namespace AdamE.AppNav.Presentation;

/// <summary>
/// Says where a modal that a <see cref="NavigationTopology"/> declares may stand over the stack of the window.
/// </summary>
/// <remarks>
/// The numbers of these values are not a storage format: nothing in the library stores a placement by its number,
/// and code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new placement takes a number that none has had, and none is renumbered.
/// </remarks>
public enum NavigationModalPlacement
{
    /// <summary>
    /// The modal may stand only while the stack holds its root entry alone. It is the default value.
    /// </summary>
    OverRoot = 0,

    /// <summary>
    /// The modal may stand over the stack whatever entries it holds.
    /// </summary>
    OverAnyEntry = 1,

    /// <summary>
    /// The modal belongs to one entry of the stack, and may stand only while that entry is the top of the stack. A
    /// modal with this placement is declared with <see cref="NavigationTopology.WithOwnedModal"/>, which takes the
    /// function that says which entry a modal belongs to.
    /// </summary>
    OverOwnerEntry = 2,
}
