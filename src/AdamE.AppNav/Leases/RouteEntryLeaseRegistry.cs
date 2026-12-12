using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Leases;

// A single writer (the router queue) prepares, presents, then commits or abandons. Shutdown follows the
// last turn. The gate serializes presenter access with retirement, detachment and release on any thread.
internal sealed class RouteEntryLeaseRegistry
{
    private readonly HashSet<RouteEntryLease> _live = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Dictionary<string, RouteEntryLease> _current = new(StringComparer.Ordinal);
    private RouteEntryLeases? _active;
    private bool _shutdown;
    // Keep at most one failed lease's error for shutdown. Every lease exposes its own failure.
    private Exception? _firstFailure;

    internal Lock Gate { get; } = new();

    // One traversal at a time under Gate. Reserve before the presenter succeeds.
    internal Stack<RouteEntryLease> Retiring { get; } = new();

    internal RouteEntryLeases Prepare(NavigationState target)
    {
        ObjectDisposedException.ThrowIf(_shutdown, this);
        if (_active is not null)
            throw new InvalidOperationException("A presentation is already in progress.");

        // Only the writer changes _current. Run application equality outside the gate, before publishing
        // the scope. If it throws there is nothing to unwind.
        List<RouteEntry> entries = [];
        foreach (WindowNode window in target.Windows)
            StateEntries.AddEntries(window, entries);

        var next = new Dictionary<string, RouteEntryLease>(StringComparer.Ordinal);
        var byId = new Dictionary<string, RouteEntry>(entries.Count, StringComparer.Ordinal);
        foreach (RouteEntry entry in entries)
        {
            byId.Add(entry.Id, entry);
            if (_current.TryGetValue(entry.Id, out RouteEntryLease? previous) && previous.Entry.Equals(entry))
                next.Add(entry.Id, previous);
        }

        lock (Gate)
        {
            _active = new RouteEntryLeases(this, byId, next);
            return _active;
        }
    }

    internal void Add(RouteEntryLease lease)
    {
        _live.Add(lease);
        Retiring.EnsureCapacity(_live.Count);
    }

    internal void Finish(RouteEntryLeases scope, Dictionary<string, RouteEntryLease> next, bool commit)
    {
        if (_active != scope)
            throw new InvalidOperationException("The presentation has ended.");

        _active = null;
        Dictionary<string, RouteEntryLease> candidates = commit ? _current : next;
        if (commit)
            _current = next;

        foreach ((string id, RouteEntryLease lease) in candidates)
        {
            if (!_current.TryGetValue(id, out RouteEntryLease? retained) || retained != lease)
                lease.Retire();
        }
    }

    internal Task ShutdownAsync()
    {
        lock (Gate)
        {
            if (_active is not null)
                throw new InvalidOperationException("A presentation is still in progress.");

            if (!_shutdown)
            {
                _shutdown = true;
                _current.Clear();
                foreach (RouteEntryLease lease in _live)
                    lease.Retire();

                CompleteIfDrained();
            }

            return _drained.Task;
        }
    }

    internal void Released(RouteEntryLease lease)
    {
        _live.Remove(lease);
        if (lease.Released.Exception is { } failure)
            _firstFailure ??= failure.InnerException;
        CompleteIfDrained();
    }

    private void CompleteIfDrained()
    {
        if (_shutdown && _live.Count == 0)
        {
            if (_firstFailure is null)
                _drained.SetResult();
            else
                _drained.SetException(_firstFailure);
        }
    }
}
