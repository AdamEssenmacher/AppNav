using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presenters;

/// <summary>An immutable observation of one rendered frame, including any completed native gestures.</summary>
internal sealed class NavigationSurfaceSnapshot
{
    /// <summary>Copies the actual stack, root first, and the modal's route entry id if shown.</summary>
    public NavigationSurfaceSnapshot(
        NavigationSurfaceFrame frame,
        IEnumerable<string> stackEntryIds,
        string? modalEntryId)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(stackEntryIds);
        string[] entries = [.. stackEntryIds];
        foreach (string id in entries)
            ArgumentException.ThrowIfNullOrWhiteSpace(id, nameof(stackEntryIds));
        if (modalEntryId is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(modalEntryId);

        Frame = frame;
        StackEntryIds = Array.AsReadOnly(entries);
        ModalEntryId = modalEntryId;
    }

    /// <summary>Gets the render the surface actually shows.</summary>
    public NavigationSurfaceFrame Frame { get; }

    /// <summary>Gets the observed stack entry ids, root first.</summary>
    public IReadOnlyList<string> StackEntryIds { get; }

    /// <summary>Gets the modal's route entry id or null if no modal is visible.</summary>
    public string? ModalEntryId { get; }

    internal bool Matches(NavigationSurfaceSnapshot? other) =>
        other?.Frame == Frame && other.ModalEntryId == ModalEntryId && StackEntryIds.SequenceEqual(other.StackEntryIds);

    internal bool Matches(NavigationSurfaceFrame frame, NavigationTopologyMatch? target) =>
        Frame == frame && ModalEntryId == target?.Modal?.RouteEntry.Id &&
        StackEntryIds.Count == (target?.Stack.Entries.Count ?? 0) && (target is null || IsPrefixOf(target.Stack));

    internal NavigationReconciliation? Report(NavigationState state, NavigationTopologyMatch? current)
    {
        if (Matches(Frame, current))
            return null;

        if (current is null || StackEntryIds.Count == 0 || !IsPrefixOf(current.Stack) ||
            (ModalEntryId is not null && ModalEntryId != current.Modal?.RouteEntry.Id))
        {
            throw new InvalidOperationException("A native change must dismiss a modal or pop a stack suffix.");
        }

        bool popped = StackEntryIds.Count < current.Stack.Entries.Count;
        if (popped && current.ModalOwnerEntryId is not null && ModalEntryId is not null)
            throw new InvalidOperationException("An owned modal cannot remain after its owner leaves.");

        WindowNode window = current.Window;
        if (current.Modal is not null && ModalEntryId is null)
            window = window.PopModal();
        if (popped)
            window = window.WithRoot(current.Stack.WithEntries(current.Stack.Entries.Take(StackEntryIds.Count)));

        return new NavigationReconciliation(state, state.WithWindow(window),
            popped ? NavigationReconciliationSource.HostBack : NavigationReconciliationSource.ModalDismissed);
    }

    private bool IsPrefixOf(StackNode stack)
    {
        if (StackEntryIds.Count > stack.Entries.Count)
            return false;
        for (int index = 0; index < StackEntryIds.Count; index++)
        {
            if (StackEntryIds[index] != stack.Entries[index].Id)
                return false;
        }

        return true;
    }
}
