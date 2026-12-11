namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// How much of the data of a diagnostic event is written.
/// </summary>
/// <remarks>
/// The numbers of the values are fixed once released. Code that stores a value should store its name.
/// <see cref="NavigationDiagnostics"/> takes a mode and an optional redactor that can further limit the data.
/// </remarks>
public enum NavigationDiagnosticDataMode
{
    /// <summary>
    /// Only the data the library has listed to keep: the names that hold no value of a route, and a reason, which is
    /// to be fixed words. It is what <see cref="NavigationDiagnosticRedactors.Safe"/> leaves of an event, and the
    /// mode where none is chosen.
    /// </summary>
    Safe = 0,

    /// <summary>
    /// Everything: an event as it was made, with all its data. It is for finding a fault on a developer's own
    /// machine, since the data can hold what the app's user entered and what a link carried.
    /// </summary>
    Full = 1,
}
