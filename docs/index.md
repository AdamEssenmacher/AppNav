# AppNav documentation

AppNav is under construction, and nothing is published yet. Guides and API documentation arrive with the code they describe.

- [The access gate](access-gate.md): the request policy the library supplies for screens that need a signed-in user, which sends a navigation that is not allowed to another route and keeps the request for later where the app says so, with the evaluator the app writes for it and the decision the evaluator returns.
- [Architecture](architecture.md): the design, the path of one navigation, the layers of the core library, package boundaries and invariants.
- [Diagnostics](diagnostics.md): the events of an operation, their kinds, phases and data, the safe and full data modes, the safe redactor and a redactor of an app's own, how to subscribe to events and how to set up logging and tracing.
- [Navigation models](navigation-models.md): the model, which declares how a set of routes is shown, with what it is asked: the canonical state, in which a route is shown in its declared shape, and a contextual state, in which it is added to where the app is or put in place of what is on top; the stack model and the branch-host model, which are declared with a recipe for each route type; and the standard planner, which plans a navigation from models by the disposition of its request.
- [Navigation state](navigation-state.md): route entries, the leaves of the state, each one occurrence of a route with its metadata and an id, stacks of them, branch hosts, such as tabs, split layouts of two columns, modals and windows, the state that holds them, with the rules that make a state valid, and how to make a changed copy of each.
- [Planning](planning.md): the navigation plan, which holds the state an operation is to lead to, and the planner that makes one, with what it is given.
- [Presentation transactions](presentation-transactions.md) describes the internal engine for attaching a surface, verifying a render, rolling back and handling native gestures.
- [Screen hosting](screen-hosting.md) describes how the internal host shares models across native screens and releases each mount safely.
- [Presenters](presenters.md): the presenter, which shows navigation state on the navigation surface of a host, what it does for each kind of plan, what it is given, and how it reports what the user changes on the surface directly.
- [Request policies](policies.md): the policy, which lets a request go on, as it is or with a part changed, sends it somewhere else or refuses it, once its route is known, with what it is given.
- [Request transformers](transformers.md): the transformer, which changes a request before it is matched to a route, with what it is given.
- [Requests](requests.md): the navigation request, with its target and metadata, and what it says about how it arrived and how it is to be carried out: its source, its time and its provenance, and its disposition and its window; and the store that keeps requests for later. The [replayer](requests.md#keeping-requests-for-later) passes those requests to the app's navigation callback.
- [Roadmap](roadmap.md): the order in which the library is being built, and what is done.
- [Route-entry leases](route-entry-leases.md) explains how to keep resources across presentations and release them after native teardown.
- [The router](router.md) shows how to connect a route table, planner and presenter, navigate to a route or a link, and read the committed state and history.
- [Routing](routing.md): route templates, how paths are matched against them, which templates are rejected, route metadata, route requests, and how a request is written as a link with its metadata as query values and read back.
- [Topology](topology.md): the topology an app with a fixed shape declares, of one window with one stack and the modals that may be shown over it, what a presenter says it supports of it, and how a state is checked against both.
