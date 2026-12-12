using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    private static WindowNode Editor(string entryId) =>
        new WindowNode("editor").PushModal(new ModalNode("sheet", new RouteEntry(entryId, new SettingsRoute())));

    [Fact]
    public async Task HostBackChecksTheNamedWindowAndCommitsBeforeNotifyingObserversEvenAfterLateCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var main = new WindowNode("main");
        NavigationState initial = new([main, Editor("entry")], main.Id);
        var planner = new Planner((_, _) => throw new InvalidOperationException());
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = initial, Diagnostics = _diagnostics });
        NavigationState? observed = null;
        using var subscription = _diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            if (e.Kind == PresentationCompleted)
                observed = router.CurrentState;
        });
        _presenter.Apply = _ =>
        {
            Assert.Same(initial, router.CurrentState);
            Assert.Empty(router.History);
            cancellation.Cancel();
            return ValueTask.CompletedTask;
        };

        var back = await router.BackAsync("editor", NavigationRequestSource.HostBack, "entry", cancellation.Token);

        Assert.Equal(BackNavigationStatus.Completed, back.Status);
        var result = Assert.IsType<NavigationResult>(back.NavigationResult);
        var (plan, presentation, token) = Assert.Single(_presenter.Calls);
        Assert.Equal(cancellation.Token, token);
        Assert.Same(initial, presentation.CurrentState);
        Assert.Null(presentation.Reconciliation);
        Assert.Same(plan, result.Plan);
        Assert.True(result.Presented);
        Assert.Null(result.ResolvedRoute);
        Assert.False(result.UsedFallback);
        Assert.Same(result.CommittedState, observed);
        Assert.Same(observed, router.CurrentState);
        Assert.Same(main, router.CurrentState.ActiveWindow);
        Assert.Empty(router.CurrentState.FindWindow("editor")!.Modals);
        var entry = Assert.Single(router.History);
        Assert.Equal(NavigationPlanKind.Back, entry.Kind);
        Assert.Equal(NavigationRequestSource.HostBack, entry.Source);
        Assert.False(entry.UsedFallback);
        Assert.False(entry.ContextualFallback);
        Assert.Equal(back.OperationId, entry.OperationId);
        Assert.Equal(back.OperationId, result.OperationId);
        Assert.Equal(back.OperationId, presentation.OperationId);
        Assert.Equal([OperationStarted, BackStarted, PresentationStarted, PresentationCompleted, BackCompleted,
            OperationCompleted], _events.Select(e => e.Kind));
        Assert.Equal(entry.Source, _events[0].Data[Keys.RequestSource]);
        Assert.All(_events, e =>
        {
            Assert.Equal(back.OperationId, e.OperationId);
            Assert.DoesNotContain(Keys.RequestDisposition, e.Data.Keys);
        });
    }

    [Theory]
    [InlineData("editor", "sheet")]
    [InlineData("editor", "ENTRY")]
    [InlineData("missing", "entry")]
    [InlineData(null, "covered")]
    public async Task StaleModalConsumesBackBeforeCallingEvenACustomNavigator(string? window, string expected)
    {
        var editor = Editor("covered").PushModal(new ModalNode("top", new RouteEntry("entry", new SettingsRoute())));
        NavigationState initial = new([editor]);
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, new()
        {
            InitialState = initial,
            BackNavigator = new Navigator((_, _) => throw new InvalidOperationException()),
            Diagnostics = _diagnostics,
        });

        var back = await router.BackAsync(window, expectedModalEntryId: expected, cancellationToken: Token);

        Assert.Equal(BackNavigationStatus.Canceled, back.Status);
        Assert.Null(back.NavigationResult);
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Empty(_presenter.Calls);
        Assert.Equal([OperationStarted, BackStarted, BackCanceled, OperationCompleted], _events.Select(e => e.Kind));
        Assert.All(_events, e => Assert.Equal(back.OperationId, e.OperationId));
    }

    [Fact(Timeout = 30_000)]
    public async Task QueuedBackRechecksModalAfterReplacementAndWaitingCancellationSkipsItsTurn()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var waiting = new CancellationTokenSource();
        NavigationState replacement = new([Editor("new")]);
        var planner = new Planner((_, _) => ValueTask.FromResult(new NavigationPlan(replacement)));
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = new([Editor("old")]) });
        _presenter.Apply = async _ =>
        {
            started.SetResult();
            await finish.Task.WaitAsync(TestContext.Current.CancellationToken);
        };

        var replacing = router.NavigateAsync(Request, Token);
        await started.Task.WaitAsync(Token);
        var canceled = router.BackAsync(cancellationToken: waiting.Token);
        var stale = router.BackAsync(expectedModalEntryId: "old", cancellationToken: Token);
        try
        {
            waiting.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled.WaitAsync(Token));
            Assert.False(stale.IsCompleted);
        }
        finally
        {
            finish.TrySetResult();
        }

        await replacing;
        Assert.Equal(BackNavigationStatus.Canceled, (await stale).Status);
        Assert.Single(_presenter.Calls);
        Assert.Same(replacement, router.CurrentState);
        Assert.Equal(NavigationPlanKind.Navigate, Assert.Single(router.History).Kind);
        await router.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => router.BackAsync(cancellationToken: Token));
    }

    [Fact]
    public async Task PoliciesSeeTheExactCandidateInRegistrationOrderUntilVetoAndSkipUnhandledBack()
    {
        var initial = State(new SettingsRoute());
        var plan = new NavigationPlan(NavigationState.Empty, NavigationPlanKind.Back, false, null);
        BackPlanningContext? input = null;
        var navigator = new Navigator((context, token) =>
        {
            Assert.Equal(Token, token);
            input = context;
            return ValueTask.FromResult(context.CurrentState == initial ? plan : null);
        });
        List<int> calls = [];
        bool allow = false;
        IBackPolicy Policy(int index) => new Policy((context, token) =>
        {
            Assert.Equal(Token, token);
            Assert.Same(input, context.PlanningContext);
            Assert.Same(plan, context.Plan);
            calls.Add(index);
            return ValueTask.FromResult(index != 2 || allow);
        });
        List<IBackPolicy> policies = [Policy(1), Policy(2), Policy(3)];
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, new()
        {
            InitialState = initial,
            BackNavigator = navigator,
            BackPolicies = policies,
            Diagnostics = _diagnostics,
        });
        policies.Clear();

        var veto = await router.BackAsync("main", cancellationToken: Token);

        Assert.Equal(BackNavigationStatus.Canceled, veto.Status);
        Assert.Null(veto.NavigationResult);
        Assert.Equal(veto.OperationId, input!.OperationId);
        Assert.Equal("main", input.WindowId);
        Assert.Equal(NavigationRequestSource.InAppCommand, input.Source);
        Assert.Same(initial, input.CurrentState);
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(_presenter.Calls);
        Assert.Empty(router.History);
        Assert.Equal([1, 2], calls);
        Assert.Equal([OperationStarted, BackStarted, BackPolicyStarted, BackPolicyCompleted, BackPolicyStarted,
            BackPolicyCompleted, BackCanceled, OperationCompleted], _events.Select(e => e.Kind));

        allow = true;
        var success = await router.BackAsync(cancellationToken: Token);
        Assert.Equal(BackNavigationStatus.Completed, success.Status);
        Assert.NotEqual(veto.OperationId, success.OperationId);
        Assert.Same(plan, Assert.Single(_presenter.Calls).Plan);
        Assert.Equal(NavigationRequestSource.InAppCommand, Assert.Single(router.History).Source);
        _events.Clear();
        var root = await router.BackAsync(cancellationToken: Token);
        Assert.Equal(BackNavigationStatus.Unhandled, root.Status);
        Assert.Null(root.NavigationResult);
        Assert.Equal([OperationStarted, BackStarted, BackUnhandled, OperationCompleted], _events.Select(e => e.Kind));
        Assert.Equal([1, 2, 1, 2, 3], calls);
        Assert.Single(_presenter.Calls);
        Assert.Single(router.History);
    }

    [Theory]
    [InlineData("navigator")]
    [InlineData("wrong kind")]
    [InlineData("policy")]
    [InlineData("presenter")]
    public async Task BackFailurePropagatesWithoutPublishingAndAllowsRetry(string step)
    {
        bool retry = false;
        var error = new FormatException("secret");
        NavigationState initial = new([Editor("entry")]);
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, new()
        {
            InitialState = initial,
            Diagnostics = _diagnostics,
            BackNavigator = new Navigator((context, token) => !retry && step == "navigator" ? throw error :
                !retry && step == "wrong kind" ? ValueTask.FromResult<NavigationPlan?>(new(initial)) :
                new DefaultBackNavigator().CreatePlanAsync(context, token)),
            BackPolicies = [new Policy((_, _) => !retry && step == "policy" ?
                ValueTask.FromException<bool>(error) : ValueTask.FromResult(true))],
        });
        _presenter.Apply = _ => !retry && step == "presenter" ? ValueTask.FromException(error) : ValueTask.CompletedTask;

        Task<BackNavigationResult> Run() => router.BackAsync(cancellationToken: Token);
        if (step == "wrong kind")
            await Assert.ThrowsAsync<InvalidOperationException>(Run);
        else
            Assert.Same(error, await Assert.ThrowsAsync<FormatException>(Run));

        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Equal(step == "presenter" ? 1 : 0, _presenter.Calls.Count);
        Assert.Equal(BackFailed, _events[^2].Kind);
        Assert.Equal(OperationFailed, _events[^1].Kind);
        Assert.Equal(step == "policy", _events.Any(e => e.Kind == BackPolicyFailed));
        Assert.All(_events, e => Assert.DoesNotContain("secret", e.Message));

        retry = true;
        Assert.Equal(BackNavigationStatus.Completed, (await Run()).Status);
        Assert.Single(router.History);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationDuringACallbackWinsOverNoPlanOrVeto(bool planning)
    {
        using var cancel = new CancellationTokenSource();
        NavigationState initial = new([Editor("entry")]);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, new()
        {
            InitialState = initial,
            BackNavigator = new Navigator((context, token) =>
            {
                if (!planning)
                    return new DefaultBackNavigator().CreatePlanAsync(context, token);
                cancel.Cancel();
                return ValueTask.FromResult<NavigationPlan?>(null);
            }),
            BackPolicies = [new Policy((_, _) =>
            {
                cancel.Cancel();
                return ValueTask.FromResult(false);
            })],
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.BackAsync(cancellationToken: cancel.Token));
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Empty(_presenter.Calls);
    }

    [Fact]
    public async Task BackRejectsInvalidInputs()
    {
        IRouterNavigator Create(RouterNavigatorFactoryOptions options) =>
            RouterNavigatorFactory.Create(Routes, new Planner(), _presenter, options);
        Assert.Throws<ArgumentNullException>(() => Create(new() { BackNavigator = null! }));
        Assert.Throws<ArgumentNullException>(() => Create(new() { BackPolicies = null! }));
        Assert.Throws<ArgumentException>(() => Create(new() { BackPolicies = [null!] }));
        await using var router = Create(new());
        await Assert.ThrowsAsync<ArgumentException>(() => router.BackAsync(" ", cancellationToken: Token));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            router.BackAsync(expectedModalEntryId: "", cancellationToken: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            router.BackAsync(source: NavigationRequestSource.Test, cancellationToken: Token));
    }

    private sealed class Navigator(Func<BackPlanningContext, CancellationToken, ValueTask<NavigationPlan?>> plan)
        : IBackNavigator
    {
        public ValueTask<NavigationPlan?> CreatePlanAsync(BackPlanningContext context,
            CancellationToken cancellationToken = default) => plan(context, cancellationToken);
    }

    private sealed class Policy(Func<BackPolicyContext, CancellationToken, ValueTask<bool>> check) : IBackPolicy
    {
        public ValueTask<bool> CanGoBackAsync(BackPolicyContext context, CancellationToken cancellationToken = default) =>
            check(context, cancellationToken);
    }
}
