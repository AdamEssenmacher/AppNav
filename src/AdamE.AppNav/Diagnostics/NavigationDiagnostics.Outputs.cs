using System.Collections;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Diagnostics;

public sealed partial class NavigationDiagnostics
{
    private ILogger? EnabledLogger(LogLevel severity)
    {
        try
        {
            return Logger?.IsEnabled(severity) == true ? Logger : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteOutputs(NavigationDiagnosticEvent diagnosticEvent, ILogger? logger, Activity? activity)
    {
        string kind = diagnosticEvent.Kind.ToString();
        var fields = new List<KeyValuePair<string, object?>>(6 + diagnosticEvent.Data.Count)
        {
            new("OperationId", diagnosticEvent.OperationId),
            new("Kind", kind),
            new("Phase", diagnosticEvent.Phase.ToString()),
            new("Severity", diagnosticEvent.Severity.ToString()),
            new("Message", diagnosticEvent.Message),
            new("Timestamp", diagnosticEvent.Timestamp),
        };
        foreach (var entry in diagnosticEvent.Data)
            fields.Add(new("data." + entry.Key, entry.Value));

        if (logger is not null)
        {
            try
            {
                logger.Log(diagnosticEvent.Severity, new EventId((int)diagnosticEvent.Kind, kind),
                    new LogState(fields, diagnosticEvent.Message), null, static (state, _) => state.ToString());
            }
            catch (Exception)
            {
                // A logger cannot prevent tracing or observer delivery.
            }
        }

        if (activity is { IsAllDataRequested: true, IsStopped: false })
        {
            try
            {
                var tags = new ActivityTagsCollection();
                foreach (var field in fields)
                    tags.Add(field);

                activity.AddEvent(new ActivityEvent(kind, diagnosticEvent.Timestamp, tags));
            }
            catch (Exception)
            {
                // Tracing cannot prevent observer delivery.
            }
        }
    }

    // ReadOnlyCollection would expose the fields shared with tracing through ICollection.SyncRoot.
    private sealed class LogState(List<KeyValuePair<string, object?>> fields, string message)
        : IReadOnlyList<KeyValuePair<string, object?>>
    {
        public int Count => fields.Count;

        public KeyValuePair<string, object?> this[int index] => fields[index];

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => fields.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => message;
    }
}
