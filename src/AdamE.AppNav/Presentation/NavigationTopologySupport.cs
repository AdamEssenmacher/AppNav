namespace AdamE.AppNav.Presentation;

/// <summary>
/// What one presenter can show of a <see cref="NavigationTopology"/>: a limit of the presenter, which can grow as
/// the presenter does without a change to the topology an app declares.
/// </summary>
/// <remarks>
/// A topology is what an app declares, and is the same for every presenter of the app. A support is what a
/// presenter says of itself. It is immutable, and safe to share across threads. It is compared by reference: two
/// supports made with the same limits are different supports.
/// </remarks>
public sealed class NavigationTopologySupport
{
    /// <summary>
    /// Initializes the limits of a presenter that shows a stack of up to a number of entries.
    /// </summary>
    /// <param name="maxStackEntries">
    /// The number of entries of the deepest stack the presenter shows as the root of the window, the root entry
    /// included: at least 1.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxStackEntries"/> is less than 1. A stack always holds its root entry.
    /// </exception>
    public NavigationTopologySupport(int maxStackEntries)
    {
        if (maxStackEntries < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxStackEntries),
                maxStackEntries,
                "A presenter shows a stack of at least one entry: a stack always holds its root entry.");
        }

        MaxStackEntries = maxStackEntries;
    }

    /// <summary>
    /// Gets the number of entries of the deepest stack the presenter shows as the root of the window, the root entry
    /// included.
    /// </summary>
    public int MaxStackEntries { get; }
}
