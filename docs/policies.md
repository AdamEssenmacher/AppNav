# Request policies

Once a [request](requests.md) has been resolved to a route, the app's own code decides what becomes of it. This guide describes the request policy, which does that, and what it is given. The types are in the `AdamE.AppNav.Policies` namespace.

## The policy

An `INavigationRequestPolicy` decides what becomes of a navigation request once the route it stands for is known: it lets it go on, as it is or with a part changed, sends it somewhere else, or refuses it, which fails the navigation. An app supplies any number of policies, or none. A policy is where the app says whether a request is allowed as it is. A [request transformer](transformers.md), which runs before the route is known, is for putting a request into the form the app uses.

The library supplies one policy, the [access gate](access-gate.md), for the usual case of screens that need a signed-in user: it can keep a request for later as well as send the navigation to the sign-in screen. The policy below is written by hand, to show what a policy is.

This policy sends every request to the sign-in screen while no user is signed in. It lets a request for the sign-in screen itself go on, and it leaves the metadata of a request it sends there behind, since that was meant for the screen that was asked for.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

bool signedIn = false;
INavigationRequestPolicy policy = new SignInFirst(() => signedIn);
RouterNavigationRequest asked = RouterNavigationRequest.FromRoute(
    new AccountRoute(), NavigationRequestSource.Push);

RouterNavigationRequest sent = await policy.ApplyAsync(
    new NavigationRequestPolicyContext(
        asked, new AccountRoute(), asked.Metadata, NavigationState.Empty, "operation-1"));
RouterNavigationRequest again = await policy.ApplyAsync(
    new NavigationRequestPolicyContext(
        sent, new SignInRoute(), sent.Metadata, NavigationState.Empty, "operation-1"));

signedIn = true;
RouterNavigationRequest allowed = await policy.ApplyAsync(
    new NavigationRequestPolicyContext(
        asked, new AccountRoute(), asked.Metadata, NavigationState.Empty, "operation-1"));

Console.WriteLine(sent.Route);                         // SignInRoute { }
Console.WriteLine(sent.Source);                        // Push
Console.WriteLine(sent.Timestamp == asked.Timestamp);  // True
Console.WriteLine(ReferenceEquals(again, sent));       // True
Console.WriteLine(ReferenceEquals(allowed, asked));    // True

public sealed class SignInFirst(Func<bool> signedIn) : INavigationRequestPolicy
{
    public ValueTask<RouterNavigationRequest> ApplyAsync(
        NavigationRequestPolicyContext context,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(
            signedIn() || context.Route is SignInRoute
                ? context.Request
                : context.Request.WithTarget(new SignInRoute()).WithMetadata(RouteMetadata.Empty));
    }
}

public sealed record SignInRoute : AppRoute;
public sealed record AccountRoute : AppRoute;
```

- **Policies run for a navigation, once its request has been resolved to a route,** in the order the app gave them, and each is given the request as the one before it left it, with the route and the metadata it resolved to. They do not run for a Back, a reconciliation or a refresh: the router resolves no request to a route for those. The context a policy is given is never `null`.
- **The destination is the context's.** A policy reads where the request goes from the `Route` and `Metadata` of the context, not from the request, whose route is `null` when it was made for a URI.
- **A policy returns the request the navigation goes on with,** which is not `null`: the request it was given, to let it go on as it is, or another in its place. The other is usually a copy of the one given with one part or several changed, made with `WithTarget`, `WithMetadata`, `WithDisposition` and `WithWindowId`.
- **A policy sends a request somewhere else by returning it with another target,** such as the sign-in screen: the navigation then goes on to that target, and succeeds if nothing else stops it. **It refuses a request by throwing,** which fails the navigation.
- **A policy that sends a request somewhere else says what metadata goes there.** The metadata of a copy made with `WithTarget` is the metadata the request carried: for a request made for a URI, that is without what the match read from the link, which only the `Metadata` of the context has. So the policy leaves out what was meant for the screen that was asked for, as the example does, and puts in what it wants kept, with `WithMetadata`. The disposition and the window the request named stay as well, unless the policy changes them with `WithDisposition` or `WithWindowId`: a request that asked to replace what is on top still asks for that at the sign-in screen.
- **How the request arrived stays.** The source, the time and the provenance of a request say how it arrived, and a policy must not return a request in which one of them is not equal to that of the request it was given: a navigation that began as a link from outside the app is still one when a policy has sent it to the sign-in screen. They are compared [as a request compares them](requests.md#equal-and-equivalent): the time as an instant, whatever its offset, and the provenance by what it holds. [The copy methods keep all three](requests.md#making-a-request), so a copy made with them keeps this rule. A request made anew, as with `FromRoute`, keeps it only if it is made with the same source, time and provenance. A policy that returns `null`, or a request whose source, time or provenance is not equal to that of the request it was given, fails the navigation.
- **Changing the target redirects.** A request that comes back with another target is a redirect: the navigation starts again with the new request, which the transformers are given, then is resolved to a route, then is given to the policies from the first. So a policy can be given a request that it sent elsewhere, with the route that one resolved to: the example is then given a request for the sign-in screen, and lets it go on. Two targets are the same when both are URIs that are equal [as a request compares URIs](requests.md#equal-and-equivalent), or both are routes that are equal. A URI and a route are never the same target, even where the URI resolves to that route: a policy that returns a request made for a link with the route of the context in its place redirects. Routes are compared with the `Equals` of the app's route, and can be hashed with its `GetHashCode`. Which of two routes is asked is not specified, and an exception one of them throws fails the navigation as one from a policy does.
- **Another change is no redirect.** A request that comes back with the same target and another part changed, such as its disposition, goes to the next policy. Its target is not matched again: the next policy, and the planner after the last, are given the route as it was. The metadata they are given is the changed request's own, for a request made for a route. For a request made for a URI it is what the changed request carries together with what the match read from the link, a value of the request kept over the link's for the same key: so a policy can add an entry there and can put another value in place of one the link gave, and cannot take away an entry that the match read from the link.
- **Redirects are bounded.** A router allows a set number of redirects in one navigation, those of transformers and those of policies counted together. A redirect beyond that number fails the navigation. So does a redirect loop: a redirect to a target that is the same, as targets are compared above, as one the navigation has had before, the target it was asked with included. So a policy must not send a request to a target the navigation has had, and no policy undoes what another did.
- **A policy can do more than return a request,** unlike a transformer: one can keep a request for later before it sends the navigation to the sign-in screen. Whatever it does is done whether or not the navigation then succeeds, since the navigation can still fail or be cancelled after a policy has run, and can be done more than once in one navigation, since a redirect runs the policies again. So a policy must not keep a record of a request as if the navigation had happened, and anything else it does has to be right when the navigation fails after it, and safe to do again.
- **An exception a policy throws fails the navigation,** and the state the app is in does not change. It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once. An exception from the `Equals` of a route or of a metadata value, which [making the context](#what-a-policy-is-given) can call, fails the navigation as well, before the policy that context is for is called.
- **The token is cancelled when the navigation is.** A policy that waits for anything passes it on. A policy that stops because of the token throws `OperationCanceledException`, or returns a task that is cancelled. That ends the navigation as any exception from a policy does: the navigation throws it, and the state does not change. A policy need not look at the token: one that returns a request although the token is cancelled has done nothing wrong.
- **A router calls its policies for one navigation at a time,** one after another, and for as long as a policy runs the state of the router is the current state of the context. The call can come from any thread. A policy that several routers share can be called by them at once. A policy must not start another operation on the router that called it and wait for it: operations run one at a time, so the two would wait for each other forever.

## What a policy is given

A `NavigationRequestPolicyContext` is what a policy is given. The code that runs a navigation makes one for each policy it calls, and a test makes one to call a policy, as the example above does.

| Part | What it is |
| --- | --- |
| `Request` | the [request](requests.md#the-request) as the transformers and the policies before this one left it, which a policy keeps or returns another in place of. It says how the navigation was asked for: its disposition, the window it is for, its source, its provenance and when it was made |
| `Route` | the route the request resolved to: where the navigation goes |
| `Metadata` | the [route metadata](routing.md#route-metadata) that travels with the route |
| `CurrentState` | the [state](navigation-state.md#the-state) the app is in |
| `OperationId` | the id of the operation, which ties together what is recorded of it, such as diagnostics. It is no part of where the navigation goes, and it is the same for every policy of one navigation, however often a redirect runs them |

A policy context carries the same parts as [what a planner is given](planning.md#what-a-planner-is-given), and is checked by the same rules. `Route` and `Metadata` are the destination the request resolved to.

- For a request made for a route, they equal the request's own route and metadata.
- For a request made for a URI, the route is the one the URI matched, or the app's fallback route when it matched none, and the metadata is what the request carried together with whatever the match read from the link, a value of the request kept over the link's for the same key. The request's own `Route` is then `null`, and its `Metadata` has only what it carried.

A context is checked against its request, as far as what a request resolves to can be told without matching it, and one that fails the check cannot be made: the constructor throws.

- For a request made for a route, the route given must equal the request's route, and the metadata given must equal the request's metadata. Otherwise the constructor throws `ArgumentException` whose `ParamName` is `route` or `metadata`.
- For a request made for a URI, the route is not compared, since only matching says which route a link stands for. The metadata given must have every entry the request carried, with an equal value, and can have more; otherwise the constructor throws `ArgumentException` whose `ParamName` is `metadata`.
- A `null` part throws `ArgumentNullException` whose `ParamName` names it: `request`, `route`, `metadata`, `currentState` or `operationId`.
- The operation id is any text that is not empty and not only white space, of any length, kept exactly as given, with any leading or trailing white space. A blank one throws `ArgumentException` whose `ParamName` is `operationId`.
- The arguments are checked in order: the request, the route, the metadata, the current state, the operation id, each wholly before the next, so a route that does not equal the request's is reported before metadata that is `null`.
- The current state can be `NavigationState.Empty`, whose `ActiveWindow` is `null`.
- A context keeps the route and the metadata it was given, not the request's, where they are equal and not the same.
- A context is compared by reference: two contexts made from the same parts are different contexts. Its `ToString` prints only its full type name, and the exceptions its constructor raises contain no part of the context. The constructor compares the route and the metadata given with the request's, asking the request's route whether it equals the one given, which can call the `Equals` of the app's routes and metadata values: an exception one of them throws is not the context's, and propagates unchanged, with whatever its message says. Metadata given as the same collection the request has is accepted without asking its values. Any other collection is compared entry by entry, and a value is asked only where both collections have an entry for the same key: so a value that both hold is asked, and a value whose key the other collection lacks is not. For a request made for a route, two collections with different numbers of entries are not equal, and that is found before any value is asked. The comparison stops at the first entry that decides it, so it need not reach every value.
- A context is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its parts are.
