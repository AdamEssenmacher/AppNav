using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;

namespace AdamE.AppNav.Diagnostics;

// The redactor behind NavigationDiagnosticRedactors.Safe, whose remarks say what it keeps.
internal sealed class SafeNavigationDiagnosticRedactor : INavigationDiagnosticRedactor
{
    public NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent)
    {
        ArgumentNullException.ThrowIfNull(diagnosticEvent);

        Dictionary<string, object?>? kept = null;
        foreach (KeyValuePair<string, object?> entry in diagnosticEvent.Data)
        {
            if (!IsKept(entry.Key, entry.Value))
                continue;

            kept ??= new Dictionary<string, object?>(StringComparer.Ordinal);
            kept[entry.Key] = entry.Value;
        }

        // An entry is kept as it is, so the data is the same where as many entries are kept as there were.
        return (kept?.Count ?? 0) == diagnosticEvent.Data.Count
            ? diagnosticEvent
            : new NavigationDiagnosticEvent(
                diagnosticEvent.Kind,
                diagnosticEvent.OperationId,
                diagnosticEvent.Message,
                diagnosticEvent.Timestamp,
                diagnosticEvent.Severity,
                kept);
    }

    // An entry is kept only for a name that is listed here with a value of what is listed with it. A URI, the
    // message of an exception and the id of a window are not listed.
    private static bool IsKept(string name, object? value)
    {
        return name switch
        {
            NavigationDiagnosticDataKeys.DurationMs => value is double,
            NavigationDiagnosticDataKeys.ExceptionType or
                NavigationDiagnosticDataKeys.Reason or
                NavigationDiagnosticDataKeys.RouteType or
                NavigationDiagnosticDataKeys.RouteTemplate or
                NavigationDiagnosticDataKeys.RouteDiagnosticCode or
                NavigationDiagnosticDataKeys.PolicyType or
                NavigationDiagnosticDataKeys.RequestTransformerType => value is string,
            NavigationDiagnosticDataKeys.RequestSource => IsDefined<NavigationRequestSource>(value),
            NavigationDiagnosticDataKeys.RequestDisposition => IsDefined<RouterNavigationDisposition>(value),
            NavigationDiagnosticDataKeys.PlanKind => IsDefined<NavigationPlanKind>(value),
            NavigationDiagnosticDataKeys.ContextualFallback => value is bool,
            NavigationDiagnosticDataKeys.OriginalKind => IsDefined<NavigationDiagnosticEventKind>(value),
            _ => false,
        };
    }

    private static bool IsDefined<TEnum>(object? value)
        where TEnum : struct, Enum
    {
        return value is TEnum defined && Enum.IsDefined(defined);
    }
}
