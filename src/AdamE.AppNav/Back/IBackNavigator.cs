using AdamE.AppNav.Planning;

namespace AdamE.AppNav.Back;

/// <summary>Plans one logical Back from the current state.</summary>
/// <remarks>
/// A navigator reads the state without changing it or consulting commit history. A plan is a candidate only.
/// A policy may cancel it and presentation may fail. Keep the ids of retained route entries and use only fixed
/// words in <see cref="NavigationPlan.Reason"/>.
/// <para>
/// Calls may come from any thread. A navigator shared across routers may receive concurrent calls. Never wait
/// for another operation on the calling router, which runs one operation at a time. Propagate failures and
/// cancellation as exceptions.
/// </para>
/// </remarks>
public interface IBackNavigator
{
    /// <summary>Chooses the complete state after one Back.</summary>
    /// <param name="context">The state and the details of this operation.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>
    /// A plan of kind <see cref="NavigationPlanKind.Back"/>, or <see langword="null"/> if Back is unhandled.
    /// </returns>
    ValueTask<NavigationPlan?> CreatePlanAsync(
        BackPlanningContext context,
        CancellationToken cancellationToken = default);
}
