using System.Collections.Immutable;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// Redacts diagnostic events and delivers them synchronously to subscribers.
/// </summary>
/// <remarks>
/// <para>
/// Each write takes a snapshot of the subscriptions in registration order before redaction. With no subscribers
/// it skips redaction. Otherwise every subscriber in the snapshot receives the same redacted event. Neither the
/// redactor nor an observer runs under the subscription lock. Writes on different threads can overlap, so both
/// must be safe to call concurrently. A nested write to this instance on the same thread is ignored.
/// </para>
/// <para>
/// If an observer throws, delivery continues. After everyone has had the event, each subscription that returned
/// normally receives one <see cref="NavigationDiagnosticEventKind.DiagnosticObserverFailed"/> event for each
/// subscription that threw. Before redaction, each report carries the same operation id and the
/// <see cref="NavigationDiagnosticDataKeys.OriginalKind"/> of the event, without exception details.
/// Reports go through the same redaction. Exceptions while delivering a failure report are ignored.
/// </para>
/// </remarks>
public sealed class NavigationDiagnostics
{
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

    internal void Write(NavigationDiagnosticEvent diagnosticEvent)
    {
        ArgumentNullException.ThrowIfNull(diagnosticEvent);

        ImmutableArray<Registration> snapshot;
        lock (_gate)
            snapshot = _registrations;

        if (snapshot.IsEmpty || !(s_writing ??= []).Add(this))
            return;

        try
        {
            Deliver(Redact(diagnosticEvent), snapshot);
        }
        finally
        {
            s_writing.Remove(this);
        }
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

    private void Deliver(NavigationDiagnosticEvent diagnosticEvent, ImmutableArray<Registration> snapshot)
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

        if (recipients is null || recipients.Count == 0 ||
            diagnosticEvent.Kind == NavigationDiagnosticEventKind.DiagnosticObserverFailed)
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

            NavigationDiagnosticEvent redacted = Redact(report);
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
