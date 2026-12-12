using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using Microsoft.Extensions.Logging;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav;

internal sealed partial class RouterNavigator
{
    public Task RefreshAsync(CancellationToken cancellationToken = default) =>
        _queue.RunAsync(RefreshCoreAsync, cancellationToken);

    private async ValueTask<bool> RefreshCoreAsync(CancellationToken cancellationToken)
    {
        using var operation = diagnostics.BeginOperation(Guid.NewGuid().ToString("N"));
        var current = CurrentState;
        var plan = new NavigationPlan(current, NavigationPlanKind.Refresh, false, null);
        Write(operation, OperationStarted, "Starting refresh.", LogLevel.Debug, plan: plan);
        Write(operation, RefreshStarted, "Reapplying the current state.", LogLevel.Debug, plan: plan);
        try
        {
            var presentation = new NavigationPresentationContext(current, operation.OperationId);
            await PresentAsync(operation, plan, presentation, prepared: null, cancellationToken).ConfigureAwait(false);
            Write(operation, RefreshCompleted, "The surface shows the current state.", LogLevel.Information, plan: plan);
            Write(operation, OperationCompleted, "Refresh succeeded.", LogLevel.Information, plan: plan);
            return true;
        }
        catch (Exception exception)
        {
            Write(operation, RefreshFailed, "Could not reapply the current state.", LogLevel.Error,
                plan: plan, exception: exception);
            Write(operation, OperationFailed, "Refresh failed.", LogLevel.Error, plan: plan, exception: exception);
            throw;
        }
    }
}
