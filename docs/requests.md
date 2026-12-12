# Requests

A navigation request says where to go, how the request arrived and how it is to be carried out. [The path of one navigation](architecture.md#the-path-of-one-navigation) starts with one. This page describes [the request](#the-request) and three things it says about itself: its [source](#sources), its [disposition](#dispositions) and its [provenance](#provenance), and then [the store](#keeping-requests-for-later) that keeps requests that cannot be carried out yet.

## The request

A `RouterNavigationRequest` is one request to navigate. It has exactly one target, a URI or a route, the metadata that travels with it, the parts that say how it arrived, which are its source, its time and its provenance, and the parts that say how it is to be carried out, which are its disposition and its window.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Requests;

RouteMetadataKey<string> campaign = new("campaign");

// A button in the app.
RouterNavigationRequest tapped = RouterNavigationRequest.FromRoute(
    new ItemRoute(42),
    NavigationRequestSource.InAppCommand);

// A link the platform handed to the app.
RouterNavigationRequest linked = RouterNavigationRequest.FromUri(
    new Uri("https://example.com/items/42?campaign=spring"),
    NavigationRequestSource.AppLink,
    provenance: new NavigationRequestProvenance(provider: "universal-link"));

// A route with its metadata, as a notification handler has it.
RouterNavigationRequest notified = RouterNavigationRequest.FromRouteRequest(
    new AppRouteRequest(new ItemRoute(42)).WithMetadata(campaign, "spring"),
    NavigationRequestSource.Push,
    RouterNavigationDisposition.Canonical);

Console.WriteLine(tapped.Route);                   // ItemRoute { Id = 42 }
Console.WriteLine(tapped.Uri is null);             // True
Console.WriteLine(linked.Route is null);           // True
Console.WriteLine(notified.Metadata.Count);        // 1
Console.WriteLine(tapped.Disposition);             // Auto
Console.WriteLine(tapped.WindowId is null);        // True: the active window
Console.WriteLine(tapped);                         // AdamE.AppNav.Requests.RouterNavigationRequest

public sealed record ItemRoute(int Id) : AppRoute;
```

| Part | What it says |
| --- | --- |
| `Uri` or `Route` | where to go: exactly one of them, and the other is `null` |
| `Metadata` | the [route metadata](routing.md#route-metadata) that travels with the request; empty when none was given |
| `Source` | where the request came from, as [Sources](#sources) describes |
| `Disposition` | how the destination relates to where the app is, as [Dispositions](#dispositions) describes; `Auto` unless given |
| `WindowId` | the id of the window the request is for, or `null` for the active window |
| `Provenance` | what is known of how the request reached the app, as [Provenance](#provenance) describes, or `null` |
| `Timestamp` | when the request was made |

Only the target says where the request asks to go. Requests that differ in anything else ask for the same destination. Where a navigation ends can still differ: a [request transformer](transformers.md) or a [request policy](policies.md) can send a request elsewhere by any part of it, as a policy that sends a link from outside the app to sign in first does.

### Making a request

- `FromRoute(route, source)` makes a request for a route, `FromUri(uri, source)` one for a URI, absolute or relative, which the route table matches to find the route, and `FromRouteRequest(routeRequest, source)` one for the route and the metadata of an [`AppRouteRequest`](routing.md#route-requests). Each takes the other parts as optional arguments.
- A `null` target throws `ArgumentNullException`. A source or a disposition that is not a value of its type throws `ArgumentOutOfRangeException`. A window id that is empty or only white space throws `ArgumentException`: `null` is how the active window is written. The target is checked first, then the source, the disposition and the window id.
- `timestamp` is when the request was made. Left out, the request is stamped with the time it is made, in UTC, read from `TimeProvider.System`. Give it for a request whose time is known: a test gives a fixed one, and a request read back from storage keeps the one it was stored with.
- A request is a class, not a record, so there is no `with` expression. `WithTarget(uri)`, `WithTarget(route)`, `WithMetadata(metadata)`, `WithDisposition(disposition)` and `WithWindowId(windowId)` each return a copy with that part changed and every other part kept, the time included. No copy method changes a request's source, time or provenance: they say how it arrived, and that does not change.

### One collection of metadata

A request has one `Metadata`, whichever its target, and it is the same typed [route metadata](routing.md#route-metadata) that an `AppRouteRequest` carries.

- For a route, it is the metadata of the `AppRouteRequest` the request was made from, or the metadata passed to `FromRoute`.
- For a URI, it is metadata given beside the link by the code that received it. The route table can read more from the link's query when it matches the link, for the keys it declares. Where both have a value for the same key, the value given with the request is the one kept: the code that made the request said it, and a link can say anything.

An `AppRouteRequest` is a route with its metadata, which is what a link stands for: the route table writes one as a link and reads one back. A `RouterNavigationRequest` is one act of navigating, to a route with its metadata or to a link that stands for one, with how that act arrived and how it is to be carried out.

### Equal and equivalent

- Two requests are equal when every part is equal, the time included. Equal requests have equal hash codes, and `==` and `!=` agree with `Equals`.
- Two requests made at different times for the same thing are not equal, but they are equivalent: `IsEquivalentTo` compares every part but the time, and `RouterNavigationRequest.EquivalenceComparer` is an `IEqualityComparer` that does the same, for a set or a dictionary that keeps one of each request whenever it was made. It compares requests as they are held in memory; [a store that keeps less of a request](#keeping-requests-for-later) compares what it keeps.
- The time is compared as an instant, so the same moment written with another offset is the same time.
- A URI is compared by the text it was made from, its `OriginalString`, ordinally and case-sensitively, and by whether it is absolute, as a [provenance](#provenance) compares its own. So links that differ only in a fragment, in user information or in the case of the host are different requests, although `System.Uri` calls them equal.
- A route is compared as the route compares, and the metadata as [route metadata](routing.md#route-metadata) compares.

A link, a route and metadata can carry values that are private to the user. So a request's `ToString` prints only its full type name, and the messages of the exceptions the request's own methods raise contain no part of a request. Comparing and hashing a request calls the `Equals` and `GetHashCode` of its route and of the values of its metadata, which are the app's code: an exception one of them throws is not the request's, and propagates unchanged, with whatever its message says, as it does from putting a request in a set.

## Sources

A `NavigationRequestSource` identifies the origin of a navigation request or a host operation.

| Source | Origin |
| --- | --- |
| `Unknown` | somewhere the caller did not name. It is the default value |
| `InAppCommand` | the app's own code or UI, as when the user taps a button |
| `AppLink` | a link the platform handed to the app: an app link, a universal link or a custom-scheme deep link |
| `Push` | the user acting on a push notification |
| `QrCode` | a scanned QR code |
| `Test` | a test or a test helper |
| `HostReconciliation` | a [presenter report](router.md#presenter-reports) of a change the surface already shows, such as a swipe back |
| `HostBack` | a Back the host asks the router to plan from the current state |

- The app names the source of each request it makes. The router reserves `HostReconciliation` and `HostBack` for recording host operations. Neither operation creates a `RouterNavigationRequest`. Supplying either source to `NavigateAsync` throws `ArgumentException`.
- The source is for the code that decides what to do with a request. A policy can treat a link from outside the app differently from a command inside it, and diagnostics and history record it.
- The sources fall into three groups. `InAppCommand` and `Test` are inside the app: such a request continues from where the user is. `Unknown`, `AppLink`, `Push` and `QrCode` are outside it, where nothing can be assumed about what the app shows. Leave the two host sources out of both groups.

## Dispositions

A `RouterNavigationDisposition` says how a request's destination relates to where the app is. It is advice to the planner, which builds the state the navigation leads to.

| Disposition | The destination is |
| --- | --- |
| `Auto` | placed as the planner chooses. It is the default value |
| `Contextual` | added to where the app is, as pushing it onto the current stack does |
| `Canonical` | shown in the shape declared for its route, whatever the app shows now |
| `ReplaceCurrent` | put in place of what is on top, so that going back does not return to what was replaced |

- A planner that follows the source takes `Auto` as `Contextual` for a request from inside the app, `InAppCommand` or `Test`, and as `Canonical` for one from outside, `Unknown`, `AppLink`, `Push` or `QrCode`. So a button in the app pushes, and a link from outside opens its destination the same way whatever the user was looking at. Reconciliation and host Back use no disposition.
- The source does not change a disposition that a request names: `Contextual`, `Canonical` and `ReplaceCurrent` mean the same from any source. A planner can still fall back. The standard planner asks for the canonical state, and marks the plan as a fallback, when a request that asks for a contextual state cannot be carried out so, as when it targets a window that is not the active one. That holds for `Contextual`, for `ReplaceCurrent`, and for an `Auto` that the planner took as `Contextual`; [The fallback](navigation-models.md#the-fallback) describes it, and [Contextual fallback](planning.md#contextual-fallback) how a plan says so.

## Provenance

A `NavigationRequestProvenance` is what is known of how a request reached the app. The source says what kind of thing sent the request; the provenance says which one, and what it said. The code that receives a request from outside the app, from a link, a notification or an SDK, is the one that knows these things, and gives as many of them as it knows.

```csharp
using AdamE.AppNav.Requests;

NavigationRequestProvenance provenance = new(
    provider: "branch",
    originalUri: new Uri("https://links.example.com/a/b7Xk"),
    correlationId: "click-7",
    isColdStart: true,
    attributes: new Dictionary<string, string> { ["channel"] = "email" });

Console.WriteLine(provenance.Provider);                 // branch
Console.WriteLine(provenance.ReferrerUri is null);      // True: not given, so not known
Console.WriteLine(provenance.Attributes["channel"]);    // email
Console.WriteLine(provenance);                          // AdamE.AppNav.Requests.NavigationRequestProvenance
```

| Part | What it says |
| --- | --- |
| `Provider` | the name of what delivered the request, such as `branch`, `firebase-push` or `qr-scanner`: a stable name the app chooses |
| `OriginalUri` | the URI the request arrived as, before anything rewrote it |
| `ReferrerUri` | the URI of what referred the user to the app, when the provider gives one that can be relied on |
| `CorrelationId` | an id that ties the request to the event that caused it, such as the id of a notification or of a click |
| `IsColdStart` | whether the request arrived as the app was starting |
| `Attributes` | anything else the provider says, as names and values |

- Every part is optional, and a part that is not given is `null`, or empty for the attributes. Nothing is guessed: `IsColdStart` is `null`, not `false`, when the code that received the request cannot tell.
- Provenance is context for the code that decides what to do with a request, and for diagnostics. It is never read to find the request's route.
- A provider and a correlation id are kept exactly as given. One that is empty or only white space throws `ArgumentException`, whose `ParamName` is `provider` or `correlationId`: pass `null` for what is not known.
- The URIs can be absolute or relative, and are kept as given.
- The attributes have distinct names, compared ordinally and case-sensitively, and no `null` name or value; a name can be the empty string, and so can a value. A `null` name or value, or a name given twice, throws `ArgumentException` whose `ParamName` is `attributes`. Leave out an attribute that has no value. They are enumerated once and copied, and `Attributes` cannot be changed.
- The URIs, the correlation id and the attributes can carry values that are private to the user, such as a token in a link. So `ToString` prints only the full type name, and the messages of the `ArgumentException`s the constructor raises never contain a name or a value: they name an attribute by its position, counted from zero. An exception that the collection of attributes throws while it is enumerated is not the constructor's: it propagates unchanged, with whatever its message says, so a lazy sequence that fails on a value can quote it. Do not put a secret in an attribute.
- Two provenances are equal when every part is equal: the provider, the correlation id and the attributes compared ordinally and case-sensitively, the attributes in any order, and each URI by the text it was made from, its `OriginalString`, compared ordinally and case-sensitively, and by whether it is absolute. A provenance records a link as it arrived, so `https://example.com/p#a` and `https://example.com/p#b` are different, as are links that differ only in user information or in the case of the host, although `System.Uri` itself calls each pair equal. Equal provenances have equal hash codes, and `==` and `!=` agree with `Equals`.
- A provenance is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads.

## Keeping requests for later

Some requests cannot be carried out when they arrive: a link opened before the user has signed in, for example. An `IDeferredNavigationRequestStore` keeps such requests so that they can be replayed later, and `InMemoryDeferredNavigationRequestStore` is one that keeps them in memory for as long as the app runs. The [access gate](access-gate.md) is a request policy that puts a request in the store when the app decides it has to wait.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Requests;

InMemoryDeferredNavigationRequestStore store = new();

await store.EnqueueAsync(RouterNavigationRequest.FromRoute(new ItemRoute(1), NavigationRequestSource.AppLink));
await store.EnqueueAsync(RouterNavigationRequest.FromRoute(new ItemRoute(2), NavigationRequestSource.Push));
await store.EnqueueAsync(RouterNavigationRequest.FromRoute(new ItemRoute(1), NavigationRequestSource.AppLink));

await DeferredNavigationRequestReplayer.ReplayAsync(store, OpenItemAsync); // Displays item 1, then item 2.
Console.WriteLine(await store.HasDeferredRequestsAsync());                 // False

// This console app displays each item as a line of text.
static ValueTask<bool> OpenItemAsync(RouterNavigationRequest request, CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    if (request.Route is not ItemRoute item)
        return ValueTask.FromResult(false);

    Console.WriteLine($"Item {item.Id}");
    return ValueTask.FromResult(true);
}

public sealed record ItemRoute(int Id) : AppRoute;
```

Call `DeferredNavigationRequestReplayer.ReplayAsync` when the app is ready, for example after sign-in. It takes one lease. Before each request, the replayer checks the caller's cancellation token and throws `OperationCanceledException` if it is cancelled. It then checks the lease immediately before navigation. If a clear has invalidated the lease, replay stops. Otherwise, the replayer calls the app's navigation callback with the request and the token. A clear between the lease check and the callback still allows that one navigation to start. Even when replay starts on the UI thread, the callback can run on another thread, so dispatch any work that touches UI controls to the UI thread.

Return `true` when navigation succeeds, including a successful redirect. The replayer waits for acknowledgement before attempting the next entry. Return `false` to leave the entry queued and continue with the next request. An exception from navigation or acknowledgement stops replay. If replay fails or is cancelled while it holds the lease, the caller receives the original exception when disposal succeeds, or the disposal exception when disposal fails. The next replay can retry any entry still queued, including one whose navigation succeeded before its acknowledgement was cancelled.

Every store keeps these rules:

- **First in, first out.** Requests are replayed in the order they were enqueued.
- **One of each.** Enqueueing a request the store already holds keeps one, so deferring the same request again does not make the queue grow. Whether two requests are the same is judged on what the store keeps of them. The in-memory store keeps whole requests, so it compares with `RouterNavigationRequest.EquivalenceComparer`, every part but the time, and keeps the one enqueued first. A store that keeps less of a request, as one that writes requests to disk can, compares what it keeps, so that a request read back and a repeat of it are the same.
- **One replay at a time.** `AcquireReplayLeaseAsync` gives a lease with the requests then in the store, and waits while another lease is held. Requests enqueued while a lease is held are kept, but are not part of that lease. Dispose the lease to let the next replay begin. A lease is not reentrant: the wait for one ends only when the lease that is held is disposed or the token is cancelled, so code that a replay runs, such as a handler of a replayed navigation that starts a replay of its own, must not await another lease, or both wait forever. A lease that is never disposed keeps every later replay waiting. When several callers wait, which of them gets the next lease is not specified.
- **At least once.** Taking a lease removes nothing. A request stays in the store until its lease acknowledges it, with `AcknowledgeAsync` and its position in `Requests`, so one that was replayed and not acknowledged is replayed again. How long a request is kept is as long as the store's storage lasts. A store that writes requests somewhere durable keeps them through the end of the process, and replays again a request whose acknowledgement the process did not live to make. The in-memory store loses every request when the process ends.
- **Deferred again.** A request enqueued while a lease holds the same request, and that leased request is still in the queue, as one that is replayed and deferred once more is, counts as a new deferral, and is the one exception to keeping the request the store already holds. The new request takes the leased one's place in the queue, so the order of the queue does not change, acknowledging the leased one does not remove it, and it is there for the next replay. That happens once for a leased request: the request now in its place was not given to the lease, so a further repeat during the same lease is an ordinary repeat, and the store keeps the first new deferral. When the leased request has already been acknowledged, the store no longer holds it, so a repeat is added after the others like any new request.
- **Clearing.** `ClearAsync` removes every request, at any time. If you acquire a replay lease directly, check `lease.IsInvalidated` immediately before each navigation. A result of `true` ends this replay. A result of `false` admits that one request. Its navigation can start even if `ClearAsync` completes between the check and the call to navigate. After the clear, every check on that lease returns `true`. An acknowledgement through the old lease applies only to its original queue entry, so an equivalent request enqueued after the clear stays queued.

A lease's `Requests` never changes while the lease is held, so a position in it keeps naming the same request. Acknowledging does nothing for a request that is already gone: acknowledged before, removed by a clear, or deferred again. A position that is not in the list throws `ArgumentOutOfRangeException`, and acknowledging through a disposed lease throws `ObjectDisposedException` and removes nothing, even when the disposal and the acknowledgement are made at once. Disposing a lease more than once does nothing more.

Every method of a store, and every member of a lease, can be called from any thread, and at once: positions of a lease can be acknowledged from several threads, and a lease can be disposed while one is. In the in-memory store the wait for another lease is asynchronous and holds no thread, and every other call takes one lock for a short time; `EnqueueAsync` compares requests under it, which runs the equality of the app's routes and metadata values, so keep that equality quick and free of locks of its own. Every method of a store, and `AcknowledgeAsync` of a lease, takes a `CancellationToken`: one that is already cancelled cancels the call, which then changes nothing, with no request added, removed or cleared and no lease taken, and awaiting it throws `OperationCanceledException`. The wait for another lease can be cancelled. `HasDeferredRequestsAsync` counts the requests of a lease that is held until they are acknowledged, and once a lease reports `IsInvalidated` it keeps reporting it. A `null` request throws `ArgumentNullException`.

The in-memory store bounds neither how many requests it holds nor how long it holds them: the app decides what to defer and when to clear. Its requests do not survive the end of the process. The host supplies durable storage when requests must survive a restart.

### Durable request snapshots

Use `DeferredNavigationRequestSerializer` to write one request at a time. The host still owns the queue, lease and acknowledgement rules above. To check for repeats, compare the requests restored from snapshots with `RouterNavigationRequest.EquivalenceComparer`. Comparing JSON would count a change in timestamp as a new deferral.

```csharp
var campaign = new RouteMetadataKey<string>("campaign");
var selection = DeferredNavigationMetadata.Empty.WithPersistentKey(campaign);
var serializer = new DeferredNavigationRequestSerializer(routes, selection);

string snapshot = serializer.Serialize(request);
RouterNavigationRequest restored = serializer.Deserialize(snapshot);
```

The in-memory store keeps the whole request. For snapshots, metadata has two lifetimes. By default every key lives only in memory. Each call to `WithPersistentKey` returns a new selection that also keeps that exact name and type across restarts. The original selection stays unchanged. Use the same selection for writing and reading. A key removed from the selection is ignored on read, so rewrite or delete old snapshots to erase its stored value.

The serializer matches a link and merges its declared query metadata with the request's own entries, giving the latter precedence. It then formats the route alone, just as it does for a typed request. For example, a link to `https://example.org/products/42?campaign=spring&extra=1#details` can become `/products/42` with a separate `campaign` entry if the table declares that key and the selection keeps it. A route's own formatted query values are part of its identity and always survive. Treat the route identity, window ID, provider and selected values as potentially private.

An unmatched link cannot use a fallback here. Invalid links, routes without formats and formats that fail to match back to an equal route with no query metadata cannot be stored. Reading checks the current table too. Restored requests always target a canonical relative URI. Policies that rely on the original host or provenance must account for that loss of context.

Version 1 is a JSON object with eight required members.

| Member | Stored value |
| --- | --- |
| `version` | The number `1` |
| `target` | Canonical relative URI from `RouteTable.Format(route)` |
| `source`, `disposition` | Exact enum names |
| `windowId`, `provider` | Strings or `null`. Only the provider name survives from provenance. Without a provider the restored provenance is `null` |
| `timestamp` | Invariant round-trip `O` text with seven fractional digits and the original numeric offset. UTC requires `+00:00`. A missing offset, `Z` and `-00:00` are rejected |
| `metadata` | An object with names such as `int:step` and string values in the built-in route format |

The first colon separates the type from the case-sensitive key name. Version 1 supports `string`, `bool`, `Guid`, `decimal`, finite `float` and `double`, `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long` and `ulong`. Only a key selected by the host can read a value. No snapshot can name a CLR type to construct.

`Deserialize` throws `FormatException` for unsupported versions, missing, extra or duplicate fields, invalid selected values and targets that are no longer canonical. Application route functions can also throw. Use trusted storage, protect its contents from disclosure or modification and bound the input size before reading. Deserialization runs application route functions and restores the recorded request source. Recheck access on replay and clear pending requests when the user changes.

### Replay through the router after a restart

Use the same store for the [access gate](access-gate.md) and replay. For a durable queue, have the store call `Serialize` inside `EnqueueAsync` and commit the entry before returning. Waiting until shutdown to save an in-memory queue would lose requests on a crash. On restart, call `Deserialize` with the current route table and key selection to supply the requests of a lease in queue order. If a snapshot is invalid, handle it in the store before replay, for example by setting it aside for migration.

The host supplies `store`, `evaluator`, `routes`, `planner` and `presenter`. Keep the [router](router.md) alive for the surface's lifetime. Start replay after the current user's access is known, outside any operation the router is running.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;

var gate = new AccessGateNavigationPolicy(evaluator, store);
await using var router = RouterNavigatorFactory.Create(routes, planner, presenter,
    new RouterNavigatorFactoryOptions { RequestPolicies = [gate] });

await DeferredNavigationRequestReplayer.ReplayAsync(store, async (request, token) =>
{
    await router.NavigateAsync(request, token);
    return true;
}, cancellationToken);
```

The router matches the restored URI and checks access again. A successful redirect to sign-in also returns `true` here. For `DeferAndRedirect`, the gate has already queued a new deferral. Give that entry a fresh identity even when it replaces an equivalent request in place. Acknowledge only the identity held by the lease, so the replacement survives. With a plain `Redirect` there is no replacement.

If presentation fails, the exception stops replay and the entry stays queued. Retry when the surface is ready. A crash after presentation but before acknowledgement can also lead to a retry, so make repeated navigation safe.

## The numbers of the values

`Unknown` and `Auto` are zero, so a request whose maker says nothing has them. The numbers of these values are not a storage format: nothing in the library stores a source or a disposition by its number, and code that stores one should store its name. The numbers are still fixed once released, because a value is compiled into the code that uses it: a new value takes a number that none has had, and none is renumbered.
