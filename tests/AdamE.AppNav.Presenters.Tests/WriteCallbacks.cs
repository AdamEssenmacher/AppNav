using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    // A native callback may inherit the presenter's reentrancy guard or run with an unrelated context.
    // Assert completion before returning to the host so a regression fails instead of deadlocking the test.
    private static Action<NavigationSurfaceFrame> Callback(NavigationSurfaceAttachment attachment, bool separate)
    {
        var context = separate ? ExecutionContext.Capture() : null;
        if (separate)
            Assert.NotNull(context);
        return frame =>
        {
            if (context is null)
                Report();
            else
                ExecutionContext.Run(context, _ => Report(), null);

            void Report() => Assert.True(attachment.ReportChangeAsync(frame).IsCompletedSuccessfully);
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObsoleteCallbacksCannotInterruptRenderingOrQueueBehindIt(bool separate)
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("root", "top"));
        var report = Callback(attachment, separate);
        await router.RefreshAsync(Token);
        var obsolete = surface.Shown!.Frame;
        await router.RefreshAsync(Token);
        var previous = surface.Shown!.Frame;
        surface.Reading = () => report(obsolete);
        surface.Preparing = _ => report(obsolete);
        surface.Applying = async _ =>
        {
            await Task.Yield();
            report(obsolete);
        };
        surface.Committing = () =>
        {
            report(obsolete);
            report(previous);
            report(surface.Shown!.Frame);
        };
        await router.RefreshAsync(Token);
        Assert.Equal(3, surface.Commits);
        Assert.Equal(0, surface.Rollbacks);
        Assert.Empty(router.History);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InterruptionConsumesBothFramesUntilRestorationHasBeenVerified(bool separate, bool usePrevious)
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var router = Router(presenter, Stack("home", "two"));
        var report = Callback(attachment, separate);
        await using (router)
        {
            await router.RefreshAsync(Token);
            var previous = surface.Shown!;
            var order = new List<string>();
            surface.Applying = async _ =>
            {
                var pending = surface.Shown!;
                surface.Shown = new NavigationSurfaceSnapshot(pending.Frame, ["home"], null);
                report(usePrevious ? previous.Frame : pending.Frame);
                await Task.Yield();
                surface.Shown = pending;
                surface.RollingBack = () =>
                {
                    order.Add("restore");
                    report(pending.Frame);
                    report(previous.Frame);
                    surface.Reading = () =>
                    {
                        order.Add("verify");
                        report(pending.Frame);
                        report(previous.Frame);
                    };
                };
                surface.CompletingRollback = () =>
                {
                    order.Add("release");
                    report(pending.Frame);
                    report(previous.Frame);
                };
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
            Assert.Equal(["restore", "verify", "release"], order);
            Assert.Same(previous, surface.Shown);
            Assert.Empty(router.History);
            surface.Reading = null;
            surface.Shown = new NavigationSurfaceSnapshot(previous.Frame, ["home"], null);
            await attachment.ReportChangeAsync(previous.Frame);
        }

        Assert.Single(router.History);
        Assert.Equal(Stack("home"), router.CurrentState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APreparationInterruptionRollsBackWithoutStartingTheRenderer(bool separate)
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("root"));
        await router.RefreshAsync(Token);
        var previous = surface.Shown!;
        var report = Callback(attachment, separate);
        surface.Preparing = _ => report(previous.Frame);
        surface.Applying = _ => throw new Exception("Unexpected render.");
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Same(previous, surface.Shown);
        Assert.Equal(1, surface.CompletedRollbacks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallbacksDuringErrorRecoveryCannotReplaceTheOriginalFailure(bool separate)
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("root"));
        var report = Callback(attachment, separate);
        var failure = new Exception();
        surface.Applying = _ => throw failure;
        surface.RollingBack = () => report(surface.Shown!.Frame);
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => router.RefreshAsync(Token)));
        Assert.Null(surface.Shown);
        Assert.Equal(1, surface.CompletedRollbacks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallbacksFromOutsideASuspendedWriteNeverWaitForItsTurn(bool rollback)
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("root"));
        await router.RefreshAsync(Token);
        var obsolete = surface.Shown!.Frame;
        await router.RefreshAsync(Token);
        var suspended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        ValueTask Suspend()
        {
            suspended.SetResult();
            return new ValueTask(release.Task);
        }

        surface.Applying = _ => rollback ? attachment.ReportChangeAsync(surface.Shown!.Frame) : Suspend();
        if (rollback)
            surface.Restoring = Suspend;
        var refresh = router.RefreshAsync(Token);
        try
        {
            Assert.Same(suspended.Task, await Task.WhenAny(suspended.Task, refresh).WaitAsync(Token));
            Assert.Equal(0, surface.CompletedRollbacks);
            var frame = rollback ? surface.Shown!.Frame : obsolete;
            Assert.True(attachment.ReportChangeAsync(frame).IsCompletedSuccessfully);
        }
        finally
        {
            release.SetResult();
        }

        if (rollback)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => refresh);
            Assert.Equal(1, surface.CompletedRollbacks);
        }
        else
        {
            await refresh;
            Assert.Equal(0, surface.Rollbacks);
        }
    }

    [Fact]
    public async Task ANewGestureAfterTheWriteQueuesWhileTheDispatcherIsReturning()
    {
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var presenter = Presenter(async work =>
        {
            await work();
            if (settled.TrySetResult())
                await release.Task.WaitAsync(Token);
        });
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var router = Router(presenter, Stack("home", "two"));
        await using (router)
        {
            var refresh = router.RefreshAsync(Token);
            Task report;
            try
            {
                Assert.Same(settled.Task, await Task.WhenAny(settled.Task, refresh).WaitAsync(Token));
                var frame = surface.Shown!.Frame;
                surface.Shown = new NavigationSurfaceSnapshot(frame, ["home"], null);
                report = attachment.ReportChangeAsync(frame).AsTask();
                Assert.False(report.IsCompleted);
            }
            finally
            {
                release.SetResult();
            }

            await refresh;
            await report;
        }

        Assert.Single(router.History);
        Assert.Equal(Stack("home"), router.CurrentState);
    }
}
