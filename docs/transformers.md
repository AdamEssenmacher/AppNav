# Request transformers

Before a [request](requests.md) is matched to a route, the app's own code can change it. This guide describes the request transformer, which does that, and what it is given. The types are in the `AdamE.AppNav.Policies` namespace.

## The transformer

An `INavigationRequestTransformer` changes a navigation request before it is matched to a route: it rewrites a link that is written in an old way, for example, into the link the route table knows. An app supplies any number of transformers, or none. A transformer is for putting a request into the form the app uses. Whether a request is allowed is for a [request policy](policies.md), which runs once the route is known.

This transformer rewrites the links an app once gave out for an item, `/i/42`, into the ones its route table knows, `/items/42`. It rewrites a relative link, as the app's own code writes one, an absolute link to the app's host, as the platform hands one over, and an absolute link with no host, as a custom-scheme link written `myapp:///i/42` is, and keeps what follows the item in each. It keeps every other request: one made for a route, a link to another host, and a link that is not an old one.

```csharp
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

INavigationRequestTransformer transformer = new OldItemLinks();
RouterNavigationRequest old = RouterNavigationRequest.FromUri(
    new Uri("https://shop.example/i/42?ref=mail"), NavigationRequestSource.AppLink);

RouterNavigationRequest rewritten = await transformer.TransformAsync(
    new NavigationRequestTransformContext(old, NavigationState.Empty, "operation-1"));
RouterNavigationRequest kept = await transformer.TransformAsync(
    new NavigationRequestTransformContext(rewritten, NavigationState.Empty, "operation-1"));
RouterNavigationRequest relative = await transformer.TransformAsync(
    new NavigationRequestTransformContext(
        old.WithTarget(new Uri("/i/42", UriKind.Relative)), NavigationState.Empty, "operation-1"));
RouterNavigationRequest custom = await transformer.TransformAsync(
    new NavigationRequestTransformContext(
        old.WithTarget(new Uri("myapp:///i/42")), NavigationState.Empty, "operation-1"));

Console.WriteLine(rewritten.Uri);                         // https://shop.example/items/42?ref=mail
Console.WriteLine(rewritten.Source);                      // AppLink
Console.WriteLine(rewritten.Timestamp == old.Timestamp);  // True
Console.WriteLine(ReferenceEquals(kept, rewritten));      // True
Console.WriteLine(relative.Uri);                          // /items/42
Console.WriteLine(custom.Uri);                            // myapp:///items/42

public sealed class OldItemLinks : INavigationRequestTransformer
{
    private const string Host = "shop.example";
    private const string OldPrefix = "/i/";

    public ValueTask<RouterNavigationRequest> TransformAsync(
        NavigationRequestTransformContext context,
        CancellationToken cancellationToken = default)
    {
        RouterNavigationRequest request = context.Request;
        if (request.Uri is not { } uri
            || (uri.IsAbsoluteUri
                && uri.Host.Length > 0
                && !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase)))
        {
            return ValueTask.FromResult(request);
        }

        // The path of the link with what follows it: for an absolute link, all that comes after the host.
        string link = uri.IsAbsoluteUri
            ? uri.GetComponents(UriComponents.PathAndQuery | UriComponents.Fragment, UriFormat.UriEscaped)
            : uri.OriginalString;
        if (!link.StartsWith(OldPrefix, StringComparison.Ordinal))
            return ValueTask.FromResult(request);

        string known = "/items/" + link[OldPrefix.Length..];
        return ValueTask.FromResult(request.WithTarget(
            uri.IsAbsoluteUri ? new Uri(uri, known) : new Uri(known, UriKind.Relative)));
    }
}
```

- **Transformers run for a navigation, before its request is matched,** in the order the app gave them, and each is given the request as the one before it left it. They do not run for a Back, a reconciliation or a refresh: the router resolves no request to a route for those. A transformer knows no route for a request made for a URI: it reads the `Uri` or the `Route` of the request, of which exactly one is not `null`. The context it is given is never `null`.
- **A transformer returns the request the navigation goes on with,** which is not `null`: the request it was given, to keep it, or another in its place. The other is usually a copy of the one given with one part or several changed, made with `WithTarget`, `WithMetadata`, `WithDisposition` and `WithWindowId`.
- **How the request arrived stays.** The source, the time and the provenance of a request say how it arrived, and a transformer must not return a request in which one of them is not equal to that of the request it was given. They are compared [as a request compares them](requests.md#equal-and-equivalent): the time as an instant, whatever its offset, and the provenance by what it holds. [The copy methods keep all three](requests.md#making-a-request), so a copy made with them keeps this rule. A request made anew, as with `FromUri`, keeps it only if it is made with the same source, time and provenance. So a rewrite does not record the link it replaced: the `OriginalUri` of a [provenance](requests.md#provenance) is what the code that received the link put there, and a request that arrived without one has none after a rewrite. A transformer that returns `null`, or a request whose source, time or provenance is not equal to that of the request it was given, fails the navigation.
- **Changing the target redirects.** A request that comes back with another target is a redirect: the transformers run again from the first, on the new request. Two targets are the same when both are URIs that are equal [as a request compares URIs](requests.md#equal-and-equivalent), or both are routes that are equal. A URI and a route are never the same target, even where the URI resolves to that route. Routes are compared with the `Equals` of the app's route, and can be hashed with its `GetHashCode`. Which of two routes is asked is not specified, and an exception one of them throws fails the navigation as one from a transformer does. A request that comes back with the same target and another part changed, such as its metadata, is no redirect: the next transformer is given it.
- **Redirects are bounded.** A router allows a set number of redirects in one navigation, those of transformers and those of request policies counted together. A redirect beyond that number fails the navigation. So does a redirect loop: a redirect to a target that is the same, as targets are compared above, as one the navigation has had before, the target it was asked with included.
- **What an app's transformers rewrite has to come to rest.** A transformer that is given a request whose target it produced leaves the target as it is, and no transformer undoes what another did. The example keeps a link to `/items/42`, which is why the second call returns the request it was given.
- **A transformer changes nothing but the request.** The navigation can still fail or be cancelled after it, and it can run more than once for one navigation. So a transformer must not keep a record of a request as if the navigation had happened, and must not change the app's state as a side effect.
- **An exception a transformer throws fails the navigation,** and the state the app is in does not change. It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once.
- **The token is cancelled when the navigation is.** A transformer that waits for anything passes it on. A transformer that stops because of the token throws `OperationCanceledException`, or returns a task that is cancelled. That ends the navigation as any exception from a transformer does: the navigation throws it, and the state does not change. A transformer need not look at the token: one that returns a request although the token is cancelled has done nothing wrong.
- **A router calls its transformers for one navigation at a time,** one after another, and for as long as a transformer runs the state of the router is the current state of the context. The call can come from any thread. A transformer that several routers share can be called by them at once. A transformer must not start another operation on the router that called it and wait for it: operations run one at a time, so the two would wait for each other forever.

## What a transformer is given

A `NavigationRequestTransformContext` is what a transformer is given. The code that runs a navigation makes one for each transformer it calls, and a test makes one to call a transformer, as the example above does.

| Part | What it is |
| --- | --- |
| `Request` | the [request](requests.md#the-request) as it now is, which a transformer keeps or returns another in place of |
| `CurrentState` | the [state](navigation-state.md#the-state) the app is in |
| `OperationId` | the id of the operation, which ties together what is recorded of it, such as diagnostics. It is no part of where the navigation goes |

- `Request` is the request as the transformers before this one left it, which for the first is the request the navigation was asked with, or the one a redirect put in its place. It has not been matched: for a request made for a URI there is no route yet, and its metadata has only what it carried, without what a match reads from the link.
- The operation id is the same for every transformer of one navigation, however often a redirect runs them.
- A `null` part throws `ArgumentNullException` whose `ParamName` names it: `request`, `currentState` or `operationId`.
- The operation id is any text that is not empty and not only white space, of any length, kept exactly as given, with any leading or trailing white space. A blank one throws `ArgumentException` whose `ParamName` is `operationId`.
- The arguments are checked in order: the request, the current state, the operation id.
- The current state can be `NavigationState.Empty`, whose `ActiveWindow` is `null`.
- A context is compared by reference: two contexts made from the same parts are different contexts. Its `ToString` prints only its full type name, the exceptions its constructor raises contain no part of the context, the operation id included, and the constructor calls no code of the app: it neither compares, hashes nor prints the request, the state or anything they hold.
- A context is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its parts are.
