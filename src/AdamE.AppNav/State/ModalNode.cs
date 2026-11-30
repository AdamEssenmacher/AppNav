namespace AdamE.AppNav.State;

/// <summary>
/// A modal in the navigation state, such as a sheet or a dialog shown over a window: an id that names the modal, the
/// route entry the modal is for, and, for a modal with navigation of its own, the content it holds.
/// </summary>
/// <remarks>
/// <para>
/// A modal always has a route entry. A modal without content shows that entry, as a sheet with one screen does. A
/// modal with content, such as a stack for a flow of several steps, shows the content, and the entry is the modal's
/// owner: it stays for as long as the modal does, whatever its content shows, so what belongs to the whole modal
/// rather than to one of its screens belongs to it.
/// </para>
/// <para>
/// A modal is not a <see cref="NavigationNode"/>, so it cannot be the content of a branch, of a column of a split or
/// of another modal: a window holds its modals. The content of a modal is not a split and holds none at any depth,
/// because what showing a split inside a modal means is not defined. A modal that would break that rule cannot be
/// made: the constructor throws.
/// </para>
/// <para>
/// The id names the modal among the modals of its window, such as <c>checkout</c>; the app chooses it. It is kept
/// exactly as given, with any leading or trailing white space, and compared ordinally and case-sensitively. White
/// space is what <see cref="char.IsWhiteSpace(char)"/> says it is.
/// </para>
/// <para>
/// A modal is immutable, and safe to share across threads as far as its entry and its content are. Two modals are
/// equal when their ids are equal, their entries are equal, and their content is equal or both have none;
/// <c>==</c> and <c>!=</c> agree with <see cref="Equals(ModalNode)"/>. A modal's <see cref="object.ToString"/> does
/// not print its id, its entry or its content, and the exceptions its constructors throw contain no id.
/// </para>
/// </remarks>
public sealed class ModalNode : IEquatable<ModalNode>
{
    /// <summary>
    /// Initializes a modal that shows its route entry and holds no content.
    /// </summary>
    /// <param name="id">
    /// The id of the modal, which names it among the modals of its window. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="routeEntry">The route entry the modal is for.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="routeEntry"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty or only white space.</exception>
    public ModalNode(string id, RouteEntry routeEntry)
        : this(id, routeEntry, null)
    {
    }

    /// <summary>
    /// Initializes a modal with the given route entry and content.
    /// </summary>
    /// <param name="id">
    /// The id of the modal, which names it among the modals of its window. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="routeEntry">The route entry the modal is for, which is its owner when it has content.</param>
    /// <param name="content">
    /// The content the modal holds, such as a <see cref="StackNode"/>, which is not a split and holds none, or
    /// <see langword="null"/> for a modal that shows its route entry.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="routeEntry"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space, or <paramref name="content"/> is a split or holds one. The
    /// arguments are checked in order.
    /// </exception>
    public ModalNode(string id, RouteEntry routeEntry, NavigationNode? content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(routeEntry);
        if (content is { ContainsSplit: true })
        {
            throw new ArgumentException(
                "The content of a modal is a split or holds one. A split cannot be inside a modal, at any depth, " +
                "because what showing one there means is not defined.",
                nameof(content));
        }

        Id = id;
        RouteEntry = routeEntry;
        Content = content;
    }

    /// <summary>
    /// Gets the id that names this modal among the modals of its window, exactly as it was given.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the route entry the modal is for: what the modal shows when it has no content, and its owner when it has.
    /// </summary>
    public RouteEntry RouteEntry { get; }

    /// <summary>
    /// Gets the content the modal holds, or <see langword="null"/> for a modal that shows its route entry.
    /// </summary>
    public NavigationNode? Content { get; }

    // The modal's own entry counts as well as those of its content: it is an occurrence of a route like any other.
    internal bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier)
    {
        if (!owners.TryAdd(RouteEntry.Id, window))
        {
            earlier = owners[RouteEntry.Id];
            return false;
        }

        earlier = -1;
        return Content is null || Content.TryAddEntryIds(owners, window, out earlier);
    }

    /// <summary>
    /// Returns a modal with the same id and content as this one, for another route entry.
    /// </summary>
    /// <param name="routeEntry">The route entry of the new modal.</param>
    /// <returns>The new modal. This modal is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="routeEntry"/> is <see langword="null"/>.</exception>
    public ModalNode WithRouteEntry(RouteEntry routeEntry)
    {
        return new ModalNode(Id, routeEntry, Content);
    }

    /// <summary>
    /// Returns a modal with the same id and route entry as this one, and the given content.
    /// </summary>
    /// <param name="content">
    /// The content of the new modal, which is not a split and holds none, or <see langword="null"/> for a modal that
    /// shows its route entry.
    /// </param>
    /// <returns>The new modal. This modal is unchanged.</returns>
    /// <exception cref="ArgumentException"><paramref name="content"/> is a split or holds one.</exception>
    public ModalNode WithContent(NavigationNode? content)
    {
        return new ModalNode(Id, RouteEntry, content);
    }

    /// <summary>
    /// Determines whether this modal equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, their route entries are equal, and their content is equal or both have none.
    /// </summary>
    /// <param name="other">The modal to compare with.</param>
    /// <returns><see langword="true"/> when the modals are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(ModalNode? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && RouteEntry.Equals(other.RouteEntry)
            && (Content is null ? other.Content is null : Content.Equals(other.Content));
    }

    /// <summary>
    /// Determines whether this modal equals an object: whether it is a modal with an equal id, an equal route entry
    /// and equal content or none.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal modal; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ModalNode);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(ModalNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(StringComparer.Ordinal.GetHashCode(Id), RouteEntry, Content);
    }

    /// <summary>
    /// Determines whether two modals are equal, as <see cref="Equals(ModalNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(ModalNode? left, ModalNode? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two modals are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(ModalNode? left, ModalNode? right)
    {
        return !(left == right);
    }
}
