namespace AdamE.AppNav.Requests;

/// <summary>
/// A <see cref="IDeferredNavigationRequestStore"/> that keeps its requests in memory, for as long as the app runs.
/// </summary>
/// <remarks>
/// <para>
/// It keeps whole requests, so two requests are the same to it when
/// <see cref="RouterNavigationRequest.EquivalenceComparer"/> says so: every part equal but the time. Of two that are
/// the same it keeps the one enqueued first, with its time, unless a lease holds that one, in which case the new one
/// takes its place in the queue as a new deferral.
/// </para>
/// <para>
/// Nothing bounds the number of requests it holds or how long it holds them: the app decides what to defer and when
/// to clear. Requests do not survive the end of the process; a store that writes them somewhere durable is the
/// host's to supply.
/// </para>
/// <para>
/// Every method can be called from any thread, and at once. The wait of <see cref="AcquireReplayLeaseAsync"/> for
/// another lease is asynchronous and holds no thread. Every other call, those of a lease included, takes the store's
/// one lock for a short time. <see cref="EnqueueAsync"/> compares requests while it holds that lock, which runs the
/// equality of the app's routes and metadata values, so the lock is held briefly only as long as that equality is
/// quick and takes no lock of its own; an exception it throws comes out of <see cref="EnqueueAsync"/> unchanged.
/// </para>
/// </remarks>
public sealed class InMemoryDeferredNavigationRequestStore : IDeferredNavigationRequestStore
{
    private readonly Lock _gate = new();

    // Held from the taking of a lease to its disposal, so that there is one replay at a time.
    private readonly SemaphoreSlim _replayGate = new(1, 1);

    // The queue, first deferred first. Each entry has an id of its own, so that a lease names the entries it holds
    // however the queue changes, and a request that is deferred again while leased can be told from the leased one.
    private readonly List<Entry> _entries = [];

    // The ids of the entries that the lease now held was given. Empty when no lease is held.
    private readonly HashSet<long> _leased = [];

    private long _nextId;

    // Counts the clears, so that a lease can tell whether the store was cleared since it was taken.
    private long _clears;

    /// <summary>
    /// Initializes a store that holds no requests.
    /// </summary>
    public InMemoryDeferredNavigationRequestStore()
    {
    }

    /// <inheritdoc/>
    public ValueTask<bool> HasDeferredRequestsAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return ValueTask.FromCanceled<bool>(cancellationToken);

        lock (_gate)
            return ValueTask.FromResult(_entries.Count > 0);
    }

    /// <inheritdoc/>
    public ValueTask EnqueueAsync(RouterNavigationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (cancellationToken.IsCancellationRequested)
            return ValueTask.FromCanceled(cancellationToken);

        lock (_gate)
        {
            int existing = _entries.FindIndex(entry => entry.Request.IsEquivalentTo(request));
            if (existing < 0)
            {
                _entries.Add(new Entry(_nextId++, request));
            }
            else if (_leased.Contains(_entries[existing].Id))
            {
                // The request is being replayed and was deferred again. It takes the place of the leased one under a
                // new id, so that acknowledging the leased one, whose id is no longer in the queue, leaves it.
                _entries[existing] = new Entry(_nextId++, request);
            }

            // Otherwise the store already holds the request, and keeps the one enqueued first.
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async ValueTask<IDeferredNavigationRequestLease> AcquireReplayLeaseAsync(
        CancellationToken cancellationToken = default)
    {
        await _replayGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            Entry[] snapshot = [.. _entries];
            foreach (Entry entry in snapshot)
                _leased.Add(entry.Id);

            return new Lease(this, snapshot, _clears);
        }
    }

    /// <inheritdoc/>
    public ValueTask ClearAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return ValueTask.FromCanceled(cancellationToken);

        lock (_gate)
        {
            _entries.Clear();
            _clears++;
        }

        return ValueTask.CompletedTask;
    }

    // Removes the entry with an id for a lease, if the queue still has it. It does not when the entry was
    // acknowledged before, removed by a clear, or replaced by a new deferral of the same request. Whether the lease
    // is still held is checked under the lock that removes the entry, so that an acknowledgement that races with the
    // lease's disposal either removes the entry while the lease is held or does nothing: once a lease has ended, a
    // request enqueued as a repeat of one it held cannot be taken away by it.
    private void Acknowledge(Lease lease, long id)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(lease.IsDisposed, lease);

            int index = _entries.FindIndex(entry => entry.Id == id);
            if (index >= 0)
                _entries.RemoveAt(index);
        }
    }

    private bool WasClearedSince(long clears)
    {
        lock (_gate)
            return _clears != clears;
    }

    // Ends a lease, once. The lease is marked as ended under the lock, with the ids it held, before the next lease
    // can be taken.
    private void Release(Lease lease)
    {
        lock (_gate)
        {
            if (lease.IsDisposed)
                return;

            lease.IsDisposed = true;
            _leased.Clear();
        }

        _replayGate.Release();
    }

    private readonly record struct Entry(long Id, RouterNavigationRequest Request);

    private sealed class Lease : IDeferredNavigationRequestLease
    {
        private readonly InMemoryDeferredNavigationRequestStore _store;
        private readonly Entry[] _entries;
        private readonly long _clears;

        // Whether the lease has ended. Read and written only under the store's lock, by the store.
        public bool IsDisposed { get; set; }

        public Lease(InMemoryDeferredNavigationRequestStore store, Entry[] entries, long clears)
        {
            _store = store;
            _entries = entries;
            _clears = clears;

            var requests = new RouterNavigationRequest[entries.Length];
            for (var i = 0; i < entries.Length; i++)
                requests[i] = entries[i].Request;

            // A read-only wrapper, so that a caller cannot cast Requests back to the array and change it.
            Requests = new ReadOnlyListView<RouterNavigationRequest>(requests);
        }

        public IReadOnlyList<RouterNavigationRequest> Requests { get; }

        public bool IsInvalidated => _store.WasClearedSince(_clears);

        public ValueTask AcknowledgeAsync(int requestIndex, CancellationToken cancellationToken = default)
        {
            if (requestIndex < 0 || requestIndex >= _entries.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestIndex),
                    requestIndex,
                    "The index is not a position in the requests of the lease.");
            }

            if (cancellationToken.IsCancellationRequested)
                return ValueTask.FromCanceled(cancellationToken);

            _store.Acknowledge(this, _entries[requestIndex].Id);
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _store.Release(this);
            return ValueTask.CompletedTask;
        }
    }
}
