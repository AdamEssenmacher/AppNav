namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// Says what a diagnostic event reports.
/// </summary>
/// <remarks>
/// <para>
/// A kind belongs to one <see cref="NavigationDiagnosticPhase"/>, which the summary of each kind names. These are
/// the kinds for the steps of a navigation that the library has so far. The kinds for
/// a Back and deferred navigation come with the code that reports them.
/// No kind has the number 0, so that a kind that was never set is not taken for one.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a kind by its number, and
/// code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new kind takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum NavigationDiagnosticEventKind
{
    /// <summary>
    /// A request transformer is about to be given a request. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RequestTransformation"/>.
    /// </summary>
    RequestTransformStarted = 100,

    /// <summary>
    /// A request transformer returned a request that a transformer may return. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RequestTransformation"/>.
    /// </summary>
    RequestTransformCompleted = 101,

    /// <summary>
    /// A request transformer failed: it threw, as it does for a cancellation, or returned what a transformer must not
    /// return. Its phase is <see cref="NavigationDiagnosticPhase.RequestTransformation"/>.
    /// </summary>
    RequestTransformFailed = 102,

    /// <summary>
    /// The URI of a request is about to be matched against the route table. A request that was made for a route is
    /// not matched, and has no event of this phase. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RouteMatching"/>.
    /// </summary>
    RouteMatchingStarted = 200,

    /// <summary>
    /// The URI of a request matched a route. Its phase is <see cref="NavigationDiagnosticPhase.RouteMatching"/>.
    /// </summary>
    RouteMatched = 201,

    /// <summary>
    /// The URI of a request matched no route, and there is no fallback route. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RouteMatching"/>.
    /// </summary>
    RouteNotMatched = 202,

    /// <summary>
    /// The URI of a request matched no route, and the fallback route was taken for it. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RouteMatching"/>.
    /// </summary>
    RouteFallbackSelected = 203,

    /// <summary>
    /// Matching failed for another reason than that no route matched, as for a value that is not valid. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RouteMatching"/>.
    /// </summary>
    RouteMatchingFailed = 204,

    /// <summary>
    /// A request policy is about to be given a request. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RequestPolicy"/>.
    /// </summary>
    RequestPolicyStarted = 300,

    /// <summary>
    /// A request policy returned a request that a policy may return. Its phase is
    /// <see cref="NavigationDiagnosticPhase.RequestPolicy"/>.
    /// </summary>
    RequestPolicyCompleted = 301,

    /// <summary>
    /// A request policy failed: it threw, as it does to refuse a request and for a cancellation, or returned what a
    /// policy must not return. Its phase is <see cref="NavigationDiagnosticPhase.RequestPolicy"/>.
    /// </summary>
    RequestPolicyFailed = 302,

    /// <summary>
    /// The planner is about to be asked for a plan. Its phase is <see cref="NavigationDiagnosticPhase.Planning"/>.
    /// </summary>
    PlanningStarted = 400,

    /// <summary>
    /// The planner returned a plan that a planner may return. Its phase is
    /// <see cref="NavigationDiagnosticPhase.Planning"/>.
    /// </summary>
    PlanningCompleted = 401,

    /// <summary>
    /// The planner failed: it threw, as it does for a cancellation, or returned what a planner must not return. Its
    /// phase is <see cref="NavigationDiagnosticPhase.Planning"/>.
    /// </summary>
    PlanningFailed = 402,

    /// <summary>
    /// The presenter is about to be given a plan, of whatever kind. Its phase is
    /// <see cref="NavigationDiagnosticPhase.Presentation"/>.
    /// </summary>
    PresentationStarted = 500,

    /// <summary>
    /// The presenter carried a plan out: its task completed successfully. Its phase is
    /// <see cref="NavigationDiagnosticPhase.Presentation"/>.
    /// </summary>
    PresentationCompleted = 501,

    /// <summary>
    /// The presenter did not carry a plan out: its call threw, or its task did not complete successfully, as for a
    /// cancellation. Its phase is <see cref="NavigationDiagnosticPhase.Presentation"/>.
    /// </summary>
    PresentationFailed = 502,

    /// <summary>
    /// A queued operation has begun. Its phase is <see cref="NavigationDiagnosticPhase.Operation"/>.
    /// </summary>
    OperationStarted = 600,

    /// <summary>
    /// An operation succeeded. Its phase is <see cref="NavigationDiagnosticPhase.Operation"/>.
    /// </summary>
    OperationCompleted = 601,

    /// <summary>
    /// An operation failed, including by cancellation. Its phase is <see cref="NavigationDiagnosticPhase.Operation"/>.
    /// </summary>
    OperationFailed = 602,

    /// <summary>
    /// The pipeline accepted a new target for the next pass.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Redirect"/>.
    /// </summary>
    RedirectAccepted = 700,

    /// <summary>
    /// The pipeline refused a redirect because no redirects remained.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Redirect"/>.
    /// </summary>
    RedirectLimitExceeded = 701,

    /// <summary>
    /// The pipeline refused a redirect to a previously visited target.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Redirect"/>.
    /// </summary>
    RedirectLoopDetected = 702,

    /// <summary>
    /// The router began checking a presenter report.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Reconciliation"/>.
    /// </summary>
    ReconciliationStarted = 800,

    /// <summary>
    /// The presenter adopted the reported state and the router committed it.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Reconciliation"/>.
    /// </summary>
    ReconciliationCompleted = 801,

    /// <summary>
    /// The report was stale or the router could not adopt it.
    /// Its phase is <see cref="NavigationDiagnosticPhase.Reconciliation"/>.
    /// </summary>
    ReconciliationFailed = 802,

    /// <summary>
    /// The router is about to reapply its current state. Its phase is <see cref="NavigationDiagnosticPhase.Refresh"/>.
    /// </summary>
    RefreshStarted = 900,

    /// <summary>
    /// The presenter reapplied the current state. Its phase is <see cref="NavigationDiagnosticPhase.Refresh"/>.
    /// </summary>
    RefreshCompleted = 901,

    /// <summary>
    /// A refresh failed, including by cancellation. Its phase is <see cref="NavigationDiagnosticPhase.Refresh"/>.
    /// </summary>
    RefreshFailed = 902,

    /// <summary>
    /// An observer of diagnostic events threw while it was given an event. Its phase is
    /// <see cref="NavigationDiagnosticPhase.Diagnostics"/>.
    /// </summary>
    DiagnosticObserverFailed = 1000,

    /// <summary>The router began checking Back. Its phase is <see cref="NavigationDiagnosticPhase.Back"/>.</summary>
    BackStarted = 1100,

    /// <summary>The router committed a Back plan. Its phase is <see cref="NavigationDiagnosticPhase.Back"/>.</summary>
    BackCompleted = 1101,

    /// <summary>Back failed, including by token cancellation. Its phase is <see cref="NavigationDiagnosticPhase.Back"/>.</summary>
    BackFailed = 1102,

    /// <summary>The requesting modal was stale or a policy vetoed the plan. Its phase is <see cref="NavigationDiagnosticPhase.Back"/>.</summary>
    BackCanceled = 1103,

    /// <summary>The navigator returned no plan. Its phase is <see cref="NavigationDiagnosticPhase.Back"/>.</summary>
    BackUnhandled = 1104,

    /// <summary>A policy is about to check the candidate Back. Its phase is <see cref="NavigationDiagnosticPhase.BackPolicy"/>.</summary>
    BackPolicyStarted = 1200,

    /// <summary>A policy returned a decision, including a veto. Its phase is <see cref="NavigationDiagnosticPhase.BackPolicy"/>.</summary>
    BackPolicyCompleted = 1201,

    /// <summary>A Back policy threw, including by cancellation. Its phase is <see cref="NavigationDiagnosticPhase.BackPolicy"/>.</summary>
    BackPolicyFailed = 1202,
}
