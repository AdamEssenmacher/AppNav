using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using Microsoft.Extensions.Logging;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav;

internal sealed partial class RouterNavigator
{
    private readonly TaskCompletionSource _detached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly PresenterSubscription _subscription = new();
    private int _detaching;

    // A custom event accessor can save the delegate even if adding or removing it fails.
    // Keep that delegate inert and free of router references outside a successful subscription.
    private sealed class PresenterSubscription
    {
        public volatile RouterNavigator? Router;

        public void Handle(object? sender, NavigationReconciliationRequestedEventArgs arguments) =>
            Router?.OnReconciliationRequested(arguments);
    }

    internal void AttachPresenter()
    {
        try
        {
            presenter.ReconciliationRequested += _subscription.Handle;
        }
        catch
        {
            try
            {
                presenter.ReconciliationRequested -= _subscription.Handle;
            }
            catch (Exception)
            {
                // The handler remains inert. Preserve the original registration failure.
            }
            throw;
        }
        _subscription.Router = this;
    }

    public async ValueTask DisposeAsync()
    {
        // Close first so a delegate captured before removal cannot submit another report.
        var drain = _queue.CloseAsync();
        if (Interlocked.Exchange(ref _detaching, 1) == 0)
        {
            _subscription.Router = null;
            try
            {
                presenter.ReconciliationRequested -= _subscription.Handle;
                _detached.SetResult();
            }
            catch (Exception exception)
            {
                _detached.SetException(exception);
            }
        }

        // Even a failing remove accessor must not let the host tear down a surface still in use.
        await drain.ConfigureAwait(false);
        var shutdown = _leases.ShutdownAsync();
        var detached = _detached.Task;
        try
        {
            await Task.WhenAll(detached, shutdown).ConfigureAwait(false);
        }
        catch when (detached.IsFaulted && shutdown.IsFaulted)
        {
            throw new AggregateException(detached.Exception.InnerException!, shutdown.Exception.InnerException!);
        }
    }

    private void OnReconciliationRequested(NavigationReconciliationRequestedEventArgs arguments)
    {
        // Reserve synchronously, before the next subscriber runs. The queue awaits the entire invocation.
        _ = ObserveReportAsync(_queue.RunReportAsync(arguments, () => ReconcileAsync(arguments.Reconciliation)));
    }

    private static async Task ObserveReportAsync(Task<bool> turn)
    {
        try
        {
            await turn.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Reconciliation failures are diagnosed inside the turn. No fault may escape the event boundary.
        }
    }

    private async ValueTask ReconcileAsync(NavigationReconciliation report)
    {
        using var operation = diagnostics.BeginOperation(Guid.NewGuid().ToString("N"));
        Write(operation, OperationStarted, "Starting a presenter report.", LogLevel.Debug, report: report);
        Write(operation, ReconciliationStarted, "Checking the reported state.", LogLevel.Debug, report: report);
        var current = CurrentState;
        bool stale = !ReferenceEquals(current, report.BaseState);
        try
        {
            if (stale)
                throw new InvalidOperationException("The report is for an earlier state.");

            var plan = new NavigationPlan(report.TargetState, NavigationPlanKind.Reconcile, false, report.Reason);
            var prepared = commits.PrepareReconciliation(operation.OperationId, plan);
            await PresentAsync(operation, plan, prepared, CancellationToken.None, report).ConfigureAwait(false);
            Write(operation, ReconciliationCompleted, "Adopted the reported state.", LogLevel.Information,
                plan: plan, report: report);
            Write(operation, OperationCompleted, "Reconciliation committed.", LogLevel.Information, plan: plan);
        }
        catch (Exception exception)
        {
            Write(operation, ReconciliationFailed, stale ? "The presenter report was stale." : "Reconciliation failed.",
                LogLevel.Error, exception: exception, report: report);
            Write(operation, OperationFailed, "The presenter report failed.", LogLevel.Error, exception: exception);
        }
    }
}
