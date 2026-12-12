# The router

Create one `IRouterNavigator` for each navigation surface. The host supplies a [route table](routing.md), a [planner](planning.md) and a [presenter](presenters.md). The router runs requests in order, including requests made from different threads. Each gets the state committed by the time its turn starts.

## Navigate to a route or a link

This example opens home and then follows a link to an item. Its presenter keeps the displayed state in memory, so the same setup can exercise the router in a test. In an app, supply the presenter for the host's UI.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;

var routes = new RouteTableBuilder()
    .Map("/items/{id}", match => new ItemRoute(match.Path("id")))
    .Build();
var model = new StackNavigationModelBuilder("main", "catalog")
    .Map<HomeRoute>(_ => "home")
    .Map<ItemRoute>(item => $"item/{item.Id}", recipe => recipe.Under(_ => new HomeRoute()))
    .Build();
var presenter = new MemoryPresenter();
var diagnostics = new NavigationDiagnostics();
using var subscription = diagnostics.Subscribe(e => Console.WriteLine($"{e.OperationId} {e.Kind}"));
await using var router = RouterNavigatorFactory.Create(
    routes, new NavigationModelPlanner(model), presenter,
    new RouterNavigatorFactoryOptions { Diagnostics = diagnostics, MaxHistoryEntries = 10 });

await router.NavigateAsync(RouterNavigationRequest.FromRoute(
    new HomeRoute(), NavigationRequestSource.InAppCommand));
NavigationResult result = await router.NavigateAsync(RouterNavigationRequest.FromUri(
    new Uri("/items/42", UriKind.Relative), NavigationRequestSource.AppLink));

Console.WriteLine(result.ResolvedRoute);                              // ItemRoute { Id = 42 }
Console.WriteLine(ReferenceEquals(presenter.Shown, router.CurrentState)); // True
Console.WriteLine(router.History.Count);                              // 2

sealed record HomeRoute : AppRoute;
sealed record ItemRoute(string Id) : AppRoute;

sealed class MemoryPresenter : INavigationPresenter
{
    public NavigationState Shown { get; private set; } = NavigationState.Empty;

    // The in-memory surface has no user gestures.
    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested
    {
        add { }
        remove { }
    }

    public ValueTask ApplyAsync(NavigationPlan plan, NavigationPresentationContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Shown = plan.TargetState;
        return ValueTask.CompletedTask;
    }
}
```

Typed requests bypass matching, so an empty route table works for an app that uses only typed routes. The [request source](requests.md#sources) tells the planner how the navigation originated. The router rejects `HostBack` and `HostReconciliation` with `ArgumentException` before queuing. Those sources are reserved for host operations.

## Configure a router

Omit the options argument to use the defaults. The factory copies each list in order when it creates the router. Changes to the lists afterwards have no effect. The factory rejects a missing dependency, initial state, list or list element, and negative limits.

| Option | Default | Purpose |
| --- | --- | --- |
| `InitialState` | `NavigationState.Empty` | Starting state for planning. Creation does no presentation and records no history. |
| `RequestTransformers` | Empty | [Transformers](transformers.md) run before matching. |
| `RequestPolicies` | Empty | [Policies](policies.md) run after resolution. |
| `BackNavigator` | `DefaultBackNavigator` | Plans a [Back](back.md) from current state. |
| `BackPolicies` | Empty | Check a candidate Back in order until a veto. |
| `FallbackRoute` | None | Use this route when a URI matches no template. A matched URI with an invalid value still fails. |
| `MaxRedirects` | 16 | Total target changes allowed across transformers and policies for one navigation. Zero forbids redirects. |
| `MaxHistoryEntries` | 128 | Number of recent commits to retain. Zero disables history. |
| `Diagnostics` | A new instance with safe redaction | Supply an instance to [subscribe to events or configure logging](diagnostics.md). |

## Show the current state

Creating a router leaves the surface alone. To show `InitialState` before any navigation, call `RefreshAsync` after the host attaches the surface.

```csharp
await router.RefreshAsync();
```

Call it again whenever the host recreates the surface. A refresh waits its turn alongside navigations and uses the state committed when that turn begins. The router passes the same state instance as both the target of a `Refresh` plan and the current state in the presentation context. The presenter shows the entire state anew, even on an empty surface. No transformer, matcher, policy or planner runs.

A refresh never changes `CurrentState` or `History`. If presentation fails or observes cancellation, the presenter restores what was on the surface when it started. **A recreated surface can therefore remain blank or stale.** The failure reaches the host, which decides when to retry. For example, show an error with a retry action that calls `RefreshAsync` once the surface is ready. The router never retries automatically. A retry takes a new turn and shows any intervening commit. If the presenter succeeds despite cancellation, the refresh succeeds.

## Presenter reports

The factory subscribes to the presenter's [`ReconciliationRequested` event](presenters.md#reporting-a-change). The router ignores reports until the event subscription succeeds. If registration fails, even a saved copy of the handler remains inactive. If the user swipes back twice while a request is running, the presenter reports the whole surface after each swipe. The router gives only the latest waiting report back to the presenter, ahead of queued requests. A report that loses its turn produces no diagnostic event. A new report cannot interrupt an operation already running.

At the start of that turn, the report's `BaseState` must be the same instance as `CurrentState`. The router makes a `Reconcile` plan with the exact target and reason from the report and gives the original report to the presenter in the context. No transformer, resolver, policy or planner runs. The presenter confirms that the surface still shows that state and adopts it. Only then does the router commit it and record a history entry with source `HostReconciliation` if history is enabled.

A stale report or a failed presentation leaves state and history unchanged. Subscribe to [diagnostics](diagnostics.md#presenter-reports) to observe the outcome. Raising the event does not wait for the router.

## Outcomes and lifetime

`NavigateAsync` returns a [result](architecture.md#results-and-history) only on success. The planner receives the final resolved route and metadata. The presenter receives the plan and the state as it was before the operation. Once the presenter succeeds, the router publishes the plan's target state and the new history together, even if the token has since been cancelled. Each read of `CurrentState` or `History` gives an immutable snapshot. A commit can fall between separate reads. Use `result.CommittedState` for the outcome of a particular operation.

Cancellation before or during the wait for a turn prevents the request from running. Once a turn starts, cancellation can stop the pipeline, planning or presentation. A failure, including observed cancellation, propagates to the caller and leaves state and history unchanged. Later requests still get their turns.

Use `await using` or await `DisposeAsync()` when the host finishes with the surface. Disposal immediately closes the queue to new requests, which fail with `ObjectDisposedException`. It also removes the presenter subscription and ignores late reports, including those delivered through a previously captured event delegate. It waits for running and waiting operations to finish without cancelling them. Repeat calls wait for the same work. The host must keep the surface and supplied dependencies available until disposal finishes and remains responsible for disposing them. State and history remain readable afterwards.

After the last turn the router retires its [route-entry leases](route-entry-leases.md) and waits for every release, including those from failed presentations. Arrange native teardown before awaiting disposal or in response to retirement. Otherwise an attachment can keep disposal waiting indefinitely. Disposal propagates the first failed lease’s error. If unsubscribing also fails, both errors are reported in an `AggregateException`.

Callbacks can run on any thread. The presenter handles UI dispatch. A callback, including a diagnostics observer, must never wait for disposal or another operation on the same router. Both would wait for that callback to return.

Call [`BackAsync`](back.md#run-a-back) for an app command or system Back. It shares the queue with navigation and refresh. A waiting presenter report takes priority over all three.
