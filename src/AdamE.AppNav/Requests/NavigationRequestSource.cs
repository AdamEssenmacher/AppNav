namespace AdamE.AppNav.Requests;

/// <summary>
/// Says where a navigation request came from: the app's own code, a link or a notification from outside it, a test,
/// or the host of the navigation surface.
/// </summary>
/// <remarks>
/// <para>
/// The source is part of how a request arrived, not of where it goes: two requests for the same destination from
/// different sources lead to the same route. It is there for the code that decides what to do with a request. A
/// policy can treat a link from outside the app differently from a command inside it, a planner given
/// <see cref="RouterNavigationDisposition.Auto"/> chooses by it, and diagnostics and history record it.
/// </para>
/// <para>
/// The app names the source of each request it makes. <see cref="HostReconciliation"/> and <see cref="HostBack"/>
/// are for the requests the router makes itself, for a change that started on the navigation surface.
/// </para>
/// <para>
/// The numbers of these values are not a format: nothing in the library stores a source by its number, and a new
/// source can be added between two others.
/// </para>
/// </remarks>
public enum NavigationRequestSource
{
    /// <summary>
    /// The source is not known, or the caller did not say. It is the default value, and is treated as coming from
    /// outside the app.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The app's own code or UI asked for the navigation, as when the user taps a button.
    /// </summary>
    InAppCommand,

    /// <summary>
    /// The platform handed the app a link: an app link, a universal link or a custom-scheme deep link.
    /// </summary>
    AppLink,

    /// <summary>
    /// The user acted on a push notification.
    /// </summary>
    Push,

    /// <summary>
    /// The user scanned a QR code.
    /// </summary>
    QrCode,

    /// <summary>
    /// A test or a test helper made the request.
    /// </summary>
    Test,

    /// <summary>
    /// The router made the request to take in a change the user made directly on the navigation surface, such as a
    /// swipe back or the selection of a tab, which the host already shows.
    /// </summary>
    HostReconciliation,

    /// <summary>
    /// The router made the request for a Back that the host started, such as a system Back gesture or button.
    /// </summary>
    HostBack,
}
