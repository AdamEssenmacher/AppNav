using AdamE.AppNav.Routing;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// The shape of navigation state that an app with a fixed shape shows: one window, whose root is one stack, and the
/// modals that may be shown over that stack, one at a time, each with where it may stand.
/// </summary>
/// <remarks>
/// <para>
/// A topology is for a presenter that can show only this shape. An app declares it once, with the ids that the
/// window, the stack and the modals have in the states its planner makes. It says nothing of one UI technology:
/// the same topology is for every presenter of the app. What a presenter itself can show of it, such as how deep a
/// stack, is that presenter's <see cref="NavigationTopologySupport"/>.
/// </para>
/// <para>
/// Checking a state against a topology is not built yet: a topology can be declared and read, and nothing in the
/// library holds a state to one so far.
/// </para>
/// <para>
/// A topology is immutable: <see cref="WithModal"/> and <see cref="WithOwnedModal"/> return a new topology, and
/// leave the one they are called on as it was. It is safe to share across threads as far as the functions of its
/// modals are. It is compared by reference. Every id is kept exactly as given, and the ids of modals are compared
/// ordinally and case-sensitively, as a state compares them. The same id can be given to the window, the stack and
/// a modal, as in a state. The messages of the exceptions that the constructor, <see cref="WithModal"/> and
/// <see cref="WithOwnedModal"/> raise contain no id.
/// </para>
/// </remarks>
public sealed class NavigationTopology
{
    private readonly Dictionary<string, NavigationModalDeclaration> _modals;

    /// <summary>
    /// Initializes a topology with the ids of its window and of the stack that is the root of that window, and no
    /// modals.
    /// </summary>
    /// <param name="windowId">The id the planner gives the window that is shown.</param>
    /// <param name="stackId">The id of the stack that is the root of that window.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="windowId"/> or <paramref name="stackId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windowId"/> or <paramref name="stackId"/> is empty or only white space. The window id is
    /// checked first.
    /// </exception>
    public NavigationTopology(string windowId, string stackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stackId);

        WindowId = windowId;
        StackId = stackId;
        _modals = new Dictionary<string, NavigationModalDeclaration>(StringComparer.Ordinal);
        Modals = new ReadOnlyDictionaryView<NavigationModalDeclaration>(_modals);
    }

    private NavigationTopology(NavigationTopology source, string modalId, NavigationModalDeclaration declaration)
    {
        WindowId = source.WindowId;
        StackId = source.StackId;
        _modals = new Dictionary<string, NavigationModalDeclaration>(source._modals, StringComparer.Ordinal)
        {
            [modalId] = declaration,
        };
        Modals = new ReadOnlyDictionaryView<NavigationModalDeclaration>(_modals);
    }

    /// <summary>
    /// Gets the id of the window that is shown.
    /// </summary>
    public string WindowId { get; }

    /// <summary>
    /// Gets the id of the stack that is the root of the window.
    /// </summary>
    public string StackId { get; }

    /// <summary>
    /// Gets the modals this topology declares, each under the id of the modal. Ids are looked up ordinally and
    /// case-sensitively. The order in which the modals are enumerated is not defined. It is a read-only dictionary,
    /// and behaves as one: its indexer throws <see cref="KeyNotFoundException"/> for an id that is not declared,
    /// and the message of that exception contains the id, so code that looks up an id it was given uses
    /// <see cref="IReadOnlyDictionary{TKey, TValue}.TryGetValue"/>.
    /// </summary>
    public IReadOnlyDictionary<string, NavigationModalDeclaration> Modals { get; }

    /// <summary>
    /// Returns a topology like this one that also declares a modal, which may stand over the root entry alone or
    /// over any entry.
    /// </summary>
    /// <param name="modalId">The id the planner gives the modal.</param>
    /// <param name="placement">
    /// Where the modal may stand: <see cref="NavigationModalPlacement.OverRoot"/> or
    /// <see cref="NavigationModalPlacement.OverAnyEntry"/>.
    /// </param>
    /// <returns>The new topology. This topology is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modalId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="placement"/> is not a value of <see cref="NavigationModalPlacement"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modalId"/> is empty or only white space, or is the id of a modal this topology already
    /// declares, with the <see cref="ArgumentException.ParamName"/> <c>modalId</c>; or <paramref name="placement"/>
    /// is <see cref="NavigationModalPlacement.OverOwnerEntry"/>, which needs the function that
    /// <see cref="WithOwnedModal"/> takes, with the <see cref="ArgumentException.ParamName"/> <c>placement</c>. The
    /// checks are made in this order: the id for <see langword="null"/> and white space, the placement, whether the
    /// id is already declared.
    /// </exception>
    public NavigationTopology WithModal(string modalId, NavigationModalPlacement placement)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modalId);
        if (!Enum.IsDefined(placement))
        {
            throw new ArgumentOutOfRangeException(
                nameof(placement),
                placement,
                "The value is not one of the values of NavigationModalPlacement.");
        }

        if (placement is NavigationModalPlacement.OverOwnerEntry)
        {
            throw new ArgumentException(
                "A modal over its owner entry needs the function that says which entry a modal belongs to: " +
                "declare it with WithOwnedModal.",
                nameof(placement));
        }

        return With(modalId, new NavigationModalDeclaration(placement, null));
    }

    /// <summary>
    /// Returns a topology like this one that also declares a modal that belongs to one entry of the stack, and may
    /// stand only while that entry is the top of the stack: its placement is
    /// <see cref="NavigationModalPlacement.OverOwnerEntry"/>.
    /// </summary>
    /// <param name="modalId">The id the planner gives the modal.</param>
    /// <param name="ownerEntryId">
    /// A function that returns the id of the stack entry a modal belongs to, given the modal's own route entry, or
    /// <see langword="null"/> for a modal that names no owner, which belongs to no entry and so may stand over
    /// none. An app usually reads the id from the metadata of the entry. The function must be safe to call from
    /// several threads at once.
    /// </param>
    /// <returns>The new topology. This topology is unchanged.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="modalId"/> or <paramref name="ownerEntryId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modalId"/> is empty or only white space, or is the id of a modal this topology already
    /// declares. The id is checked for <see langword="null"/> and white space first, then the function for
    /// <see langword="null"/>, then whether the id is already declared.
    /// </exception>
    public NavigationTopology WithOwnedModal(string modalId, Func<RouteEntry, string?> ownerEntryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modalId);
        ArgumentNullException.ThrowIfNull(ownerEntryId);

        return With(modalId, new NavigationModalDeclaration(NavigationModalPlacement.OverOwnerEntry, ownerEntryId));
    }

    private NavigationTopology With(string modalId, NavigationModalDeclaration declaration)
    {
        if (_modals.ContainsKey(modalId))
        {
            throw new ArgumentException(
                "A modal with this id is already declared in this topology. Ids are compared ordinally and " +
                "case-sensitively.",
                nameof(modalId));
        }

        return new NavigationTopology(this, modalId, declaration);
    }
}
