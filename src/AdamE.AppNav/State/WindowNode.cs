namespace AdamE.AppNav.State;

/// <summary>
/// A window in the navigation state: an id that names the window, the content at its root, when it has any, and the
/// modals shown over it, from the first shown to the one on top.
/// </summary>
/// <remarks>
/// <para>
/// The root is what the window shows under any modals: a <see cref="StackNode"/>, a <see cref="BranchHostNode"/> or
/// a <see cref="SplitNode"/>. A window that shows nothing has no root, which is how a place in the state with
/// nothing in it is written, since a stack is never empty. The modals are in the order they were shown, so the last
/// is the one on top, and <see cref="TopModal"/> gives it.
/// </para>
/// <para>
/// The ids of a window's modals are distinct, compared ordinally and case-sensitively, so that an id names one
/// modal. A window that would break that rule cannot be made: the constructor throws. A window is not a
/// <see cref="NavigationNode"/>, so it cannot be the content of a branch, a column or a modal: the navigation state
/// holds its windows.
/// </para>
/// <para>
/// The id names the window among the windows of the state, such as <c>main</c>; the app chooses it. It is kept
/// exactly as given, with any leading or trailing white space, and compared ordinally and case-sensitively. White
/// space is what <see cref="char.IsWhiteSpace(char)"/> says it is.
/// </para>
/// <para>
/// A window is immutable: its modals are copied when it is made, so a later change to the collection they came from
/// does not change the window, and <see cref="Modals"/> cannot be changed or cast to a collection that can. So a
/// window is safe to share across threads, as far as its root and its modals are. Two windows are equal when their
/// ids are equal, their roots are equal or both have none, and they have equal modals in the same order;
/// <c>==</c> and <c>!=</c> agree with <see cref="Equals(WindowNode)"/>. A window's <see cref="object.ToString"/>
/// does not print its id, its root or its modals, and the exceptions its constructors throw contain no id; a modal
/// is named by its position instead.
/// </para>
/// </remarks>
public sealed class WindowNode : IEquatable<WindowNode>
{
    private readonly ModalNode[] _modals;

    /// <summary>
    /// Initializes a window that shows nothing: no root and no modals.
    /// </summary>
    /// <param name="id">
    /// The id of the window, which names it among the windows of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty or only white space.</exception>
    public WindowNode(string id)
        : this(id, null, [])
    {
    }

    /// <summary>
    /// Initializes a window with the given root and no modals.
    /// </summary>
    /// <param name="id">
    /// The id of the window, which names it among the windows of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="root">
    /// The content at the root of the window, or <see langword="null"/> for a window that shows nothing.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty or only white space.</exception>
    public WindowNode(string id, NavigationNode? root)
        : this(id, root, [])
    {
    }

    /// <summary>
    /// Initializes a window with the given root and modals.
    /// </summary>
    /// <param name="id">
    /// The id of the window, which names it among the windows of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="root">
    /// The content at the root of the window, or <see langword="null"/> for a window with nothing under its modals.
    /// </param>
    /// <param name="modals">
    /// The modals shown over the root, from the first shown to the one on top. None <see langword="null"/>, and no
    /// two with the same id; there may be none. They are enumerated once, one at a time, and copied, so the
    /// collection never receives anything of the window's that it could change. A default
    /// <c>ImmutableArray&lt;ModalNode&gt;</c> is not an empty collection: enumerating it throws its own exception,
    /// which propagates unchanged.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="modals"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space; or <paramref name="modals"/> has a modal that is
    /// <see langword="null"/>, or two modals with the same id. For <paramref name="modals"/>, the message gives the
    /// positions of the modals, counted from zero, but not their ids. The arguments are checked in order.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="modals"/> throws while it is enumerated, unchanged.
    /// </exception>
    public WindowNode(string id, NavigationNode? root, IEnumerable<ModalNode> modals)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(modals);

        // Enumerated one modal at a time into a list of the window's own. A collection expression or ToArray may hand
        // the new array to the source's CopyTo, and a source that kept it could change the window afterwards.
        var list = new List<ModalNode>();
        foreach (ModalNode modal in modals)
            list.Add(modal);

        ModalNode[] copy = list.ToArray();

        // The position of the earlier modal with an id, so that a repeat can name both.
        var positions = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is not { } current)
            {
                throw new ArgumentException(
                    $"The modal at position {i} of a window is null. Every modal of a window must be a modal.",
                    nameof(modals));
            }

            if (!positions.TryAdd(current.Id, i))
            {
                throw new ArgumentException(
                    $"The modals at positions {positions[current.Id]} and {i} of a window have the same id. The ids " +
                    "of the modals of a window must be distinct, compared ordinally and case-sensitively, so that " +
                    "an id names one modal.",
                    nameof(modals));
            }
        }

        Id = id;
        Root = root;
        _modals = copy;

        // A read-only wrapper, so that a caller cannot cast Modals back to the array and change the window.
        Modals = new ReadOnlyListView<ModalNode>(copy);
    }

    /// <summary>
    /// Gets the id that names this window among the windows of the state, exactly as it was given.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the content at the root of the window, or <see langword="null"/> when the window has none.
    /// </summary>
    public NavigationNode? Root { get; }

    /// <summary>
    /// Gets the modals shown over the root, from the first shown to the one on top. It is empty when there are none.
    /// </summary>
    public IReadOnlyList<ModalNode> Modals { get; }

    /// <summary>
    /// Gets the modal on top, the last of <see cref="Modals"/>, or <see langword="null"/> when the window has none.
    /// </summary>
    public ModalNode? TopModal => _modals.Length == 0 ? null : _modals[^1];

    // The ids of the route entries of the root and of every modal.
    internal bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier)
    {
        earlier = -1;
        if (Root is not null && !Root.TryAddEntryIds(owners, window, out earlier))
            return false;

        foreach (ModalNode modal in _modals)
        {
            if (!modal.TryAddEntryIds(owners, window, out earlier))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Returns a window with the same id and modals as this one, and the given root.
    /// </summary>
    /// <param name="root">
    /// The content at the root of the new window, or <see langword="null"/> for a window with no root.
    /// </param>
    /// <returns>The new window. This window is unchanged.</returns>
    public WindowNode WithRoot(NavigationNode? root)
    {
        return new WindowNode(Id, root, _modals);
    }

    /// <summary>
    /// Returns a window with the same id and root as this one, and the given modals, by the rules of the
    /// constructor.
    /// </summary>
    /// <param name="modals">
    /// The modals of the new window, from the first shown to the one on top. None <see langword="null"/>, and no two
    /// with the same id; an empty collection gives a window with no modals.
    /// </param>
    /// <returns>The new window. This window is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modals"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modals"/> has a modal that is <see langword="null"/>, or two modals with the same id.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="modals"/> throws while it is enumerated, unchanged.
    /// </exception>
    public WindowNode WithModals(IEnumerable<ModalNode> modals)
    {
        return new WindowNode(Id, Root, modals);
    }

    /// <summary>
    /// Returns a window with the modals of this one and the given modal on top.
    /// </summary>
    /// <param name="modal">The modal that is on top in the new window.</param>
    /// <returns>The new window. This window is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modal"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="modal"/> has the id of a modal of this window. The message does not contain the id.
    /// </exception>
    public WindowNode PushModal(ModalNode modal)
    {
        ArgumentNullException.ThrowIfNull(modal);
        foreach (ModalNode existing in _modals)
        {
            if (string.Equals(existing.Id, modal.Id, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The modal has the id of a modal that the window already has. The ids of the modals of a " +
                    "window must be distinct, compared ordinally and case-sensitively, so that an id names one modal.",
                    nameof(modal));
            }
        }

        return new WindowNode(Id, Root, [.. _modals, modal]);
    }

    /// <summary>
    /// Returns a window with the modals of this one except the one on top.
    /// </summary>
    /// <returns>The new window. This window is unchanged.</returns>
    /// <exception cref="InvalidOperationException">
    /// This window has no modals. Check <see cref="TopModal"/> or the count of <see cref="Modals"/> first.
    /// </exception>
    public WindowNode PopModal()
    {
        if (_modals.Length == 0)
        {
            throw new InvalidOperationException(
                "The window has no modals, so there is none to pop. Check TopModal or the count of Modals first.");
        }

        return new WindowNode(Id, Root, _modals[..^1]);
    }

    /// <summary>
    /// Determines whether this window equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, their roots are equal or both have none, and they have equal modals in the same order.
    /// </summary>
    /// <param name="other">The window to compare with.</param>
    /// <returns><see langword="true"/> when the windows are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(WindowNode? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && (Root is null ? other.Root is null : Root.Equals(other.Root))
            && _modals.AsSpan().SequenceEqual(other._modals);
    }

    /// <summary>
    /// Determines whether this window equals an object: whether it is a window with an equal id, an equal root or
    /// none, and equal modals in the same order.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal window; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as WindowNode);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(WindowNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Root);
        foreach (ModalNode modal in _modals)
            hash.Add(modal);

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two windows are equal, as <see cref="Equals(WindowNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(WindowNode? left, WindowNode? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two windows are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(WindowNode? left, WindowNode? right)
    {
        return !(left == right);
    }
}
