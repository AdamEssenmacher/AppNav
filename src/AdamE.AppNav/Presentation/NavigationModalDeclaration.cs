using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a <see cref="NavigationTopology"/> declares of one modal: where it may stand over the stack, and, for a
/// modal that belongs to an entry of the stack, the function that says which.
/// </summary>
/// <remarks>
/// A declaration is made by <see cref="NavigationTopology.WithModal"/> or
/// <see cref="NavigationTopology.WithOwnedModal"/>, and is read from <see cref="NavigationTopology.Modals"/>. It is
/// immutable, and safe to share across threads as far as its function is.
/// </remarks>
public sealed class NavigationModalDeclaration
{
    internal NavigationModalDeclaration(NavigationModalPlacement placement, Func<RouteEntry, string?>? ownerEntryId)
    {
        Placement = placement;
        OwnerEntryId = ownerEntryId;
    }

    /// <summary>
    /// Gets where the modal may stand over the stack.
    /// </summary>
    public NavigationModalPlacement Placement { get; }

    /// <summary>
    /// Gets the function that returns the id of the stack entry a modal belongs to, given the modal's own route
    /// entry, for a modal whose placement is <see cref="NavigationModalPlacement.OverOwnerEntry"/>; otherwise
    /// <see langword="null"/>. It is the function that was given to
    /// <see cref="NavigationTopology.WithOwnedModal"/>.
    /// </summary>
    public Func<RouteEntry, string?>? OwnerEntryId { get; }
}
