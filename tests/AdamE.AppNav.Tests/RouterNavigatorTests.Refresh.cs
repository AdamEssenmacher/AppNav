using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheHostExplicitlyPresentsTheInitialStateWithoutANavigation(bool empty)
    {
        var initial = empty ? NavigationState.Empty : State(new SettingsRoute());
        var planner = new Planner((_, _) => throw new InvalidOperationException());
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter, new()
        {
            InitialState = initial,
            Diagnostics = _diagnostics,
            RequestTransformers = [new MarkWindow()],
            RequestPolicies = [new RedirectFallback(new SettingsRoute(), new Uri("/other", UriKind.Relative))],
        });
        Assert.Empty(_presenter.Calls);
        Assert.Empty(_events);

        await router.RefreshAsync(Token);

        var (plan, context, token) = Assert.Single(_presenter.Calls);
        Assert.Equal(Token, token);
        Assert.Equal(NavigationPlanKind.Refresh, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Null(plan.Reason);
        Assert.Same(initial, plan.TargetState);
        Assert.Same(initial, context.CurrentState);
        Assert.Null(context.Reconciliation);
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Equal([OperationStarted, RefreshStarted, PresentationStarted, PresentationCompleted,
            RefreshCompleted, OperationCompleted], _events.Select(e => e.Kind));
        Assert.All(_events, e =>
        {
            Assert.Equal(context.OperationId, e.OperationId);
            Assert.Equal(NavigationPlanKind.Refresh, e.Data[Keys.PlanKind]);
            Assert.Equal(false, e.Data[Keys.ContextualFallback]);
            Assert.DoesNotContain(Keys.RequestSource, e.Data.Keys);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedRefreshPreservesTheEntireHistoryAndTheHostCanRetry(bool asynchronous)
    {
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { MaxHistoryEntries = 2, Diagnostics = _diagnostics });
        var first = await router.NavigateAsync(Request, Token);
        var second = await router.NavigateAsync(Request, Token);
        var history = router.History;
        using var subscription = _diagnostics.Subscribe(_events.Add);
        var failure = new FormatException("secret");
        _presenter.Apply = _ => asynchronous ? ValueTask.FromException(failure) : throw failure;

        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => router.RefreshAsync(Token)));

        Assert.Equal(3, _presenter.Calls.Count);
        Assert.Same(second.CommittedState, router.CurrentState);
        Assert.Same(history, router.History);
        Assert.Equal([OperationStarted, RefreshStarted, PresentationStarted, PresentationFailed,
            RefreshFailed, OperationFailed], _events.Select(e => e.Kind));
        Assert.All(_events.TakeLast(3), e =>
        {
            Assert.Equal(_presenter.Calls[2].Context.OperationId, e.OperationId);
            Assert.Equal(typeof(FormatException).FullName, e.Data[Keys.ExceptionType]);
            Assert.DoesNotContain("secret", e.Message);
            Assert.DoesNotContain(Keys.ExceptionMessage, e.Data.Keys);
        });

        _presenter.Apply = null;
        await router.RefreshAsync(Token);

        Assert.Equal(4, _presenter.Calls.Count);
        Assert.NotEqual(_presenter.Calls[2].Context.OperationId, _presenter.Calls[3].Context.OperationId);
        Assert.All(_presenter.Calls.Skip(2), call => Assert.Same(second.CommittedState, call.Plan.TargetState));
        Assert.Same(second.CommittedState, router.CurrentState);
        Assert.Same(history, router.History);
        Assert.Equal([first.OperationId, second.OperationId], history.Select(entry => entry.OperationId));
    }

    [Theory]
    [InlineData(RefreshStarted)]
    [InlineData(PresentationStarted)]
    public async Task ObservedCancellationFailsOnlyTheStepsThatStarted(NavigationDiagnosticEventKind cancelAt)
    {
        using var cancellation = new CancellationTokenSource();
        using var subscription = _diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            if (e.Kind == cancelAt)
                cancellation.Cancel();
        });
        _presenter.Apply = token => ValueTask.FromCanceled(token);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { Diagnostics = _diagnostics });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.RefreshAsync(cancellation.Token));

        Assert.Equal(cancelAt == RefreshStarted ? 0 : 1, _presenter.Calls.Count);
        Assert.Equal(cancelAt == RefreshStarted ? RefreshStarted : PresentationFailed, _events[^3].Kind);
        Assert.Equal(RefreshFailed, _events[^2].Kind);
        Assert.Equal(OperationFailed, _events[^1].Kind);
        Assert.Same(NavigationState.Empty, router.CurrentState);
        Assert.Empty(router.History);
    }

    [Fact(Timeout = 30_000)]
    public async Task RefreshReadsStateOnItsTurnAndSuccessfulPresentationWinsOverLateCancellationDuringDisposal()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var waiting = new CancellationTokenSource();
        using var late = new CancellationTokenSource();
        _presenter.Apply = async token =>
        {
            if (token == late.Token)
            {
                late.Cancel();
                return;
            }
            started.TrySetResult();
            await finish.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { Diagnostics = _diagnostics });

        var navigation = router.NavigateAsync(Request, Token);
        await started.Task.WaitAsync(Token);
        var skipped = router.RefreshAsync(waiting.Token);
        var accepted = router.RefreshAsync(late.Token);
        waiting.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => skipped.WaitAsync(Token));
        var drain = router.DisposeAsync().AsTask();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => router.RefreshAsync(Token));
        Assert.Single(_presenter.Calls);
        Assert.False(drain.IsCompleted);
        finish.SetResult();
        await Task.WhenAll(navigation, accepted, drain).WaitAsync(Token);

        var committed = await navigation;
        Assert.True(late.IsCancellationRequested);
        Assert.Equal(2, _presenter.Calls.Count);
        Assert.Same(committed.CommittedState, _presenter.Calls[1].Plan.TargetState);
        Assert.Same(committed.CommittedState, _presenter.Calls[1].Context.CurrentState);
        Assert.Same(committed.CommittedState, router.CurrentState);
        Assert.Equal(committed.OperationId, Assert.Single(router.History).OperationId);
        Assert.Single(_events, e => e.Kind == RefreshStarted);
        Assert.Equal(RefreshCompleted, _events[^2].Kind);
    }
}
