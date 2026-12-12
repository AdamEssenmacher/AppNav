using AdamE.AppNav.Planning;

namespace AdamE.AppNav.Back;

/// <summary>The input to a Back navigator together with the plan it proposes.</summary>
public sealed class BackPolicyContext
{
    /// <summary>Makes a context for evaluating a candidate Back.</summary>
    /// <param name="planningContext">The context given to the navigator.</param>
    /// <param name="plan">The candidate Back plan.</param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan is for another kind of operation.</exception>
    public BackPolicyContext(BackPlanningContext planningContext, NavigationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(planningContext);
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Kind != NavigationPlanKind.Back)
        {
            throw new ArgumentException("A Back policy requires a Back plan.", nameof(plan));
        }

        PlanningContext = planningContext;
        Plan = plan;
    }

    /// <summary>Gets the context given to the navigator, including the current state.</summary>
    public BackPlanningContext PlanningContext { get; }

    /// <summary>Gets the proposed plan, including the complete target state.</summary>
    public NavigationPlan Plan { get; }
}
