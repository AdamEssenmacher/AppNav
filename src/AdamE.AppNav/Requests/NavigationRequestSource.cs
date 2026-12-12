namespace AdamE.AppNav.Requests;

/// <summary>
/// Identifies the origin of a navigation request or a host operation.
/// </summary>
/// <remarks>
/// <para>
/// The source is part of how a request arrived, not of where it asks to go: requests that differ only in their
/// source ask for the same destination. It is there for the code that decides what to do with a request. A policy
/// can treat a link from outside the app differently from a command inside it, and can send one elsewhere, a planner
/// given <see cref="RouterNavigationDisposition.Auto"/> chooses by it, and diagnostics and history record it.
/// </para>
/// <para>
/// The app names the source of each request it makes. <see cref="HostReconciliation"/> and <see cref="HostBack"/>
/// are reserved for recording host operations. Neither operation creates a <see cref="RouterNavigationRequest"/>.
/// <see cref="IRouterNavigator.NavigateAsync"/> rejects requests with either source.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a source by its number, and
/// code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new source takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum NavigationRequestSource
{
    /// <summary>
    /// The source is not known, or the caller did not say. It is the default value, and is treated as coming from
    /// outside the app, as <see cref="AppLink"/>, <see cref="Push"/> and <see cref="QrCode"/> are.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The app's own code or UI asked for the navigation, as when the user taps a button.
    /// </summary>
    InAppCommand = 1,

    /// <summary>
    /// The platform handed the app a link: an app link, a universal link or a custom-scheme deep link.
    /// </summary>
    AppLink = 2,

    /// <summary>
    /// The user acted on a push notification.
    /// </summary>
    Push = 3,

    /// <summary>
    /// The user scanned a QR code.
    /// </summary>
    QrCode = 4,

    /// <summary>
    /// A test or a test helper made the request.
    /// </summary>
    Test = 5,

    /// <summary>
    /// The presenter reported a change the surface already shows, such as a swipe back or a tab selection.
    /// The router uses this source in diagnostics and history for reconciliation.
    /// </summary>
    HostReconciliation = 6,

    /// <summary>
    /// The host asked for a Back to be planned from the current state, for example after a system Back button press.
    /// </summary>
    HostBack = 7,
}
