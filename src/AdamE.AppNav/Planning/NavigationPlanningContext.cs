using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// What a planner is given to plan one navigation: the request, the route it resolved to with the metadata that
/// travels with it, the state the app is in, and the id of the operation.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Route"/> and <see cref="Metadata"/> are the destination the request resolved to. For a request made
/// for a route, they equal the request's own route and metadata. For a request made for a URI, the route is the one
/// the URI matched, or the app's fallback route when it matched none, and the metadata is what the request carried
/// together with whatever the match read from the link, a value of the request kept over the link's for the same
/// key; the request's own <see cref="RouterNavigationRequest.Route"/> is then <see langword="null"/>, and its
/// metadata has only what it carried. A planner reads the destination from here, not from the request, and puts the
/// metadata on the route entry it makes for the route.
/// </para>
/// <para>
/// <see cref="Request"/> says how the navigation was asked for: its disposition, the window it is for, its source,
/// its provenance and when it was made. It is the request as the steps before planning left it: a request
/// transformer can have changed its target, its metadata, its disposition or its window, and not how it arrived.
/// </para>
/// <para>
/// A context cannot say that a request resolved to something other than what it asked for. For a request made for a
/// route, the route given must equal the request's and the metadata given must equal the request's. For a request
/// made for a URI, the route is not compared, since only matching says which route a link stands for, and the
/// metadata given must have every entry the request carried, with an equal value, and can have more. A context that
/// would break one of these rules cannot be made: the constructor throws.
/// </para>
/// <para>
/// A context is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is immutable,
/// and safe to share across threads as far as its parts are. It keeps the route and the metadata it was given, not
/// the request's, where they are equal and not the same. It is compared by reference: two contexts made from the
/// same parts are different contexts. Its <see cref="object.ToString"/> prints nothing it holds, and the exceptions
/// its constructor raises contain no part of it. The constructor compares the route and the metadata given with the
/// request's, which can call the <see cref="object.Equals(object)"/> of the app's routes and metadata values: an
/// exception one of them throws is not the context's, and propagates unchanged, with whatever its message says.
/// Metadata given as the same collection the request has is accepted without asking its values. Any other
/// collection is compared entry by entry, and a value is asked only where both collections have an entry for the
/// same key: so a value that both hold is asked, and a value whose key the other collection lacks is not. For a
/// request made for a route, two collections with different numbers of entries are not equal, and that is found
/// before any value is asked. The comparison stops at the first entry that decides it, so it need not reach every
/// value.
/// </para>
/// </remarks>
public sealed class NavigationPlanningContext
{
    /// <summary>
    /// Initializes a context, as the code that runs a navigation does for the planner it calls, and as a test does to
    /// call a planner.
    /// </summary>
    /// <param name="request">The request that is being planned.</param>
    /// <param name="route">
    /// The route the request resolved to. For a request made for a route, it equals that route; the request's route
    /// is asked whether it equals this one.
    /// </param>
    /// <param name="metadata">
    /// The metadata that travels with the route. For a request made for a route, it equals the request's metadata.
    /// For a request made for a URI, it has every entry of the request's metadata, and can have more.
    /// </param>
    /// <param name="currentState">
    /// The state the app is in. It can be <see cref="NavigationState.Empty"/>, which has no window.
    /// </param>
    /// <param name="operationId">
    /// The id of the operation, which ties together what is recorded of it. Not empty and not only white space. It
    /// is kept exactly as given, with any leading or trailing white space.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="request"/>, <paramref name="route"/>, <paramref name="metadata"/>,
    /// <paramref name="currentState"/> or <paramref name="operationId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="request"/> was made for a route and <paramref name="route"/> does not equal it, or
    /// <paramref name="metadata"/> does not equal its metadata; or <paramref name="request"/> was made for a URI and
    /// <paramref name="metadata"/> lacks an entry of its metadata, or has another value for one; or
    /// <paramref name="operationId"/> is empty or only white space. The arguments are checked in order: the
    /// request, the route, the metadata, the current state, the operation id, each wholly before the next, so a route
    /// that does not equal the request's is reported before metadata that is <see langword="null"/>. The exception's
    /// <see cref="ArgumentException.ParamName"/> names the first that is wrong, and no message contains a part of the
    /// request, of the route or of the metadata.
    /// </exception>
    public NavigationPlanningContext(
        RouterNavigationRequest request,
        AppRoute route,
        RouteMetadata metadata,
        NavigationState currentState,
        string operationId)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(route);
        if (request.Route is { } requested && !requested.Equals(route))
        {
            throw new ArgumentException(
                "The request was made for a route, and the route given is not equal to it. The route of a context " +
                "is the one its request resolved to, which for a request made for a route is that route.",
                nameof(route));
        }

        ArgumentNullException.ThrowIfNull(metadata);
        if (request.Route is not null)
        {
            if (!request.Metadata.Equals(metadata))
            {
                throw new ArgumentException(
                    "The request was made for a route, and the metadata given is not equal to the request's. The " +
                    "metadata of a context is what its request resolved to, which for a request made for a route " +
                    "is the request's own.",
                    nameof(metadata));
            }
        }
        else if (!metadata.HasEveryEntryOf(request.Metadata))
        {
            throw new ArgumentException(
                "The request was made for a URI, and the metadata given lacks an entry of the request's metadata, " +
                "or has another value for one. The metadata of a context is what the request carried together with " +
                "what the match read from the link, a value of the request kept over the link's for the same key.",
                nameof(metadata));
        }

        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);

        Request = request;
        Route = route;
        Metadata = metadata;
        CurrentState = currentState;
        OperationId = operationId;
    }

    /// <summary>
    /// Gets the request that is being planned: how the navigation was asked for.
    /// </summary>
    public RouterNavigationRequest Request { get; }

    /// <summary>
    /// Gets the route the request resolved to: where the navigation goes.
    /// </summary>
    public AppRoute Route { get; }

    /// <summary>
    /// Gets the metadata that travels with <see cref="Route"/>.
    /// </summary>
    public RouteMetadata Metadata { get; }

    /// <summary>
    /// Gets the state the app is in, which a plan is made from. It can be <see cref="NavigationState.Empty"/>, whose
    /// <see cref="NavigationState.ActiveWindow"/> is <see langword="null"/>.
    /// </summary>
    public NavigationState CurrentState { get; }

    /// <summary>
    /// Gets the id of the operation, exactly as it was given. It is for what is recorded of the operation, such as
    /// diagnostics, and is no part of where the navigation goes.
    /// </summary>
    public string OperationId { get; }
}
