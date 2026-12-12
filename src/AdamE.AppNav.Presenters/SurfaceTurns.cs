namespace AdamE.AppNav.Presenters;

// Keep ownership through asynchronous rendering. Only dispatch after admission, so a waiting
// replacement never occupies the UI thread that has to finish the previous transaction.
internal sealed class SurfaceTurns(Func<Func<ValueTask>, ValueTask> dispatch)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly AsyncLocal<Callback?> _callback = new();

    public void ThrowIfNested()
    {
        if (_callback.Value is { Running: true })
            throw new InvalidOperationException("A surface callback cannot start a nested presentation turn.");
    }

    public async ValueTask RunAsync(Func<ValueTask> work, CancellationToken token = default)
    {
        ThrowIfNested();
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await work().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public ValueTask OnUiAsync(Func<ValueTask> work) => dispatch(async () =>
    {
        // A dispatcher need not flow ExecutionContext. Install the guard inside its callback.
        var callback = new Callback();
        _callback.Value = callback;
        try
        {
            await work();
        }
        finally
        {
            callback.Running = false;
            _callback.Value = null;
        }
    });

    // The router queues a new turn in the event handler and inherits its execution context.
    // The event contract forbids handlers from synchronously waiting for that turn.
    public void Notify(Action raise)
    {
        var callback = _callback.Value;
        _callback.Value = null;
        try
        {
            raise();
        }
        finally
        {
            _callback.Value = callback;
        }
    }

    private sealed class Callback
    {
        public volatile bool Running = true;
    }
}
