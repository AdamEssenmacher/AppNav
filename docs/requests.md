# Requests

A navigation request says where to go and how the request arrived. [The path of one navigation](architecture.md#the-path-of-one-navigation) starts with one. For now this page describes two things a request says about itself, its [source](#sources) and its [disposition](#dispositions); the request itself, and the rest of what it carries, arrive with the code that builds them.

Neither is part of where the request goes. The same destination can be asked for from any source and with any disposition, and it is the same route.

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
- `InAppCommand` and `Test` are the sources inside the app: such a request continues from where the user is. Every other source, `Unknown` included, is taken to come from outside, where nothing can be assumed about what the app shows.

## Dispositions

A `RouterNavigationDisposition` says how a request's destination relates to where the app is. It is advice to the planner, which builds the state the navigation leads to.

| Disposition | The destination is |
| --- | --- |
| `Auto` | placed as the planner chooses. It is the default value |
| `Contextual` | added to where the app is, as pushing it onto the current stack does |
| `Canonical` | shown in the shape declared for its route, whatever the app shows now |
| `ReplaceCurrent` | put in place of what is on top, so that going back does not return to what was replaced |

- A planner that follows the source takes `Auto` as `Contextual` for a request from inside the app, `InAppCommand` or `Test`, and as `Canonical` for any other. So a button in the app pushes, and a link from outside opens its destination the same way whatever the user was looking at.
- A request that names another disposition is carried out as it says, whatever its source.

## The numbers of the values

`Unknown` and `Auto` are zero, so a request whose maker says nothing has them. Otherwise the numbers of these values are not a format: nothing in the library stores a source or a disposition by its number, and a new value can be added between two others. Code that stores one should store its name.
