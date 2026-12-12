using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    [Fact(Timeout = 30_000)]
    public async Task OnlyTheLatestWaitingReportRunsBeforeAnEarlierQueuedNavigation()
    {
        var initial = State(new SettingsRoute());
        var target = State(new ProductRoute("item"));
        var earlier = new NavigationReconciliation(initial, target, NavigationReconciliationSource.HostBack);
        var latest = new NavigationReconciliation(initial, target, NavigationReconciliationSource.BranchChanged, "Tab selected");
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<NavigationState> plannedFrom = [];
        var planner = new Planner(async (context, token) =>
        {
            plannedFrom.Add(context.CurrentState);
            if (plannedFrom.Count == 1)
            {
                started.SetResult();
                await release.Task.WaitAsync(token);
            }
            return new NavigationPlan(context.CurrentState);
        });
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = initial, Diagnostics = _diagnostics });
        using var subscription = _diagnostics.Subscribe(_events.Add);

        var first = router.NavigateAsync(Request, Token);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        var next = router.NavigateAsync(Request, Token);
        _presenter.Report(earlier);
        _presenter.Report(latest);
        release.SetResult();
        await Task.WhenAll(first, next).WaitAsync(Token);

        Assert.Equal(2, plannedFrom.Count);
        Assert.Same(target, plannedFrom[1]);
        Assert.Equal([NavigationPlanKind.Navigate, NavigationPlanKind.Reconcile, NavigationPlanKind.Navigate],
            router.History.Select(entry => entry.Kind));
        Assert.Equal(3, _presenter.Calls.Count);
        var (plan, context, token) = _presenter.Calls[1];
        Assert.False(token.CanBeCanceled);
        Assert.Same(latest, context.Reconciliation);
        Assert.Same(initial, context.CurrentState);
        Assert.Same(target, plan.TargetState);
        Assert.Equal(latest.Reason, plan.Reason);
        Assert.Equal(NavigationPlanKind.Reconcile, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Equal(context.OperationId, router.History[1].OperationId);
        Assert.Equal(NavigationRequestSource.HostReconciliation, router.History[1].Source);
        Assert.False(router.History[1].UsedFallback);
        Assert.Equal(router.History.Select(entry => entry.OperationId), _events.Select(e => e.OperationId).Distinct());
        var events = _events.Where(e => e.OperationId == context.OperationId).ToArray();
        Assert.Equal([OperationStarted, ReconciliationStarted, PresentationStarted, PresentationCompleted,
            ReconciliationCompleted, OperationCompleted], events.Select(e => e.Kind));
        Assert.Equal(NavigationRequestSource.HostReconciliation, events[0].Data[Keys.RequestSource]);
        Assert.Equal(latest.Source, events[1].Data[Keys.ReconciliationSource]);
        Assert.Equal(latest.Reason, events[1].Data[Keys.Reason]);
        Assert.DoesNotContain(_events, e => e.Kind == ReconciliationFailed);
    }

    [Fact(Timeout = 30_000)]
    public async Task AReportThatBecameStaleWhileWaitingFailsWithoutPresentationEvenForAnEqualState()
    {
        var initial = new NavigationState([]);
        Assert.Equal(initial, NavigationState.Empty);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var planner = new Planner(async (_, token) =>
        {
            started.SetResult();
            await release.Task.WaitAsync(token);
            return new NavigationPlan(NavigationState.Empty);
        });
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = initial, Diagnostics = _diagnostics });
        using var subscription = _diagnostics.Subscribe(_events.Add);
        var navigation = router.NavigateAsync(Request, Token);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        _presenter.Report(new(initial, State(new SettingsRoute()), NavigationReconciliationSource.ModalDismissed));
        release.SetResult();
        var result = await navigation;
        await router.DisposeAsync();

        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Equal(result.OperationId, Assert.Single(router.History).OperationId);
        Assert.Same(result.Plan, Assert.Single(_presenter.Calls).Plan);
        Assert.Equal([OperationStarted, ReconciliationStarted, ReconciliationFailed, OperationFailed],
            _events.Where(e => e.OperationId != result.OperationId).Select(e => e.Kind));
        Assert.DoesNotContain(Keys.Reason, _events[^2].Data.Keys);
    }

    [Theory(Timeout = 30_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusalIsDiagnosedWithoutCommitAndTheQueueMovesOn(bool synchronous)
    {
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { Diagnostics = _diagnostics });
        var initial = router.CurrentState;
        var error = new InvalidOperationException("private details");
        _presenter.Apply = _ =>
        {
            _presenter.Apply = null;
            return synchronous ? throw error : ValueTask.FromException(error);
        };
        _presenter.Report(new(initial, State(new SettingsRoute()), NavigationReconciliationSource.HostBack));
        var next = await router.NavigateAsync(Request, TestContext.Current.CancellationToken);

        Assert.Same(initial, _presenter.Calls[1].Context.CurrentState);
        Assert.Equal(next.OperationId, Assert.Single(router.History).OperationId);
        Assert.Equal([OperationStarted, ReconciliationStarted, PresentationStarted, PresentationFailed,
            ReconciliationFailed, OperationFailed], _events.Where(e => e.OperationId != next.OperationId).Select(e => e.Kind));
        Assert.Equal(typeof(InvalidOperationException).FullName, _events[4].Data[Keys.ExceptionType]);
        Assert.DoesNotContain(Keys.ExceptionMessage, _events[4].Data.Keys);
    }

    [Fact(Timeout = 30_000)]
    public async Task DisposalDetachesOnceAndDrainsAReportEvenWhenALaterSubscriberThrows()
    {
        var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { Diagnostics = _diagnostics });
        var report = new NavigationReconciliation(router.CurrentState, State(new SettingsRoute()),
            NavigationReconciliationSource.HostBack);
        var captured = _presenter.Subscribers;
        Assert.NotNull(captured);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _presenter.Apply = async _ =>
        {
            started.SetResult();
            await release.Task.WaitAsync(Token);
        };
        List<NavigationState> seen = [];
        using var subscription = _diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            seen.Add(router.CurrentState);
        });
        Task? drain = null;
        _presenter.ReconciliationRequested += (_, _) =>
        {
            drain = router.DisposeAsync().AsTask();
            Assert.False(drain.IsCompleted);
            Assert.Empty(_events);
            throw new InvalidOperationException();
        };
        Assert.Throws<InvalidOperationException>(() => _presenter.Report(report));
        Assert.NotNull(drain);
        var repeated = router.DisposeAsync().AsTask();
        NavigationReconciliationRequestedEventArgs.Raise(_presenter, captured, report);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(drain.IsCompleted);
        Assert.False(repeated.IsCompleted);
        Assert.Same(report.BaseState, router.CurrentState);
        Assert.Empty(router.History);
        release.SetResult();
        await Task.WhenAll(drain, repeated).WaitAsync(Token);

        Assert.Same(report.TargetState, router.CurrentState);
        Assert.Single(router.History);
        Assert.Single(_presenter.Calls);
        Assert.Equal(6, seen.Count);
        Assert.All(seen.Skip(3), state => Assert.Same(report.TargetState, state));
        Assert.Single(_presenter.Subscribers!.GetInvocationList());
        Assert.Equal(1, _presenter.Removals);
        Assert.False(_presenter.Disposed);
    }

    [Fact(Timeout = 30_000)]
    public async Task AFailedRemovalStillDrainsTheReportAndFailsBothDisposals()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _presenter.Apply = async _ => await release.Task.WaitAsync(TestContext.Current.CancellationToken);
        _presenter.ThrowOnRemove = true;
        var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter);
        _presenter.Report(new(router.CurrentState, NavigationState.Empty, NavigationReconciliationSource.HostBack));

        var first = router.DisposeAsync().AsTask();
        var second = router.DisposeAsync().AsTask();
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        release.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.WaitAsync(Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.WaitAsync(Token));
        Assert.Equal(1, _presenter.Removals);
        Assert.Single(router.History);
    }

    [Fact]
    public async Task AReportDuringRegistrationIsIgnoredEvenWhenRegistrationSucceeds()
    {
        var report = new NavigationReconciliation(NavigationState.Empty, NavigationState.Empty,
            NavigationReconciliationSource.HostBack);
        _presenter.OnAdd = () => _presenter.Report(report);
        var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter);
        await router.DisposeAsync();

        Assert.Empty(_presenter.Calls);
        Assert.Empty(router.History);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedRegistrationNeverActivatesTheCapturedHandler(bool cleanupFails)
    {
        // Retain the otherwise unreachable router so we can drain every turn before asserting no calls.
        var pipeline = new NavigationRequestPipeline(new NavigationRequestResolver(Routes, null), [], [], 0);
        var router = new RouterNavigator(new Planner(), _presenter, pipeline, new DefaultBackNavigator(), [],
            new RouterCommitStore(NavigationState.Empty, 1), _diagnostics);
        using var subscription = _diagnostics.Subscribe(_events.Add);
        var report = new NavigationReconciliation(NavigationState.Empty, NavigationState.Empty,
            NavigationReconciliationSource.HostBack);
        var failure = new InvalidOperationException();
        EventHandler<NavigationReconciliationRequestedEventArgs>? captured = null;
        _presenter.ThrowOnRemove = cleanupFails;
        _presenter.OnAdd = () =>
        {
            captured = _presenter.Subscribers;
            _presenter.Report(report);
            throw failure;
        };

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(router.AttachPresenter));
        Assert.Equal(1, _presenter.Removals);
        Assert.NotNull(captured);
        NavigationReconciliationRequestedEventArgs.Raise(_presenter, captured, report);
        _presenter.ThrowOnRemove = false;
        await router.DisposeAsync();

        Assert.Empty(_presenter.Calls);
        Assert.Empty(router.History);
        Assert.Empty(_events);
    }

    [Fact]
    public void AFailedSubscriptionDoesNotLeaveTheRouterAttached()
    {
        var presenter = new Presenter { OnAdd = () => throw new InvalidOperationException() };
        Assert.Throws<InvalidOperationException>(() => RouterNavigatorFactory.Create(Routes, new Planner(), presenter));
        Assert.Null(presenter.Subscribers);
    }
}
