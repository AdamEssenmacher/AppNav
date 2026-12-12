using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav;

// The operation queue supplies the single writer. Within one turn, prepare before calling the presenter,
// publish once on success and discard on failure. Readers can take a consistent snapshot at any time.
internal sealed class RouterCommitStore
{
    private readonly int _historyCapacity;
    private Snapshot _current;

    public RouterCommitStore(NavigationState initialState, int historyCapacity)
    {
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentOutOfRangeException.ThrowIfNegative(historyCapacity);

        _historyCapacity = historyCapacity;
        _current = new Snapshot(initialState, ReadOnlyListView<NavigationHistoryEntry>.Empty);
    }

    public Snapshot Current => Volatile.Read(ref _current);

    public PreparedCommit PrepareNavigation(string operationId, NavigationPlan plan, ResolvedNavigationRequest resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        return Prepare(new NavigationResult(operationId, plan, NavigationPlanKind.Navigate, resolved), resolved.Request.Source);
    }

    public PreparedCommit PrepareReconciliation(string operationId, NavigationPlan plan)
    {
        return Prepare(new NavigationResult(operationId, plan, NavigationPlanKind.Reconcile), NavigationRequestSource.HostReconciliation);
    }

    public PreparedCommit PrepareBack(BackPlanningContext context, NavigationPlan plan)
    {
        return Prepare(new NavigationResult(context.OperationId, plan, NavigationPlanKind.Back), context.Source);
    }

    private PreparedCommit Prepare(NavigationResult result, NavigationRequestSource source)
    {
        IReadOnlyList<NavigationHistoryEntry> history = Current.History;
        if (_historyCapacity > 0)
        {
            int keep = Math.Min(history.Count, _historyCapacity - 1);
            var entries = new NavigationHistoryEntry[keep + 1];
            int start = history.Count - keep;
            for (int i = 0; i < keep; i++)
                entries[i] = history[start + i];

            entries[keep] = new NavigationHistoryEntry(result, source);
            history = new ReadOnlyListView<NavigationHistoryEntry>(entries);
        }

        return new PreparedCommit(this, result, new Snapshot(result.CommittedState, history));
    }

    internal sealed class Snapshot(NavigationState state, IReadOnlyList<NavigationHistoryEntry> history)
    {
        public NavigationState State { get; } = state;

        public IReadOnlyList<NavigationHistoryEntry> History { get; } = history;
    }

    internal sealed class PreparedCommit(RouterCommitStore owner, NavigationResult result, Snapshot next)
    {
        public NavigationResult Result { get; } = result;

        // After presentation succeeds there must be no cancellation check, allocation or call into app code.
        public void Publish() => Volatile.Write(ref owner._current, next);
    }
}
