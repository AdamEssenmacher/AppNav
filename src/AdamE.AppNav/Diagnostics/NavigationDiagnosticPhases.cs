namespace AdamE.AppNav.Diagnostics;

// The phase each kind belongs to. A kind that is not listed is not a kind.
internal static class NavigationDiagnosticPhases
{
    public static bool TryGetPhase(NavigationDiagnosticEventKind kind, out NavigationDiagnosticPhase phase)
    {
        NavigationDiagnosticPhase? found = kind switch
        {
            NavigationDiagnosticEventKind.RequestTransformStarted or
            NavigationDiagnosticEventKind.RequestTransformCompleted or
            NavigationDiagnosticEventKind.RequestTransformFailed =>
                NavigationDiagnosticPhase.RequestTransformation,
            NavigationDiagnosticEventKind.RouteMatchingStarted or
            NavigationDiagnosticEventKind.RouteMatched or
            NavigationDiagnosticEventKind.RouteNotMatched or
            NavigationDiagnosticEventKind.RouteFallbackSelected or
            NavigationDiagnosticEventKind.RouteMatchingFailed =>
                NavigationDiagnosticPhase.RouteMatching,
            NavigationDiagnosticEventKind.RequestPolicyStarted or
            NavigationDiagnosticEventKind.RequestPolicyCompleted or
            NavigationDiagnosticEventKind.RequestPolicyFailed =>
                NavigationDiagnosticPhase.RequestPolicy,
            NavigationDiagnosticEventKind.PlanningStarted or
            NavigationDiagnosticEventKind.PlanningCompleted or
            NavigationDiagnosticEventKind.PlanningFailed =>
                NavigationDiagnosticPhase.Planning,
            NavigationDiagnosticEventKind.PresentationStarted or
            NavigationDiagnosticEventKind.PresentationCompleted or
            NavigationDiagnosticEventKind.PresentationFailed =>
                NavigationDiagnosticPhase.Presentation,
            NavigationDiagnosticEventKind.OperationStarted or
            NavigationDiagnosticEventKind.OperationCompleted or
            NavigationDiagnosticEventKind.OperationFailed =>
                NavigationDiagnosticPhase.Operation,
            NavigationDiagnosticEventKind.RedirectAccepted or
            NavigationDiagnosticEventKind.RedirectLimitExceeded or
            NavigationDiagnosticEventKind.RedirectLoopDetected =>
                NavigationDiagnosticPhase.Redirect,
            NavigationDiagnosticEventKind.ReconciliationStarted or
            NavigationDiagnosticEventKind.ReconciliationCompleted or
            NavigationDiagnosticEventKind.ReconciliationFailed =>
                NavigationDiagnosticPhase.Reconciliation,
            NavigationDiagnosticEventKind.RefreshStarted or
            NavigationDiagnosticEventKind.RefreshCompleted or
            NavigationDiagnosticEventKind.RefreshFailed =>
                NavigationDiagnosticPhase.Refresh,
            NavigationDiagnosticEventKind.DiagnosticObserverFailed =>
                NavigationDiagnosticPhase.Diagnostics,
            NavigationDiagnosticEventKind.BackStarted or
            NavigationDiagnosticEventKind.BackCompleted or
            NavigationDiagnosticEventKind.BackFailed or
            NavigationDiagnosticEventKind.BackCanceled or
            NavigationDiagnosticEventKind.BackUnhandled =>
                NavigationDiagnosticPhase.Back,
            NavigationDiagnosticEventKind.BackPolicyStarted or
            NavigationDiagnosticEventKind.BackPolicyCompleted or
            NavigationDiagnosticEventKind.BackPolicyFailed =>
                NavigationDiagnosticPhase.BackPolicy,
            _ => null,
        };

        phase = found.GetValueOrDefault();
        return found is not null;
    }
}
