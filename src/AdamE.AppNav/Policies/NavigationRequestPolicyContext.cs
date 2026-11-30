using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Policies;

/// <summary>
/// What a request policy is given: the request as it now is, the route it resolved to with the metadata that
/// travels with it, the state the app is in, and the id of the operation.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Route"/> and <see cref="Metadata"/> are the destination the request resolved to. For a request made
/// for a route, they equal the request's own route and metadata. For a request made for a URI, the route is the one
/// the URI matched, or the app's fallback route when it matched none, and the metadata is what the request carried
/// together with whatever the match read from the link, a value of the request kept over the link's for the same
/// key; the request's own <see cref="RouterNavigationRequest.Route"/> is then <see langword="null"/>, and its
/// metadata has only what it carried. A policy reads the destination from here, not from the request.
/// </para>
/// <para>
/// <see cref="Request"/> is the request as the transformers and the policies before this one left it. It is what a
/// policy keeps or returns another in place of, and it says how the navigation was asked for: its disposition, the
/// window it is for, its source, its provenance and when it was made.
/// </para>
/// <para>
/// A context is checked against its request, as far as what a request resolves to can be told without matching it. For
/// a request made for a route, the route given must equal the request's and the metadata given must equal the
/// request's. For a request made for a URI, the route is not compared, since only matching says which route a link
/// stands for, and the metadata given must have every entry the request carried, with an equal value, and can have
/// more. A context that would break one of these rules cannot be made: the constructor throws. These are the rules of a
/// <see cref="Planning.NavigationPlanningContext"/>, which carries the same parts to the planner.
/// </para>
/// <para>
/// A context is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is immutable,
/// and safe to share across threads as far as its parts are. It keeps the route and the metadata it was given, not the
/// request's, where they are equal and not the same. It is compared by reference: two contexts made from the same parts
/// are different contexts. Its <see cref="object.ToString"/> prints only the full name of its type, and the exceptions
/// its constructor raises contain no part of it. The constructor compares the route and the metadata given with the
/// request's, which can call the <see cref="object.Equals(object)"/> of the app's routes and metadata values: an
/// exception one of them throws is not the context's, and propagates unchanged, with whatever its message says.
/// Metadata given as the same collection the request has is accepted without asking its values. Any other collection is
/// compared entry by entry, and a value is asked only where both collections have an entry for the same key: so a value
/// that both hold is asked, and a value whose key the other collection lacks is not. For a request made for a route,
/// two collections with different numbers of entries are not equal, and that is found before any value is asked. The
/// comparison stops at the first entry that decides it, so it need not reach every value.
/// </para>
/// </remarks>
public sealed class NavigationRequestPolicyContext
{
    /// <summary>
    /// Initializes a context, as the code that runs a navigation does for each policy it calls, and as a test does to
    /// call a policy.
    /// </summary>
    /// <param name="request">The request as it now is.</param>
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
    /// The id of the operation, which ties together what is recorded of it. Not empty and not only white space, and
    /// of any length. It is kept exactly as given, with any leading or trailing white space.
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
    /// context.
    /// </exception>
    public NavigationRequestPolicyContext(
        RouterNavigationRequest request,
        AppRoute route,
        RouteMetadata metadata,
        NavigationState currentState,
        string operationId)
    {
        ResolvedDestination.ThrowIfNotOf(request, route, metadata);
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);

        Request = request;
        Route = route;
        Metadata = metadata;
        CurrentState = currentState;
        OperationId = operationId;
    }

    /// <summary>
    /// Gets the request as it now is, which a policy keeps or returns another in place of.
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
    /// Gets the state the app is in. It can be <see cref="NavigationState.Empty"/>, whose
    /// <see cref="NavigationState.ActiveWindow"/> is <see langword="null"/>.
    /// </summary>
    public NavigationState CurrentState { get; }

    /// <summary>
    /// Gets the id of the operation, exactly as it was given. It is for what is recorded of the operation, such as
    /// diagnostics, and is no part of where the navigation goes. It is the same for every policy of one navigation,
    /// however often a redirect runs them.
    /// </summary>
    public string OperationId { get; }
}
