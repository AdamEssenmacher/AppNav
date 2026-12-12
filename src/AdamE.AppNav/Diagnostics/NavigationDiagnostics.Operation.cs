using System.Diagnostics;

namespace AdamE.AppNav.Diagnostics;

public sealed partial class NavigationDiagnostics
{
    internal Operation BeginOperation(string operationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        return new Operation(this, operationId);
    }

    // Only an explicit scope can attach events to a trace. An ambient activity may belong to another operation
    // or to the host, even when its tags happen to match.
    internal sealed class Operation : IDisposable
    {
        private readonly NavigationDiagnostics _owner;
        private readonly string _operationId;
        private readonly Activity? _previous;
        private Activity? _activity;

        internal Operation(NavigationDiagnostics owner, string operationId)
        {
            _owner = owner;
            _operationId = operationId;
            // Starting a trace here could invoke the same listener recursively. Keep this operation untraced
            // for its lifetime. Later writes can still reach the logger and observers after the callback returns.
            if (!owner.TryEnter())
                return;

            _previous = Activity.Current;
            try
            {
                // Source discovery and sampling can each change Current even when no activity is created.
                ActivitySource? source = Source.Instance;
                RestoreCurrent(_previous);
                _activity = source?.CreateActivity("AppNav.Navigation", ActivityKind.Internal);
                RestoreCurrent(_previous);
                if (_activity is null)
                    return;

                if (_activity.IsAllDataRequested)
                    _activity.SetTag("OperationId", operationId);

                // Keep a reference before Start, which can set Current and then throw in a listener.
                _activity.Start();
                // ActivityStarted can leave a child current or stop the navigation activity itself.
                RestoreCurrent(_activity.IsStopped ? _previous : _activity);
            }
            catch (Exception)
            {
                Stop(_activity, _previous);
                _activity = null;
            }
            finally
            {
                owner.Exit();
            }
        }

        internal string OperationId => _operationId;

        internal bool MayHaveOutputs
        {
            get
            {
                // Only publication calls Logger.IsEnabled, once and under the guard against recursive writes.
                if (_owner.Logger is not null || _activity is { IsAllDataRequested: true, IsStopped: false })
                    return true;

                lock (_owner._gate)
                    return !_owner._registrations.IsEmpty;
            }
        }

        internal void Write(NavigationDiagnosticEvent diagnosticEvent)
        {
            ArgumentNullException.ThrowIfNull(diagnosticEvent);
            _owner.Write(diagnosticEvent, diagnosticEvent.OperationId == _operationId ? _activity : null);
        }

        public void Dispose()
        {
            Activity? activity = Interlocked.Exchange(ref _activity, null);
            if (activity is null)
                return;

            // Disposal from a callback must still stop the activity without releasing the enclosing guard.
            bool entered = _owner.TryEnter();
            try
            {
                Stop(activity, Activity.Current == activity ? _previous : Activity.Current);
            }
            finally
            {
                if (entered)
                    _owner.Exit();
            }
        }

        private static void Stop(Activity? activity, Activity? restore)
        {
            try
            {
                activity?.Dispose();
            }
            catch (Exception)
            {
                // A stop listener can throw before the runtime restores Current.
            }

            RestoreCurrent(restore);
        }

        private static void RestoreCurrent(Activity? restore)
        {
            // If an outer scope ended first, its activity can no longer be made current.
            while (restore is { IsStopped: true })
                restore = restore.Parent;

            try
            {
                if (Activity.Current != restore)
                    Activity.Current = restore;
            }
            catch (Exception)
            {
                // A CurrentChanged handler can itself throw after the assignment.
            }
        }
    }

    private static class Source
    {
        internal static readonly ActivitySource? Instance;

        static Source()
        {
            try
            {
                Instance = new ActivitySource(ActivitySourceName);
            }
            catch (Exception)
            {
                // .NET 11 retains the source in its registry before calling ShouldListenTo. Retrying after
                // a listener throws could retain another unreachable source on every operation.
            }
        }
    }
}
