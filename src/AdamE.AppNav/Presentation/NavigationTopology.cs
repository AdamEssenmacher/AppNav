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
/// <see cref="Match"/> checks a state that has a window against the topology and against what a presenter
/// supports, and refuses a state of another shape by throwing <see cref="NotSupportedException"/>. A state with no
/// window has no shape to check, and is not refused. A presenter calls it for the target state of a plan, of
/// whatever kind, before it changes anything.
/// </para>
/// <para>
/// A topology is immutable: <see cref="WithModal"/> and <see cref="WithOwnedModal"/> return a new topology, and
/// leave the one they are called on as it was. It is safe to share across threads as far as the functions of its
/// modals are. It is compared by reference. Every id is kept exactly as given, and ids are compared ordinally and
/// case-sensitively, as a state compares them. The same id can be given to the window, the stack and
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
    /// several threads at once. It says the same for the same entry every time, and changes nothing: it works the
    /// owner out from the entry it is given and from nothing else, since <see cref="Match"/> and
    /// <see cref="OwnerEntryIdOf"/> call it at different times for the same modal.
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

    /// <summary>
    /// Checks a state against this topology and against what a presenter supports, and returns the parts of the
    /// shape, or <see langword="null"/> for a state with no window. It changes nothing itself; for an owned modal
    /// it calls the function of the declaration, which is to change nothing either.
    /// </summary>
    /// <param name="state">The state to check, as the target state of a plan.</param>
    /// <param name="support">What the presenter that is to show the state supports.</param>
    /// <returns>
    /// The window, its stack and the modal over it, where there is one; or <see langword="null"/> for a state with
    /// no window, which shows nothing and has no shape to check.
    /// </returns>
    /// <remarks>
    /// A state with a window has the shape of the topology when it has one window and no more, whose id is
    /// <see cref="WindowId"/>; the root
    /// of that window is a stack whose id is <see cref="StackId"/>, with no more entries than
    /// <see cref="NavigationTopologySupport.MaxStackEntries"/>; and the window shows no modal, or one modal that the
    /// topology declares, that has no content of its own, and that stands where its declaration says it may. A
    /// modal declared <see cref="NavigationModalPlacement.OverRoot"/> may stand only while the stack holds its root
    /// entry alone. One declared <see cref="NavigationModalPlacement.OverOwnerEntry"/> may stand only while the
    /// entry it belongs to, as the function of its declaration says for the modal's route entry, is the top of the
    /// stack; a modal that names no owner may stand over none, and neither may one whose function returns an id
    /// that is not the id of the top entry, the empty text included. Ids are compared ordinally and
    /// case-sensitively. The function of an owned modal is called once.
    /// The checks are made in the order of this paragraph, and the first that fails is the one that is reported.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="state"/> or <paramref name="support"/> is <see langword="null"/>; the state is checked
    /// first.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The state has another shape than the topology declares, or one the presenter does not support. The message
    /// says which of these rules the state breaks, in fixed words, and contains no id and no part of a route.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that the function of an owned modal throws, unchanged.
    /// </exception>
    public NavigationTopologyMatch? Match(NavigationState state, NavigationTopologySupport support)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(support);

        if (state.Windows.Count == 0)
            return null;

        if (state.Windows.Count != 1)
        {
            throw new NotSupportedException(
                "The state has more than one window. The topology declares one window.");
        }

        WindowNode window = state.Windows[0];
        if (!string.Equals(window.Id, WindowId, StringComparison.Ordinal))
            throw new NotSupportedException("The window of the state is not the window the topology declares.");

        if (window.Root is not StackNode stack || !string.Equals(stack.Id, StackId, StringComparison.Ordinal))
            throw new NotSupportedException("The root of the window is not the stack the topology declares.");

        if (stack.Entries.Count > support.MaxStackEntries)
            throw new NotSupportedException("The stack has more entries than the presenter shows.");

        if (window.Modals.Count == 0)
            return new NavigationTopologyMatch(window, stack, null, null);

        if (window.Modals.Count != 1)
        {
            throw new NotSupportedException(
                "The window shows more than one modal. The topology allows one modal at a time.");
        }

        ModalNode modal = window.Modals[0];
        if (!_modals.TryGetValue(modal.Id, out NavigationModalDeclaration? declaration))
            throw new NotSupportedException("The modal is not declared in the topology.");

        if (modal.Content is not null)
        {
            throw new NotSupportedException(
                "The modal has content of its own. A modal of the topology shows its route entry alone.");
        }

        string? owner = null;
        switch (declaration.Placement)
        {
            case NavigationModalPlacement.OverRoot when stack.Entries.Count != 1:
                throw new NotSupportedException(
                    "The modal is declared over the root entry alone, and the stack holds more than its root " +
                    "entry.");
            case NavigationModalPlacement.OverOwnerEntry:
                owner = declaration.OwnerEntryId!(modal.RouteEntry);
                if (!string.Equals(owner, stack.Top.Id, StringComparison.Ordinal))
                {
                    throw new NotSupportedException(
                        "The modal is declared over its owner entry, and the entry it belongs to is not the top of " +
                        "the stack, or it names no owner.");
                }

                break;
        }

        return new NavigationTopologyMatch(window, stack, modal, owner);
    }

    /// <summary>
    /// Returns what the function of a modal's declaration says is the id of the stack entry the modal belongs to,
    /// for a modal this topology declares with <see cref="WithOwnedModal"/>.
    /// </summary>
    /// <param name="modal">The modal.</param>
    /// <returns>
    /// What the function of the modal's declaration returns for the modal's route entry, as it returns it: it is
    /// not checked against any stack, and is <see langword="null"/> for a modal that names no owner. For a modal
    /// that the topology does not declare, or declares with another placement, it is <see langword="null"/> as
    /// well, and no function is called. The function of an owned modal is called once.
    /// </returns>
    /// <remarks>
    /// It is for a host that removes entries from the stack as part of a change of the user, as for a Back the user
    /// made on the surface: a modal that belongs to an entry that is gone goes with it, in the same change.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="modal"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exception">
    /// Any exception that the function of an owned modal throws, unchanged.
    /// </exception>
    public string? OwnerEntryIdOf(ModalNode modal)
    {
        ArgumentNullException.ThrowIfNull(modal);
        return _modals.TryGetValue(modal.Id, out NavigationModalDeclaration? declaration)
            ? declaration.OwnerEntryId?.Invoke(modal.RouteEntry)
            : null;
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
