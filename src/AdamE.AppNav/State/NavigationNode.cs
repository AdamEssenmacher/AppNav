namespace AdamE.AppNav.State;

/// <summary>
/// A part of the navigation state that holds content and has an id of its own, such as a
/// <see cref="StackNode"/>. Only the node types of this library derive from it.
/// </summary>
/// <remarks>
/// <para>
/// The id names the node in the structure of the state, such as <c>main</c> for the stack of a window; the app
/// chooses it. The id is kept exactly as given, with any leading or trailing white space, and compared ordinally and
/// case-sensitively. White space is what <see cref="char.IsWhiteSpace(char)"/> says it is.
/// </para>
/// <para>
/// A path from a node to a stack can contain at most 64 nodes, including both ends. A branch host adds a level
/// to its deepest branch content, and a split adds a level to its deepest column.
/// </para>
/// <para>
/// A node is immutable, and two nodes are equal when they are of the same type and their content is equal, as each
/// node type describes; <c>==</c> and <c>!=</c> agree with <see cref="Equals(NavigationNode)"/> for variables of
/// this type or of a node type. For variables of another type, such as <see cref="object"/> or an interface,
/// <c>==</c> compares references, as it does for any class.
/// </para>
/// </remarks>
public abstract class NavigationNode : IEquatable<NavigationNode>
{
    // Private protected, so that only the node types of this assembly derive from this one, and code that receives a
    // node can know every type it may be.
    private protected NavigationNode(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        Id = id;
    }

    /// <summary>
    /// Gets the id that names this node in the structure of the state, exactly as it was given.
    /// </summary>
    public string Id { get; }

    internal const int MaximumDepth = 64;

    // The number of nodes on the longest path to a stack, including this node. Containers compute it once from
    // their immediate children so a new parent can enforce the limit without walking its subtree.
    internal abstract int Depth { get; }

    // Whether this node is a split or holds one at any depth. Each node works it out once, when it is made, from the
    // nodes it holds, so that a place that cannot hold a split, such as a column of another split, can refuse a
    // node without walking its tree.
    internal abstract bool ContainsSplit { get; }

    // Records the id of every route entry this node holds, at any depth, as used by the window at a position, so that
    // the navigation state can check that no id is used twice. It stops at the first id that is already recorded and
    // returns false, with the position of the window that used it first, which can be the same window. Checking each
    // id as the walk reaches it keeps the walk short for a tree that repeats one, however the tree is shaped.
    internal abstract bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier);

    /// <summary>
    /// Determines whether this node equals another: whether they are of the same type and their content is equal, as
    /// the node type describes.
    /// </summary>
    /// <param name="other">The node to compare with.</param>
    /// <returns><see langword="true"/> when the nodes are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(NavigationNode? other)
    {
        return Equals((object?)other);
    }

    /// <summary>
    /// Determines whether this node equals an object: whether it is a node of the same type with equal content.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal node; otherwise <see langword="false"/>.</returns>
    public abstract override bool Equals(object? obj);

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(NavigationNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public abstract override int GetHashCode();

    /// <summary>
    /// Determines whether two nodes are equal, as <see cref="Equals(NavigationNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(NavigationNode? left, NavigationNode? right)
    {
        return left is null ? right is null : left.Equals((object?)right);
    }

    /// <summary>
    /// Determines whether two nodes are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(NavigationNode? left, NavigationNode? right)
    {
        return !(left == right);
    }
}
