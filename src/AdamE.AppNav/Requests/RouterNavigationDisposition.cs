namespace AdamE.AppNav.Requests;

/// <summary>
/// Says how a navigation request's destination relates to where the app is: added to it, put in place of what is on
/// top, or shown in its own declared shape whatever the app shows now.
/// </summary>
/// <remarks>
/// <para>
/// The disposition is advice to the planner, which builds the state the navigation leads to. It is part of how a
/// request is to be carried out, not of where it goes: the same destination can be reached with any of them.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a disposition by its number,
/// and code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new disposition takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum RouterNavigationDisposition
{
    /// <summary>
    /// The planner chooses. It is the default value. A planner that follows the request's
    /// <see cref="NavigationRequestSource"/> takes <see cref="Contextual"/> for a request from inside the app or a
    /// test, which continues from where the user is, and <see cref="Canonical"/> for one from outside, of an unknown
    /// source, a link, a notification or a QR code, which cannot rely on where the user is. The sources of the
    /// requests the router makes itself do not come into it: those requests are not planned from a disposition.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Add the destination to where the app is, as pushing it onto the current stack does.
    /// </summary>
    Contextual = 1,

    /// <summary>
    /// Show the destination in the shape declared for its route, whatever the app shows now, as a link opened from
    /// outside the app does.
    /// </summary>
    Canonical = 2,

    /// <summary>
    /// Put the destination in place of what is on top, as replacing the top entry of the current stack does, so that
    /// going back does not return to what was replaced.
    /// </summary>
    ReplaceCurrent = 3,
}
