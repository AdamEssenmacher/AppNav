using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// Redacts diagnostic events and delivers them synchronously to logs, traces and subscribers.
/// </summary>
/// <remarks>
/// <para>
/// Each write takes a snapshot of the subscriptions in registration order before checking the logger or redacting
/// the event. Redaction runs once for all outputs and is skipped when none needs the event. Each output runs
/// outside the subscription lock. Writes on different threads can overlap, so callbacks must be safe to call
/// concurrently. A nested write to this instance on the same thread is ignored. If a redactor, logger,
/// observer or activity listener synchronously starts another operation on this instance, that operation
/// has no activity for its entire lifetime. After the enclosing callback and delivery finish, later events
/// from that operation can still reach the logger and observers.
/// </para>
/// <para>
/// If an observer throws, delivery continues. After everyone has had the event, each subscription that returned
/// normally receives one <see cref="NavigationDiagnosticEventKind.DiagnosticObserverFailed"/> event for each
/// subscription that threw. Before redaction, each report carries the same operation id and the
/// <see cref="NavigationDiagnosticDataKeys.OriginalKind"/> of the event, without exception details.
/// Reports go through the same redaction, logging and tracing even when every observer threw. Exceptions while
/// delivering a failure report are ignored. Exceptions from logging or tracing do not generate reports.
/// </para>
/// </remarks>
public sealed partial class NavigationDiagnostics
{
    /// <summary>
    /// The name of the shared <see cref="ActivitySource"/> for navigation operations.
    /// </summary>
    /// <remarks>
    /// Each sampled operation starts an internal activity named <c>AppNav.Navigation</c>. When the listener
    /// requests all data, the activity carries the <c>OperationId</c> tag. Each event for that operation has
    /// its kind as its name and the same fields as the <see cref="Logger"/> state as tags. If a listener throws
    /// while the shared source is being constructed, tracing remains unavailable for this load of the library.
    /// </remarks>
    public const string ActivitySourceName = "AdamE.AppNav";

    // Keep all active instances on this thread so that a write through another instance cannot loop back.
    [ThreadStatic]
    private static HashSet<NavigationDiagnostics>? s_writing;

    private readonly Lock _gate = new();
    private readonly INavigationDiagnosticRedactor? _redactor;
    private ImmutableArray<Registration> _registrations = [];

    /// <summary>
    /// Initializes diagnostics with no subscribers.
    /// </summary>
    /// <param name="dataMode">How much data may be delivered. Full data can include user input.</param>
    /// <param name="redactor">
    /// An optional redactor that can change only event data. In <see cref="NavigationDiagnosticDataMode.Safe"/>
    /// mode, <see cref="NavigationDiagnosticRedactors.Safe"/> filters the data both before and after this
    /// redactor. In <see cref="NavigationDiagnosticDataMode.Full"/> mode it receives the original event.
    /// If it throws, returns <see langword="null"/> or changes anything outside the data, including the timestamp
    /// offset, subscribers receive the original event with all data removed.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dataMode"/> is not a value of <see cref="NavigationDiagnosticDataMode"/>.
    /// </exception>
    public NavigationDiagnostics(
        NavigationDiagnosticDataMode dataMode = NavigationDiagnosticDataMode.Safe,
        INavigationDiagnosticRedactor? redactor = null)
    {
        if (!Enum.IsDefined(dataMode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(dataMode), dataMode, "The value is not one of the values of NavigationDiagnosticDataMode.");
        }

        DataMode = dataMode;
        _redactor = redactor;
    }

    /// <summary>
    /// Gets the data mode used for every event delivered by this instance.
    /// </summary>
    public NavigationDiagnosticDataMode DataMode { get; }

    /// <summary>
    /// Gets or initializes the optional logger for redacted events. The default is <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// An enabled event uses its severity as the log level and its kind's number and name as the event id.
    /// The formatter returns the fixed message. No exception is passed. The structured state contains
    /// <c>OperationId</c>, <c>Kind</c>, <c>Phase</c>, <c>Severity</c> and <c>Message</c> as strings,
    /// <c>Timestamp</c> as a <see cref="DateTimeOffset"/> and each remaining data value under its name
    /// prefixed with <c>data.</c>. In full mode a provider can receive and format objects containing user input.
    /// </remarks>
    public ILogger? Logger { get; init; }

    /// <summary>
    /// Registers an observer to receive events on the writing thread.
    /// </summary>
    /// <param name="observer">
    /// A single synchronous callback that returns promptly. Do not pass an <c>async void</c> method or an
    /// asynchronous lambda. <see cref="NavigationDiagnostics"/> cannot catch exceptions from either.
    /// </param>
    /// <returns>
    /// A subscription that can be disposed repeatedly from any thread. Disposal removes only this registration,
    /// even when the same callback was registered several times. It neither waits for nor changes delivery to a
    /// snapshot already taken, including any failure reports.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="observer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="observer"/> has more than one callback.</exception>
    public IDisposable Subscribe(Action<NavigationDiagnosticEvent> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!observer.HasSingleTarget)
            throw new ArgumentException("Register each callback separately.", nameof(observer));

        var registration = new Registration(this, observer);
        lock (_gate)
            _registrations = _registrations.Add(registration);

        return new Subscription(registration);
    }

    internal void Write(NavigationDiagnosticEvent diagnosticEvent) => Write(diagnosticEvent, null);

    private bool TryEnter() => (s_writing ??= []).Add(this);

    private void Exit() => s_writing!.Remove(this);

    private void Write(NavigationDiagnosticEvent diagnosticEvent, Activity? activity)
    {
        ArgumentNullException.ThrowIfNull(diagnosticEvent);
        if (!TryEnter())
            return;

        try
        {
            ImmutableArray<Registration> snapshot;
            lock (_gate)
                snapshot = _registrations;

            NavigationDiagnosticEvent? redacted = Publish(diagnosticEvent, activity, !snapshot.IsEmpty);
            if (redacted is not null && !snapshot.IsEmpty)
                Deliver(redacted, snapshot, activity);
        }
        finally
        {
            Exit();
        }
    }

    private NavigationDiagnosticEvent? Publish(NavigationDiagnosticEvent diagnosticEvent, Activity? activity,
        bool hasObservers)
    {
        ILogger? logger = EnabledLogger(diagnosticEvent.Severity);
        if (activity is not { IsAllDataRequested: true, IsStopped: false })
            activity = null;

        if (logger is null && activity is null && !hasObservers)
            return null;

        NavigationDiagnosticEvent redacted = Redact(diagnosticEvent);
        if (logger is not null || activity is not null)
            WriteOutputs(redacted, logger, activity);

        return redacted;
    }

    private NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent original)
    {
        bool safe = DataMode == NavigationDiagnosticDataMode.Safe;
        NavigationDiagnosticEvent input = safe ? NavigationDiagnosticRedactors.Safe.Redact(original) : original;
        if (_redactor is null)
            return input;

        NavigationDiagnosticEvent? result;
        try
        {
            result = _redactor.Redact(input);
        }
        catch (Exception)
        {
            result = null;
        }

        if (result is null || result.Kind != original.Kind || result.OperationId != original.OperationId ||
            result.Message != original.Message || !result.Timestamp.EqualsExact(original.Timestamp) ||
            result.Severity != original.Severity)
        {
            return new NavigationDiagnosticEvent(
                original.Kind, original.OperationId, original.Message, original.Timestamp, original.Severity);
        }

        return safe ? NavigationDiagnosticRedactors.Safe.Redact(result) : result;
    }

    private void Deliver(NavigationDiagnosticEvent diagnosticEvent, ImmutableArray<Registration> snapshot,
        Activity? activity)
    {
        // Until the first failure every earlier registration succeeded. Only then do we need a separate list.
        List<Registration>? recipients = null;
        for (int i = 0; i < snapshot.Length; i++)
        {
            if (snapshot[i].TryNotify(diagnosticEvent))
                recipients?.Add(snapshot[i]);
            else
                recipients ??= [.. snapshot.AsSpan(0, i)];
        }

        if (recipients is null || diagnosticEvent.Kind == NavigationDiagnosticEventKind.DiagnosticObserverFailed)
            return;

        int failureCount = snapshot.Length - recipients.Count;
        for (int i = 0; i < failureCount; i++)
        {
            var report = new NavigationDiagnosticEvent(
                NavigationDiagnosticEventKind.DiagnosticObserverFailed,
                diagnosticEvent.OperationId,
                "A diagnostic observer threw an exception.",
                TimeProvider.System.GetUtcNow(),
                LogLevel.Error,
                new Dictionary<string, object?> { [NavigationDiagnosticDataKeys.OriginalKind] = diagnosticEvent.Kind });

            NavigationDiagnosticEvent? redacted = Publish(report, activity, recipients.Count != 0);
            if (redacted is null)
                continue;

            foreach (Registration registration in recipients)
                registration.TryNotify(redacted);
        }
    }

    private sealed class Registration(NavigationDiagnostics owner, Action<NavigationDiagnosticEvent> observer)
    {
        internal NavigationDiagnostics Owner { get; } = owner;

        internal bool TryNotify(NavigationDiagnosticEvent diagnosticEvent)
        {
            try
            {
                observer(diagnosticEvent);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    // A disposed token releases both the observer and its owner even if the caller keeps the token.
    private sealed class Subscription(Registration registration) : IDisposable
    {
        private readonly Lock _gate = registration.Owner._gate;
        private Registration? _registration = registration;

        public void Dispose()
        {
            lock (_gate)
            {
                if (_registration is null)
                    return;

                NavigationDiagnostics owner = _registration.Owner;
                owner._registrations = owner._registrations.Remove(_registration);
                _registration = null;
            }
        }
    }
}
