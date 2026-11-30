using AdamE.AppNav.Requests;

namespace AdamE.AppNav.Policies;

/// <summary>
/// Changes a navigation request before it is matched to a route: rewrites a link that is written in an old way, for
/// example, into the link the route table knows.
/// </summary>
/// <remarks>
/// <para>
/// An app supplies any number of transformers, or none. A transformer is for putting a request into the form the
/// app uses. Whether a request is allowed is for a request policy, which runs once the route is known.
/// </para>
/// <para>
/// <b>When transformers run.</b> They run for a navigation, before its request is matched, in the order the app
/// gave them, and each is given the request as the one before it left it. They do not run for a Back, a
/// reconciliation or a refresh: the router resolves no request to a route for those. A transformer knows no route
/// for a request made for a URI: it reads the <see cref="RouterNavigationRequest.Uri"/> or the
/// <see cref="RouterNavigationRequest.Route"/> of the request, of which exactly one is not <see langword="null"/>.
/// </para>
/// <para>
/// <b>What a transformer returns.</b> It returns the request the navigation goes on with, which is not
/// <see langword="null"/>: the request it was given, to keep it, or another in its place. The other is usually a
/// copy of the one given with one part or several changed, made with
/// <see cref="RouterNavigationRequest.WithTarget(Uri)"/>, <see cref="RouterNavigationRequest.WithTarget(AppRoute)"/>,
/// <see cref="RouterNavigationRequest.WithMetadata(RouteMetadata)"/>,
/// <see cref="RouterNavigationRequest.WithDisposition(RouterNavigationDisposition)"/> and
/// <see cref="RouterNavigationRequest.WithWindowId(string)"/>.
/// </para>
/// <para>
/// <b>How the request arrived stays.</b> The source, the time and the provenance of a request say how it arrived,
/// and a transformer must not return a request in which one of them is not equal to that of the request it was
/// given. They are compared as a request compares them: the time as an instant, whatever its offset, and the
/// provenance by what it holds. The copy methods keep all three, so a copy made with them keeps this rule. A request
/// made anew, as with <see cref="RouterNavigationRequest.FromUri"/>, keeps it only if it is made with the same
/// source, time and provenance. So a rewrite does not record the link it replaced:
/// <see cref="NavigationRequestProvenance.OriginalUri"/> is what the code that received the link put there, and a
/// request that arrived without one has none after a rewrite. A transformer that returns <see langword="null"/>,
/// or a request whose source, time or provenance is not equal to that of the request it was given, fails the
/// navigation.
/// </para>
/// <para>
/// <b>Changing the target redirects.</b> A request that comes back with another target is a redirect: the
/// transformers run again from the first, on the new request. Two targets are the same when both are URIs that are
/// equal as a request compares URIs, or both are routes that are equal. A URI and a route are never the same target,
/// even where the URI resolves to that route. Routes are compared with the
/// <see cref="object.Equals(object)"/> of the app's route, and can be hashed with its
/// <see cref="object.GetHashCode"/>. Which of two routes is asked is not specified, and an exception one of them
/// throws fails the navigation as one from a transformer does. A request that comes back with the same target and
/// another part changed, such as its metadata, is no redirect: the next transformer is given it.
/// </para>
/// <para>
/// <b>Redirects are bounded.</b> A router allows a set number of redirects in one navigation, those of
/// transformers and those of request policies counted together. A redirect beyond that number fails the navigation.
/// So does a redirect loop: a redirect to a target that is the same, as targets are compared above, as one the
/// navigation has had before, the target it was asked with included. So what an app's transformers rewrite has to
/// come to rest: a transformer that is given a request whose target it produced leaves the target as it is, and no
/// transformer undoes what another did.
/// </para>
/// <para>
/// <b>A transformer changes nothing but the request.</b> The navigation can still fail or be cancelled after it, and
/// it can run more than once for one navigation. So a transformer must not keep a record of a request as if the
/// navigation had happened, and must not change the app's state as a side effect.
/// </para>
/// <para>
/// <b>Failing.</b> An exception a transformer throws fails the navigation, and the state the app is in does not
/// change. It makes no difference whether the exception is thrown by the call or carried by the task it returns,
/// which is awaited once.
/// </para>
/// <para>
/// <b>Cancelling.</b> The token is cancelled when the navigation is. A transformer that waits for anything passes it
/// on. A transformer that stops because of the token throws <see cref="OperationCanceledException"/>, or returns a
/// task that is cancelled. That ends the navigation as any exception from a transformer does: the navigation throws
/// it, and the state does not change. A transformer need not look at the token: one that returns a request although
/// the token is cancelled has done nothing wrong.
/// </para>
/// <para>
/// <b>Threads.</b> A router calls its transformers for one navigation at a time, one after another, and for as long
/// as a transformer runs the state of the router is the current state of the context. The call can come from any
/// thread. A transformer that several routers share can be called by them at once. A transformer must not start
/// another operation on the router that called it and wait for it: operations run one at a time, so the two would
/// wait for each other forever.
/// </para>
/// </remarks>
public interface INavigationRequestTransformer
{
    /// <summary>
    /// Returns the request a navigation goes on with, by the rules the remarks of this interface give.
    /// </summary>
    /// <param name="context">
    /// The request as it now is, the state the app is in and the id of the operation. It is never
    /// <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the navigation.</param>
    /// <returns>
    /// The request, which is not <see langword="null"/>: the one of the context, or another in its place, whose
    /// source, time and provenance equal those of the one of the context.
    /// </returns>
    ValueTask<RouterNavigationRequest> TransformAsync(
        NavigationRequestTransformContext context,
        CancellationToken cancellationToken = default);
}
