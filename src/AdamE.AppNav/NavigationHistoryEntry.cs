using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;

namespace AdamE.AppNav;

/// <summary>
/// A summary of one committed operation in the router's bounded history.
/// </summary>
/// <remarks>
/// An entry keeps only the operation id, kind, source and two fallback flags. Reading history does not
/// keep past routes, plans or states alive. Its <see cref="object.ToString"/> prints only the type name.
/// </remarks>
public sealed class NavigationHistoryEntry
{
    internal NavigationHistoryEntry(NavigationResult result, NavigationRequestSource source)
    {
        OperationId = result.OperationId;
        Kind = result.Plan.Kind;
        Source = source;
        UsedFallback = result.UsedFallback;
        ContextualFallback = result.Plan.ContextualFallback;
    }

    /// <summary>
    /// Gets the id of the committed operation, shared with its diagnostics.
    /// </summary>
    public string OperationId { get; }

    /// <summary>
    /// Gets the kind of plan the presenter carried out.
    /// </summary>
    public NavigationPlanKind Kind { get; }

    /// <summary>
    /// Gets where the request came from, or <see cref="NavigationRequestSource.HostReconciliation"/>
    /// for a change the presenter reported.
    /// </summary>
    public NavigationRequestSource Source { get; }

    /// <summary>
    /// Gets whether the final request used the fallback route, as reported by <see cref="NavigationResult.UsedFallback"/>.
    /// </summary>
    public bool UsedFallback { get; }

    /// <summary>
    /// Gets whether the planner fell back to the route's declared shape, as reported by
    /// <see cref="NavigationPlan.ContextualFallback"/>.
    /// </summary>
    public bool ContextualFallback { get; }
}
