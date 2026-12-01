namespace AdamE.AppNav.State;

/// <summary>
/// A host of branches in the navigation state, such as a set of tabs: one or more branches, each keeping content of
/// its own, of which exactly one is selected.
/// </summary>
/// <remarks>
/// <para>
/// Every branch keeps its content whether or not it is selected, so selecting another branch and coming back finds
/// the first as it was left. The selected branch is the one the host shows. The default branch, when the host has
/// one, is the branch a Back returns the host to when the selected branch has nothing left to go back from; a host
/// with no default branch has no such step.
/// </para>
/// <para>
/// A host always has at least one branch, the ids of its branches are distinct, compared ordinally and
/// case-sensitively, and its selected branch and its default branch, when it has one, are branches of the host. So
/// <see cref="SelectedBranch"/> is never <see langword="null"/>. A host that would break one of these rules cannot be
/// made: the constructor throws.
/// </para>
/// <para>
/// A host is immutable: its branches are copied when it is made, so a later change to the collection they came from
/// does not change the host, and <see cref="Branches"/> cannot be changed or cast to a collection that can. So a host
/// is safe to share across threads, as far as the content of its branches is.
/// </para>
/// <para>
/// Two hosts are equal when their ids are equal, they have equal branches in the same order, the same branch is
/// selected and they have the same default branch or none. A host's <see cref="object.ToString"/> does not print its
/// id or its branches, and the exceptions its constructors throw contain no id; a branch is named by its position
/// instead.
/// </para>
/// </remarks>
public sealed class BranchHostNode : NavigationNode, IEquatable<BranchHostNode>
{
    private readonly NavigationBranch[] _branches;

    /// <summary>
    /// Initializes a host with the given branches and selected branch, and no default branch.
    /// </summary>
    /// <param name="id">
    /// The id of the host, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="branches">
    /// The branches, in the order the host has them. At least one, none <see langword="null"/>, and no two with the
    /// same id. They are enumerated once, one at a time, and copied, so the collection never receives anything of the
    /// host's that it could change. A default <c>ImmutableArray&lt;NavigationBranch&gt;</c> is not an empty
    /// collection: enumerating it throws its own exception, which propagates unchanged.
    /// </param>
    /// <param name="selectedBranchId">The id of the branch that is selected, which must be one of the branches.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/>, <paramref name="branches"/> or <paramref name="selectedBranchId"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space; or <paramref name="branches"/> has no branches, has a
    /// branch that is <see langword="null"/>, has two branches with the same id, or would make the host deeper than
    /// 64 nodes; or <paramref name="selectedBranchId"/> is not the id of one of the branches.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="branches"/> throws while it is enumerated, unchanged.
    /// </exception>
    public BranchHostNode(string id, IEnumerable<NavigationBranch> branches, string selectedBranchId)
        : this(id, branches, selectedBranchId, null)
    {
    }

    /// <summary>
    /// Initializes a host with the given branches, selected branch and default branch.
    /// </summary>
    /// <param name="id">
    /// The id of the host, which names it in the structure of the state. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="branches">
    /// The branches, in the order the host has them. At least one, none <see langword="null"/>, and no two with the
    /// same id. They are enumerated once, one at a time, and copied, so the collection never receives anything of the
    /// host's that it could change. A default <c>ImmutableArray&lt;NavigationBranch&gt;</c> is not an empty
    /// collection: enumerating it throws its own exception, which propagates unchanged.
    /// </param>
    /// <param name="selectedBranchId">The id of the branch that is selected, which must be one of the branches.</param>
    /// <param name="defaultBranchId">
    /// The id of the default branch, which must be one of the branches, or <see langword="null"/> for a host with no
    /// default branch.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/>, <paramref name="branches"/> or <paramref name="selectedBranchId"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or only white space; or <paramref name="branches"/> has no branches, has a
    /// branch that is <see langword="null"/>, has two branches with the same id, or would make the host deeper than
    /// 64 nodes; or <paramref name="selectedBranchId"/>, or a <paramref name="defaultBranchId"/> that is not
    /// <see langword="null"/>, is not the id of one of the branches. The arguments are checked in order, and the
    /// exception's <see cref="ArgumentException.ParamName"/> names the first that is wrong. The message gives the
    /// position of a branch, counted from zero, but no id.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="branches"/> throws while it is enumerated, unchanged, such as the
    /// <see cref="InvalidOperationException"/> of a default <c>ImmutableArray&lt;NavigationBranch&gt;</c>.
    /// </exception>
    public BranchHostNode(
        string id,
        IEnumerable<NavigationBranch> branches,
        string selectedBranchId,
        string? defaultBranchId)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(branches);

        // Enumerated one branch at a time into a list of the host's own. A collection expression or ToArray may hand
        // the new array to the source's CopyTo, and a source that kept it could change the host afterwards.
        var list = new List<NavigationBranch>();
        foreach (NavigationBranch branch in branches)
            list.Add(branch);

        NavigationBranch[] copy = list.ToArray();
        if (copy.Length == 0)
        {
            throw new ArgumentException(
                "A branch host must have at least one branch. A place in the navigation state that has no branches " +
                "has no branch host rather than an empty one.",
                nameof(branches));
        }

        // The position of each branch by its id, so that a repeat can name both and the selected and default
        // branches are found without a search.
        var positions = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is not { } current)
            {
                throw new ArgumentException(
                    $"The branch at position {i} of a branch host is null. Every branch of a host must be a branch.",
                    nameof(branches));
            }

            if (!positions.TryAdd(current.Id, i))
            {
                throw new ArgumentException(
                    $"The branches at positions {positions[current.Id]} and {i} of a branch host have the same id. " +
                    "The ids of the branches of a host must be distinct, compared ordinally and case-sensitively, " +
                    "so that an id names one branch.",
                    nameof(branches));
            }

            Depth = Math.Max(Depth, DepthWithBranch(current, i, nameof(branches)));
        }

        ArgumentNullException.ThrowIfNull(selectedBranchId);
        if (!positions.TryGetValue(selectedBranchId, out int selected))
        {
            throw new ArgumentException(
                "The selected branch id is not the id of a branch of the host. Ids are compared ordinally and " +
                "case-sensitively, and nothing is trimmed.",
                nameof(selectedBranchId));
        }

        if (defaultBranchId is not null && !positions.ContainsKey(defaultBranchId))
        {
            throw new ArgumentException(
                "The default branch id is not the id of a branch of the host. Ids are compared ordinally and " +
                "case-sensitively, and nothing is trimmed. Pass null for a host with no default branch.",
                nameof(defaultBranchId));
        }

        _branches = copy;
        foreach (NavigationBranch branch in copy)
            ContainsSplit |= branch.Content.ContainsSplit;

        // A read-only wrapper, so that a caller cannot cast Branches back to the array and change the host.
        Branches = new ReadOnlyListView<NavigationBranch>(copy);
        SelectedBranch = copy[selected];
        DefaultBranchId = defaultBranchId;
    }

    /// <summary>
    /// Gets the branches, in the order the host has them. There is always at least one.
    /// </summary>
    public IReadOnlyList<NavigationBranch> Branches { get; }

    internal override int Depth { get; }

    // A host holds a split when the content of any of its branches is one or holds one.
    internal override bool ContainsSplit { get; }

    // Every branch counts, selected or not, since each keeps its content.
    internal override bool TryAddEntryIds(Dictionary<string, int> owners, int window, out int earlier)
    {
        foreach (NavigationBranch branch in _branches)
        {
            if (!branch.Content.TryAddEntryIds(owners, window, out earlier))
                return false;
        }

        earlier = -1;
        return true;
    }

    /// <summary>
    /// Gets the id of the selected branch, the one the host shows.
    /// </summary>
    public string SelectedBranchId => SelectedBranch.Id;

    /// <summary>
    /// Gets the selected branch, the one the host shows. It is always one of <see cref="Branches"/>.
    /// </summary>
    public NavigationBranch SelectedBranch { get; }

    /// <summary>
    /// Gets the id of the default branch, the one a Back returns the host to, or <see langword="null"/> when the host
    /// has none. When it is not <see langword="null"/>, it is the id of one of <see cref="Branches"/>.
    /// </summary>
    public string? DefaultBranchId { get; }

    /// <summary>
    /// Returns a host like this one with another branch selected.
    /// </summary>
    /// <param name="selectedBranchId">The id of the branch to select, which must be one of the branches.</param>
    /// <returns>
    /// The new host, with the id, the branches and the default branch of this one. This host is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="selectedBranchId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="selectedBranchId"/> is not the id of one of the branches.
    /// </exception>
    public BranchHostNode WithSelectedBranch(string selectedBranchId)
    {
        return new BranchHostNode(Id, _branches, selectedBranchId, DefaultBranchId);
    }

    /// <summary>
    /// Returns a host like this one with the branch of the same id replaced by the given branch, in the same place.
    /// </summary>
    /// <param name="branch">The branch that replaces the one with its id.</param>
    /// <returns>
    /// The new host, with the id, the other branches, the selected branch id and the default branch id of this one.
    /// This host is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="branch"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// No branch of this host has the id of <paramref name="branch"/>, or its content would make the host deeper
    /// than 64 nodes. The message does not contain the id.
    /// </exception>
    public BranchHostNode WithBranch(NavigationBranch branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        for (var i = 0; i < _branches.Length; i++)
        {
            if (!string.Equals(_branches[i].Id, branch.Id, StringComparison.Ordinal))
                continue;

            DepthWithBranch(branch, i, nameof(branch));
            NavigationBranch[] replaced = [.. _branches];
            replaced[i] = branch;
            return new BranchHostNode(Id, replaced, SelectedBranchId, DefaultBranchId);
        }

        throw new ArgumentException(
            "No branch of the host has the id of the branch given, so there is none to replace. Ids are compared " +
            "ordinally and case-sensitively. To change which branches a host has, use WithBranches.",
            nameof(branch));
    }

    /// <summary>
    /// Returns a host with the id, the selected branch id and the default branch id of this one, and the given
    /// branches, by the rules of the constructor.
    /// </summary>
    /// <param name="branches">
    /// The branches of the new host. At least one, none <see langword="null"/>, no two with the same id, and among
    /// them a branch with the selected branch id of this host and, when this host has a default branch, one with its
    /// id.
    /// </param>
    /// <returns>The new host. This host is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="branches"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branches"/> has no branches, has a branch that is <see langword="null"/>, has two branches
    /// with the same id, would make the host deeper than 64 nodes, or has no branch with the selected branch id or
    /// the default branch id of this host. The exception's <see cref="ArgumentException.ParamName"/> is
    /// <c>branches</c> in each case.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="branches"/> throws while it is enumerated, unchanged.
    /// </exception>
    public BranchHostNode WithBranches(IEnumerable<NavigationBranch> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);

        // Enumerated here, once, so that the ids this host keeps can be looked for before the constructor reports a
        // missing one under a parameter this method does not have.
        var list = new List<NavigationBranch>();
        foreach (NavigationBranch branch in branches)
            list.Add(branch);

        ThrowIfKeptIdIsMissing(list, SelectedBranchId, "selected");
        if (DefaultBranchId is not null)
            ThrowIfKeptIdIsMissing(list, DefaultBranchId, "default");

        return new BranchHostNode(Id, list, SelectedBranchId, DefaultBranchId);
    }

    private static int DepthWithBranch(NavigationBranch branch, int position, string paramName)
    {
        if (branch.Content.Depth >= MaximumDepth)
        {
            throw new ArgumentException(
                $"The content of the branch at position {position} would make the host deeper than {MaximumDepth} " +
                "nodes.",
                paramName);
        }

        return 1 + branch.Content.Depth;
    }

    private static void ThrowIfKeptIdIsMissing(List<NavigationBranch> branches, string id, string which)
    {
        // An empty list and a null branch are left for the constructor, which reports them in its own words.
        foreach (NavigationBranch? branch in branches)
        {
            if (branch is null || string.Equals(branch.Id, id, StringComparison.Ordinal))
                return;
        }

        if (branches.Count == 0)
            return;

        throw new ArgumentException(
            $"None of the branches given has the id of the {which} branch of the host. A host made with " +
            "WithBranches keeps its selected and default branch ids, so the branches must include them; make a new " +
            "BranchHostNode to change them together with the branches.",
            nameof(branches));
    }

    /// <summary>
    /// Determines whether this host equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, they have equal branches in the same order, the same branch is selected, and they have the
    /// same default branch or none.
    /// </summary>
    /// <param name="other">The host to compare with.</param>
    /// <returns><see langword="true"/> when the hosts are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(BranchHostNode? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(SelectedBranchId, other.SelectedBranchId, StringComparison.Ordinal)
            && string.Equals(DefaultBranchId, other.DefaultBranchId, StringComparison.Ordinal)
            && _branches.AsSpan().SequenceEqual(other._branches);
    }

    /// <summary>
    /// Determines whether this host equals an object: whether it is a host with an equal id, equal branches in the
    /// same order, the same selected branch and the same default branch or none.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal host; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as BranchHostNode);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(BranchHostNode)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(SelectedBranchId, StringComparer.Ordinal);
        hash.Add(DefaultBranchId, StringComparer.Ordinal);
        foreach (NavigationBranch branch in _branches)
            hash.Add(branch);

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two hosts are equal, as <see cref="Equals(BranchHostNode)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(BranchHostNode? left, BranchHostNode? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two hosts are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(BranchHostNode? left, BranchHostNode? right)
    {
        return !(left == right);
    }
}
