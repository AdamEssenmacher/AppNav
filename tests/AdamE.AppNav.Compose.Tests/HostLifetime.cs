using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Compose.Tests;

public sealed partial class MainActivity
{
    // Suspend the first UI continuation after the presenter admits a host. A second host
    // can then be admitted and refreshed before the first AttachAsync returns to its caller.
    private sealed class HoldContinuation : SynchronizationContext
    {
        public TaskCompletionSource<Action> Posted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            if (!Posted.TrySetResult(() => callback(state)))
                Android.App.Application.SynchronizationContext.Post(callback, state);
        }
    }

    private sealed partial class Session
    {
        private Action? _onMount;
        private NavigationState? _destination;

        public async Task VerifyLifetimeAsync(MainActivity activity)
        {
            await using var host = await AttachAsync(activity);
            Task? rejection = null;
            _onMount = () =>
            {
                _onMount = null;
                rejection = RejectNestedAsync();
            };
            await _router.RefreshAsync();
            await rejection!;
            Check(_views[^1].IsShown);

            var refresh = _router.RefreshAsync();
            while (_views.Count == 2 && !refresh.IsCompleted)
                await Task.Yield();
            Check(!refresh.IsCompleted);
            var saved = SynchronizationContext.Current;
            var hold = new HoldContinuation();
            Task<IAsyncDisposable> earlier;
            try
            {
                SynchronizationContext.SetSynchronizationContext(hold);
                earlier = AttachAsync(activity).AsTask();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(saved);
            }

            var resume = await hold.Posted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await refresh;
            await using var latest = await AttachAsync(activity);
            // The obsolete root still occupies the window until the new render. Its Back is inert.
            activity.OnBackPressedDispatcher.OnBackPressed();
            await _router.RefreshAsync();
            Check(_router.CurrentState == Stack("detail"));
            resume();
            await using var obsolete = await earlier.WaitAsync(TimeSpan.FromSeconds(3));
            await host.DisposeAsync();
            activity.OnBackPressedDispatcher.OnBackPressed();
            await WaitForBackAsync(_models[1]);
            Check(_router.CurrentState.ActiveWindow!.Root is StackNode { Entries.Count: 1 });
            await obsolete.DisposeAsync();
            await latest.DisposeAsync();
            await _router.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Check(_models.All(model => model.Released.IsCompletedSuccessfully));

            async Task RejectNestedAsync()
            {
                await ExpectNestedAsync(host.DisposeAsync);
                await ExpectNestedAsync(async () => { await AttachAsync(activity); });
                // The continuation inherits the still-running mount callback.
                await Task.Yield();
                await ExpectNestedAsync(host.DisposeAsync);
                await ExpectNestedAsync(async () => { await AttachAsync(activity); });
            }
        }

        private static async Task ExpectNestedAsync(Func<ValueTask> action)
        {
            try
            {
                await action();
            }
            catch (InvalidOperationException error) when (error.Message.Contains("nested presentation turn", StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("The active renderer accepted a nested lifetime operation.");
        }

        public async Task VerifyMovesAsync(MainActivity activity)
        {
            await using var router = _router;
            await using var host = await AttachAsync(activity);
            await router.RefreshAsync();
            var stack = Stack("detail");
            var entries = ((StackNode)stack.ActiveWindow!.Root!).Entries;
            var modal = new NavigationState([new WindowNode("main", new StackNode("pages", [entries[0]]))
                .PushModal(new ModalNode("sheet", entries[1]))]);
            var original = _views[^1];
            var request = RouterNavigationRequest.FromRoute(new Page("move"), NavigationRequestSource.InAppCommand);

            foreach (var target in new[] { modal, stack })
            {
                _destination = target;
                var previous = router.CurrentState;
                using var cancel = new CancellationTokenSource();
                _onMount = () =>
                {
                    _onMount = null;
                    // Queue cancellation behind staging and ahead of the next frame.
                    Android.App.Application.SynchronizationContext.Post(_ => cancel.Cancel(), null);
                };
                try
                {
                    await router.NavigateAsync(request, cancel.Token);
                    throw new InvalidOperationException("A cancelled move committed.");
                }
                catch (System.OperationCanceledException)
                {
                    Check(router.CurrentState == previous && original.IsShown);
                }

                await router.NavigateAsync(request);
                Check(router.CurrentState == target && _models.Count == 2 && !_models[1].IsRetired);
                Check(_views[^1] != original && _views[^1].IsShown);
                original = _views[^1];
            }
        }
    }
}
