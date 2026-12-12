using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    private static NavigationSurfacePresenter Presenter(Func<Func<ValueTask>, ValueTask>? dispatch = null) =>
        new(new NavigationTopology("window", "pages").WithModal("sheet", NavigationModalPlacement.OverAnyEntry)
                .WithOwnedModal("owned", _ => "owner"),
            new NavigationTopologySupport(4), dispatch ?? (work => work()));

    [Fact]
    public async Task RouterPublishesOnlyAfterAcknowledgmentAndReappliesEvenAnEqualTarget()
    {
        var presenter = Presenter();
        var surface = new Surface();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = Stack("home");
        var next = Stack("home", "next");
        await using var router = Router(presenter, initial, next);
        await router.RefreshAsync(Token);
        surface.Applying = async token =>
        {
            entered.SetResult();
            await acknowledge.Task.WaitAsync(token);
        };
        Task<NavigationResult> navigation = NavigateAsync(router, Token);
        try
        {
            Assert.Same(entered.Task, await Task.WhenAny(entered.Task, navigation).WaitAsync(Token));
            Assert.Same(initial, router.CurrentState);
            Assert.Empty(router.History);
            Assert.Equal(1, surface.Commits);
        }
        finally
        {
            acknowledge.SetResult();
        }

        await navigation;
        Assert.Same(next, router.CurrentState);
        var frame = surface.Shown!.Frame;
        surface.Applying = null;
        await router.RefreshAsync(Token);
        Assert.NotSame(frame, surface.Shown.Frame);
        Assert.Single(router.History);
        await router.BackAsync(cancellationToken: Token);
        Assert.Equal(initial, router.CurrentState);
        Assert.Equal([NavigationPlanKind.Refresh, NavigationPlanKind.Navigate, NavigationPlanKind.Refresh,
            NavigationPlanKind.Back], surface.Plans);
    }

    [Fact]
    public async Task CancellationRestoresActualSurfaceBeforeRouterAbandonsTheNewLease()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = Stack("home", "detail");
        await using var router = Router(presenter, initial, Stack("next"));
        await router.RefreshAsync(Token);
        var before = new NavigationSurfaceSnapshot(surface.Shown!.Frame, ["home"], null);
        surface.Shown = before;
        RouteEntryLease? opened = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        surface.Preparing = context =>
        {
            opened = context.Leases!.GetOrOpen("next", out bool isNew);
            if (isNew)
                opened.Close();
        };
        surface.Applying = _ =>
        {
            stop.Cancel();
            return ValueTask.CompletedTask;
        };
        surface.RollingBack = () => Assert.False(opened!.IsRetired);
        surface.CompletingRollback = () => Assert.False(opened!.IsRetired);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NavigateAsync(router, stop.Token));
        Assert.Equal(1, surface.CompletedRollbacks);
        Assert.True(opened!.IsRetired);
        Assert.Same(before, surface.Shown);
        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Equal(1, surface.Rollbacks);
    }

    [Fact]
    public async Task CancellationDuringCommitCannotSplitRouterAndSurface()
    {
        var presenter = Presenter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var surface = new Surface { Committing = stop.Cancel };
        await using var attachment = await presenter.AttachAsync(surface);
        var next = Stack("next");
        await using var router = Router(presenter, NavigationState.Empty, next);
        await NavigateAsync(router, stop.Token);
        Assert.Same(next, router.CurrentState);
        Assert.Equal(["next"], surface.Shown!.StackEntryIds);
        Assert.Equal(0, surface.Rollbacks);
    }

    [Fact]
    public async Task OldAcknowledgmentWithIdenticalIdsCannotConfirmAReplacement()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = Stack("home");
        var next = new NavigationState([new WindowNode("window",
            new StackNode("pages", [new RouteEntry("home", new Page("different"))]))]);
        await using var router = Router(presenter, initial, next);
        await router.RefreshAsync(Token);
        var old = surface.Shown;
        surface.Applying = _ =>
        {
            surface.Shown = old;
            return ValueTask.CompletedTask;
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => NavigateAsync(router, Token));
        Assert.Same(initial, router.CurrentState);
        Assert.Equal(1, surface.Rollbacks);
        Assert.Same(old, surface.Shown);
    }

    [Fact]
    public async Task BothErrorsSurviveAFailedRollbackAndAReplacementCanRecover()
    {
        var presenter = Presenter();
        var failure = new Exception();
        var rollback = new Exception();
        var surface = new Surface { Applying = _ => throw failure, RollingBack = () => throw rollback };
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        var errors = await Assert.ThrowsAsync<AggregateException>(() => router.RefreshAsync(Token));
        Assert.Equal([failure, rollback], errors.InnerExceptions);
        Assert.Equal(0, surface.CompletedRollbacks);
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        var replacement = new Surface();
        await using var next = await presenter.AttachAsync(replacement);
        await router.RefreshAsync(Token);
        Assert.Equal(["home"], replacement.Shown!.StackEntryIds);
    }

    [Fact]
    public async Task ReplacementDrainsTheActiveTransactionAndDisposalOnlyDetachesItsOwnGeneration()
    {
        var presenter = Presenter();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var surface = new Surface
        {
            Applying = async token =>
            {
                entered.SetResult();
                await release.Task.WaitAsync(token);
            },
        };
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        Task refresh = router.RefreshAsync(Token);
        var replacement = new Surface();
        Task<NavigationSurfaceAttachment> attaching;
        try
        {
            Assert.Same(entered.Task, await Task.WhenAny(entered.Task, refresh).WaitAsync(Token));
            attaching = presenter.AttachAsync(replacement).AsTask();
            Assert.False(attaching.IsCompleted);
        }
        finally
        {
            release.SetResult();
        }

        await refresh;
        await using var current = await attaching;
        await attachment.DisposeAsync();
        Assert.Null(replacement.Shown);
        await router.RefreshAsync(Token);
        Assert.Single(replacement.Plans);
        await current.DisposeAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
    }
}
