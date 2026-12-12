using AdamE.AppNav.Presentation;

namespace AdamE.AppNav;

internal sealed class RouterOperationQueue
{
    private readonly Lock _gate = new();
    private readonly LinkedList<TaskCompletionSource> _waiting = new();
    private TaskCompletionSource<bool>? _pendingReport;
    private bool _busy;
    private TaskCompletionSource? _drained;

    public ValueTask CloseAsync()
    {
        lock (_gate)
        {
            if (_drained is null)
            {
                _drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!_busy)
                    _drained.SetResult();
            }

            return new ValueTask(_drained.Task);
        }
    }

    public async Task<TResult> RunAsync<TResult>(
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        LinkedListNode<TaskCompletionSource>? node = null;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_drained is not null, typeof(IRouterNavigator));
            cancellationToken.ThrowIfCancellationRequested();
            if (_busy)
                node = _waiting.AddLast(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            else
                _busy = true;
        }

        try
        {
            // Even an idle queue runs the callback asynchronously in the caller's execution context.
            Task turn = node?.Value.Task ?? Task.CompletedTask;
            await turn.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            cancellationToken.ThrowIfCancellationRequested();
            return await operation(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Release(node);
        }
    }

    // A superseded report returns false without calling the presenter.
    public async Task<bool> RunReportAsync(
        NavigationReconciliationRequestedEventArgs arguments,
        Func<ValueTask> report)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(report);

        Task<bool> turn;
        lock (_gate)
        {
            if (_drained is not null)
                return false;

            if (_busy)
            {
                _pendingReport?.SetResult(false);
                _pendingReport = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                turn = _pendingReport.Task;
            }
            else
            {
                _busy = true;
                turn = Task.FromResult(true);
            }
        }

        if (!await turn.ConfigureAwait(false))
            return false;

        try
        {
            // Reserve the turn in the handler, but let every synchronous subscriber unwind before admission.
            await arguments.HandlersCompleted.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

            // A newer report may have arrived between granting this turn and resuming here.
            lock (_gate)
            {
                if (_pendingReport is not null)
                    return false;
            }

            await report().ConfigureAwait(false);
            return true;
        }
        finally
        {
            Release(null);
        }
    }

    private void Release(LinkedListNode<TaskCompletionSource>? node)
    {
        lock (_gate)
        {
            // Cancellation removes a waiter. Once detached, it owns the turn even if WaitAsync threw.
            if (node?.List is not null)
            {
                _waiting.Remove(node);
                return;
            }

            if (_pendingReport is { } report)
            {
                _pendingReport = null;
                report.SetResult(true);
            }
            else if (_waiting.First is { } next)
            {
                _waiting.RemoveFirst();
                next.Value.SetResult();
            }
            else
            {
                _busy = false;
                _drained?.SetResult();
            }
        }
    }
}
