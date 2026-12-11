using AdamE.AppNav.Routing;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Diagnostics;

/// <summary>
/// One thing that happened while an operation was carried out, as diagnostics report it.
/// </summary>
/// <remarks>
/// <para>
/// An event says what happened with its <see cref="Kind"/>, which operation it belongs to with its
/// <see cref="OperationId"/>, and how much it matters with its <see cref="Severity"/>. Its <see cref="Message"/> is
/// fixed words for a person to read, and everything that varies is in its <see cref="Data"/>, under names such as
/// those of <see cref="NavigationDiagnosticDataKeys"/>, so that what is written of an event can leave a value out
/// without changing its words.
/// </para>
/// <para>
/// An event only reports. The result or the exception of an operation is what counts, and nothing that is done with
/// an event changes it.
/// </para>
/// <para>
/// An event is a class, not a record, so there is no <see langword="with"/> expression to copy it. Its parts and
/// its data cannot be changed; only an object that is a value of its data can change, where that object can. An
/// event is safe to share across threads to the same extent. It is compared by reference. Its
/// <see cref="object.ToString"/> prints only the full name of its type. The messages of the exceptions its
/// constructors raise contain no operation id, no message and nothing of the data. For an undefined kind or
/// severity, the exception message gives the number that was passed. For <see cref="LogLevel.None"/>, it gives
/// the name <c>None</c>.
/// </para>
/// </remarks>
public sealed class NavigationDiagnosticEvent
{
    private static readonly ReadOnlyDictionaryView<object?> NoData = new(new Dictionary<string, object?>());

    /// <summary>
    /// Initializes an event with no data.
    /// </summary>
    /// <param name="kind">What the event reports.</param>
    /// <param name="operationId">The id of the operation the event belongs to.</param>
    /// <param name="message">A text in fixed words that says what happened.</param>
    /// <param name="timestamp">When it happened.</param>
    /// <param name="severity">How much the event matters.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a value of <see cref="NavigationDiagnosticEventKind"/>, or
    /// <paramref name="severity"/> is not a value of <see cref="LogLevel"/> or is <see cref="LogLevel.None"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operationId"/> or <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="operationId"/> or <paramref name="message"/> is empty or only white space. The arguments are
    /// checked in the order they are given.
    /// </exception>
    public NavigationDiagnosticEvent(
        NavigationDiagnosticEventKind kind,
        string operationId,
        string message,
        DateTimeOffset timestamp,
        LogLevel severity)
        : this(kind, operationId, message, timestamp, severity, null)
    {
    }

    /// <summary>
    /// Initializes an event with every part.
    /// </summary>
    /// <param name="kind">What the event reports.</param>
    /// <param name="operationId">
    /// The id of the operation the event belongs to: any text that is not empty and not only white space, kept
    /// exactly as given. It is written with the event whatever is left out of the data, so it is to be an id that
    /// says nothing, such as a generated <see cref="Guid"/>, and not one made from a value of a route, of
    /// metadata or of a link. Nothing checks it.
    /// </param>
    /// <param name="message">
    /// A text for a person to read that says what happened, in fixed words: it must not contain a value of a route,
    /// of metadata or of a link, which belong in <paramref name="data"/>. It is kept exactly as given.
    /// </param>
    /// <param name="timestamp">When it happened.</param>
    /// <param name="severity">
    /// How much the event matters: any value of <see cref="LogLevel"/> but <see cref="LogLevel.None"/>.
    /// </param>
    /// <param name="data">
    /// What varies, each value under a name, or <see langword="null"/> for none. The entries are copied, so a change
    /// to the dictionary afterwards does not change the event. A value can be <see langword="null"/>.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a value of <see cref="NavigationDiagnosticEventKind"/>, or
    /// <paramref name="severity"/> is not a value of <see cref="LogLevel"/> or is <see cref="LogLevel.None"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operationId"/> or <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="operationId"/> or <paramref name="message"/> is empty or only white space, or
    /// <paramref name="data"/> has a name that is empty or only white space. The arguments are checked in the order
    /// they are given.
    /// </exception>
    public NavigationDiagnosticEvent(
        NavigationDiagnosticEventKind kind,
        string operationId,
        string message,
        DateTimeOffset timestamp,
        LogLevel severity,
        IReadOnlyDictionary<string, object?>? data)
    {
        if (!NavigationDiagnosticPhases.TryGetPhase(kind, out NavigationDiagnosticPhase phase))
        {
            throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "The value is not one of the values of NavigationDiagnosticEventKind.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!Enum.IsDefined(severity) || severity is LogLevel.None)
        {
            throw new ArgumentOutOfRangeException(
                nameof(severity),
                severity,
                "The value is not a severity: it is not one of the values of LogLevel, or it is None.");
        }

        Kind = kind;
        Phase = phase;
        OperationId = operationId;
        Message = message;
        Timestamp = timestamp;
        Severity = severity;
        Data = Copy(data);
    }

    /// <summary>
    /// Gets what the event reports.
    /// </summary>
    public NavigationDiagnosticEventKind Kind { get; }

    /// <summary>
    /// Gets the part of the work of navigation the event belongs to, which follows from its <see cref="Kind"/>.
    /// </summary>
    public NavigationDiagnosticPhase Phase { get; }

    /// <summary>
    /// Gets the id of the operation the event belongs to, exactly as it was given. The code that writes events gives
    /// the events of one operation the same id, which is to be an id that says nothing, such as a generated
    /// <see cref="Guid"/>.
    /// </summary>
    public string OperationId { get; }

    /// <summary>
    /// Gets the text in fixed words that says what happened, exactly as it was given.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Gets when it happened.
    /// </summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>
    /// Gets how much the event matters.
    /// </summary>
    public LogLevel Severity { get; }

    /// <summary>
    /// Gets what varies, each value under its name. It is never <see langword="null"/>, and is empty for an event
    /// with no data. Names are looked up ordinally and case-sensitively, and the order in which the entries are
    /// enumerated is not defined.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Data { get; }

    private static ReadOnlyDictionaryView<object?> Copy(IReadOnlyDictionary<string, object?>? data)
    {
        if (data is null || data.Count == 0)
            return NoData;

        var copy = new Dictionary<string, object?>(data.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> entry in data)
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
            {
                throw new ArgumentException(
                    "The data has a name that is empty or only white space.", nameof(data));
            }

            // Two names that the dictionary given tells apart can be one name here, as where it compares in another
            // way: the entry that comes later is the one that is kept.
            copy[entry.Key] = entry.Value;
        }

        return new ReadOnlyDictionaryView<object?>(copy);
    }
}
