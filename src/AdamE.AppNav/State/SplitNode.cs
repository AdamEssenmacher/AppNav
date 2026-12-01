namespace AdamE.AppNav.State;

/// <summary>
/// A split layout in the navigation state: two columns side by side, a primary column that always has content, such
/// as a list of items, and a secondary column that has content when something is selected, such as the item chosen
/// from the list.
/// </summary>
/// <remarks>
/// <para>
/// A split says where the app is, not how much room there is to show it. With room for both, the columns are shown
/// side by side. Without, they are shown as one, and <see cref="CompactColumn"/> names the column that is then on
/// top: the secondary column, over the primary one, or the primary column alone. A change in the room there is
/// changes only how the split is shown, never the split, so showing it narrow and then wide again shows the same
/// content.
/// </para>
/// <para>
/// A split differs from a <see cref="BranchHostNode"/>. A host shows one branch at a time, and which one is part of
/// the state; its branches are peers. A split's columns are both part of what is shown, whether they are seen
/// together depends only on the room there is, and the secondary column belongs to what the primary column shows.
/// </para>
/// <para>
/// A split always has primary content, its compact column is one of its two columns, and it is the secondary column
/// only when the split has secondary content. Neither column is a split or holds one at any depth, inside a branch
/// host for example, because what showing a split inside a split as one column means is not defined. A split that
/// would break one of these rules cannot be made: the constructor throws.
/// </para>
/// <para>
/// A split is immutable, and safe to share across threads as far as the content of its columns is. Two splits are
/// equal when their ids are equal, their primary content is equal, their secondary content is equal or both have
/// none, and they have the same compact column. A split's <see cref="object.ToString"/> does not print its id or its
/// content, and the exceptions its constructors throw contain no id.
/// </para>
/// </remarks>
public sealed class SplitNode : NavigationNode, IEquatable<SplitNode>
{
    /// <summary>
    /// Initializes a split with nothing selected: no secondary content, and the primary column as its compact column.
    /// </summary>
    /// <param name="id">
    /// The id of the split, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="primary">The content of the primary column, which is not a split and holds none.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="primary"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space, or <paramref name="primary"/> is a split, holds one or would
    /// make this split deeper than 64 nodes.
    /// </exception>
    public SplitNode(string id, NavigationNode primary)
        : this(id, primary, null, SplitColumn.Primary, secondaryRequired: false)
    {
    }

    /// <summary>
    /// Initializes a split with something selected: secondary content, and the secondary column as its compact
    /// column.
    /// </summary>
    /// <param name="id">
    /// The id of the split, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="primary">The content of the primary column, which is not a split and holds none.</param>
    /// <param name="secondary">The content of the secondary column, which is not a split and holds none.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/>, <paramref name="primary"/> or <paramref name="secondary"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space, or <paramref name="primary"/> or
    /// <paramref name="secondary"/> is a split, holds one or would make this split deeper than 64 nodes. The
    /// arguments are checked in order.
    /// </exception>
    public SplitNode(string id, NavigationNode primary, NavigationNode secondary)
        : this(id, primary, secondary, SplitColumn.Secondary, secondaryRequired: true)
    {
    }

    /// <summary>
    /// Initializes a split with the given content and compact column.
    /// </summary>
    /// <param name="id">
    /// The id of the split, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="primary">The content of the primary column, which is not a split and holds none.</param>
    /// <param name="secondary">
    /// The content of the secondary column, which is not a split and holds none, or <see langword="null"/> when
    /// nothing is selected.
    /// </param>
    /// <param name="compactColumn">
    /// The column that is on top when the split is shown as one column. <see cref="SplitColumn.Secondary"/> needs
    /// <paramref name="secondary"/> not to be <see langword="null"/>. <see cref="SplitColumn.Primary"/> with
    /// secondary content is a split that shows the content beside the primary column when there is room, and the
    /// primary column alone when there is not.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="primary"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space; or <paramref name="primary"/> or
    /// <paramref name="secondary"/> is a split, holds one or would make this split deeper than 64 nodes; or
    /// <paramref name="compactColumn"/> is <see cref="SplitColumn.Secondary"/> and <paramref name="secondary"/> is
    /// <see langword="null"/>. The arguments are checked in order, and the exception's
    /// <see cref="ArgumentException.ParamName"/> names the first that is wrong.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="compactColumn"/> is not a value of <see cref="SplitColumn"/>.
    /// </exception>
    public SplitNode(string id, NavigationNode primary, NavigationNode? secondary, SplitColumn compactColumn)
        : this(id, primary, secondary, compactColumn, secondaryRequired: false)
    {
    }

    // Every constructor comes here, so that the arguments are checked in one order: the id, the primary content, the
    // secondary content, the compact column. secondaryRequired is for the constructor that takes secondary content
    // and no compact column, where null is a mistake rather than a split with nothing selected.
    private SplitNode(
        string id,
        NavigationNode primary,
        NavigationNode? secondary,
        SplitColumn compactColumn,
        bool secondaryRequired)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(primary);
        Depth = DepthWithColumn(primary, nameof(primary));

        if (secondaryRequired)
            ArgumentNullException.ThrowIfNull(secondary);

        if (secondary is not null)
            Depth = Math.Max(Depth, DepthWithColumn(secondary, nameof(secondary)));

        if (compactColumn is not (SplitColumn.Primary or SplitColumn.Secondary))
        {
            throw new ArgumentOutOfRangeException(
                nameof(compactColumn),
                compactColumn,
                "The compact column of a split must be SplitColumn.Primary or SplitColumn.Secondary.");
        }

        if (compactColumn == SplitColumn.Secondary && secondary is null)
        {
            throw new ArgumentException(
                "The compact column of a split is its secondary column, but the split has no secondary content. A " +
                "split with nothing selected has the primary column as its compact column.",
                nameof(compactColumn));
        }

        Primary = primary;
        Secondary = secondary;
        CompactColumn = compactColumn;
    }

    /// <summary>
    /// Gets the content of the primary column.
    /// </summary>
    public NavigationNode Primary { get; }

    /// <summary>
    /// Gets the content of the secondary column, or <see langword="null"/> when nothing is selected.
    /// </summary>
    public NavigationNode? Secondary { get; }

    /// <summary>
    /// Gets the column that is on top when the split is shown as one column: the secondary column, over the primary
    /// one, or the primary column alone. It is <see cref="SplitColumn.Secondary"/> only when
    /// <see cref="Secondary"/> is not <see langword="null"/>.
    /// </summary>
    public SplitColumn CompactColumn { get; }

    internal override int Depth { get; }

    // A split is one.
    internal override bool ContainsSplit => true;

    internal override bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier)
    {
        if (!Primary.TryAddEntryIds(owners, window, out earlier))
            return false;

        return Secondary is null || Secondary.TryAddEntryIds(owners, window, out earlier);
    }

    /// <summary>
    /// Returns a split like this one with other primary content.
    /// </summary>
    /// <param name="primary">The content of the primary column, which is not a split and holds none.</param>
    /// <returns>
    /// The new split, with the id, the secondary content and the compact column of this one. This split is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="primary"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="primary"/> is a split, holds one or would make this split deeper than 64 nodes.
    /// </exception>
    public SplitNode WithPrimary(NavigationNode primary)
    {
        return new SplitNode(Id, primary, Secondary, CompactColumn);
    }

    /// <summary>
    /// Returns a split like this one with something selected: the given secondary content, and the secondary column
    /// as its compact column, whatever the compact column of this one.
    /// </summary>
    /// <param name="secondary">The content of the secondary column, which is not a split and holds none.</param>
    /// <returns>The new split, with the id and the primary content of this one. This split is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="secondary"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="secondary"/> is a split, holds one or would make this split deeper than 64 nodes.
    /// </exception>
    public SplitNode WithSecondary(NavigationNode secondary)
    {
        return new SplitNode(Id, Primary, secondary);
    }

    /// <summary>
    /// Returns a split like this one with the given secondary content and compact column.
    /// </summary>
    /// <param name="secondary">The content of the secondary column, which is not a split and holds none.</param>
    /// <param name="compactColumn">The column that is on top when the new split is shown as one column.</param>
    /// <returns>The new split, with the id and the primary content of this one. This split is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="secondary"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="secondary"/> is a split, holds one or would make this split deeper than 64 nodes.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="compactColumn"/> is not a value of <see cref="SplitColumn"/>.
    /// </exception>
    public SplitNode WithSecondary(NavigationNode secondary, SplitColumn compactColumn)
    {
        ArgumentNullException.ThrowIfNull(secondary);

        return new SplitNode(Id, Primary, secondary, compactColumn);
    }

    /// <summary>
    /// Returns a split like this one with nothing selected: no secondary content, and the primary column as its
    /// compact column, whatever the compact column of this one.
    /// </summary>
    /// <returns>The new split, with the id and the primary content of this one. This split is unchanged.</returns>
    public SplitNode WithoutSecondary()
    {
        return new SplitNode(Id, Primary);
    }

    /// <summary>
    /// Returns a split like this one with another compact column.
    /// </summary>
    /// <param name="compactColumn">The column that is on top when the new split is shown as one column.</param>
    /// <returns>
    /// The new split, with the id and the content of both columns of this one. This split is unchanged.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="compactColumn"/> is <see cref="SplitColumn.Secondary"/> and this split has no secondary
    /// content.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="compactColumn"/> is not a value of <see cref="SplitColumn"/>.
    /// </exception>
    public SplitNode WithCompactColumn(SplitColumn compactColumn)
    {
        return new SplitNode(Id, Primary, Secondary, compactColumn);
    }

    /// <summary>
    /// Determines whether this split equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, their primary content is equal, their secondary content is equal or both have none, and they
    /// have the same compact column.
    /// </summary>
    /// <param name="other">The split to compare with.</param>
    /// <returns><see langword="true"/> when the splits are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(SplitNode? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && CompactColumn == other.CompactColumn
            && Primary.Equals(other.Primary)
            && (Secondary is null ? other.Secondary is null : Secondary.Equals(other.Secondary));
    }

    /// <summary>
    /// Determines whether this split equals an object: whether it is a split with an equal id, equal content in each
    /// column and the same compact column.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal split; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as SplitNode);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(SplitNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(StringComparer.Ordinal.GetHashCode(Id), Primary, Secondary, CompactColumn);
    }

    /// <summary>
    /// Determines whether two splits are equal, as <see cref="Equals(SplitNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(SplitNode? left, SplitNode? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two splits are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(SplitNode? left, SplitNode? right)
    {
        return !(left == right);
    }

    private static int DepthWithColumn(NavigationNode column, string paramName)
    {
        if (column.ContainsSplit)
        {
            throw new ArgumentException(
                $"The {paramName} content of a split is a split or holds one. A split cannot be inside another " +
                "split, at any depth, because what showing the inner one as one column means is not defined.",
                paramName);
        }

        if (column.Depth >= MaximumDepth)
        {
            throw new ArgumentException(
                $"The {paramName} content would make the split deeper than {MaximumDepth} nodes.",
                paramName);
        }

        return 1 + column.Depth;
    }
}
