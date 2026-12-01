using AdamE.AppNav.Requests;

namespace AdamE.AppNav.Policies;

/// <summary>
/// The access gate: a request policy that asks an <see cref="INavigationAccessEvaluator"/> whether a request is
/// allowed, and where it is not, sends the navigation to the route the evaluator names, after having the request
/// kept in a <see cref="IDeferredNavigationRequestStore"/> when the evaluator says so.
/// </summary>
/// <remarks>
/// <para>
/// The gate is the usual way to put screens behind sign-in: the app writes the evaluator, which says who may go
/// where, and the gate keeps the rules of a request policy. It is a policy like any other: it runs where the app
/// puts it among its policies, and is given the request as the transformers and the policies before it left it.
/// </para>
/// <para>
/// <b>Allowed.</b> For <see cref="NavigationAccessDecision.Allow"/> the gate returns the request it was given, the
/// same instance, and the store is not touched.
/// </para>
/// <para>
/// <b>Redirected.</b> For <see cref="NavigationAccessDecision.Redirect"/> and
/// <see cref="NavigationAccessDecision.DeferAndRedirect"/> the gate returns a copy of the request it was given whose
/// target is the route of the decision and whose metadata is the metadata of the decision, which is none unless the
/// evaluator gave some. Its disposition is the one of the decision, or the one the request has when the decision
/// names none. Its window, its source, its time and its provenance are those of the request: a navigation that began as
/// a link from outside the app is still one at the sign-in screen, and opens in the window that was asked for. A
/// request with another target is a redirect, so the navigation starts again with the copy: it is given to the
/// transformers, resolved to a route, and given to the policies from the first. The gate is given it in turn as the
/// transformers and the policies before the gate leave it, and asks the evaluator about that. Where none of them
/// changes it, that is the request for the route of the decision. One of them can change a part of the copy, or send it
/// on elsewhere, and then the evaluator is asked about the request as it was changed, with the route it then resolved
/// to. One of them can also fail the navigation before the gate is given anything: by throwing, or with a redirect that
/// is beyond the bound or is a loop. A redirect is not always followed: redirects are bounded, and a redirect to a
/// target the navigation has had before is a loop, and either fails the navigation without the gate being given the
/// copy. Take an evaluator that sends a request for one route to a second, and the request for the second back to the
/// first, with nothing before the gate that changes either. For a request made for the first route, its second redirect
/// is the loop, and where its decisions deferred, the gate has by then handed the store two requests. For a request
/// made for a URI that resolves to the first route, the redirect back is no loop, since a URI and a route are never the
/// same target: where the bound allows that redirect, the evaluator is asked about the copy that goes back, and its
/// third redirect is the loop, the gate having by then handed the store three requests. A router that allows fewer
/// redirects fails the navigation sooner. What the store kept of the requests it was handed before the navigation
/// failed stays there.
/// </para>
/// <para>
/// <b>Deferred.</b> For <see cref="NavigationAccessDecision.DeferAndRedirect"/> the gate first enqueues the request it
/// was given in the store, the same instance and whole, with its own target, metadata and disposition, and awaits that
/// before it returns. A request made for a URI is handed over with the URI, and with the metadata it carried, not with
/// what the match read from the link, which a replay reads again. What is kept of the request is the store's to say:
/// the in-memory store keeps whole requests, and keeps this instance unless it already holds the same request, and a
/// store that writes requests somewhere durable can keep less, such as only the metadata it is configured to keep. The
/// store keeps one of each request, so a request that the gate is given again as it was, and defers again, is not kept
/// twice. Whether two requests are the same is the store's to say, on the request as the gate was given it: where a
/// transformer or a policy before the gate changes a request in another way each time, as one that puts the id of the
/// operation in its metadata does, the second is another request to a store that keeps that entry, as the in-memory
/// store does, and is kept beside the first. The request stays in the store whether or not the navigation to the other
/// route then succeeds: it is kept because it could not be carried out, which is so either way. Nothing in the gate
/// replays it; the app does, when it can be carried out, as after sign-in.
/// </para>
/// <para>
/// <b>Replayed.</b> A replayed request goes through the gate like any other. One that the evaluator turns away again
/// leads to a navigation to the other route, which succeeds if nothing else stops it, so the success of a replayed
/// navigation does not say that the request was carried out. What becomes of the request in the store depends on the
/// decision. Where it is <see cref="NavigationAccessDecision.Redirect"/>, nothing is enqueued, and acknowledging the
/// replayed request removes it for good. Where it is <see cref="NavigationAccessDecision.DeferAndRedirect"/> again, the
/// gate enqueues the request it was given while the lease of the replay is held. If that request is the same to the
/// store as the replayed one, as it is when it reaches the gate as it was kept, the store counts it as a new deferral:
/// acknowledging the replayed request does not remove it, and it is there for the next replay. If a transformer or a
/// policy before the gate has made it another request to the store, it is enqueued as any other request is, by the same
/// rules of the store: it is added after the others when the store does not hold it yet, and when the store already
/// holds it, as after an earlier replay that changed the request in the same way, it is not added again. Where the
/// lease of this replay holds the one the store already has, it counts as a new deferral in that one's place, which
/// acknowledging that one does not remove. The replayed one stays as well unless it is acknowledged. So an app replays
/// when its evaluator will allow what was kept.
/// </para>
/// <para>
/// <b>Mistakes of the evaluator.</b> The gate throws <see cref="InvalidOperationException"/>, which fails the
/// navigation, when the evaluator returns <see langword="null"/>, and when it redirects to a route that equals the
/// route the request already resolved to, the <see cref="NavigationRequestPolicyContext.Route"/> of the context: an
/// evaluator allows a request, sends it to another route than the one it resolved to, or refuses it by throwing. The
/// messages of these two exceptions contain no part of the request, of a route or of metadata. The route of the context
/// is asked whether it equals the one of the decision, with its <see cref="object.Equals(object)"/>, and an exception
/// that throws is not the gate's: it propagates unchanged, with whatever its message says. In each of these three cases
/// that call of the gate keeps no request. A request that an earlier call kept stays in the store: an evaluator that
/// defers a link, and then redirects the request for the route it sent to to that same route, fails the navigation on
/// the second call, with the link kept by the first.
/// </para>
/// <para>
/// <b>Failing and cancelling.</b> The gate catches nothing. An exception from the evaluator, which is how an
/// evaluator refuses a request, and an exception from the store both fail the navigation, as one from any policy
/// does. The call of the gate in which the evaluator throws keeps no request, and a request that an earlier call kept
/// stays in the store. The gate passes its token to the evaluator and to the store, and does not look at it itself: a
/// store that is given a cancelled token keeps nothing and its call is cancelled, which ends the navigation. Where the
/// evaluator returns <see cref="NavigationAccessDecision.Allow"/> or <see cref="NavigationAccessDecision.Redirect"/>
/// although the token is cancelled, the gate returns what it would return otherwise: the request, or the copy.
/// </para>
/// <para>
/// <b>Order among policies.</b> A policy that changes what the evaluator decides on goes before the gate. A policy
/// after the gate that changes a part of an allowed request and leaves its target, such as an entry of its metadata
/// that says which workspace is asked for, starts nothing again: the gate is not asked about the change, and the
/// planner is given it. So whatever the evaluator reads to decide, of the request or of the metadata of the context, is
/// settled before the gate. A policy that runs before the gate has run by the time a request is turned away, and what
/// it changed is in the request the store is handed. A policy that only acts on a request being allowed, and changes
/// nothing the evaluator reads, goes after the gate: it is not given a request the gate turned away, since a redirect
/// starts the policies again from the first.
/// </para>
/// <para>
/// <b>Threads.</b> A gate holds nothing but its evaluator and its store, and can be shared by several routers and
/// called by them at once, as far as its evaluator can. The store can always be.
/// </para>
/// </remarks>
public sealed class AccessGateNavigationPolicy : INavigationRequestPolicy
{
    private readonly INavigationAccessEvaluator _evaluator;
    private readonly IDeferredNavigationRequestStore _deferredRequests;

    /// <summary>
    /// Initializes an access gate with the evaluator it asks and the store it has requests kept in.
    /// </summary>
    /// <param name="evaluator">The evaluator, which decides what becomes of each request.</param>
    /// <param name="deferredRequests">
    /// The store in which a request is kept when the evaluator decides
    /// <see cref="NavigationAccessDecision.DeferAndRedirect"/>. It is the store the app replays from.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="evaluator"/> or <paramref name="deferredRequests"/> is <see langword="null"/>. The evaluator
    /// is checked first.
    /// </exception>
    public AccessGateNavigationPolicy(
        INavigationAccessEvaluator evaluator,
        IDeferredNavigationRequestStore deferredRequests)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(deferredRequests);

        _evaluator = evaluator;
        _deferredRequests = deferredRequests;
    }

    /// <summary>
    /// Asks the evaluator about the request of the context and returns the request the navigation goes on with: the
    /// one given when it is allowed, and otherwise a copy that goes to the route of the decision, after the one given
    /// has been kept in the store when the decision says so.
    /// </summary>
    /// <param name="context">
    /// The request as it now is, the route it resolved to with its metadata, the state the app is in and the id of
    /// the operation. It is given to the evaluator as it is.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that cancels the navigation. It is given to the evaluator and to the store.
    /// </param>
    /// <returns>
    /// The request of the context, the same instance, when the evaluator allows it; otherwise a copy of it with the
    /// route and the metadata of the decision, and with the disposition of the decision when it names one.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="context"/> is <see langword="null"/>. Like every exception of this method, it is carried by
    /// the task the method returns.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The evaluator returned <see langword="null"/>, or a decision that redirects to a route that equals the route
    /// of the context. This call keeps no request.
    /// </exception>
    public async ValueTask<RouterNavigationRequest> ApplyAsync(
        NavigationRequestPolicyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        NavigationAccessDecision? decision = await _evaluator
            .EvaluateAsync(context, cancellationToken)
            .ConfigureAwait(false);
        if (decision is null)
        {
            throw new InvalidOperationException(
                "The access evaluator returned no decision. It returns Allow, Redirect or DeferAndRedirect, and " +
                "refuses a request by throwing.");
        }

        RouterNavigationRequest request = context.Request;
        if (decision.IsAllowed)
            return request;

        if (context.Route.Equals(decision.RedirectRoute))
        {
            throw new InvalidOperationException(
                "The access evaluator redirected a request to the route it already resolved to. An evaluator " +
                "allows a request, sends it to another route than the one it resolved to, or refuses it by throwing.");
        }

        // The copy is made before the request is kept, so that nothing can fail between the two.
        RouterNavigationRequest redirect = request
            .WithTarget(decision.RedirectRoute)
            .WithMetadata(decision.RedirectMetadata);
        if (decision.RedirectDisposition is { } disposition)
            redirect = redirect.WithDisposition(disposition);

        if (decision.DefersRequest)
            await _deferredRequests.EnqueueAsync(request, cancellationToken).ConfigureAwait(false);

        return redirect;
    }
}
