# The access gate

Most apps have screens that need a signed-in user. The access gate is the [request policy](policies.md) the library supplies for that: the app says who may go where, and the gate sends a navigation that is not allowed to another screen, keeping the request for later where the app says so. This guide describes the gate, the evaluator the app writes for it, and the decision the evaluator returns. The types are in the `AdamE.AppNav.Policies` namespace.

## The gate

An `AccessGateNavigationPolicy` is made from an `INavigationAccessEvaluator`, which the app writes, and an [`IDeferredNavigationRequestStore`](requests.md#keeping-requests-for-later), the store the app replays from. Each time the gate is given a request it asks the evaluator, which returns a `NavigationAccessDecision`: allow the request, redirect the navigation, or defer the request and redirect.

This evaluator sends every request to the sign-in screen while no user is signed in. A request from outside the app, such as a link, is kept, so that it can be replayed once the user has signed in, and a request from inside the app is dropped. The sources are grouped [as the requests guide groups them](requests.md#sources).

For a host that uses the router, see [replay after a restart](requests.md#replay-through-the-router-after-a-restart). The example below exercises the policy only: it calls the gate itself, as a router does in an app, and carries out no navigation. In an app the replay gives each request of the lease to the router, which runs the gate, and [acknowledges the request only when that navigation succeeds](requests.md#keeping-requests-for-later). A request that is not acknowledged stays in the store and is replayed again. The example acknowledges the link where an app would, after the navigation.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

bool signedIn = false;
var store = new InMemoryDeferredNavigationRequestStore();
INavigationRequestPolicy gate = new AccessGateNavigationPolicy(new SignedInOnly(() => signedIn), store);
RouterNavigationRequest link = RouterNavigationRequest.FromUri(
    new Uri("/account", UriKind.Relative), NavigationRequestSource.AppLink);

RouterNavigationRequest sent = await gate.ApplyAsync(
    new NavigationRequestPolicyContext(
        link, new AccountRoute(), link.Metadata, NavigationState.Empty, "operation-1"));
RouterNavigationRequest atSignIn = await gate.ApplyAsync(
    new NavigationRequestPolicyContext(
        sent, new SignInRoute(), sent.Metadata, NavigationState.Empty, "operation-1"));

Console.WriteLine(sent.Route);                              // SignInRoute { }
Console.WriteLine(sent.Source);                             // AppLink
Console.WriteLine(sent.Timestamp == link.Timestamp);        // True
Console.WriteLine(ReferenceEquals(atSignIn, sent));         // True

signedIn = true;
await using (IDeferredNavigationRequestLease lease = await store.AcquireReplayLeaseAsync())
{
    RouterNavigationRequest kept = lease.Requests[0];
    RouterNavigationRequest allowed = await gate.ApplyAsync(
        new NavigationRequestPolicyContext(
            kept, new AccountRoute(), kept.Metadata, NavigationState.Empty, "operation-2"));

    Console.WriteLine(lease.Requests.Count);                // 1
    Console.WriteLine(ReferenceEquals(kept, link));         // True
    Console.WriteLine(ReferenceEquals(allowed, link));      // True

    // An app navigates to the request here, with its router, and acknowledges it only when that succeeds.
    await lease.AcknowledgeAsync(0);
}

Console.WriteLine(await store.HasDeferredRequestsAsync());  // False

public sealed class SignedInOnly(Func<bool> signedIn) : INavigationAccessEvaluator
{
    public ValueTask<NavigationAccessDecision> EvaluateAsync(
        NavigationRequestPolicyContext context,
        CancellationToken cancellationToken = default)
    {
        if (signedIn() || context.Route is SignInRoute)
            return ValueTask.FromResult(NavigationAccessDecision.Allow());

        bool fromOutside = context.Request.Source
            is NavigationRequestSource.Unknown or NavigationRequestSource.AppLink
            or NavigationRequestSource.Push or NavigationRequestSource.QrCode;

        return ValueTask.FromResult(
            fromOutside
                ? NavigationAccessDecision.DeferAndRedirect(new SignInRoute())
                : NavigationAccessDecision.Redirect(new SignInRoute()));
    }
}

public sealed record SignInRoute : AppRoute;
public sealed record AccountRoute : AppRoute;
```

The gate is a request policy like any other, and [what a policy must keep to](policies.md#the-policy) holds for it. It runs where the app puts it among its policies, and is given the request as the transformers and the policies before it left it.

- **An allowed request goes on as it is.** For `Allow` the gate returns the request it was given, the same instance, and the store is not touched.
- **A redirect is a copy of the request that goes to the route of the decision.** For `Redirect` and `DeferAndRedirect` the gate returns a copy of the request it was given whose target is the route of the decision, also when the request was made for a URI. Its metadata is the metadata of the decision, which is none unless the evaluator gave some: the metadata of the request that was asked was meant for the screen that was asked for, and does not go along. Its disposition is the one of the decision, or the one the request has when the decision names none.
- **How the request arrived stays, and so does its window.** The source, the time and the provenance of the copy are those of the request, [as every policy must keep them](policies.md#the-policy): a navigation that began as a link from outside the app is still one at the sign-in screen. The copy is for the window the request was for. A decision names no window.
- **A redirect starts the navigation again.** The copy has another target, so the navigation starts again with it, [as after the redirect of any policy](policies.md#the-policy): the copy is given to the transformers, resolved to a route, and given to the policies from the first. The gate is given it in turn as the transformers and the policies before the gate leave it, and asks the evaluator about that. Where none of them changes it, that is the request for the route of the decision: the example is then given the request for the sign-in screen, and allows it. One of them can change a part of the copy, or send it on elsewhere, and then the evaluator is asked about the request as it was changed, with the route it then resolved to. One of them can also fail the navigation before the gate is given anything: by throwing, or with a redirect that is beyond the bound or is a loop.
- **A redirect is not always followed.** Redirects are bounded, and a redirect to a target the navigation has had before is a loop: either fails the navigation, [as for any policy](policies.md#the-policy), and the gate is not given the copy. Take an evaluator that sends a request for one route to a second, and the request for the second back to the first, with nothing before the gate that changes either. For a request made for the first route, its second redirect is the loop: the evaluator is not asked about the copy that goes back, and where its decisions were `DeferAndRedirect`, the gate has by then handed the store two requests. For a request made for a URI that resolves to the first route, the redirect back is no loop, since [a URI and a route are never the same target](policies.md#the-policy). Where the bound allows that redirect, the evaluator is asked about the copy that goes back, and its third redirect, to the second route once more, is the loop, the gate having by then handed the store three requests. A router that allows fewer redirects fails the navigation sooner. What the store kept of the requests it was handed before the navigation failed stays there.
- **The store is handed the whole request.** For `DeferAndRedirect` the gate first enqueues the request it was given in the store, the same instance, with its own target, metadata and disposition, and waits for that before it returns. A request made for a URI is handed over with the URI and with the metadata it carried, not with what the match read from the link, which a replay reads again. What is kept of the request is the store's to say. The in-memory store keeps whole requests, and keeps this instance unless it already holds the same request. A store that writes requests somewhere durable can keep less, such as only the metadata it is configured to keep, so an app that needs a part of a request at its replay uses a store that keeps that part. [The store keeps one of each request](requests.md#keeping-requests-for-later), so a request that the gate is given again as it was, and defers again, is not kept twice. Whether two requests are the same is the store's to say, on the request as the gate was given it: where a transformer or a policy before the gate changes a request in another way each time, as one that puts the id of the operation in its metadata does, the second is another request to a store that keeps that entry, as the in-memory store does, and is kept beside the first.
- **The request stays in the store whether or not the navigation to the other route then succeeds.** It is kept because it could not be carried out, which is so either way. Nothing in the gate replays it: the app does, when the request can be carried out, as after sign-in.
- **A replayed request goes through the gate like any other.** One that the evaluator turns away again leads to a navigation to the other route, which succeeds if nothing else stops it, so the success of a replayed navigation does not say that the request was carried out. What becomes of the request in the store depends on the decision. Where it is `Redirect`, nothing is enqueued, and acknowledging the replayed request removes it for good. Where it is `DeferAndRedirect` again, the gate enqueues the request it was given while the lease of the replay is held. If that request is the same to the store as the replayed one, as it is when it reaches the gate as it was kept, [the store counts it as a new deferral](requests.md#keeping-requests-for-later): acknowledging the replayed request does not remove it, and it is there for the next replay. If a transformer or a policy before the gate has made it another request to the store, it is enqueued as any other request is, by the same rules of the store: it is added after the others when the store does not hold it yet, and when the store already holds it, as after an earlier replay that changed the request in the same way, it is not added again. Where the lease of this replay holds the one the store already has, it counts as a new deferral in that one's place, which acknowledging that one does not remove. The replayed one stays as well unless it is acknowledged. So an app replays when its evaluator will allow what was kept.
- **A mistake of the evaluator fails the navigation.** The gate throws `InvalidOperationException` when the evaluator returns `null`, and when it redirects to a route that equals the route the request already resolved to, the `Route` of the context. The messages of these two exceptions contain no part of the request, of a route or of metadata. The route of the context is asked whether it equals the one of the decision, with its `Equals`, and an exception that throws is not the gate's: it propagates unchanged, with whatever its message says. In each of these three cases that call of the gate keeps no request. A request that an earlier call kept stays in the store: an evaluator that defers a link, and then redirects the request for the route it sent to to that same route, fails the navigation on the second call, with the link kept by the first.
- **The gate catches nothing.** An exception from the evaluator, which is how an evaluator refuses a request, and an exception from the store both fail the navigation, as one from any policy does. The call of the gate in which the evaluator throws keeps no request, and a request that an earlier call kept stays in the store.
- **The gate passes its token to the evaluator and to the store, and does not look at it itself.** A store that is given a cancelled token keeps nothing and its call is cancelled, which ends the navigation. Where the evaluator returns `Allow` or `Redirect` although the token is cancelled, the gate returns what it would return otherwise: the request, or the copy.
- **A policy that changes what the evaluator decides on goes before the gate.** A policy after the gate that changes a part of an allowed request and leaves its target, such as an entry of its metadata that says which workspace is asked for, [starts nothing again](policies.md#the-policy): the gate is not asked about the change, and the planner is given it. So whatever the evaluator reads to decide, of the request or of the metadata of the context, is settled before the gate. A policy that runs before the gate has run by the time a request is turned away, and what it changed is in the request the store is handed.
- **A policy that only acts on a request being allowed goes after the gate,** when it changes nothing the evaluator reads. It is not given a request the gate turned away, since a redirect starts the policies again from the first.
- **A gate can be shared.** It holds nothing but its evaluator and its store, so several routers can share one and call it at once, as far as its evaluator can be. A gate cannot be made without an evaluator or without a store: the constructor throws `ArgumentNullException` whose `ParamName` is `evaluator` or `deferredRequests`, the evaluator checked first. A `null` context fails with `ArgumentNullException` whose `ParamName` is `context`, which the task the gate returns carries, and the evaluator is not asked.

## The evaluator

An `INavigationAccessEvaluator` is the app's part of the gate. Its one method, `EvaluateAsync`, is given the [context the gate was given](policies.md#what-a-policy-is-given) and the token of the navigation, and returns a decision.

- **The gate calls the evaluator once each time the gate is given a request:** once the request has been resolved to a route, and again for the request a redirect led to, the gate's own redirect included, when the navigation gets as far as the gate again. The context is never `null`.
- **The destination is the context's.** An evaluator reads where the request goes from the `Route` and `Metadata` of the context, not from the request, whose route is `null` when it was made for a URI.
- **An evaluator returns a decision,** which is not `null`. One that returns `null` fails the navigation.
- **An evaluator is asked about where it sent a request.** A redirect runs the transformers and the policies again, so when the navigation gets as far as the gate again, the evaluator is asked about the request the gate is then given. The simple pattern is to allow it: where nothing before the gate changes the copy, that is the request for the route the evaluator sent the navigation to, as the example allows a request for the sign-in screen. An evaluator can also send that request on, as from the sign-in screen to a screen that chooses how to sign in, and allow the request for that one. It sends it on with `Redirect`: with `DeferAndRedirect` the gate would hand the store the request for the sign-in screen, to be replayed later.
- **An evaluator's redirects are held by the rules for every policy,** and by one of the gate. Each redirect counts toward [the bound on redirects](policies.md#the-policy). A redirect beyond the bound fails the navigation, and so does a redirect to a target the navigation has had before, which is a loop. The gate's own rule is that a decision that redirects to a route that equals the one the request already resolved to fails the navigation, and that call of the gate keeps no request. A request the gate kept when it sent the navigation there stays in the store.
- **What comes before the gate counts.** Where a transformer or a policy before the gate sends the copy on to another route, and the navigation gets as far as the gate, the evaluator is asked about that route: an evaluator that allows only the sign-in screen, behind a policy that sends the sign-in screen on to an onboarding screen, sends the navigation back to the sign-in screen, which is a loop.
- **An evaluator refuses a request by throwing,** which fails the navigation, and that call of the gate keeps no request. A request that an earlier call of the gate kept in the same navigation stays in the store: an evaluator that defers a link and then throws when it is asked about the route it sent to leaves the link kept. It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once. There is no decision that refuses.
- **What an evaluator does besides deciding** is done whether or not the navigation then succeeds, and can be done more than once in one navigation, as [for any policy](policies.md#the-policy).
- **The token is cancelled when the navigation is.** An evaluator that waits for anything passes it on. One that stops because of the token throws `OperationCanceledException`, or returns a task that is cancelled, which ends the navigation as any exception from a policy does. An evaluator need not look at the token.
- **The call can come from any thread.** An evaluator of a gate that several routers share can be called by them at once. An evaluator must not start another operation on the router that called it and wait for it: operations run one at a time, so the two would wait for each other forever.

## The decision

A `NavigationAccessDecision` is made with one of three methods.

| Method | What becomes of the request | Where the navigation goes |
| --- | --- | --- |
| `Allow()` | it goes on as it is | where the request asked |
| `Redirect(route, metadata, disposition)` | it is dropped | to the route |
| `DeferAndRedirect(route, metadata, disposition)` | it is kept in the store of the gate | to the route |

The metadata and the disposition can be left out.

- `metadata` is the metadata that goes to the route. Left out or `null`, none goes.
- `disposition` is the [disposition](requests.md#dispositions) the navigation goes on with. Left out or `null`, the navigation keeps the one the request has. `Auto` is a disposition like the others: a decision that names it puts it in place of the request's.

A decision has these parts.

| Part | What it is |
| --- | --- |
| `IsAllowed` | whether the request is allowed. When it is `false`, `RedirectRoute` and `RedirectMetadata` are not `null` |
| `DefersRequest` | whether the request is kept in the store before the navigation is sent elsewhere: `true` only for a decision made with `DeferAndRedirect` |
| `RedirectRoute` | the route the navigation is sent to, or `null` when the request is allowed |
| `RedirectMetadata` | the metadata that goes to the route, which has no entries when none was given, or `null` when the request is allowed |
| `RedirectDisposition` | the disposition the navigation goes on with, or `null` when it keeps the one the request has, as it does when none was given and when the request is allowed |

- A `null` route throws `ArgumentNullException` whose `ParamName` is `route`. A disposition that is not a value of `RouterNavigationDisposition` throws `ArgumentOutOfRangeException` whose `ParamName` is `disposition`, and which gives the number that was passed. The route is checked first.
- A decision is compared by reference: two decisions made from the same parts are different decisions. `Allow()` returns the same decision every time.
- Its `ToString` prints only the full name of its type, and the exceptions its methods raise contain no part of a route or of metadata. Making a decision calls no code of the app.
- A decision is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its route and the values of its metadata are.
