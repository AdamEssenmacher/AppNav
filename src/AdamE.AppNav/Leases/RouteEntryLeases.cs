using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Leases;

/// <summary>Access to the leases of a single presentation's target state.</summary>
/// <remarks>
/// A presenter can use this object concurrently during presentation. Leases survive a successful presentation
/// while equal entries remain in the state, even across moves. On failure, only leases opened by this presentation
/// are retired. Keep an attachment for each artifact that outlives the presentation.
/// </remarks>
public sealed class RouteEntryLeases
{
    private readonly Lock _gate;
    private RouteEntryLeaseRegistry? _registry;
    private NavigationState? _target;
    private Dictionary<string, RouteEntry>? _entries;
    private Dictionary<string, RouteEntryLease>? _leases;

    internal RouteEntryLeases(RouteEntryLeaseRegistry registry, NavigationState target)
    {
        _gate = registry.Gate;
        _registry = registry;
        _target = target;
        _leases = new(StringComparer.Ordinal);
    }

    // Before presentation, outside the gate. Entry equality can invoke application code.
    internal void Retain(Dictionary<string, RouteEntryLease> current)
    {
        foreach ((string id, RouteEntryLease lease) in current)
        {
            if (Entries.TryGetValue(id, out RouteEntry? entry) && lease.Entry.Equals(entry))
                _leases!.Add(id, lease);
        }
    }

    // Skip traversal entirely when the presenter never uses leases.
    private Dictionary<string, RouteEntry> Entries
    {
        get
        {
            if (_entries is null)
            {
                List<RouteEntry> entries = [];
                foreach (WindowNode window in _target!.Windows)
                    StateEntries.AddEntries(window, entries);

                _entries = new(entries.Count, StringComparer.Ordinal);
                foreach (RouteEntry entry in entries)
                    _entries.Add(entry.Id, entry);
            }

            return _entries;
        }
    }

    /// <summary>Gets the lease for a target entry or opens it on first use.</summary>
    /// <param name="entryId">The exact, case-sensitive id of an entry in the target state.</param>
    /// <param name="opened">
    /// Whether this call opened the lease. Only the opener calls <see cref="RouteEntryLease.Close"/>, in a
    /// <see langword="finally"/> block after setup. Other callers can see the lease while setup is in progress.
    /// </param>
    /// <param name="parent">
    /// An optional lease in this target. A new child retires with its parent and delays its parent's release.
    /// The parent is fixed at opening. Removing or replacing the parent retires even a child whose entry stays
    /// equal. Omit this argument to look up an existing lease regardless of its parent.
    /// </param>
    /// <returns>
    /// The lease for this occurrence. Even a retired lease is returned while its entry remains equal.
    /// Check <see cref="RouteEntryLease.TryAttach"/> before using resources.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="entryId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The target has no such entry, or the parent is outside this target.</exception>
    /// <exception cref="InvalidOperationException">
    /// Presentation has ended, the parent of a new lease has retired, or an existing lease has a different parent.
    /// </exception>
    public RouteEntryLease GetOrOpen(string entryId, out bool opened, RouteEntryLease? parent = null)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        lock (_gate)
        {
            if (_registry is null)
                throw new InvalidOperationException("The presentation has ended.");
            if (!Entries.TryGetValue(entryId, out RouteEntry? entry))
                throw new ArgumentException("The entry is outside the target state.", nameof(entryId));
            if (parent is not null && (!_leases!.TryGetValue(parent.Entry.Id, out var match) || match != parent))
                throw new ArgumentException("The parent is outside the target state.", nameof(parent));

            if (_leases!.TryGetValue(entryId, out RouteEntryLease? lease))
            {
                if (parent is not null && !lease.HasParent(parent))
                    throw new InvalidOperationException("The lease has a different parent.");

                opened = false;
                return lease;
            }

            if (parent is { IsRetired: true })
                throw new InvalidOperationException("A retired lease cannot accept new children.");

            lease = new RouteEntryLease(_registry, entry, parent);
            _leases.Add(entryId, lease);
            _registry.Add(lease);
            opened = true;
            return lease;
        }
    }

    internal void Commit() => Finish(commit: true);

    internal void Abandon() => Finish(commit: false);

    private void Finish(bool commit)
    {
        lock (_gate)
        {
            if (_registry is null)
                throw new InvalidOperationException("The presentation has ended.");

            _registry.Finish(this, _leases!, commit);
            _registry = null;
            _target = null;
            _entries = null;
            _leases = null;
        }
    }
}
