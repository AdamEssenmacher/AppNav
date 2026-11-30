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

## The numbers of the values

`Unknown` and `Auto` are zero, so a request whose maker says nothing has them. The numbers of these values are not a storage format: nothing in the library stores a source or a disposition by its number, and code that stores one should store its name. The numbers are still fixed once released, because a value is compiled into the code that uses it: a new value takes a number that none has had, and none is renumbered.
