using AdamE.AppNav.Back;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Microsoft.Extensions.Logging;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav;

internal sealed partial class RouterNavigator(
    IAppNavigationPlanner planner,
    INavigationPresenter presenter,
    NavigationRequestPipeline pipeline,
    IBackNavigator backNavigator,
    IBackPolicy[] backPolicies,
    RouterCommitStore commits,
    NavigationDiagnostics diagnostics) : IRouterNavigator
{
    private readonly RouterOperationQueue _queue = new();
    private readonly RouteEntryLeaseRegistry _leases = new();

    public NavigationState CurrentState => commits.Current.State;

    public IReadOnlyList<NavigationHistoryEntry> History => commits.Current.History;

    public Task<NavigationResult> NavigateAsync(
        RouterNavigationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Source is NavigationRequestSource.HostBack or NavigationRequestSource.HostReconciliation)
            throw new ArgumentException("A host operation cannot be submitted as a navigation.", nameof(request));

        return _queue.RunAsync(token => NavigateCoreAsync(request, token), cancellationToken);
    }

    private async ValueTask<NavigationResult> NavigateCoreAsync(
        RouterNavigationRequest request, CancellationToken cancellationToken)
    {
        using var operation = diagnostics.BeginOperation(Guid.NewGuid().ToString("N"));
        Write(operation, OperationStarted, "Starting navigation.", LogLevel.Debug, request: request);
        try
        {
            NavigationState current = CurrentState;
            var resolved = await pipeline.RunAsync(request, current, operation, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var context = new NavigationPlanningContext(
                resolved.Request, resolved.Route, resolved.Metadata, current, operation.OperationId);
            // Constructing the context can invoke application equality code.
            cancellationToken.ThrowIfCancellationRequested();
            var prepared = await PlanAsync(operation, context, resolved, cancellationToken).ConfigureAwait(false);
            NavigationPlan plan = prepared.Result.Plan;
            await PresentAsync(operation, plan, prepared, cancellationToken).ConfigureAwait(false);
            Write(operation, OperationCompleted, "Navigation committed.", LogLevel.Information, plan: plan);
            return prepared.Result;
        }
        catch (Exception exception)
        {
            Write(operation, OperationFailed, "Navigation failed.", LogLevel.Error, exception: exception);
            throw;
        }
    }

    private async ValueTask<RouterCommitStore.PreparedCommit> PlanAsync(
        NavigationDiagnostics.Operation operation,
        NavigationPlanningContext context,
        ResolvedNavigationRequest resolved,
        CancellationToken cancellationToken)
    {
        Write(operation, PlanningStarted, "Planning navigation.", LogLevel.Debug, route: context.Route);
        RouterCommitStore.PreparedCommit prepared;
        try
        {
            var plan = await planner.CreatePlanAsync(context, cancellationToken).ConfigureAwait(false);
            // Preparation also validates the planner's return value.
            prepared = commits.PrepareNavigation(operation.OperationId, plan, resolved);
        }
        catch (Exception exception)
        {
            Write(operation, PlanningFailed, "Planning failed.", LogLevel.Error, route: context.Route, exception: exception);
            throw;
        }

        Write(operation, PlanningCompleted, "The planner returned a plan.", LogLevel.Information,
            route: context.Route, plan: prepared.Result.Plan);
        return prepared;
    }

    private async ValueTask PresentAsync(
        NavigationDiagnostics.Operation operation,
        NavigationPlan plan,
        RouterCommitStore.PreparedCommit? prepared,
        CancellationToken cancellationToken,
        NavigationReconciliation? report = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var leases = _leases.Prepare(plan.TargetState);
        // Entry equality during preparation can run application code.
        if (cancellationToken.IsCancellationRequested)
        {
            leases.Abandon();
            cancellationToken.ThrowIfCancellationRequested();
        }

        try
        {
            var presentation = new NavigationPresentationContext(CurrentState, operation.OperationId, report, leases);
            Write(operation, PresentationStarted, "Applying the plan.", LogLevel.Debug, plan: plan);
            await presenter.ApplyAsync(plan, presentation, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            leases.Abandon();
            Write(operation, PresentationFailed, "Presentation failed.", LogLevel.Error,
                plan: plan, exception: exception);
            throw;
        }

        // A successful presentation wins even over late cancellation. Publish before notifying observers.
        lock (_leases.Gate)
        {
            prepared?.Publish();
            leases.Commit();
        }

        Write(operation, PresentationCompleted, "The presenter applied the plan.", LogLevel.Information, plan: plan);
    }

    private static void Write(
        NavigationDiagnostics.Operation operation,
        NavigationDiagnosticEventKind kind,
        string message,
        LogLevel severity,
        RouterNavigationRequest? request = null,
        AppRoute? route = null,
        NavigationPlan? plan = null,
        Exception? exception = null,
        NavigationReconciliation? report = null,
        NavigationRequestSource? backSource = null)
    {
        try
        {
            if (!operation.MayHaveOutputs)
                return;

            var data = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (request is not null)
            {
                data[Keys.RequestSource] = request.Source;
                data[Keys.RequestDisposition] = request.Disposition;
            }
            if (backSource is not null)
                data[Keys.RequestSource] = backSource;
            if (report is not null)
            {
                data[Keys.RequestSource] = NavigationRequestSource.HostReconciliation;
                data[Keys.ReconciliationSource] = report.Source;
                if (report.Reason is not null)
                    data[Keys.Reason] = report.Reason;
            }
            if (route is not null)
                data[Keys.RouteType] = route.GetType().FullName;
            if (plan is not null)
            {
                data[Keys.PlanKind] = plan.Kind;
                data[Keys.ContextualFallback] = plan.ContextualFallback;
            }
            if (exception is not null)
                data[Keys.ExceptionType] = exception.GetType().FullName;

            operation.Write(new NavigationDiagnosticEvent(
                kind, operation.OperationId, message, TimeProvider.System.GetUtcNow(), severity, data));
        }
        catch (Exception)
        {
            // Even constructing an event must leave the operation's outcome intact.
        }
    }
}
