namespace AdamE.AppNav.Planning;

/// <summary>
/// Says which kind of operation a <see cref="NavigationPlan"/> was made for.
/// </summary>
/// <remarks>
/// <para>
/// Every operation that changes or reapplies the navigation state is carried out from a plan, so that the code that
/// shows a state is told in one way what it is to show and why. A planner makes the plan of a navigation and a back
/// navigator that of a Back. No planner runs for a reconciliation or a refresh: the router makes their plans itself,
/// from a state it already has.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a kind by its number, and
/// code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new kind takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum NavigationPlanKind
{
    /// <summary>
    /// The plan carries out a navigation request. A planner makes it. It is the default value.
    /// </summary>
    Navigate = 0,

    /// <summary>
    /// The plan carries out one Back from the current state. A back navigator makes it.
    /// </summary>
    Back = 1,

    /// <summary>
    /// The plan takes in a change the user made directly on the navigation surface. The router makes it, and its
    /// target state is the state the presenter reported, which the host already shows unless the user has changed
    /// the surface again since.
    /// </summary>
    Reconcile = 2,

    /// <summary>
    /// The plan reapplies the current state, as after the host has recreated what it shows. The router makes it,
    /// and its target state is the current state, unchanged.
    /// </summary>
    Refresh = 3,
}
