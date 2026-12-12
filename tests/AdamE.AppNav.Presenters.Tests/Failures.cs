using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    [Fact]
    public async Task UnreadableRestorationKeepsStagedMountsForHostTeardown()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        await router.RefreshAsync(Token);
        var failure = new Exception();
        var read = new Exception();
        surface.Applying = _ => throw failure;
        surface.RollingBack = () => surface.Reading = () => throw read;
        var errors = await Assert.ThrowsAsync<AggregateException>(() => router.RefreshAsync(Token));
        Assert.Equal([failure, read], errors.InnerExceptions);
        Assert.Equal(0, surface.CompletedRollbacks);
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        var replacement = new Surface();
        await using var next = await presenter.AttachAsync(replacement);
        await router.RefreshAsync(Token);
        Assert.Single(replacement.Plans);
    }

    [Fact]
    public async Task AReportedRollbackSuccessIsVerifiedBeforeReusingTheHost()
    {
        var presenter = Presenter();
        var failure = new Exception();
        var surface = new Surface { Applying = _ => throw failure, SkipRestore = true };
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        var errors = await Assert.ThrowsAsync<AggregateException>(() => router.RefreshAsync(Token));
        Assert.Same(failure, errors.InnerExceptions[0]);
        Assert.IsType<InvalidOperationException>(errors.InnerExceptions[1]);
        Assert.Equal(0, surface.CompletedRollbacks);
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Single(surface.Plans);
    }

    [Fact]
    public async Task ReentryFromAnAsyncSurfaceCallbackFailsInsteadOfWaitingForItself()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        surface.Applying = async _ =>
        {
            await Task.Yield();
            await presenter.AttachAsync(new Surface());
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Null(surface.Shown);
        Assert.Equal(1, surface.Rollbacks);
        surface.Applying = null;
        await router.RefreshAsync(Token);
        Assert.Equal(1, surface.Commits);
    }

    [Fact]
    public async Task CancellationBetweenPreparationAndRenderingReleasesTheStage()
    {
        var presenter = Presenter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var surface = new Surface
        {
            Preparing = _ => stop.Cancel(),
            Applying = _ => throw new InvalidOperationException("Unexpected render."),
        };
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.RefreshAsync(stop.Token));
        Assert.Null(surface.Shown);
        Assert.Equal(1, surface.Rollbacks);
        Assert.Equal(0, surface.Commits);
    }

    [Fact]
    public async Task FailedPreparationLeavesTheLastFrameUsableForGestures()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var router = Router(presenter, Stack("home", "one"));
        await using (router)
        {
            await router.RefreshAsync(Token);
            var shown = surface.Shown!;
            var failure = new Exception();
            surface.Preparing = _ => throw failure;
            Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => router.RefreshAsync(Token)));
            Assert.Same(shown, surface.Shown);
            Assert.Equal(0, surface.Rollbacks);
            surface.Shown = new NavigationSurfaceSnapshot(shown.Frame, ["home"], null);
            await attachment.ReportChangeAsync(shown.Frame);
        }

        Assert.Equal(Stack("home"), router.CurrentState);
    }

    [Fact]
    public async Task AFrameWithAnIncorrectStackRollsBackEvenWhenTheRenderReturnsSuccessfully()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"));
        surface.Applying = _ =>
        {
            surface.Shown = new NavigationSurfaceSnapshot(surface.Shown!.Frame, ["other"], null);
            return ValueTask.CompletedTask;
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Null(surface.Shown);
        Assert.Equal(1, surface.Rollbacks);
        Assert.Equal(0, surface.Commits);
    }

    [Fact]
    public async Task CancelledWaitingOperationCannotStartEvenWhenTheTurnBecomesAvailable()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        surface.Applying = token => new ValueTask(release.Task.WaitAsync(token));
        var initial = Stack("home");
        var context = new NavigationPresentationContext(initial, "test");
        var first = presenter.ApplyAsync(new NavigationPlan(initial), context, Token).AsTask();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = presenter.ApplyAsync(new NavigationPlan(initial), context, stop.Token).AsTask();
        stop.Cancel();
        release.SetResult();
        await first;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Single(surface.Plans);
        Assert.Equal(1, surface.Commits);
    }
}
