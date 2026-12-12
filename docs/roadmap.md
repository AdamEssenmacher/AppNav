# Roadmap

AppNav is built in a planned order, so that each part lands on top of the parts it depends on. The [architecture](architecture.md) describes the design this order builds.

## How work lands

- Work lands in small pull requests. Each adds one discrete, named capability, with its tests and documentation, and `main` builds and passes its tests after every one.
- A milestone below is a grouping of related pull requests, not a pull request. Its pull requests are planned when the milestone starts, and the order within a milestone may shift.
- No package is published until the core release gate (milestone 12).

A checked box means the work is merged to `main`.

## Repository

- [x] Build skeleton: solution, central package management, warnings as errors, public API tracking, trim and AOT analyzers
- [x] Continuous integration: build and test on Linux, Windows and macOS; format check; pack
- [x] Contribution and security guidance, and issue and pull request templates
- [x] Dependabot updates for GitHub Actions and NuGet
- [x] Architecture overview and roadmap

## Core

The core is the `AdamE.AppNav` package. Its milestones are the layers in the [architecture](architecture.md#layers), in the same order.

- [x] **1. Routing.** Route templates, with literal, required, optional and catch-all parameters; constraints and value codecs; the route table, with match precedence that does not depend on registration order and conflicts reported when the table is built; matching URIs, including their query strings, and formatting routes back to URIs; route metadata.
- [x] **2. Navigation state.** `NavigationState` and its nodes: windows, stacks, branch hosts, split layouts and modals, with their route entries; structural identity, and validation when a state is built.
- [x] **3. Requests, provenance and deferral.** `RouterNavigationRequest`, with its window, metadata and timestamp; request sources, dispositions and provenance; the deferred-request store contract and an in-memory store.
- [x] **4. Planner contracts and policies.** `NavigationPlan`; the planner contract (`IAppNavigationPlanner`), request transformers and policies, and the access gate.
- [x] **5. Navigation models.** The stack and branch-host models, route recipes, and the standard planner, which applies them with each disposition, including contextual fallback.
- [x] **6. Presenter contract and topology.** `INavigationPresenter`, presentation context, reconciliation, and `NavigationTopology` for checking the target state of a plan against a presenter's supported shape.
- [x] **7. Diagnostics.** Structured diagnostic events, data redaction with safe and full data modes, logging, and an activity source for tracing.
  - [x] [The diagnostic event](diagnostics.md), with the kinds and phases of the steps of a navigation and the names of its data.
  - [x] [Data modes and redaction](diagnostics.md#what-is-written-of-an-event): the safe and full modes, the safe redactor and the contract of an app's own redactor.
  - [x] [The diagnostics object and its observers](diagnostics.md#observing-events), including what happens when a redactor or an observer throws.
  - [x] [Logging and tracing](diagnostics.md#logging-and-tracing) with `ILogger` and an activity for each operation when sampled.
- [x] **8. The router.** `IRouterNavigator` and its factory: the navigation pipeline, results, fallback routes, history, operation serialization, redirect-loop protection, reconciliation and refresh.
  - [x] Require a reconciliation's base state to be the same instance as the current state in a presentation context. [#120](https://github.com/AdamEssenmacher/AppNav/issues/120)
  - [x] Resolve a transformed request internally, including [matching events](diagnostics.md#route-matching-events), fallback routes and [metadata changes that keep the same target](policies.md#the-policy).
  - [x] Run the [internal request pipeline](architecture.md#the-path-of-one-navigation) with ordered transformers and policies, a shared redirect limit, loop detection, cancellation checks and [events for each call](diagnostics.md#transformer-and-policy-events).
  - [x] Serialize operations in an [internal queue per router](architecture.md#operation-queue), giving the latest waiting presenter report priority over ordinary operations.
  - [x] Prepare [results and bounded history](architecture.md#results-and-history) internally and publish state and history together after successful presentation.
  - [x] Reserve a report's turn in the event handler and [wait for synchronous subscribers to finish](presenters.md#reporting-a-change) before reconciling. [#131](https://github.com/AdamEssenmacher/AppNav/issues/131)
  - [x] Connect the [public router and factory](router.md) to request processing, planning, presentation, diagnostics and commit. Drain accepted operations on disposal.
  - [x] Reconcile [presenter reports](router.md#presenter-reports), dropping superseded reports before presentation and committing only after adoption. [#119](https://github.com/AdamEssenmacher/AppNav/issues/119)
  - [x] Let the host [refresh the initial or current state](router.md#show-the-current-state) after attachment or recreation and retry after failure. [#117](https://github.com/AdamEssenmacher/AppNav/issues/117)
  - [x] Report [redirect events](diagnostics.md#redirect-events) for accepted redirects, exhausted limits and loops.
- [x] **9. Back navigation.** The back navigator contract (`IBackNavigator`), the default back navigator (including how it chooses a column in a split and when the split yields Back), Back policies that can cancel a candidate plan, and the router's Back operation.
- [x] **10. Deferred navigation.** Metadata lifetimes, which say what a stored request keeps; the versioned request serializer and the replayer.
  - [x] [Replay a lease through the app's navigation callback](requests.md#keeping-requests-for-later). A deterministic test covers a clear between admission and navigation, including an equivalent request enqueued after the clear. [#96](https://github.com/AdamEssenmacher/AppNav/issues/96)
  - [x] [Serialize versioned snapshots](requests.md#durable-request-snapshots) with canonical targets, selected metadata and provider-only provenance.
  - [x] [Replay through the router after a restart](requests.md#replay-through-the-router-after-a-restart), checking access again and retaining requests through a new deferral or failed presentation.
- [x] **11. [Route-entry leases](route-entry-leases.md).** `RouteEntryLease`, which owns what a route entry borrows and is retired and released as its entry leaves the committed state; the lease registry; and the leases' part in the router's commit.
- [ ] **12. Core release gate.** Allocation budgets, package inspection, a clean consumer build from the packed package, the release workflow, and the first preview package of `AdamE.AppNav`.

## Presenters

Presenter milestones follow the core. They are less settled than the core and may change before they start; each is planned in small pull requests the same way.

- [ ] **13. Presentation transactions.** A UI-independent presenter layer, shared by the native presenters below, that applies plans to a replaceable navigation surface and reconciles native gestures into navigation state.
  - [x] Implement and test [internal presentation transactions](presentation-transactions.md) for the existing stack and modal topology.
- [ ] **14. Screen hosting.** Hosting that mounts each route's screen on the navigation surface, backed by its route-entry lease, shared by the native presenters below.
  - [x] Implement and test [internal screen hosting](screen-hosting.md) across presentation, rollback, reconciliation and host recreation.
- [ ] **15. SwiftUI.** iOS scene hosting and SwiftUI rendering. Adds iOS builds to continuous integration.
  - [x] Build and exercise the [internal SwiftUI scene host](swiftui.md) for the existing stack and modal topology on an iOS simulator.
- [ ] **16. Jetpack Compose.** Android activity hosting for a Navigation 3 surface. Adds Android builds to continuous integration.
  - [x] Build and test the [internal Android host](compose-hosting.md) with Navigation 3, a modal, Back and activity recreation.

## Not scheduled

These are under consideration, with no commitment and no place in the order. Each needs a decision before it is scheduled.

- A .NET MAUI presenter
- UIKit and Android view presenters for apps that use neither SwiftUI nor Compose
- A source generator for route registration: convention routes, which map a route type from its template with no hand-written functions, and route modules for composing tables, would arrive with it
- A navigation model for split layouts: the stack and branch-host models of milestone 5 do not produce one, so until this is scheduled an app reaches a split layout through a planner it writes itself
- Layouts that show three or more destinations side by side, such as a sidebar, a list and a detail: a split layout shows two
- Sample applications
