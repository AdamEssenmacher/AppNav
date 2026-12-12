using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav;

/// <summary>
/// The outcome of a committed navigation or reconciliation.
/// </summary>
/// <remarks>
/// A result keeps the plan and any resolved route. Both can contain application data. Its
/// <see cref="object.ToString"/> prints only the type name. The router keeps a
/// <see cref="NavigationHistoryEntry"/> in history in place of the full result.
/// </remarks>
public sealed class NavigationResult
{
    internal NavigationResult(string operationId, NavigationPlan plan, ResolvedNavigationRequest? resolved)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        if (plan is null)
            throw new InvalidOperationException("The operation produced no plan.");

        NavigationPlanKind expected = resolved is null ? NavigationPlanKind.Reconcile : NavigationPlanKind.Navigate;
        if (plan.Kind != expected)
            throw new InvalidOperationException("The plan is for a different kind of operation.");

        OperationId = operationId;
        Plan = plan;
        ResolvedRoute = resolved?.Route;
        UsedFallback = resolved?.UsedFallback ?? false;
    }

    /// <summary>
    /// Gets the id shared by this operation's diagnostics, presentation context and history entry.
    /// </summary>
    public string OperationId { get; }

    /// <summary>
    /// Gets the exact route given to the planner after all redirects, or <see langword="null"/> for a
    /// reconciliation. A planner can open a different destination. See <see cref="CommittedState"/> for what opened.
    /// </summary>
    public AppRoute? ResolvedRoute { get; }

    /// <summary>
    /// Gets the plan the presenter carried out.
    /// </summary>
    public NavigationPlan Plan { get; }

    /// <summary>
    /// Gets the exact target state of <see cref="Plan"/> that the router committed.
    /// </summary>
    public NavigationState CommittedState => Plan.TargetState;

    /// <summary>
    /// Gets whether the presenter was asked to show the target. For a reconciliation the presenter confirmed
    /// and adopted a change the host already showed, so this is <see langword="false"/>.
    /// </summary>
    public bool Presented => Plan.Kind != NavigationPlanKind.Reconcile;

    /// <summary>
    /// Gets whether the final request resolved to the fallback route because its URI matched no route.
    /// This is independent of <see cref="NavigationPlan.ContextualFallback"/>.
    /// </summary>
    public bool UsedFallback { get; }
}
