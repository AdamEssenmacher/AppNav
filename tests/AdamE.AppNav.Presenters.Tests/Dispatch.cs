using System.Collections.Concurrent;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    [Fact]
    public async Task SurfaceCallsRemainOnTheUiThreadThroughAsynchronousSuccessAndFailure()
    {
        using var ui = new UiThread();
        var presenter = Presenter(ui.Dispatch);
        var surface = new Surface
        {
            CheckAccess = () => Assert.Same(ui, SynchronizationContext.Current),
            Applying = async _ => await Task.Yield(),
        };
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home", "item"));
        await router.RefreshAsync(Token);
        var failure = new Exception();
        surface.Applying = async _ =>
        {
            await Task.Yield();
            throw failure;
        };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => router.RefreshAsync(Token)));
        Assert.Equal(1, surface.Rollbacks);
        surface.Shown = new NavigationSurfaceSnapshot(surface.Shown!.Frame, ["home"], null);
        presenter.ReconciliationRequested += (_, _) => Assert.Same(ui, SynchronizationContext.Current);
        await attachment.ReportChangeAsync(surface.Shown.Frame);
        surface.Applying = null;
        await router.RefreshAsync(Token);
        Assert.Equal(Stack("home"), router.CurrentState);
    }

    private sealed class UiThread : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _work = [];
        private readonly Thread _thread;

        public UiThread()
        {
            _thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var action in _work.GetConsumingEnumerable())
                    action();
            })
            {
                IsBackground = true,
            };
            _thread.Start();
        }

        public override void Post(SendOrPostCallback callback, object? state) => _work.Add(() => callback(state));

        public ValueTask Dispatch(Func<ValueTask> work)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(async _ =>
            {
                try
                {
                    await work();
                    completion.SetResult();
                }
                catch (Exception error)
                {
                    completion.SetException(error);
                }
            }, null);
            return new ValueTask(completion.Task);
        }

        public void Dispose()
        {
            _work.CompleteAdding();
            _thread.Join();
            _work.Dispose();
        }
    }
}
