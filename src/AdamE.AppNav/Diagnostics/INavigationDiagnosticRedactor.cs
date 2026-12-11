namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// Chooses what is written of a diagnostic event, before the event is written anywhere.
/// </summary>
/// <remarks>
/// <para>
/// A redactor is a rule for what may be written of an event, which an app can write for itself. It is given an
/// event and returns the event to write in its place: the same one, where it has nothing to change, or a new one
/// made from it. An event cannot be changed, so a redactor never changes the one it is given.
/// </para>
/// <para>
/// <b>What a redactor may change.</b> A redactor changes the data of an event, and nothing else. The event it
/// returns has the kind, the operation id, the message, the timestamp and the severity of the event it was given,
/// so that what is written still says what happened, to which operation, and when. A redactor can leave an entry
/// of the data out, put another value in its place, or add an entry.
/// </para>
/// <para>
/// <b>What a redactor must not do.</b> It does not return <see langword="null"/>. It does not throw to leave an
/// event out: there is no way for a redactor to keep an event from being written, only to choose what is written
/// of it. It does not wait, and does not navigate: it is called while an operation is carried out, on whatever
/// thread that is.
/// </para>
/// <para>
/// <b>Threads.</b> A redactor can be called from any thread, and from several at once, so it holds nothing that
/// changes, or guards what it holds.
/// </para>
/// <para>
/// In <see cref="NavigationDiagnosticDataMode.Safe"/> mode, <see cref="NavigationDiagnostics"/> applies
/// <see cref="NavigationDiagnosticRedactors.Safe"/> before and after the app's redactor. In either mode, if the
/// app's redactor throws, returns <see langword="null"/> or changes anything outside the data, subscribers
/// receive the original event with all data removed.
/// </para>
/// </remarks>
public interface INavigationDiagnosticRedactor
{
    /// <summary>
    /// Returns the event to write in place of an event.
    /// </summary>
    /// <param name="diagnosticEvent">The event that is about to be written. It is never <see langword="null"/>.</param>
    /// <returns>
    /// The event to write: <paramref name="diagnosticEvent"/> itself, or an event with the same kind, operation id,
    /// message, timestamp and severity and other data. It is never <see langword="null"/>.
    /// </returns>
    NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent);
}
