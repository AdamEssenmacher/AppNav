namespace AdamE.AppNav.State;

/// <summary>
/// A stack of route entries in the navigation state: one or more entries in order, from the root of the stack to
/// its top, which is the entry the stack shows.
/// </summary>
/// <remarks>
/// <para>
/// A stack always has at least one entry, so its <see cref="Top"/> is never <see langword="null"/>, and a place in
/// the state that shows nothing has no stack rather than an empty one. The ids of its entries are distinct, compared
/// ordinally and case-sensitively, so that an id names one entry of the stack. A stack that would break either rule
/// cannot be made: the constructor throws.
/// </para>
/// <para>
/// A stack is immutable: its entries are copied when it is made, so a later change to the collection they came from
/// does not change the stack, and <see cref="Entries"/> cannot be changed or cast to a collection that can. So a
/// stack is safe to share across threads, as far as its entries are, as <see cref="RouteEntry"/> describes.
/// </para>
/// <para>
/// Two stacks are equal when their ids are equal and they have equal entries in the same order. A stack's
/// <see cref="object.ToString"/> does not print its id or its entries, and the exceptions its constructor throws
/// contain neither an id nor anything from a route, since the id of an entry is often built from route values,
/// which can come from a link; an entry is named by its position instead.
/// </para>
/// </remarks>
public sealed class StackNode : NavigationNode, IEquatable<StackNode>
{
    private readonly RouteEntry[] _entries;

    /// <summary>
    /// Initializes a stack with the given entries, from its root to its top.
    /// </summary>
    /// <param name="id">
    /// The id of the stack, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="entries">
    /// The entries, in order from the root of the stack to its top. At least one, none <see langword="null"/>, and no
    /// two with the same id. They are enumerated once, one at a time, and copied, so the collection never receives
    /// anything of the stack's that it could change. A default <c>ImmutableArray&lt;RouteEntry&gt;</c> is not an empty
    /// collection: enumerating it throws its own exception, which propagates unchanged.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="entries"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space; or <paramref name="entries"/> has no entries, has an entry
    /// that is <see langword="null"/>, or has two entries with the same id. For <paramref name="entries"/>, the
    /// message gives the positions of the entries, counted from zero, but not their ids.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="entries"/> throws while it is enumerated, unchanged, such as the
    /// <see cref="InvalidOperationException"/> of a default <c>ImmutableArray&lt;RouteEntry&gt;</c>.
    /// </exception>
    public StackNode(string id, IEnumerable<RouteEntry> entries)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // Enumerated one entry at a time into a list of the stack's own. A collection expression or ToArray may hand
        // the new array to the source's CopyTo, and a source that kept it could change the stack afterwards.
        var list = new List<RouteEntry>();
        foreach (RouteEntry entry in entries)
            list.Add(entry);

        RouteEntry[] copy = list.ToArray();
        if (copy.Length == 0)
        {
            throw new ArgumentException(
                "A stack must have at least one entry. A place in the navigation state that shows nothing has no " +
                "stack rather than an empty one.",
                nameof(entries));
        }

        // The messages give positions, not ids: an id is often built from route values, which can come from a link.
        // The position of the earlier entry with an id, so that a repeat can name both.
        var positions = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is not { } entry)
            {
                throw new ArgumentException(
                    $"The entry at position {i} of a stack is null. Every entry of a stack must be a route entry.",
                    nameof(entries));
            }

            if (!positions.TryAdd(entry.Id, i))
            {
                throw new ArgumentException(
                    $"The entries at positions {positions[entry.Id]} and {i} of a stack have the same id. The ids " +
                    "of the entries of a stack must be distinct, compared ordinally and case-sensitively, so that " +
                    "an id names one entry.",
                    nameof(entries));
            }
        }

        _entries = copy;

        // A read-only wrapper, so that a caller cannot cast Entries back to the array and change the stack.
        Entries = new ReadOnlyListView<RouteEntry>(copy);
    }

    /// <summary>
    /// Gets the entries, in order from the root of the stack to its top. There is always at least one.
    /// </summary>
    public IReadOnlyList<RouteEntry> Entries { get; }

    /// <summary>
    /// Gets the top entry, the last of <see cref="Entries"/>, which is the one the stack shows.
    /// </summary>
    public RouteEntry Top => _entries[^1];

    internal override int Depth => 1;

    // A stack holds route entries only.
    internal override bool ContainsSplit => false;

    internal override bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier)
    {
        foreach (RouteEntry entry in _entries)
        {
            if (!owners.TryAdd(entry.Id, window))
            {
                earlier = owners[entry.Id];
                return false;
            }
        }

        earlier = -1;
        return true;
    }

    /// <summary>
    /// Returns a stack with the same id as this one and the given entries, by the rules of the constructor.
    /// </summary>
    /// <param name="entries">
    /// The entries of the new stack, in order from its root to its top. At least one, none <see langword="null"/>,
    /// and no two with the same id.
    /// </param>
    /// <returns>The new stack. This stack is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="entries"/> has no entries, has an entry that is <see langword="null"/>, or has two entries
    /// with the same id.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="entries"/> throws while it is enumerated, unchanged.
    /// </exception>
    public StackNode WithEntries(IEnumerable<RouteEntry> entries)
    {
        return new StackNode(Id, entries);
    }

    /// <summary>
    /// Returns a stack with the entries of this one and the given entry on top.
    /// </summary>
    /// <param name="entry">The entry that is the top of the new stack.</param>
    /// <returns>The new stack. This stack is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="entry"/> has the id of an entry of this stack. The message does not contain the id.
    /// </exception>
    public StackNode Push(RouteEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        foreach (RouteEntry existing in _entries)
        {
            if (string.Equals(existing.Id, entry.Id, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The entry has the id of an entry that is already in the stack. The ids of the entries of a " +
                    "stack must be distinct, compared ordinally and case-sensitively, so that an id names one entry.",
                    nameof(entry));
            }
        }

        return new StackNode(Id, [.. _entries, entry]);
    }

    /// <summary>
    /// Returns a stack with the entries of this one except its top.
    /// </summary>
    /// <returns>The new stack, whose top is the entry under the top of this one. This stack is unchanged.</returns>
    /// <exception cref="InvalidOperationException">
    /// This stack has one entry, so the stack without it would have none, and a stack always has at least one. Check
    /// the count of <see cref="Entries"/> first; a place that shows nothing has no stack.
    /// </exception>
    public StackNode Pop()
    {
        if (_entries.Length == 1)
        {
            throw new InvalidOperationException(
                "The stack has one entry, so it cannot be popped: a stack always has at least one entry. Check the " +
                "count of Entries first; a place in the navigation state that shows nothing has no stack.");
        }

        return new StackNode(Id, _entries[..^1]);
    }

    /// <summary>
    /// Determines whether this stack equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, and they have equal entries in the same order.
    /// </summary>
    /// <param name="other">The stack to compare with.</param>
    /// <returns><see langword="true"/> when the stacks are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(StackNode? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && _entries.AsSpan().SequenceEqual(other._entries);
    }

    /// <summary>
    /// Determines whether this stack equals an object: whether it is a stack with an equal id and equal entries in
    /// the same order.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal stack; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as StackNode);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(StackNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        foreach (RouteEntry entry in _entries)
            hash.Add(entry);

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two stacks are equal, as <see cref="Equals(StackNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(StackNode? left, StackNode? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two stacks are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(StackNode? left, StackNode? right)
    {
        return !(left == right);
    }
}
