using AdamE.AppNav.Back;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using Microsoft.Extensions.Logging;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav;

internal sealed partial class RouterNavigator
{
    public Task<BackNavigationResult> BackAsync(
        string? windowId = null,
        NavigationRequestSource source = NavigationRequestSource.InAppCommand,
        string? expectedModalEntryId = null,
        CancellationToken cancellationToken = default)
    {
        if (windowId is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        if (source is not (NavigationRequestSource.InAppCommand or NavigationRequestSource.HostBack))
            throw new ArgumentOutOfRangeException(nameof(source), source, "Back must come from the app or the host.");
        if (expectedModalEntryId is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(expectedModalEntryId);

        return _queue.RunAsync(token => BackCoreAsync(windowId, source, expectedModalEntryId, token), cancellationToken);
    }

    private async ValueTask<BackNavigationResult> BackCoreAsync(
        string? windowId, NavigationRequestSource source, string? expectedModalEntryId, CancellationToken cancellationToken)
    {
        using var operation = diagnostics.BeginOperation(Guid.NewGuid().ToString("N"));
        var context = new BackPlanningContext(CurrentState, source, operation.OperationId, windowId);
        Write(operation, OperationStarted, "Starting Back.", LogLevel.Debug, backSource: source);
        Write(operation, BackStarted, "Checking Back.", LogLevel.Debug, backSource: source);
        try
        {
            var result = await RunBackAsync(operation, context, expectedModalEntryId, cancellationToken)
                .ConfigureAwait(false);
            Write(operation, OperationCompleted, "Back finished.", LogLevel.Information,
                plan: result.NavigationResult?.Plan, backSource: source);
            return result;
        }
        catch (Exception exception)
        {
            Write(operation, BackFailed, "Back failed.", LogLevel.Error, exception: exception, backSource: source);
            Write(operation, OperationFailed, "Back failed.", LogLevel.Error, exception: exception, backSource: source);
            throw;
        }
    }

    private async ValueTask<BackNavigationResult> RunBackAsync(
        NavigationDiagnostics.Operation operation,
        BackPlanningContext context,
        string? expectedModalEntryId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (expectedModalEntryId is not null)
        {
            var current = context.CurrentState;
            var window = context.WindowId is { } id ? current.FindWindow(id) : current.ActiveWindow;
            if (window?.TopModal?.RouteEntry.Id != expectedModalEntryId)
            {
                Write(operation, BackCanceled, "The requesting modal is stale.", LogLevel.Information);
                return new(context.OperationId, BackNavigationStatus.Canceled);
            }
        }

        var plan = await backNavigator.CreatePlanAsync(context, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan is null)
        {
            Write(operation, BackUnhandled, "No Back plan is available.", LogLevel.Information);
            return new(context.OperationId, BackNavigationStatus.Unhandled);
        }

        if (plan.Kind != NavigationPlanKind.Back)
            throw new InvalidOperationException("The Back navigator returned a plan of another kind.");

        if (backPolicies.Length > 0)
        {
            var candidate = new BackPolicyContext(context, plan);
            foreach (var policy in backPolicies)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool allowed = await CheckBackAsync(operation, policy, candidate, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!allowed)
                {
                    Write(operation, BackCanceled, "A policy canceled Back.", LogLevel.Information, plan: plan);
                    return new(context.OperationId, BackNavigationStatus.Canceled);
                }
            }
        }

        var prepared = commits.PrepareBack(context, plan);
        var result = new BackNavigationResult(context.OperationId, BackNavigationStatus.Completed, prepared.Result);
        var presentation = new NavigationPresentationContext(context.CurrentState, context.OperationId);
        await PresentAsync(operation, plan, presentation, prepared, cancellationToken).ConfigureAwait(false);
        Write(operation, BackCompleted, "Back committed.", LogLevel.Information, plan: plan);
        return result;
    }

    private static async ValueTask<bool> CheckBackAsync(
        NavigationDiagnostics.Operation operation,
        IBackPolicy policy,
        BackPolicyContext candidate,
        CancellationToken cancellationToken)
    {
        Write(operation, BackPolicyStarted, "Checking a Back policy.", LogLevel.Debug, plan: candidate.Plan);
        try
        {
            bool allowed = await policy.CanGoBackAsync(candidate, cancellationToken).ConfigureAwait(false);
            Write(operation, BackPolicyCompleted, allowed ? "Back allowed." : "Back vetoed.",
                LogLevel.Information, plan: candidate.Plan);
            return allowed;
        }
        catch (Exception exception)
        {
            Write(operation, BackPolicyFailed, "A Back policy failed.", LogLevel.Error,
                plan: candidate.Plan, exception: exception);
            throw;
        }
    }
}
