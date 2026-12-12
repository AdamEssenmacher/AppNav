namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// The redactors the library has itself.
/// </summary>
public static class NavigationDiagnosticRedactors
{
    /// <summary>
    /// Gets the redactor that leaves of an event only the data the library has listed to keep: the names that hold
    /// no value of a route, and a reason, which is to be fixed words. It is what
    /// <see cref="NavigationDiagnosticDataMode.Safe"/> means.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The redactor keeps an entry of the data only where its name is listed below and its value is what is listed
    /// with that name. Everything else is left out: the list says what is kept, and a name needs no listing to be
    /// left out. The redactor returns an event with the same kind, operation id, message, timestamp and severity,
    /// and with the data that is left. Where it leaves nothing out, it returns the event it was given.
    /// </para>
    /// <para>
    /// <b>What is kept.</b> Of the names of <see cref="NavigationDiagnosticDataKeys"/>:
    /// <see cref="NavigationDiagnosticDataKeys.DurationMs"/> with a <see cref="double"/>, whatever number it is;
    /// <see cref="NavigationDiagnosticDataKeys.ExceptionType"/>,
    /// <see cref="NavigationDiagnosticDataKeys.Reason"/>,
    /// <see cref="NavigationDiagnosticDataKeys.RouteType"/>,
    /// <see cref="NavigationDiagnosticDataKeys.RouteTemplate"/>,
    /// <see cref="NavigationDiagnosticDataKeys.RouteDiagnosticCode"/>,
    /// <see cref="NavigationDiagnosticDataKeys.PolicyType"/> and
    /// <see cref="NavigationDiagnosticDataKeys.RequestTransformerType"/> with a <see cref="string"/>, whatever
    /// text it is; <see cref="NavigationDiagnosticDataKeys.RequestSource"/> with a value of
    /// <see cref="Requests.NavigationRequestSource"/>;
    /// <see cref="NavigationDiagnosticDataKeys.ReconciliationSource"/> with a value of
    /// <see cref="Presentation.NavigationReconciliationSource"/>;
    /// <see cref="NavigationDiagnosticDataKeys.RequestDisposition"/> with a value of
    /// <see cref="Requests.RouterNavigationDisposition"/>;
    /// <see cref="NavigationDiagnosticDataKeys.PlanKind"/> with a value of
    /// <see cref="Planning.NavigationPlanKind"/>;
    /// <see cref="NavigationDiagnosticDataKeys.ContextualFallback"/> with a <see cref="bool"/>; and
    /// <see cref="NavigationDiagnosticDataKeys.OriginalKind"/> with a value of
    /// <see cref="NavigationDiagnosticEventKind"/>. A value of an enum is one of the values the enum defines: a
    /// number of the type of the enum that is none of them is left out.
    /// </para>
    /// <para>
    /// <b>What is left out.</b> <see cref="NavigationDiagnosticDataKeys.Uri"/>,
    /// <see cref="NavigationDiagnosticDataKeys.ExceptionMessage"/> and
    /// <see cref="NavigationDiagnosticDataKeys.WindowId"/>, whatever their values; every other name that is not
    /// listed above, as the names that code which writes events of its own uses; and an entry with a listed name
    /// whose value is not what is listed with it, a value that is <see langword="null"/> included. Nothing of a
    /// URI is kept, not its scheme either: every part of a URI is text that the link or the app's user chose.
    /// </para>
    /// <para>
    /// <b>What the redactor cannot check.</b> It keeps the operation id of an event, which is to be an id that
    /// says nothing, such as a generated <see cref="Guid"/>, and its message and a
    /// <see cref="NavigationDiagnosticDataKeys.Reason"/>, which are to be fixed words; and it keeps the names of
    /// types, a template and a code as the texts they are. It cannot tell whether a text is what its name says. So
    /// what it leaves holds no value of a route only as far as the code that made the event kept the rules for
    /// these texts: an operation id that was made from the number of an order is written with that number.
    /// </para>
    /// <para>
    /// The redactor holds nothing that changes, and is safe to call from several threads at once. Its
    /// <see cref="INavigationDiagnosticRedactor.Redact"/> throws <see cref="ArgumentNullException"/> for an event
    /// that is <see langword="null"/>.
    /// </para>
    /// </remarks>
    public static INavigationDiagnosticRedactor Safe { get; } = new SafeNavigationDiagnosticRedactor();
}
