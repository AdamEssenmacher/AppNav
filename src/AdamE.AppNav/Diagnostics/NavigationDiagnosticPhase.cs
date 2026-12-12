namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// Says which part of the work of navigation a diagnostic event belongs to.
/// </summary>
/// <remarks>
/// The phase of an event follows from its kind: <see cref="NavigationDiagnosticEvent.Phase"/> reads it from the
/// kind, and it is not given with an event. No phase has the number 0. The numbers of these values are not a
/// storage format: nothing in the library stores a phase by its number, and code that stores one should store its
/// name. The numbers are still fixed once released, because a value is compiled into the code that uses it: a new
/// phase takes a number that none has had, and none is renumbered.
/// </remarks>
public enum NavigationDiagnosticPhase
{
    /// <summary>
    /// Request transformers, which change a request before it is matched to a route.
    /// </summary>
    RequestTransformation = 1,

    /// <summary>
    /// Matching the URI of a request against the route table.
    /// </summary>
    RouteMatching = 2,

    /// <summary>
    /// Request policies, which let a request go on, send it elsewhere or refuse it.
    /// </summary>
    RequestPolicy = 3,

    /// <summary>
    /// Planning: making the plan of a navigation.
    /// </summary>
    Planning = 4,

    /// <summary>
    /// Presentation: a presenter carrying out a plan.
    /// </summary>
    Presentation = 5,

    /// <summary>
    /// An operation as a whole, from the start of its turn to its outcome.
    /// </summary>
    Operation = 6,

    /// <summary>
    /// Accepting or refusing a change of target returned by a request transformer or policy.
    /// </summary>
    Redirect = 7,

    /// <summary>
    /// Checking and adopting a state reported by the presenter.
    /// </summary>
    Reconciliation = 8,

    /// <summary>
    /// Reapplying the entire current state to the navigation surface.
    /// </summary>
    Refresh = 9,

    /// <summary>
    /// The diagnostics themselves, as an observer that failed.
    /// </summary>
    Diagnostics = 10,

    /// <summary>Checking and handling a logical Back.</summary>
    Back = 11,

    /// <summary>Checking a candidate Back against a policy.</summary>
    BackPolicy = 12,
}
