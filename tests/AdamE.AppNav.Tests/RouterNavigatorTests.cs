using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    private static readonly RouteMetadataKey<int> Step = new("step");
    private static readonly RouteTable Routes = new RouteTableBuilder()
        .Map("/products/{id}", c => new ProductRoute(c.Path("id")))
        .AddQueryMetadata(Step)
        .Build();

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static RouterNavigationRequest Request => RouterNavigationRequest.FromRoute(
        new SettingsRoute(), NavigationRequestSource.InAppCommand);

    private readonly NavigationDiagnostics _diagnostics = new();
    private readonly List<NavigationDiagnosticEvent> _events = [];
    private readonly Presenter _presenter = new();

    [Fact]
    public async Task TypedNavigationCommitsThePlanBeforeCompletionObserversRun()
    {
        var initial = State(new ProductRoute("first"));
        var request = Request;
        var plan = new NavigationPlan(State(new ProductRoute("actual")), NavigationPlanKind.Navigate, true, null);
        NavigationPlanningContext? planning = null;
        var planner = new Planner((context, token) =>
        {
            Assert.Equal(Token, token);
            planning = context;
            return ValueTask.FromResult(plan);
        });
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = initial, Diagnostics = _diagnostics });
        List<NavigationState> seen = [];
        using var subscription = _diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            seen.Add(router.CurrentState);
        });

        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Empty(_presenter.Calls);
        var result = await router.NavigateAsync(request, Token);

        Assert.NotNull(planning);
        Assert.Same(request, planning.Request);
        Assert.Same(request.Route, planning.Route);
        Assert.Same(planning.Route, result.ResolvedRoute);
        Assert.Same(initial, planning.CurrentState);
        Assert.Equal(result.OperationId, planning.OperationId);
        var call = Assert.Single(_presenter.Calls);
        Assert.Same(plan, call.Plan);
        Assert.Same(initial, call.Context.CurrentState);
        Assert.Equal(Token, call.Token);
        Assert.Equal(result.OperationId, call.Context.OperationId);
        Assert.Null(call.Context.Reconciliation);
        Assert.Same(plan, result.Plan);
        Assert.Same(plan.TargetState, result.CommittedState);
        Assert.Same(plan.TargetState, router.CurrentState);
        var entry = Assert.Single(router.History);
        Assert.Equal(result.OperationId, entry.OperationId);
        Assert.Equal(request.Source, entry.Source);
        Assert.True(entry.ContextualFallback);
        Assert.False(entry.UsedFallback);
        Assert.Equal([OperationStarted, PlanningStarted, PlanningCompleted, PresentationStarted,
            PresentationCompleted, OperationCompleted], _events.Select(e => e.Kind));
        Assert.All(_events, e => Assert.Equal(result.OperationId, e.OperationId));
        Assert.All(seen.Take(4), state => Assert.Same(initial, state));
        Assert.All(seen.Skip(4), state => Assert.Same(plan.TargetState, state));
        Assert.Equal(request.Source, _events[0].Data[Keys.RequestSource]);
        Assert.Equal(typeof(SettingsRoute).FullName, _events[1].Data[Keys.RouteType]);
        Assert.Equal(true, _events[2].Data[Keys.ContextualFallback]);
        Assert.Equal(NavigationPlanKind.Navigate, _events[3].Data[Keys.PlanKind]);
    }

    [Fact]
    public async Task ARedirectRunsTheCopiedPipelineAndPlansTheFinalMatchWithItsMetadata()
    {
        var link = new Uri("/products/42?step=7", UriKind.Relative);
        var original = RouterNavigationRequest.FromUri(new Uri("/missing", UriKind.Relative),
            NavigationRequestSource.AppLink);
        var fallback = new SettingsRoute();
        List<INavigationRequestTransformer> transformers = [new MarkWindow()];
        List<INavigationRequestPolicy> policies = [new RedirectFallback(fallback, link)];
        var planner = new Planner((context, _) =>
        {
            Assert.Same(link, context.Request.Uri);
            Assert.Equal("detail", context.Request.WindowId);
            Assert.Equal(new ProductRoute("42"), context.Route);
            Assert.Equal(RouteMetadata.Empty.With(Step, 7), context.Metadata);
            return ValueTask.FromResult(new NavigationPlan(State(context.Route)));
        });
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter, new()
        {
            Diagnostics = _diagnostics,
            FallbackRoute = fallback,
            RequestTransformers = transformers,
            RequestPolicies = policies,
            MaxRedirects = 1,
        });
        transformers.Clear();
        policies.Clear();

        var result = await router.NavigateAsync(original, Token);

        Assert.False(result.UsedFallback);
        Assert.Equal(new ProductRoute("42"), result.ResolvedRoute);
        Assert.Equal(original.Source, Assert.Single(router.History).Source);
        Assert.All(_events, e => Assert.Equal(result.OperationId, e.OperationId));
        Assert.Equal([RouteFallbackSelected, RouteMatched],
            _events.Where(e => e.Kind is RouteFallbackSelected or RouteMatched).Select(e => e.Kind));
    }

    [Fact]
    public async Task ResolutionAndRedirectFailuresLeaveTheLastCommittedSnapshotIntact()
    {
        var fallback = new SettingsRoute();
        var link = new Uri("/missing", UriKind.Relative);
        var request = RouterNavigationRequest.FromUri(link, NavigationRequestSource.Push);
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, new()
        {
            Diagnostics = _diagnostics,
            FallbackRoute = fallback,
            RequestPolicies = [new RedirectFallback(fallback, new Uri("/other", UriKind.Relative))],
            MaxRedirects = 0,
        });
        await router.NavigateAsync(Request, Token);
        var state = router.CurrentState;
        var history = router.History;

        await Assert.ThrowsAsync<InvalidOperationException>(() => router.NavigateAsync(request, Token));
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => router.NavigateAsync(
            request.WithTarget(new Uri("/products/42?step=bad", UriKind.Relative)), Token));

        Assert.Same(state, router.CurrentState);
        Assert.Same(history, router.History);
        Assert.Single(_presenter.Calls);
        Assert.Equal(2, _events.Count(e => e.Kind == OperationFailed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(NavigationPlanKind.Back)]
    [InlineData(NavigationPlanKind.Reconcile)]
    [InlineData(NavigationPlanKind.Refresh)]
    public async Task InvalidPlansFailBeforePresentation(NavigationPlanKind? kind)
    {
        using var subscription = _diagnostics.Subscribe(_events.Add);
        NavigationPlan? invalid = kind is null ? null : new(NavigationState.Empty, kind.Value, false, null);
        await using var router = RouterNavigatorFactory.Create(Routes,
            new Planner((_, _) => ValueTask.FromResult(invalid!)), _presenter, new() { Diagnostics = _diagnostics });

        await Assert.ThrowsAsync<InvalidOperationException>(() => router.NavigateAsync(Request, Token));

        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Empty(_presenter.Calls);
        Assert.Equal([OperationStarted, PlanningStarted, PlanningFailed, OperationFailed], _events.Select(e => e.Kind));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ACallbackFailurePreservesTheExceptionAndTheCommit(bool presentation, bool asynchronous)
    {
        var failure = new FormatException("secret");
        var planner = new Planner((context, _) => presentation
            ? ValueTask.FromResult(new NavigationPlan(State(context.Route)))
            : asynchronous ? ValueTask.FromException<NavigationPlan>(failure) : throw failure);
        _presenter.Apply = _ => asynchronous ? ValueTask.FromException(failure) : throw failure;
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { Diagnostics = _diagnostics });

        var actual = await Assert.ThrowsAsync<FormatException>(() => router.NavigateAsync(Request, Token));

        Assert.Same(failure, actual);
        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Equal(presentation ? PresentationFailed : PlanningFailed, _events[^2].Kind);
        Assert.Equal(OperationFailed, _events[^1].Kind);
        Assert.All(_events.TakeLast(2), e =>
        {
            Assert.Equal(typeof(FormatException).FullName, e.Data[Keys.ExceptionType]);
            Assert.DoesNotContain("secret", e.Message);
            Assert.DoesNotContain(Keys.ExceptionMessage, e.Data.Keys);
        });
    }

    [Theory]
    [InlineData(PlanningStarted, false)]
    [InlineData(PlanningCompleted, false)]
    [InlineData(PresentationStarted, true)]
    public async Task CancellationStopsBeforeTheNextCallButStartedCallsReceiveTheToken(
        NavigationDiagnosticEventKind cancelAt, bool presented)
    {
        using var cancellation = new CancellationTokenSource();
        using var subscription = _diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            if (e.Kind == cancelAt)
                cancellation.Cancel();
        });
        var planner = new Planner((context, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            Assert.Equal(cancelAt == PlanningStarted, token.IsCancellationRequested);
            return ValueTask.FromResult(new NavigationPlan(State(context.Route)));
        });
        _presenter.Apply = token => ValueTask.FromCanceled(token);
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { Diagnostics = _diagnostics });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.NavigateAsync(Request, cancellation.Token));

        Assert.Empty(router.History);
        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Equal(presented ? 1 : 0, _presenter.Calls.Count);
        Assert.Equal(presented ? PresentationFailed : PlanningCompleted, _events[^2].Kind);
        Assert.Equal(OperationFailed, _events[^1].Kind);
    }

    [Fact(Timeout = 30_000)]
    public async Task SuccessfulPresentationAfterCancellationCommitsBeforeTheNextTurnAndDisposalDrainsBoth()
    {
        using var cancellation = new CancellationTokenSource();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var caller = new AsyncLocal<int>();
        List<int> callers = [];
        List<NavigationState> states = [];
        var planner = new Planner((context, _) =>
        {
            callers.Add(caller.Value);
            states.Add(context.CurrentState);
            caller.Value = -1;
            return ValueTask.FromResult(new NavigationPlan(State(context.Route)));
        });
        _presenter.Apply = async _ =>
        {
            started.TrySetResult();
            await finish.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { Diagnostics = _diagnostics, MaxHistoryEntries = 1 });
        caller.Value = 1;
        var first = router.NavigateAsync(Request, cancellation.Token);
        await started.Task.WaitAsync(Token);
        cancellation.Cancel();
        using var waiting = new CancellationTokenSource();
        var skipped = router.NavigateAsync(Request, waiting.Token);
        caller.Value = 2;
        var second = router.NavigateAsync(Request, Token);
        waiting.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => skipped.WaitAsync(Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.NavigateAsync(Request, waiting.Token));
        var drain = router.DisposeAsync().AsTask();
        var repeated = router.DisposeAsync().AsTask();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => router.NavigateAsync(Request, Token));
        Assert.False(drain.IsCompleted);
        Assert.False(repeated.IsCompleted);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.Empty(router.History);
        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Single(_presenter.Calls);

        finish.SetResult();
        await Task.WhenAll(drain, repeated).WaitAsync(Token);
        var a = await first;
        var b = await second;

        Assert.NotEqual(a.OperationId, b.OperationId);
        Assert.Same(a.CommittedState, states[1]);
        Assert.Same(b.CommittedState, router.CurrentState);
        Assert.Equal(b.OperationId, Assert.Single(router.History).OperationId);
        Assert.Equal([1, 2], callers);
        Assert.Equal(2, caller.Value);
        Assert.Equal([a.OperationId, b.OperationId], _events.Select(e => e.OperationId).Distinct());
        Assert.Equal(2, _events.Count(e => e.Kind == OperationCompleted));
        Assert.False(_presenter.Disposed);
    }

    [Fact]
    public async Task SuccessfulFallbackCanCommitWithoutKeepingHistory()
    {
        var fallback = new SettingsRoute();
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { FallbackRoute = fallback, MaxHistoryEntries = 0 });
        var request = RouterNavigationRequest.FromUri(new Uri("/missing", UriKind.Relative),
            NavigationRequestSource.AppLink);

        var result = await router.NavigateAsync(request, Token);

        Assert.True(result.UsedFallback);
        Assert.Same(fallback, result.ResolvedRoute);
        Assert.Same(result.CommittedState, router.CurrentState);
        Assert.Empty(router.History);
    }

    [Fact]
    public async Task HostOperationsAndNullRequestsCannotBeSubmitted()
    {
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter);
        await Assert.ThrowsAsync<ArgumentNullException>(() => router.NavigateAsync(null!, Token));
        foreach (var source in new[] { NavigationRequestSource.HostBack, NavigationRequestSource.HostReconciliation })
        {
            var request = RouterNavigationRequest.FromRoute(new SettingsRoute(), source);
            await Assert.ThrowsAsync<ArgumentException>(() => router.NavigateAsync(request, Token));
        }
        Assert.Empty(_presenter.Calls);
    }

    [Fact]
    public void TheFactoryRejectsMissingDependenciesInvalidListsAndNegativeLimits()
    {
        var planner = new Planner();
        Assert.Throws<ArgumentNullException>("routes", () => RouterNavigatorFactory.Create(null!, planner, _presenter));
        Assert.Throws<ArgumentNullException>("planner", () => RouterNavigatorFactory.Create(Routes, null!, _presenter));
        Assert.Throws<ArgumentNullException>("presenter", () => RouterNavigatorFactory.Create(Routes, planner, null!));
        Assert.Throws<ArgumentNullException>(() => Create(new() { InitialState = null! }));
        Assert.Throws<ArgumentNullException>(() => Create(new() { RequestTransformers = null! }));
        Assert.Throws<ArgumentNullException>(() => Create(new() { RequestPolicies = null! }));
        Assert.Throws<ArgumentException>(() => Create(new() { RequestTransformers = [null!] }));
        Assert.Throws<ArgumentException>(() => Create(new() { RequestPolicies = [null!] }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(new() { MaxRedirects = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(new() { MaxHistoryEntries = -1 }));

        IRouterNavigator Create(RouterNavigatorFactoryOptions options) =>
            RouterNavigatorFactory.Create(Routes, planner, _presenter, options);
    }

    private static NavigationState State(AppRoute route) =>
        new([new WindowNode("main", new StackNode("root", [new RouteEntry("a", route)]))]);

    private sealed class Planner(
        Func<NavigationPlanningContext, CancellationToken, ValueTask<NavigationPlan>>? plan = null)
        : IAppNavigationPlanner
    {
        public ValueTask<NavigationPlan> CreatePlanAsync(NavigationPlanningContext context,
            CancellationToken cancellationToken = default) =>
            plan?.Invoke(context, cancellationToken) ?? ValueTask.FromResult(new NavigationPlan(State(context.Route)));
    }

    private sealed class Presenter : INavigationPresenter, IAsyncDisposable
    {
        public EventHandler<NavigationReconciliationRequestedEventArgs>? Subscribers { get; private set; }
        public int Removals { get; private set; }
        public bool ThrowOnAdd { get; init; }
        public bool ThrowOnRemove { get; set; }

        public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested
        {
            add
            {
                Subscribers += value;
                if (ThrowOnAdd)
                    throw new InvalidOperationException();
            }
            remove
            {
                Removals++;
                Subscribers -= value;
                if (ThrowOnRemove)
                    throw new InvalidOperationException();
            }
        }

        public void Report(NavigationReconciliation report) =>
            NavigationReconciliationRequestedEventArgs.Raise(this, Subscribers, report);

        public List<(NavigationPlan Plan, NavigationPresentationContext Context, CancellationToken Token)> Calls { get; } = [];
        public Func<CancellationToken, ValueTask>? Apply { get; set; }
        public bool Disposed { get; private set; }

        public ValueTask ApplyAsync(NavigationPlan plan, NavigationPresentationContext context,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((plan, context, cancellationToken));
            return Apply?.Invoke(cancellationToken) ?? ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class MarkWindow : INavigationRequestTransformer
    {
        public ValueTask<RouterNavigationRequest> TransformAsync(NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(context.Request.WithWindowId("detail"));
    }

    private sealed class RedirectFallback(AppRoute fallback, Uri link) : INavigationRequestPolicy
    {
        public ValueTask<RouterNavigationRequest> ApplyAsync(NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(
                ReferenceEquals(context.Route, fallback) ? context.Request.WithTarget(link) : context.Request);
    }
}
