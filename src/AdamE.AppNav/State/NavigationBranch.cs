namespace AdamE.AppNav.State;

/// <summary>
/// One branch of a <see cref="BranchHostNode"/>, such as one tab: an id that names the branch in its host, and the
/// content the branch keeps, whether or not it is the one selected.
/// </summary>
/// <remarks>
/// <para>
/// The id names the branch among the branches of its host, such as <c>home</c> or <c>settings</c>; the app chooses
/// it. The id is kept exactly as given, with any leading or trailing white space, and compared ordinally and
/// case-sensitively. White space is what <see cref="char.IsWhiteSpace(char)"/> says it is.
/// </para>
/// <para>
/// A branch holds no label, icon or other text to show for it. What a host shows for a branch is not part of where
/// the app is, so it is not part of the state: a presenter finds it from the id of the host and the id of the branch.
/// </para>
/// <para>
/// A branch is immutable, and safe to share across threads as far as its content is. Two branches are equal when
/// their ids are equal and their content is equal; <c>==</c> and <c>!=</c> agree with
/// <see cref="Equals(NavigationBranch)"/>. A branch's <see cref="object.ToString"/> does not print its id or its
/// content.
/// </para>
/// </remarks>
public sealed class NavigationBranch : IEquatable<NavigationBranch>
{
    /// <summary>
    /// Initializes a branch with the given content.
    /// </summary>
    /// <param name="id">
    /// The id of the branch, which names it among the branches of its host. Any text that is not empty and not only
    /// white space.
    /// </param>
    /// <param name="content">The content the branch keeps, such as a <see cref="StackNode"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="id"/> or <paramref name="content"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty or only white space.</exception>
    public NavigationBranch(string id, NavigationNode content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(content);

        Id = id;
        Content = content;
    }

    /// <summary>
    /// Gets the id that names this branch among the branches of its host, exactly as it was given.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the content the branch keeps.
    /// </summary>
    public NavigationNode Content { get; }

    /// <summary>
    /// Returns a branch with the same id as this one and the given content.
    /// </summary>
    /// <param name="content">The content of the new branch.</param>
    /// <returns>The new branch. This branch is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public NavigationBranch WithContent(NavigationNode content)
    {
        return new NavigationBranch(Id, content);
    }

    /// <summary>
    /// Determines whether this branch equals another: whether their ids are equal, compared ordinally and
    /// case-sensitively, and their content is equal.
    /// </summary>
    /// <param name="other">The branch to compare with.</param>
    /// <returns><see langword="true"/> when the branches are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(NavigationBranch? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(Id, other.Id, StringComparison.Ordinal) && Content.Equals(other.Content);
    }

    /// <summary>
    /// Determines whether this branch equals an object: whether it is a branch with an equal id and equal content.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal branch; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as NavigationBranch);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(NavigationBranch)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(StringComparer.Ordinal.GetHashCode(Id), Content);
    }

    /// <summary>
    /// Determines whether two branches are equal, as <see cref="Equals(NavigationBranch)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(NavigationBranch? left, NavigationBranch? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two branches are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(NavigationBranch? left, NavigationBranch? right)
    {
        return !(left == right);
    }
}
