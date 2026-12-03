namespace AdamE.AppNav.Planning;

/// <summary>
/// Plans a navigation: given a request, the route it resolved to and the state the app is in, says which state the
/// app is to be in once the navigation has been carried out.
/// </summary>
/// <remarks>
/// <para>
/// An app supplies one planner. It can write one, as a class that implements this interface, or declare navigation
/// models that the standard planner, <see cref="NavigationModelPlanner"/>, turns into plans.
/// </para>
/// <para>
/// <b>A planner decides; it changes nothing.</b> It reads the context it is given and returns a plan, and whether
/// that plan is ever shown is not its concern: the navigation can still fail or be cancelled after it. So a planner
/// must not keep a record of what it planned as if it had happened, and must not change the app's state as a side
/// effect.
/// </para>
/// <para>
/// <b>The destination is the context's.</b> A planner reads where the navigation goes from the
/// <see cref="NavigationPlanningContext.Route"/> and <see cref="NavigationPlanningContext.Metadata"/> of the context,
/// not from the request, whose route is <see langword="null"/> when it was made for a URI, and puts that metadata on
/// the route entry it makes for the route. From the request it reads how the navigation was asked for.
/// </para>
/// <para>
/// <b>The plan.</b> A planner returns a plan that is not <see langword="null"/> and whose kind is
/// <see cref="NavigationPlanKind.Navigate"/>. Its target state is the whole state the app is to be in: usually the
/// current state of the context with one thing changed, keeping what the navigation does not touch, and for a
/// navigation that changes nothing, the current state itself. A plan that is <see langword="null"/> or of another
/// kind fails the navigation. A reason, when the plan has one, is fixed words, as
/// <see cref="NavigationPlan.Reason"/> describes.
/// </para>
/// <para>
/// <b>Route entries.</b> A planner chooses the id of each route entry it adds. The id must be one that no other
/// entry of the target state has, since the id of an entry is used once in the whole state: a state that repeats one
/// cannot be made, and the exception fails the navigation. So the same route shown a second time needs a new id. An
/// entry that a planner carries over from the current state keeps its id, which is what says that it is the same
/// occurrence of its route.
/// </para>
/// <para>
/// <b>The request's disposition and window.</b> A planner carries out the request's disposition as it understands
/// it, and marks the plan as a contextual fallback when it shows the destination in its declared shape because what
/// was asked for could not be done. A planner that is written by hand is given
/// <see cref="Requests.RouterNavigationDisposition.Auto"/> as it is, and decides what it means. It likewise decides
/// what to do for a request whose window id is not that of the active window, or names no window of the state: the
/// current state can have no window at all, as <see cref="State.NavigationState.Empty"/> has none.
/// </para>
/// <para>
/// <b>Failing.</b> A planner that cannot plan a route throws; it does not return a plan that leads nowhere. An
/// exception a planner throws fails the navigation, and the state the app is in does not change. It makes no
/// difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once.
/// An exception from the <see cref="object.Equals(object)"/> of a route or of a metadata value, which making the
/// context can call, fails the navigation as well, before the planner is called.
/// </para>
/// <para>
/// <b>Cancelling.</b> The token is cancelled when the navigation is. A planner that waits for anything passes it on.
/// A planner that stops because of the token throws <see cref="OperationCanceledException"/>, or returns a task
/// that is cancelled. That ends the navigation as any exception from a planner does: the navigation throws it, and
/// the state does not change. A planner need not look at the token: one that returns a plan although the token is
/// cancelled has done nothing wrong.
/// </para>
/// <para>
/// <b>Threads.</b> A router calls its planner for one operation at a time, and for as long as the planner runs the
/// state of the router is the current state of the context. The call can come from any thread. A planner that
/// several routers share can be called by them at once. A planner must not start another operation on the router
/// that called it and wait for it: operations run one at a time, so the two would wait for each other forever.
/// </para>
/// </remarks>
public interface IAppNavigationPlanner
{
    /// <summary>
    /// Makes the plan for a navigation, by the rules the remarks of this interface give.
    /// </summary>
    /// <param name="context">
    /// The request, the route it resolved to with its metadata, the state the app is in and the id of the operation.
    /// It is never <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the navigation.</param>
    /// <returns>
    /// The plan, which is not <see langword="null"/>, and whose kind is <see cref="NavigationPlanKind.Navigate"/>.
    /// </returns>
    ValueTask<NavigationPlan> CreatePlanAsync(
        NavigationPlanningContext context,
        CancellationToken cancellationToken = default);
}
