using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    private RouteEntryLeases Scope => Assert.IsType<RouteEntryLeases>(_presenter.Calls[^1].Context.Leases);

    private RouteEntryLease Open(string id = "a")
    {
        var lease = Scope.GetOrOpen(id, out bool opened);
        if (opened)
            lease.Close();
        return lease;
    }

    [Fact(Timeout = 30_000)]
    public async Task BackRetiresTheModalButItsModelLivesUntilTheViewFinishesDismissing()
    {
        var window = State(new SettingsRoute()).ActiveWindow!.PushModal(
            new ModalNode("sheet", new RouteEntry("modal", new ProductRoute("42"))));
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { InitialState = new([window]) });
        List<RouteEntryLease> roots = [];
        RouteEntryLease? modal = null;
        IDisposable? view = null;
        bool disposed = false;
        _presenter.Apply = _ =>
        {
            roots.Add(Open());
            if (_presenter.Calls[^1].Plan.Kind == NavigationPlanKind.Refresh)
            {
                modal = Scope.GetOrOpen("modal", out bool opened);
                try
                {
                    Assert.True(opened);
                    modal.Own(() =>
                    {
                        disposed = true;
                        return ValueTask.CompletedTask;
                    });
                    Assert.True(modal.TryAttach(out view));
                }
                finally
                {
                    modal.Close();
                }
            }
            return ValueTask.CompletedTask;
        };

        try
        {
            await router.RefreshAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(modal);
            Assert.Throws<InvalidOperationException>(() => Scope.GetOrOpen("modal", out _));
            await router.BackAsync(cancellationToken: Token);
            Assert.Same(roots[0], roots[1]);
            Assert.False(roots[0].IsRetired);
            Assert.True(modal.IsRetired);
            Assert.False(modal.Released.IsCompleted);
            Assert.False(disposed);
        }
        finally
        {
            view?.Dispose();
        }

        await modal.Released.WaitAsync(Token);
        Assert.True(disposed);
    }

    [Theory(Timeout = 30_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedReplacementRollsBackAndRecoveryRefreshReusesTheOriginal(bool cancel)
    {
        using var cancellation = new CancellationTokenSource();
        var initial = State(new ProductRoute("42"));
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter,
            new() { InitialState = initial });
        List<RouteEntryLease> attempts = [];
        _presenter.Apply = token =>
        {
            attempts.Add(Open());
            if (attempts.Count != 2)
                return ValueTask.CompletedTask;

            Assert.False(attempts[0].IsRetired);
            if (!cancel)
                throw new FormatException();
            cancellation.Cancel();
            return ValueTask.FromCanceled(token);
        };

        await router.RefreshAsync(TestContext.Current.CancellationToken);
        if (cancel)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.NavigateAsync(Request, cancellation.Token));
        else
            await Assert.ThrowsAsync<FormatException>(() => router.NavigateAsync(Request, Token));

        Assert.Throws<InvalidOperationException>(() => Scope.GetOrOpen("a", out _));
        Assert.Same(initial, router.CurrentState);
        Assert.True(attempts[1].IsRetired);
        await attempts[1].Released.WaitAsync(Token);
        await router.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Same(attempts[0], attempts[2]);
        Assert.False(attempts[0].IsRetired);
        await router.NavigateAsync(Request, Token);
        Assert.True(attempts[0].IsRetired);
        Assert.NotSame(attempts[1], attempts[3]);
        Assert.False(attempts[3].IsRetired);
    }

    [Fact(Timeout = 30_000)]
    public async Task EqualEntriesSurviveNavigationReconciliationAndStaleReports()
    {
        await using var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter);
        List<RouteEntryLease> seen = [];
        _presenter.Apply = _ =>
        {
            seen.Add(Open());
            return ValueTask.CompletedTask;
        };

        await router.NavigateAsync(Request, Token);
        await router.NavigateAsync(Request, Token);
        var report = new NavigationReconciliation(router.CurrentState, State(new SettingsRoute()),
            NavigationReconciliationSource.HostBack);
        _presenter.Report(report);
        await router.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Same(report.TargetState, router.CurrentState);
        _presenter.Report(new(report.BaseState, NavigationState.Empty, NavigationReconciliationSource.HostBack));
        await router.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(5, seen.Count);
        Assert.All(seen, lease => Assert.Same(seen[0], lease));
        Assert.False(seen[0].IsRetired);

        _presenter.Apply = null;
        _presenter.Report(new(router.CurrentState, NavigationState.Empty, NavigationReconciliationSource.HostBack));
        await router.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.True(seen[0].IsRetired);
        Assert.Same(NavigationState.Empty, router.CurrentState);
    }

    [Theory(Timeout = 30_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposalDrainsAcceptedPresentationsAndReportsCleanupDespiteRemovalFailure(bool failRemoval)
    {
        var router = RouterNavigatorFactory.Create(Routes, new Planner(), _presenter);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource cleanup = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new FormatException();
        List<RouteEntryLease> seen = [];
        _presenter.ThrowOnRemove = failRemoval;
        _presenter.Apply = async _ =>
        {
            var lease = Open();
            seen.Add(lease);
            if (seen.Count == 1)
            {
                started.SetResult();
                await finish.Task.WaitAsync(Token);
            }
            else
            {
                Assert.False(lease.IsRetired);
                lease.Own(() => new ValueTask(cleanup.Task));
            }
        };

        var navigation = router.NavigateAsync(Request, Token);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        var refresh = router.RefreshAsync(Token);
        var first = router.DisposeAsync().AsTask();
        var second = router.DisposeAsync().AsTask();
        finish.SetResult();
        await Task.WhenAll(navigation, refresh).WaitAsync(Token);
        Assert.Same(seen[0], seen[1]);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        cleanup.SetException(failure);

        foreach (var disposal in new[] { first, second, router.DisposeAsync().AsTask() })
        {
            if (failRemoval)
            {
                var error = await Assert.ThrowsAsync<AggregateException>(() => disposal.WaitAsync(Token));
                Assert.Collection(error.InnerExceptions,
                    exception => Assert.IsType<InvalidOperationException>(exception),
                    exception => Assert.Same(failure, exception));
            }
            else
            {
                Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => disposal.WaitAsync(Token)));
            }
        }
        Assert.True(seen[0].IsRetired);
        Assert.Equal(1, _presenter.Removals);
        Assert.False(_presenter.Disposed);
    }

    [Fact]
    public async Task EqualityCanFailOrCancelBeforePresentationAndIsNeverNeededToPublish()
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new EqualityProbe();
        var initial = State(new ProbeRoute(probe));
        var planner = new Planner((_, _) => ValueTask.FromResult(
            new NavigationPlan(State(new ProbeRoute(new EqualityProbe())))));
        await using var router = RouterNavigatorFactory.Create(Routes, planner, _presenter,
            new() { InitialState = initial });
        List<RouteEntryLease> seen = [];
        _presenter.Apply = _ =>
        {
            seen.Add(Open());
            probe.Compare = () => throw new FormatException();
            return ValueTask.CompletedTask;
        };

        await router.RefreshAsync(Token);
        await Assert.ThrowsAsync<FormatException>(() => router.NavigateAsync(Request, Token));
        probe.Compare = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.NavigateAsync(Request, cancellation.Token));
        Assert.Single(_presenter.Calls);
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.False(seen[0].IsRetired);

        probe.Compare = null;
        await router.NavigateAsync(Request, Token);
        Assert.Same(seen[0], seen[1]);
        Assert.Single(router.History);
    }

    private sealed record ProbeRoute(EqualityProbe Value) : AppRoute;

    private sealed class EqualityProbe
    {
        public Action? Compare { get; set; }

        public override bool Equals(object? obj)
        {
            Compare?.Invoke();
            return obj is EqualityProbe;
        }

        public override int GetHashCode() => 0;
    }
}
