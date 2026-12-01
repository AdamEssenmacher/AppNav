using AdamE.AppNav.Requests;

namespace AdamE.AppNav.Policies;

/// <summary>
/// Decides what becomes of a navigation request once the route it stands for is known: lets it go on, as it is or with
/// a part changed, sends it somewhere else, or refuses it, which fails the navigation.
/// </summary>
/// <remarks>
/// <para>
/// An app supplies any number of policies, or none. A policy is where the app says whether a request is allowed as
/// it is: a policy that sends a request for a screen that needs a signed-in user to the sign-in screen is one. A
/// request transformer, which runs before the route is known, is for putting a request into the form the app uses.
/// The library supplies one policy, the <see cref="AccessGateNavigationPolicy"/>, for screens that need a signed-in
/// user.
/// </para>
/// <para>
/// <b>When policies run.</b> They run for a navigation, once its request has been resolved to a route, in the order
/// the app gave them, and each is given the request as the one before it left it, with the route and the metadata
/// it resolved to. They do not run for a Back, a reconciliation or a refresh: the router resolves no request to a
/// route for those. A policy reads where the request goes from the
/// <see cref="NavigationRequestPolicyContext.Route"/> and <see cref="NavigationRequestPolicyContext.Metadata"/> of
/// the context, not from the request, whose route is <see langword="null"/> when it was made for a URI.
/// </para>
/// <para>
/// <b>What a policy returns.</b> It returns the request the navigation goes on with, which is not
/// <see langword="null"/>: the request it was given, to let it go on as it is, or another in its place. The other is
/// usually a copy of the one given with one part or several changed, made with
/// <see cref="RouterNavigationRequest.WithTarget(Uri)"/>, <see cref="RouterNavigationRequest.WithTarget(AppRoute)"/>,
/// <see cref="RouterNavigationRequest.WithMetadata(RouteMetadata)"/>,
/// <see cref="RouterNavigationRequest.WithDisposition(RouterNavigationDisposition)"/> and
/// <see cref="RouterNavigationRequest.WithWindowId(string)"/>.
/// </para>
/// <para>
/// <b>Sending a request somewhere else, and refusing one.</b> A policy sends a request somewhere else by returning it
/// with another target, such as the sign-in screen: the navigation then goes on to that target, and succeeds if nothing
/// else stops it. A policy refuses a request by throwing, which fails the navigation. The metadata of a copy made with
/// <see cref="RouterNavigationRequest.WithTarget(AppRoute)"/> or <see cref="RouterNavigationRequest.WithTarget(Uri)"/>
/// is the metadata the request carried: for a request made for a URI, that is without what the match read from the
/// link, which only the <see cref="NavigationRequestPolicyContext.Metadata"/> of the context has. So a policy that
/// sends a request somewhere else says what metadata goes there: it leaves out what was meant for the screen that was
/// asked for, and puts in what it wants kept, with <see cref="RouterNavigationRequest.WithMetadata(RouteMetadata)"/>.
/// The disposition and the window the request named stay as well, unless the policy changes them with
/// <see cref="RouterNavigationRequest.WithDisposition(RouterNavigationDisposition)"/> or
/// <see cref="RouterNavigationRequest.WithWindowId(string)"/>: a request that asked to replace what is on top still
/// asks for that at the sign-in screen.
/// </para>
/// <para>
/// <b>How the request arrived stays.</b> The source, the time and the provenance of a request say how it arrived,
/// and a policy must not return a request in which one of them is not equal to that of the request it was given:
/// a navigation that began as a link from outside the app is still one when a policy has sent it to the sign-in
/// screen. They are compared as a request compares them: the time as an instant, whatever its offset, and the
/// provenance by what it holds. The copy methods keep all three, so a copy made with them keeps this rule. A request
/// made anew, as with <see cref="RouterNavigationRequest.FromRoute"/>, keeps it only if it is made with the same
/// source, time and provenance. A policy that returns <see langword="null"/>, or a request whose source, time or
/// provenance is not equal to that of the request it was given, fails the navigation.
/// </para>
/// <para>
/// <b>Changing the target redirects.</b> A request that comes back with another target is a redirect: the navigation
/// starts again with the new request, which the transformers are given, then is resolved to a route, then is given to
/// the policies from the first. So a policy can be given a request that it sent elsewhere, with the route that one
/// resolved to. Two targets are the same when both are URIs that are equal as a request compares URIs, or both are
/// routes that are equal. A URI and a route are never the same target, even where the URI resolves to that route: a
/// policy that returns a request made for a link with the route of the context in its place redirects. Routes are
/// compared with the <see cref="object.Equals(object)"/> of the app's route, and can be hashed with its
/// <see cref="object.GetHashCode"/>. Which of two routes is asked is not specified, and an exception one of them throws
/// fails the navigation as one from a policy does.
/// </para>
/// <para>
/// <b>Another change is no redirect.</b> A request that comes back with the same target and another part changed, such
/// as its disposition, goes to the next policy. Its target is not matched again: the next policy, and the planner after
/// the last, are given the route as it was. The metadata they are given is the changed request's own, for a request
/// made for a route. For a request made for a URI it is what the changed request carries together with what the match
/// read from the link, a value of the request kept over the link's for the same key: so a policy can add an entry there
/// and can put another value in place of one the link gave, and cannot take away an entry that the match read from the
/// link.
/// </para>
/// <para>
/// <b>Redirects are bounded.</b> A router allows a set number of redirects in one navigation, those of
/// transformers and those of policies counted together. A redirect beyond that number fails the navigation. So does
/// a redirect loop: a redirect to a target that is the same, as targets are compared above, as one the navigation
/// has had before, the target it was asked with included. So a policy must not send a request to a target the
/// navigation has had, and no policy undoes what another did.
/// </para>
/// <para>
/// <b>What else a policy does.</b> Unlike a transformer, a policy can do more than return a request: one can keep a
/// request for later before it sends the navigation to the sign-in screen. Whatever it does is done whether or not
/// the navigation then succeeds, since the navigation can still fail or be cancelled after a policy has run, and can
/// be done more than once in one navigation, since a redirect runs the policies again. So a policy must not keep a
/// record of a request as if the navigation had happened, and anything else it does has to be right when the
/// navigation fails after it, and safe to do again.
/// </para>
/// <para>
/// <b>Failing.</b> An exception a policy throws fails the navigation, and the state the app is in does not change.
/// It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is
/// awaited once. An exception from the <see cref="object.Equals(object)"/> of a route or of a metadata value, which
/// making the context can call, fails the navigation as well, before the policy that context is for is called.
/// </para>
/// <para>
/// <b>Cancelling.</b> The token is cancelled when the navigation is. A policy that waits for anything passes it on.
/// A policy that stops because of the token throws <see cref="OperationCanceledException"/>, or returns a task that
/// is cancelled. That ends the navigation as any exception from a policy does: the navigation throws it, and the
/// state does not change. A policy need not look at the token: one that returns a request although the token is
/// cancelled has done nothing wrong.
/// </para>
/// <para>
/// <b>Threads.</b> A router calls its policies for one navigation at a time, one after another, and for as long as
/// a policy runs the state of the router is the current state of the context. The call can come from any thread. A
/// policy that several routers share can be called by them at once. A policy must not start another operation on the
/// router that called it and wait for it: operations run one at a time, so the two would wait for each other
/// forever.
/// </para>
/// </remarks>
public interface INavigationRequestPolicy
{
    /// <summary>
    /// Returns the request a navigation goes on with, by the rules the remarks of this interface give.
    /// </summary>
    /// <param name="context">
    /// The request as it now is, the route it resolved to with its metadata, the state the app is in and the id of
    /// the operation. It is never <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the navigation.</param>
    /// <returns>
    /// The request, which is not <see langword="null"/>: the one of the context, or another in its place, whose
    /// source, time and provenance equal those of the one of the context.
    /// </returns>
    ValueTask<RouterNavigationRequest> ApplyAsync(
        NavigationRequestPolicyContext context,
        CancellationToken cancellationToken = default);
}
