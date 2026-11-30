# Requests

A navigation request says where to go and how the request arrived. [The path of one navigation](architecture.md#the-path-of-one-navigation) starts with one. For now this page describes three things a request says about itself, its [source](#sources), its [disposition](#dispositions) and its [provenance](#provenance); the request itself, and the rest of what it carries, arrive with the code that builds them.

None of them is part of where the request goes. The same destination can be asked for from any source, with any disposition and any provenance, and it is the same route.

## Sources

A `NavigationRequestSource` says where a request came from.

| Source | The request came from |
| --- | --- |
| `Unknown` | somewhere the caller did not name. It is the default value |
| `InAppCommand` | the app's own code or UI, as when the user taps a button |
| `AppLink` | a link the platform handed to the app: an app link, a universal link or a custom-scheme deep link |
| `Push` | the user acting on a push notification |
| `QrCode` | a scanned QR code |
| `Test` | a test or a test helper |
| `HostReconciliation` | the router, taking in a change the user made directly on the navigation surface, such as a swipe back, which the host already shows |
| `HostBack` | the router, for a Back that the host started, such as a system Back gesture |

- The app names the source of each request it makes. `HostReconciliation` and `HostBack` are for the requests the router makes itself.
- The source is for the code that decides what to do with a request. A policy can treat a link from outside the app differently from a command inside it, and diagnostics and history record it.
- The sources fall into three groups. `InAppCommand` and `Test` are inside the app: such a request continues from where the user is. `Unknown`, `AppLink`, `Push` and `QrCode` are outside it, where nothing can be assumed about what the app shows. `HostReconciliation` and `HostBack` are neither: the router makes those requests for an operation that already has its state, the one the host shows or the one a Back is planned from, so code that tells inside from outside should leave them out of both.

## Dispositions

A `RouterNavigationDisposition` says how a request's destination relates to where the app is. It is advice to the planner, which builds the state the navigation leads to.

| Disposition | The destination is |
| --- | --- |
| `Auto` | placed as the planner chooses. It is the default value |
| `Contextual` | added to where the app is, as pushing it onto the current stack does |
| `Canonical` | shown in the shape declared for its route, whatever the app shows now |
| `ReplaceCurrent` | put in place of what is on top, so that going back does not return to what was replaced |

- A planner that follows the source takes `Auto` as `Contextual` for a request from inside the app, `InAppCommand` or `Test`, and as `Canonical` for one from outside, `Unknown`, `AppLink`, `Push` or `QrCode`. So a button in the app pushes, and a link from outside opens its destination the same way whatever the user was looking at. The requests the router makes itself are not planned from a disposition.
- The source does not change a disposition that a request names: `Contextual`, `Canonical` and `ReplaceCurrent` mean the same from any source. A planner can still fall back. The standard planner builds the canonical state, and marks the plan as a fallback, when a `Contextual` or `ReplaceCurrent` request cannot be carried out as it says, as when it targets a window that is not the active one; [the path of one navigation](architecture.md#the-path-of-one-navigation) describes it.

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

## The numbers of the values

`Unknown` and `Auto` are zero, so a request whose maker says nothing has them. The numbers of these values are not a storage format: nothing in the library stores a source or a disposition by its number, and code that stores one should store its name. The numbers are still fixed once released, because a value is compiled into the code that uses it: a new value takes a number that none has had, and none is renumbered.
