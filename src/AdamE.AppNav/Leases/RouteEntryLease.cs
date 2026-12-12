using System.Diagnostics.CodeAnalysis;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Leases;

/// <summary>
/// Owns resources borrowed by one <see cref="RouteEntry"/> across presentations and native view recreations.
/// </summary>
/// <remarks>
/// Retirement prevents new attachments and children. Release waits for the opener to call <see cref="Close"/>,
/// every attachment to be disposed, every tracked task to finish and each child to finish releasing.
/// These operations are thread-safe. Callbacks that need a UI thread must arrange their own dispatch.
/// </remarks>
public sealed class RouteEntryLease
{
    private readonly Lock _gate;
    private readonly CancellationTokenSource _retirement = new();
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stack<Func<ValueTask>> _cleanup = new();
    private readonly HashSet<RouteEntryLease> _children = new();
    // Preserve parent identity after release without keeping the parent or its entry alive.
    private readonly object _identity = new();
    private readonly object? _parentIdentity;
    private List<Exception>? _errors;
    private RouteEntryLeaseRegistry? _registry;
    private RouteEntryLease? _parent;
    private bool _closed;
    private bool _retired;
    private bool _notified;
    private bool _releasing;
    private int _holds;

    internal RouteEntryLease(RouteEntryLeaseRegistry registry, RouteEntry entry, RouteEntryLease? parent)
    {
        _registry = registry;
        _gate = registry.Gate;
        Entry = entry;
        RetiredToken = _retirement.Token;
        _parentIdentity = parent?._identity;
        _parent = parent;
        parent?._children.Add(this);
    }

    internal bool HasParent(RouteEntryLease parent) => _parentIdentity == parent._identity;

    /// <summary>Gets the entry that first opened the lease.</summary>
    public RouteEntry Entry { get; }

    /// <summary>Gets whether the lease or an ancestor has been retired, even if cleanup is still pending.</summary>
    public bool IsRetired
    {
        get
        {
            lock (_gate)
                return _retired;
        }
    }

    /// <summary>
    /// Gets a token cancelled asynchronously after retirement. Release waits for callbacks invoked by cancellation.
    /// Registering after cancellation starts can run the callback inline outside that wait. Hold the opener or
    /// an attachment through registration and use <see cref="Track"/> for any asynchronous work the callback starts.
    /// A callback must never block waiting for release.
    /// </summary>
    public CancellationToken RetiredToken { get; }

    /// <summary>
    /// Gets the task that finishes after all release callbacks have run. It faults with any exceptions from
    /// retirement callbacks or resource cleanup. Awaiting it throws the original error for a single failure or
    /// an <see cref="AggregateException"/> for several. Tracked work has its own result.
    /// </summary>
    public Task Released => _released.Task;

    /// <summary>
    /// Finishes opening this lease. The opener calls this even if setup failed. Repeated calls have no effect.
    /// </summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            TryRelease();
        }
    }

    /// <summary>
    /// Retires this lease and its descendants without waiting for them to release. Repeated calls have no effect.
    /// </summary>
    public void Retire()
    {
        lock (_gate)
        {
            if (_retired)
                return;

            // The registry lock protects the whole tree. Visit it iteratively even for a deep stack of screens.
            Stack<RouteEntryLease> pending = _registry!.Retiring;
            pending.Push(this);
            while (pending.TryPop(out RouteEntryLease? lease))
            {
                lease._retired = true;
                foreach (RouteEntryLease child in lease._children)
                {
                    if (!child._retired)
                        pending.Push(child);
                }

                ThreadPool.UnsafeQueueUserWorkItem(static item => _ = item.NotifyAsync(), lease, preferLocal: false);
            }
        }
    }

    /// <summary>
    /// Keeps resources alive until the returned attachment is disposed. Use one attachment for each native artifact.
    /// </summary>
    /// <param name="attachment">An idempotent attachment on success, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="false"/> if the lease has retired.</returns>
    public bool TryAttach([NotNullWhen(true)] out IDisposable? attachment)
    {
        lock (_gate)
        {
            if (_retired)
            {
                attachment = null;
                return false;
            }

            attachment = new Attachment(this);
            _holds++;
            return true;
        }
    }

    /// <summary>
    /// Keeps resources alive until a task succeeds, faults or is cancelled. The caller handles the task's result.
    /// If retirement can race with starting work, hold an attachment until registration completes.
    /// </summary>
    /// <param name="work">The work. It must not depend on release of this lease or an ancestor.</param>
    /// <exception cref="ArgumentNullException"><paramref name="work"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Release has begun.</exception>
    public void Track(Task work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            ThrowIfReleasing();
            _holds++;
        }
        _ = WaitForWorkAsync(work);
    }

    /// <summary>
    /// Registers a resource's cleanup. Callbacks run one at a time in reverse registration order on the thread
    /// pool. A failure does not skip remaining callbacks. Registration is possible even after retirement while
    /// the opener or an attachment still holds the lease.
    /// </summary>
    /// <param name="release">The cleanup callback. It must not wait for this lease or an ancestor to release.</param>
    /// <exception cref="ArgumentNullException"><paramref name="release"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Release has begun.</exception>
    public void Own(Func<ValueTask> release)
    {
        ArgumentNullException.ThrowIfNull(release);
        lock (_gate)
        {
            ThrowIfReleasing();
            _cleanup.Push(release);
        }
    }

    private async Task WaitForWorkAsync(Task work)
    {
        await work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        DropHold();
    }

    private void DropHold()
    {
        lock (_gate)
        {
            _holds--;
            TryRelease();
        }
    }

    private void ThrowIfReleasing()
    {
        if (_releasing)
            throw new InvalidOperationException("The lease has begun releasing its resources.");
    }

    private async Task NotifyAsync()
    {
        try
        {
            await _retirement.CancelAsync().ConfigureAwait(false);
        }
        catch (AggregateException errors)
        {
            _errors = [.. errors.InnerExceptions];
        }

        lock (_gate)
        {
            _notified = true;
            TryRelease();
        }
    }

    private void TryRelease()
    {
        if (!_notified || !_closed || _holds != 0 || _children.Count != 0 || _releasing)
            return;

        _releasing = true;
        QueueRelease();
    }

    // Awaiting a callback can resume inline on a UI thread. Give each callback a fresh pool dispatch
    // without flowing the previous callback's execution context, even after synchronous completion.
    private void QueueRelease() =>
        ThreadPool.UnsafeQueueUserWorkItem(static item => _ = item.ReleaseNextAsync(), this, preferLocal: false);

    private async Task ReleaseNextAsync()
    {
        if (_cleanup.TryPop(out Func<ValueTask>? release))
        {
            try
            {
                await release().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                (_errors ??= []).Add(error);
            }

            if (_cleanup.Count != 0)
            {
                QueueRelease();
                return;
            }
        }

        _retirement.Dispose();
        lock (_gate)
        {
            if (_errors is null)
                _released.SetResult();
            else
                _released.SetException(_errors.Count == 1 ? _errors[0] : new AggregateException(_errors));

            _registry!.Released(this);
            _registry = null;
            _parent?._children.Remove(this);
            _parent?.TryRelease();
            _parent = null;
        }
    }

    private sealed class Attachment(RouteEntryLease lease) : IDisposable
    {
        private RouteEntryLease? _lease = lease;

        public void Dispose() => Interlocked.Exchange(ref _lease, null)?.DropHold();
    }
}
