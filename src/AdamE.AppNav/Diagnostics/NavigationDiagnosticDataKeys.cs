namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// The names the core library uses for the values in the data of a diagnostic event.
/// </summary>
/// <remarks>
/// The data of an event is a dictionary from a name to a value. These are the names the core library uses for
/// what it writes, each with the kind of value it stands for. Code that
/// writes events of its own can use other names. The names are compared ordinally and case-sensitively, and are
/// fixed once released.
/// </remarks>
public static class NavigationDiagnosticDataKeys
{
    /// <summary>
    /// How long a step took, in milliseconds, as a <see cref="double"/>.
    /// </summary>
    public const string DurationMs = "durationMs";

    /// <summary>
    /// The full name of the type of an exception, as a <see cref="string"/>.
    /// </summary>
    public const string ExceptionType = "exceptionType";

    /// <summary>
    /// The message of an exception, as a <see cref="string"/>. A message can contain anything, the values of a route
    /// included.
    /// </summary>
    public const string ExceptionMessage = "exceptionMessage";

    /// <summary>
    /// The reason of a plan, as a <see cref="string"/>: a text the code that made the plan chose, which is to be
    /// fixed words.
    /// </summary>
    public const string Reason = "reason";

    /// <summary>
    /// The URI of a request, as a <see cref="string"/>. A URI can contain the values of a route.
    /// </summary>
    public const string Uri = "uri";

    /// <summary>
    /// The source of a request, as a <see cref="Requests.NavigationRequestSource"/>.
    /// </summary>
    public const string RequestSource = "requestSource";

    /// <summary>
    /// The user action reported by the presenter, as a <see cref="Presentation.NavigationReconciliationSource"/>.
    /// </summary>
    public const string ReconciliationSource = "reconciliationSource";

    /// <summary>
    /// The disposition of a request, as a <see cref="Requests.RouterNavigationDisposition"/>.
    /// </summary>
    public const string RequestDisposition = "requestDisposition";

    /// <summary>
    /// The id of a window, as a <see cref="string"/>: a text the app chose.
    /// </summary>
    public const string WindowId = "windowId";

    /// <summary>
    /// The full name of the type of a route, as a <see cref="string"/>. It has no value of the route.
    /// </summary>
    public const string RouteType = "routeType";

    /// <summary>
    /// The text of a route template, as a <see cref="string"/>. A template has the names of its parameters, and no
    /// values.
    /// </summary>
    public const string RouteTemplate = "routeTemplate";

    /// <summary>
    /// The code of a route diagnostic, as a <see cref="string"/>.
    /// </summary>
    public const string RouteDiagnosticCode = "routeDiagnosticCode";

    /// <summary>
    /// The kind of a plan, as a <see cref="Planning.NavigationPlanKind"/>.
    /// </summary>
    public const string PlanKind = "planKind";

    /// <summary>
    /// Whether a plan is a contextual fallback, as a <see cref="bool"/>.
    /// </summary>
    public const string ContextualFallback = "contextualFallback";

    /// <summary>
    /// The full name of the type of a request policy, as a <see cref="string"/>.
    /// </summary>
    public const string PolicyType = "policyType";

    /// <summary>
    /// The full name of the type of a request transformer, as a <see cref="string"/>.
    /// </summary>
    public const string RequestTransformerType = "requestTransformerType";

    /// <summary>
    /// The kind of the event an observer was given when it threw, as a
    /// <see cref="NavigationDiagnosticEventKind"/>, in an event of the kind
    /// <see cref="NavigationDiagnosticEventKind.DiagnosticObserverFailed"/>.
    /// </summary>
    public const string OriginalKind = "originalKind";
}
