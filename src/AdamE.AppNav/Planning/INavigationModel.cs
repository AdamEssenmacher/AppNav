using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// Declares how a set of routes is shown: the shape each of them has when it is shown on its own, and how one of
/// them is added to where the app is.
/// </summary>
/// <remarks>
/// <para>
/// A model is the part of planning that knows shapes. A planner that works from models reads the request, decides
/// what is asked for, and asks a model for the state: the planner knows dispositions, sources and fallbacks, and a
/// model knows none of them. An app declares its models, or writes one as a class that implements this interface for
/// a shape no declared model has.
/// </para>
/// <para>
/// <b>A model decides; it changes nothing.</b> It reads what it is given and returns a state. Whether that state is
/// ever shown is not its concern: the planner can choose another, and the navigation can fail or be cancelled. So a
/// model must not keep a record of what it returned as if it had happened, and must not change the app's state as a
/// side effect. Its methods return without waiting for anything: they are given no token, and are not asynchronous.
/// </para>
/// <para>
/// <b>Which routes are a model's.</b> <see cref="Maps"/> says whether the model shows a route. Its answer depends on
/// the route alone: equal routes get the same answer, every time. A planner asks a model for a state only for a route
/// the model maps, and a model that is asked for another throws.
/// </para>
/// <para>
/// <b>The canonical state.</b> <see cref="CreateCanonicalState"/> returns the state in which the route is shown in the
/// shape the model declares for it, whatever the window showed: a link opens its destination in the same shape whatever
/// the user was looking at. It never returns <see langword="null"/>. The window id it is given is the one the request
/// names, or <see langword="null"/> when the request names none, which is how the active window is written. The route
/// is shown in the window named where the current state has it, whether or not it is the active one, and in the active
/// window where none is named. The id can also name no window of the current state, and the current state can have no
/// window at all, as <see cref="NavigationState.Empty"/> has none, so that there is no active window either: what the
/// model does in these two cases is the model's to decide. The state it returns is the whole state. The window it shows
/// the route in is the active window of that state, and the other windows are kept as they are.
/// </para>
/// <para>
/// <b>The contextual state.</b> <see cref="TryCreateContextualState"/> returns the current state with the route added
/// to where the app is, for <see cref="ContextualChange.Push"/>, or put in place of what is on top, for
/// <see cref="ContextualChange.ReplaceTop"/>. Where the app is, is in the active window of the current state, which is
/// the active window of the state returned as well. A model that cannot make the change from the current state returns
/// <see langword="null"/>, and does not throw: the current state can be one that another model made, or one with no
/// window. The planner that asked can then ask for the canonical state instead, as the standard planner,
/// <see cref="NavigationModelPlanner"/>, does. Declining is for a change that cannot be made where the app is: a
/// model that finds a mistake in what it was set up with, as in the ids it gives its entries, throws, as it does for
/// a canonical state. What a contextual change does to the entries
/// that are there, such as going back to an entry that already shows the route in place of adding another, is the
/// model's to decide.
/// </para>
/// <para>
/// <b>Route entries.</b> The entry a model makes for the route, or goes back to, carries the metadata the model is
/// given: an entry that was there and that the model goes back to is put in again with the metadata given, under the id
/// it had. An entry a model makes or keeps for another route, as for a screen the declared shape shows under the route,
/// does not carry it, since that metadata was meant for the route that was asked for; what metadata such an entry has
/// is the model's to decide. A model chooses the id of each route entry it adds. The id must be one that no other entry
/// of the state it returns has, the entries of the windows it does not touch included, since the id of an entry is used
/// once in the whole state: a state that repeats one cannot be made, and the exception fails the navigation. An entry's
/// id says which occurrence of its route it is. An entry that a model carries over from the current state keeps its id.
/// A model gives an entry it makes an id that the current state has only when it means that occurrence, as when a
/// canonical state shows a screen that the model showed in that window before, and never the id of an entry for another
/// route.
/// </para>
/// <para>
/// <b>Failing.</b> A model that cannot make the canonical state for a route it maps throws; it does not return a state
/// that does not show the route. An exception a model throws fails the navigation, and the state the app is in does not
/// change.
/// </para>
/// <para>
/// <b>Threads.</b> The calls can come from any thread, and a model that several routers share can be called by them
/// at once. A model that holds nothing that changes, as one that is made once from what the app declares does, is
/// safe to share.
/// </para>
/// </remarks>
public interface INavigationModel
{
    /// <summary>
    /// Returns whether this model shows a route.
    /// </summary>
    /// <param name="route">The route. It is never <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the model can be asked for a state for the route; otherwise
    /// <see langword="false"/>.
    /// </returns>
    bool Maps(AppRoute route);

    /// <summary>
    /// Returns the state in which a route is shown in the shape this model declares for it, whatever the app shows
    /// now.
    /// </summary>
    /// <param name="currentState">The state the app is in. It is never <see langword="null"/>.</param>
    /// <param name="route">The route to show, which this model maps. It is never <see langword="null"/>.</param>
    /// <param name="metadata">
    /// The route metadata that travels with the route, which goes on the entry made for it. It is never
    /// <see langword="null"/>.
    /// </param>
    /// <param name="windowId">
    /// The id of the window the request names, or <see langword="null"/> when it names none, which is how the active
    /// window is written.
    /// </param>
    /// <returns>
    /// The whole state the app is to be in, which is not <see langword="null"/>, and whose active window is the one
    /// the route is shown in.
    /// </returns>
    NavigationState CreateCanonicalState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        string? windowId);

    /// <summary>
    /// Returns the current state with a route added to where the app is, or put in place of what is on top, or
    /// <see langword="null"/> when that cannot be done from the current state.
    /// </summary>
    /// <param name="currentState">The state the app is in. It is never <see langword="null"/>.</param>
    /// <param name="route">The route to show, which this model maps. It is never <see langword="null"/>.</param>
    /// <param name="metadata">
    /// The route metadata that travels with the route, which goes on the entry made for it. It is never
    /// <see langword="null"/>.
    /// </param>
    /// <param name="change">The change that is asked for. It is a value of <see cref="ContextualChange"/>.</param>
    /// <returns>
    /// The whole state the app is to be in, or <see langword="null"/> when the model cannot make the change from
    /// the current state.
    /// </returns>
    NavigationState? TryCreateContextualState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        ContextualChange change);
}
