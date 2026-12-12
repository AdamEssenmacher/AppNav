# Architecture

> **Status:** this page describes the design AppNav is being built to. The code arrives in small pull requests in the order set out in the [roadmap](roadmap.md), and until a part has landed, the types named here do not exist yet. Type names are the planned ones and may change before they ship. Sections will link to code as it lands.

## The central idea

AppNav treats navigation as durable logical state, not as a sequence of page operations.

A **route** is a typed value that names a destination in application terms, such as `InventoryItemRoute(itemId)`. It is not a page, a view model or a command. Routes derive from `AppRoute`, and a **route table** maps each route type to a URI template, for matching and formatting.

**Navigation state** (`NavigationState`) is an immutable tree of windows, stacks, branch hosts (such as tabs), split layouts (two destinations side by side) and modals whose leaves are **route entries**: one occurrence of a route, with a stable ID that is used once in the whole state. When a state has windows, exactly one of them is the active window. It holds no pages, controls or view models. The [navigation state guide](navigation-state.md) describes each part and its rules.

The **router** (`IRouterNavigator`) owns the current navigation state. Every change to it, whether from a request, a Back or the user acting on native UI, goes through the router, which commits a new state only after the presenter has shown it.

The **host** is the application code that owns the native UI: its windows, lifecycle and platform events. A **presenter** (`INavigationPresenter`) shows navigation state on the host's **navigation surface**, the part of the native UI that the presenter alone drives, made of **native artifacts** such as views. Native artifacts are disposable: they can be torn down and recreated from the current state without a new navigation or a change to history.

## The path of one navigation

The internal `NavigationRequestPipeline` runs steps 2 through 4. It takes a request, the current state and a diagnostic operation, and returns the final request with its resolved route and metadata. The [router](router.md) takes this result through planning, presentation and commit.

The pipeline checks for cancellation before resolution and before returning the result. It also checks before building each transformer or policy context and again after building a policy context, before the policy's [start event](diagnostics.md#transformer-and-policy-events). If an observer cancels during either kind of start event, the transformer or policy still runs with the cancelled token. After each valid return, the pipeline records completion and checks for cancellation before comparing targets.

```mermaid
flowchart TD
    R[Request] --> T[Transform]
    T --> M[Resolve target]
    M --> P[Policies]
    P --> L[Plan]
    L --> A[Present]
    A -->|success| C[Commit state and history]
    T -. redirect .-> T
    P -. redirect .-> T
    T -->|error, cancellation, redirect limit or loop| F[State and history unchanged]
    M -->|no match without fallback, invalid value or error| F
    P -->|error, cancellation, redirect limit or loop| F
    L -->|error or cancellation| F
    A -->|failure or cancellation| F
```

1. **Request.** Every navigation is a `RouterNavigationRequest`: exactly one target, a URI or a typed route, with request metadata, plus how it arrived and how it is to be carried out. How it arrived is its **source**, such as an in-app command, an app link, a push notification, a QR code or a test; a timestamp; and optional **provenance**, provider-specific context such as the original URI and a correlation ID. How it is to be carried out is its **disposition** (step 5) and an optional target window. None of this is part of the destination's identity. A route target carries its metadata with it, as an `AppRouteRequest` does: an `AppRouteRequest` is a route with its metadata, which the route table writes as a link and reads back, and a `RouterNavigationRequest` is one navigation to such a route, or to a link that stands for one, with how it arrived and how it is to be carried out. A request has one collection of metadata, the typed route metadata, whichever its target; for a URI target it is combined with what the match reads from the link's query, and a value given with the request is kept over the link's for the same key. The [requests guide](requests.md) describes each part.
2. **Transform.** Request transformers (`INavigationRequestTransformer`) can normalize or replace the target, for example rewriting an outdated URI. They run in the order the application gave them, and each keeps the request or returns another in its place, usually a copy of it with a part changed. A change of target is a redirect, which runs the transformers again from the first; any other change goes on to the next transformer. Redirects are bounded, as step 4 describes. A transformer must keep the source, the time and the provenance of the request, which say how it arrived: one that returns no request, or a request in which one of those is not equal to the given request's, fails the navigation. The [transformers guide](transformers.md) describes the transformer and what it is given.
3. **Resolve the target.** The internal resolver takes the request as the transformers left it. A typed route goes straight through with its request metadata, without consulting the route table. For a URI, the resolver matches the link once and combines the metadata read from the query with the request metadata. The request wins for each key they share. The request itself keeps its URI and its own metadata.

   When [no template matches](routing.md#when-a-match-fails) (`route.not_matched`), the resolver selects the fallback route with the request metadata alone. If no fallback was supplied, resolution fails. An invalid value in a matched link always fails resolution, and an exception from matching propagates unchanged. The [matching events](diagnostics.md#route-matching-events) distinguish these outcomes.
4. **Policies.** Request policies (`INavigationRequestPolicy`) run against the matched route and the current state, in the order the application gave them; each lets the request go on, as it is or with a part changed, sends it somewhere else by returning it with another target, or refuses it by throwing, which fails the navigation. Like a transformer, a policy must keep the source, the time and the provenance of the request: one that returns no request, or a request in which one of those is not equal to the given request's, fails the navigation. The [policies guide](policies.md) describes the policy and what it is given. The built-in access gate (`AccessGateNavigationPolicy`) is one such policy, which runs where the application puts it among them and is held to the same rules: it asks an application-supplied evaluator (`INavigationAccessEvaluator`) to allow the request, redirect it, which is sending it somewhere else, or defer it (see deferred navigation below) and redirect. The [access gate guide](access-gate.md) describes it. A change of target restarts the pipeline at step 2. Any other change goes on to the next policy [without matching again](policies.md#the-policy).

   Transformers and policies share one redirect limit for the whole navigation. For example, if a transformer rewrites `/i/42` to `/items/42` and a policy redirects to `SignInRoute`, that uses two redirects. The pipeline checks the limit first. If no redirects remain, it reports a limit error even if the redirect would also form a loop. Otherwise, it rejects a redirect back to any previous target, including the initial `/i/42`, as a loop. It compares [URI targets by their original text and whether they are absolute](requests.md#equal-and-equivalent), and route targets by the route's own `Equals`. A URI and a route are always distinct targets, even when the URI matches that route.

5. **Plan.** A **planner** (`IAppNavigationPlanner`) receives a context with the request, the typed route it resolved to with its metadata, and the current state, and returns a `NavigationPlan` holding the complete target state; the [planning guide](planning.md) describes a plan, the planner and what it is given. Applications can write a planner or declare **navigation models**, which the standard planner (`NavigationModelPlanner`) turns into plans; the [navigation models guide](navigation-models.md) describes both. The stack model declares a canonical stack for each route; the branch-host model declares branches, such as tabs, each with a stack of its own.

   The disposition tells the planner how to relate the destination to the current state:

   | Disposition | Planning |
   | --- | --- |
   | `Contextual` | Push onto a compatible current stack |
   | `ReplaceCurrent` | Replace the top entry of the current stack |
   | `Canonical` | Build the route's declared shape, whatever the current state |
   | `Auto` | The standard planner treats it as `Contextual` for in-app and test requests and as `Canonical` for requests from outside the app, whose source is unknown, an app link, a push notification or a QR code; a hand-written planner receives `Auto` as is. Reconciliation and host Back use no route request or disposition |

   When a request that asks for a contextual state cannot be satisfied, including when it targets a window that is not active, the standard planner asks the model for the canonical state instead and marks the plan as a fallback. That holds for `Contextual`, for `ReplaceCurrent`, and for an `Auto` that the planner took as `Contextual`; [The fallback](navigation-models.md#the-fallback) gives the rules.

   A plan always holds a valid state, because a state that breaks a rule of the tree cannot be built: the constructor that would build it throws. A planner that tries gets that exception, which fails the navigation as any exception from a planner does, so the router has no separate validation of the state. It checks only that the planner returned a plan, and one for a navigation: no plan, or a plan of another kind, fails the navigation.
6. **Present.** The router passes the plan to the presenter's `ApplyAsync`, which changes the navigation surface to match; the [presenters guide](presenters.md) describes the presenter and what it is given.
7. **Commit.** Only after `ApplyAsync` succeeds does the router make the target its current state and add an entry to its **history**, a bounded record of committed operations.

A successful navigation returns a [`NavigationResult`](#results-and-history). Every navigation failure throws instead: an unmatched URI without a fallback, a URI that matches a template but carries an invalid value, an exception from matching a URI, the application's create functions, constraints and codecs included, a redirect beyond the limit, a redirect loop, an exception from a transformer, policy, planner or presenter, or from a route's own `Equals` or `GetHashCode` where the router compares targets, or from the `Equals` of a route or of a metadata value where the context of a policy or of the planner is made, a transformer or a policy that returns no request or a request whose source, time or provenance is not equal to the given request's, a planner that returns no plan or a plan that is not for a navigation, or cancellation. A cancellation is such a failure, and throws `OperationCanceledException`, whichever step observed it. One that is asked for too late is not: once the presenter's task has completed successfully, the router commits the target state and the operation succeeds, although its token is cancelled. A policy that sends a request somewhere else does not fail the navigation, which goes on to the other target and succeeds if nothing else stops it; a policy that refuses a request throws, which is one of the failures above. A navigation that fails at any step leaves state and history unchanged.

The pipeline writes structured diagnostic events with the same operation ID for one navigation. `NavigationDiagnostics` redacts each event once for observers, an optional `ILogger` and the operation's activity. The [diagnostics guide](diagnostics.md#logging-and-tracing) describes the fields in the log and trace.

## Results and history

A `NavigationResult` carries the operation ID and the exact plan the presenter carried out. For a navigation, `ResolvedRoute` is the route given to the planner after all redirects. A custom planner might open a different destination. To see what opened, read `CommittedState`, the same instance as `Plan.TargetState`. A [completed Back](back.md#run-a-back) has no request, so `ResolvedRoute` is null and `Presented` is true. A reconciliation also has no request, but `Presented` is false. The presenter confirmed what the host already showed.

Two kinds of fallback can occur independently. `UsedFallback` says the **final** request used the fallback route because its URI matched no route. If a policy then redirects to a matched route, the result for that navigation has `UsedFallback` set to false. `Plan.ContextualFallback` says the planner had to use the route's declared shape because it could not make the requested contextual change.

History contains one `NavigationHistoryEntry` per retained commit, oldest first. Even an operation that commits the same state counts. Each entry keeps only the operation ID, plan kind, request source and both fallback flags. This lets a reader correlate commits with diagnostics without keeping past requests, routes, plans or states alive. The initial state, refreshes and failed operations add nothing. At capacity the oldest entry drops out on the next commit. A capacity of zero disables history.

The internal `RouterCommitStore` prepares a result and a new snapshot of state and history before presentation. During one [queue turn](#operation-queue), the writer discards that preparation on failure or publishes it in one write after success, without checking cancellation, allocating or calling application code. Readers holding an earlier snapshot keep seeing it unchanged. A commit can fall between separate reads of `CurrentState` and `History`.

The router compares leased entries to the target before calling the presenter. After publishing the snapshot it retires removed and replaced leases before reporting success. On failure it retires only leases opened during that presentation. Neither path waits for resource cleanup.

## Other operations

Back, reconciliation and refresh also go through `ApplyAsync`, each as a plan of its own [kind](planning.md#kinds): Back with the plan its back navigator made; reconciliation with a plan the router makes from the state the presenter reported, which the host already shows unless the user has changed the surface again since, so that the presenter can confirm it matches the navigation surface and adopt it rather than navigate (the result reports `Presented` as false); refresh with a plan the router makes from the current state, unchanged.

- **Back.** A **back navigator** (`IBackNavigator`) plans one logical Back from the current state. The default one lets the content of a modal handle it first, then dismisses the modal, pops a stack (the selected branch's content first), or returns a branch host to its default branch. A split tries its compact column. An exhausted secondary clears the selection, while an exhausted primary yields to the enclosing host. The [Back guide](back.md) describes the order and how a window is chosen. Back policies can inspect the candidate plan and cancel it before presentation. A Back returns one of three results: `Completed`, with the committed state; `Canceled`, when a Back policy cancels it or the modal that asked for it is no longer on top; or `Unhandled`, when nothing in the state can handle it. Only `Unhandled` tells the host to apply its own root-level behavior. Failures throw, as they do for a navigation. A Back the host starts, such as a system Back gesture, is recorded with a host-Back source.
- **Reconciliation.** When the user changes the navigation surface directly, by a swipe-back gesture or a tab selection, for example, the presenter reports the state the change is reported from, which is the target state of the last plan it carried out, and the state the host now shows, as a `NavigationReconciliation`; the [presenters guide](presenters.md#what-the-user-changes) describes it. The router commits it, with a host-reconciliation source, only if that starting state is still the current one; otherwise it rejects the reconciliation as stale. Waiting reconciliations are admitted before any queued navigation, Back or refresh, because the host already shows their state. The [router](router.md#presenter-reports) drops a waiting report as soon as a newer report replaces it. It commits nothing for a stale report or a failed presentation and reports the failure through [diagnostics](diagnostics.md#presenter-reports).
- **Refresh.** The host calls [`RefreshAsync`](router.md#show-the-current-state) to show the initial state after attachment or the latest state after recreating the surface. The host also controls retries after failure. Refresh runs no planner: the router makes its plan from the current state, and it changes neither state nor history.

Request transformers and request policies run for none of these: the router resolves no request to a route for them.

## Operation queue

The internal `RouterOperationQueue` runs one operation at a time per router. It schedules callbacks asynchronously, even when idle. An ordinary callback can start on another thread before the caller returns. For a [presenter report](presenters.md#reporting-a-change), the router's handler passes the event arguments to `RunReportAsync` to reserve a turn immediately. The queue waits for both that turn and the end of the synchronous event invocation before its final check for a newer report. `NavigationReconciliationRequestedEventArgs.Raise` signals completion even when a subscriber throws. The queue waits for the callback to finish before starting the next operation.

Ordinary operations (navigation, Back and refresh) run in the order queued. A waiting [presenter report](presenters.md#what-the-user-changes) takes the next turn even ahead of ordinary operations queued earlier, because the surface already shows the change. If a report is waiting at the end of every turn, ordinary operations can wait indefinitely. Each new report replaces any waiting report. The queue also skips a selected report if a newer one is waiting at the final check before its callback starts. For each skipped report, `RunReportAsync` returns `false` without running its callback or reporting a failure. A new report never interrupts a running operation.

Cancellation before queuing or while waiting prevents an ordinary operation's callback from running. The queue checks the token again when the operation gets its turn. Once the callback starts, it decides how to handle cancellation. The queue preserves a successful result even if the token was cancelled.

## Layers

The table lists the core library’s layers in build order. Each builds mainly on the layers above it. [Back navigation](back.md) extends the router with `BackAsync`. [Route-entry leases](route-entry-leases.md) let presenters keep resources across changes to the surface. The [roadmap](roadmap.md) follows this order.

| Layer | Owns |
| --- | --- |
| Routing | Route templates, constraints and value codecs; the route table; matching and formatting; route metadata |
| Navigation state | `NavigationState` and its nodes, structural identity, validation when a state is built |
| Requests, provenance and deferral | `RouterNavigationRequest`, sources, dispositions and provenance; the deferred-request store contract and an in-memory store |
| Planner contracts and policies | `NavigationPlan`, `IAppNavigationPlanner`, request transformers and policies, the access gate |
| Navigation models | Stack and branch-host models, route recipes, the standard planner |
| Presenter contract and topology | `INavigationPresenter`, presentation context, reconciliation, `NavigationTopology` |
| Diagnostics | Diagnostic events, data redaction, observers, logging and an activity source |
| The router | `IRouterNavigator` and its factory: the pipeline, results, fallback routes, history, serialized operations, redirect-loop protection, reconciliation, refresh |
| Back navigation | `IBackNavigator`, the default back navigator, Back policies, the router's Back operation |
| Deferred navigation | Metadata lifetimes, the versioned request serializer and the replayer |
| Route-entry leases | `RouteEntryLease`, its registry, and its part in the router's commit |

**Deferred navigation** keeps a request for later replay, across sign-in or a process restart. The core defines the store contract and supplies an in-memory store and a replayer. A host supplies durable storage. [DeferredNavigationRequestSerializer](requests.md#durable-request-snapshots) writes a deliberately limited, versioned snapshot of each request, keeping its target formatted as a canonical URI, its source, window, disposition, timestamp, the metadata it is configured to keep, and only the provider name from its provenance.

When the application is ready to replay, for example after sign-in, it calls `DeferredNavigationRequestReplayer.ReplayAsync` with a store and a navigation callback. The replayer takes a lease and calls the callback for each admitted request in queue order. Before each request it checks the cancellation token and throws `OperationCanceledException` if it is cancelled. If the callback returns `true`, the replayer waits for that entry's acknowledgement. If it returns `false`, the replayer leaves the entry queued and continues with the next request.

If cancellation, navigation or acknowledgement ends replay with an exception, later requests wait for another replay. The host decides when to retry. The caller receives the original exception if lease disposal succeeds, or the disposal exception if disposal fails.

A request deferred again during replay can still navigate successfully if the [access gate](access-gate.md) redirects it to another route. The store then keeps the request the gate enqueued during the replay. Where that is the replayed request as it was kept, it takes that one's place, and acknowledging removes nothing. Where a transformer or a policy before the gate made it another request to the store, acknowledging removes the original, and the changed request stays queued.

A [**route-entry lease**](route-entry-leases.md) (`RouteEntryLease`) owns what one route entry borrows, such as a view model, a dependency-injection scope or a subscription, for as long as that entry is part of the state. The core retires a lease when its entry leaves: a commit drops the entry, the navigation that introduced it ends without committing, the application or a parent lease retires it, or the router shuts down. It releases the lease only once the code that opened it has closed it and no native artifact, child lease or tracked work still holds it.

## Packages

`AdamE.AppNav` is the core: every layer above, with no UI framework dependency. It targets `net11.0`, is trim- and AOT-compatible, and runs in plain unit tests without a device or UI thread.

Presenter packages sit on top. Each implements `INavigationPresenter` for one UI technology using only the core's public API; an application's routes, models and policies do not change with the presenter. The first presenters will target SwiftUI on iOS and Jetpack Compose on Android.

A presenter **must**:

- map route entries to its own native artifacts;
- supply what a branch host shows for each of its branches, such as the label and icon of a tab, found from the id of the host and the id of the branch: the state holds no titles, icons or badges, because they can change while the app stays where it is;
- complete the task of `ApplyAsync` successfully only once the target state is fully shown, and throw otherwise, finishing its rollback before it throws; it can stop early because of the token, in the same way, but need not look at the token;
- report the user's own changes to the navigation surface as reconciliations naming the state they are reported from, which is the target state of the last plan it carried out;
- handle native events and the thread affinity of its native artifacts.

A presenter **must not**:

- change the navigation surface outside `ApplyAsync`, except as the user's changes it reports;
- treat its own view of the navigation surface as committed state, or show a target state it kept from an earlier plan in place of the one it is given, for a refresh as for any other plan;
- share its navigation surface with another router.

`NavigationTopology` is for presenters with a fixed shape: one window with one root stack and at most one of its declared modals over it at a time. Such a presenter checks the target state of every plan against the declared shape, and against its own limits, before it changes anything; the [topology guide](topology.md) describes the declaration and the check.

## Invariants

- **Operations are serialized.** The router runs navigation, Back, reconciliation and refresh one at a time. So code that an operation runs, such as a transformer, a policy or a planner, must not start another operation on the same router and wait for it: the two would wait for each other.
- **Presentation precedes commit.** A failed or cancelled operation leaves state and history unchanged. An operation is cancelled only up to the moment the presenter's task completes successfully: after that a pending commit is published, whatever the token says. Refresh has no pending commit. Every state a router commits after the one it starts with has first gone through the presenter's `ApplyAsync`, but not every one was drawn by the presenter: a reconciliation commits the state the user made on the surface, which the presenter confirms and adopts without changing the surface. The state a router starts with does not go through a presenter at all: it is committed without having been shown, and it is first shown by the plan of an operation, such as a refresh.
- **State is immutable and valid.** Navigation state is made of immutable values that compare by content. A state that breaks a rule of the tree cannot be built, because its constructors refuse it, so the router's initial state and every state a plan or a reconciliation carries is a valid one.
- **Stale reconciliations are rejected.** A reconciliation commits only against the exact state it was observed from.
- **Back does not traverse history.** History records what was committed; Back plans from the current state.
- **Diagnostics never change outcomes.** The result or exception of an operation is authoritative; diagnostic events only observe it.
