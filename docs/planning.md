# Planning

Planning turns a navigation request, and where the app is, into the state the app is to be in. [The path of one navigation](architecture.md#the-path-of-one-navigation) describes where it happens. This page describes [the plan](#the-plan), which is what planning produces, [the planner](#the-planner) that makes one, and [what a planner is given](#what-a-planner-is-given). [Navigation models](navigation-models.md), and the standard planner that makes plans from them, have a guide of their own.

## The plan

A `NavigationPlan` says what an operation is to lead to: the whole [navigation state](navigation-state.md) the app is to be in once the operation has been carried out.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

NavigationState current = new(
[
    new WindowNode("main", new StackNode("root", [new RouteEntry("home", new HomeRoute())])),
]);

// Push an item onto the root stack of the active window.
WindowNode window = current.ActiveWindow!;
var stack = (StackNode)window.Root!;
NavigationState target = current.WithWindow(
    window.WithRoot(stack.Push(new RouteEntry("item-42", new ItemRoute(42)))));

NavigationPlan plan = new(target);

Console.WriteLine(plan.Kind);                                        // Navigate
Console.WriteLine(plan.ContextualFallback);                          // False
Console.WriteLine(plan.Reason is null);                              // True
Console.WriteLine(((StackNode)plan.TargetState.ActiveWindow!.Root!).Top.Id);   // item-42
Console.WriteLine(plan);                                             // AdamE.AppNav.Planning.NavigationPlan

public sealed record HomeRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

| Part | What it says |
| --- | --- |
| `TargetState` | the state the app is to be in once the operation has been carried out |
| `Kind` | the kind of operation the plan is for: `Navigate`, `Back`, `Reconcile` or `Refresh` |
| `ContextualFallback` | whether the plan shows its destination in the shape declared for its route because what the request asked for could not be done |
| `Reason` | a short text for diagnostics that says how the plan was arrived at, or `null` |

- **A plan holds the complete target state, not the steps to reach it.** The code that shows the state, which is a [presenter](presenters.md), works out what has to change from what its navigation surface shows, as [the presenters guide](presenters.md#what-a-presenter-is-given) describes.
- **A plan always holds a valid state.** A navigation state that breaks a rule [cannot be made](navigation-state.md#the-state), so nothing checks the rules of that state again. Code that is given a plan can still refuse it for reasons of its own, as code that can show only some shapes of state does.
- **A plan can lead to the state the app is already in,** when there is nothing to change. Its target state then equals the current one.
- `new NavigationPlan(targetState)` is a plan for a navigation: its kind is `Navigate`, it is not a contextual fallback, and it has no reason. `new NavigationPlan(targetState, kind, contextualFallback, reason)` gives every part.

### Kinds

| Kind | The plan |
| --- | --- |
| `Navigate` | carries out a navigation request. A planner makes it. It is the default value |
| `Back` | carries out one Back from the current state. A back navigator makes it |
| `Reconcile` | takes in a change the user made directly on the navigation surface. The router makes it, and its target state is the state the presenter reported, which the host already shows unless the user has changed the surface again since |
| `Refresh` | reapplies the current state, as after the host has recreated what it shows. The router makes it, and its target state is the current state, unchanged |

Every operation that changes or reapplies the state is carried out from a plan, so that the code that shows a state is told in one way what it is to show and why. No planner runs for a reconciliation or a refresh: the router makes their plans itself, from a state it already has.

The numbers of these values are not a storage format: nothing in the library stores a kind by its number, and code that stores one should store its name. The numbers are still fixed once released, because a value is compiled into the code that uses it: a new kind takes a number that none has had, and none is renumbered.

### Contextual fallback

A request can ask for its destination to be added to where the app is, with the [disposition](requests.md#dispositions) `Contextual`, or put in place of what is on top, with `ReplaceCurrent`. When that cannot be done, a planner can show the destination in the shape declared for its route instead, and says so by making the plan a contextual fallback. Such a plan gives up the stacks and selections the request meant to keep, so the flag is there for diagnostics, and for code that wants to know that it happened.

- A plan for a request that asked for the declared shape, with `Canonical`, is not a fallback.
- A request with `Auto` left the choice to the planner, and counts as asking for what the planner took it as: a plan for one taken as `Contextual` that could not be carried out so is a fallback, and a plan for one taken as `Canonical` is not.
- Only a plan of the kind `Navigate` can be a fallback, since no request is planned for a Back, a reconciliation or a refresh. `contextualFallback` given as `true` with another kind throws `ArgumentException` whose `ParamName` is `contextualFallback`.

### Reason

The reason is a short text that says how the plan was arrived at, such as `Dismiss modal`. Diagnostics may write a reason as it is, so use fixed words: it must not contain a value of a route, of metadata or of a link.

- A plan with no reason has `null`. A reason that is empty or only white space throws `ArgumentException` whose `ParamName` is `reason`. A reason is otherwise kept exactly as given, with any leading or trailing white space.

### Rules

- A `null` target state throws `ArgumentNullException` whose `ParamName` is `targetState`. A kind that is not a value of `NavigationPlanKind` throws `ArgumentOutOfRangeException` whose `ParamName` is `kind`. The arguments are checked in order: the target state, the kind, the contextual fallback, the reason.
- Two plans are equal when their target states are equal, they are of the same kind, both or neither is a contextual fallback, and their reasons are equal, compared ordinally and case-sensitively, or both have none. Equal plans have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` plans are equal.
- A plan's `ToString` prints only its full type name, and the messages of the exceptions its constructors raise contain neither the reason nor any part of the state; the one for a kind that is not a kind gives the number that was passed. Comparing and hashing a plan compares and hashes its target state, which calls the `Equals` and `GetHashCode` of the app's routes and metadata values: an exception one of them throws is not the plan's, and propagates unchanged.
- A plan is a class, not a record, so there is no `with` expression to copy it; a different plan is a new one. It is immutable and safe to share across threads as far as its target state is.

## The planner

An `IAppNavigationPlanner` plans a navigation: given a request, the route it resolved to and the state the app is in, it says which state the app is to be in once the navigation has been carried out. An app supplies one planner. It can write one, as a class that implements the interface, or declare [navigation models](navigation-models.md) that [the standard planner](navigation-models.md#the-standard-planner), `NavigationModelPlanner`, turns into plans.

This planner is for an app of one window. It pushes every item onto the stack of that window, leaves the state as it is when home is asked for where home is on top, and refuses what it cannot plan. It reads neither the disposition nor the window of the request, which a planner for an app with more shapes would.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

IAppNavigationPlanner planner = new ShopPlanner();
NavigationState current = new(
[
    new WindowNode("main", new StackNode("root", [new RouteEntry("home", new HomeRoute())])),
]);

// A context is made by the code that runs a navigation. A test makes one to call a planner.
ItemRoute route = new(42);
RouterNavigationRequest request = RouterNavigationRequest.FromRoute(route, NavigationRequestSource.Test);
NavigationPlanningContext context = new(request, route, request.Metadata, current, operationId: "test-1");

NavigationPlan plan = await planner.CreatePlanAsync(context);
var stack = (StackNode)plan.TargetState.ActiveWindow!.Root!;

Console.WriteLine(plan.Kind);                         // Navigate
Console.WriteLine(stack.Entries.Count);               // 2
Console.WriteLine(stack.Top.Route);                   // ItemRoute { Id = 42 }
Console.WriteLine(stack.Top.Id.StartsWith("item-"));  // True
Console.WriteLine(((StackNode)current.ActiveWindow!.Root!).Entries.Count);   // 1: the planner changed nothing

public sealed class ShopPlanner : IAppNavigationPlanner
{
    public ValueTask<NavigationPlan> CreatePlanAsync(
        NavigationPlanningContext context,
        CancellationToken cancellationToken = default)
    {
        NavigationState current = context.CurrentState;
        switch (context.Route)
        {
            // Asking for home where home is already on top changes nothing.
            case HomeRoute when current.ActiveWindow is { Root: StackNode { Top.Route: HomeRoute } }:
                return ValueTask.FromResult(new NavigationPlan(current));

            // An item is pushed onto the stack of the active window, with the metadata that travels with it, under
            // an id of its own, so that the same item can be shown twice.
            case ItemRoute item when current.ActiveWindow is { Root: StackNode stack } window:
                RouteEntry entry = new($"item-{Guid.NewGuid():N}", item, context.Metadata);
                NavigationState pushed = current.WithWindow(window.WithRoot(stack.Push(entry)));
                return ValueTask.FromResult(new NavigationPlan(pushed));

            default:
                throw new NotSupportedException("This planner cannot plan the route from the state the app is in.");
        }
    }
}

public sealed record HomeRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

- **A planner decides; it changes nothing.** It reads the context it is given, which is never `null`, and returns a plan. Whether that plan is ever shown is not its concern: the navigation can still fail or be cancelled after it. So a planner must not keep a record of what it planned as if it had happened, and must not change the app's state as a side effect.
- **The destination is the context's.** A planner reads where the navigation goes from the `Route` and `Metadata` of the context, not from the request, whose route is `null` when it was made for a URI, and puts that metadata on the route entry it makes for the route. From the request it reads how the navigation was asked for.
- **The plan is of the kind `Navigate` and is not `null`.** Its target state is the whole state the app is to be in: usually the current state of the context with one thing changed, made with the methods that [make a changed copy](navigation-state.md#making-a-changed-copy), keeping what the navigation does not touch. For a navigation that changes nothing, it is the current state itself. A plan that is `null` or of another kind fails the navigation. A [reason](#reason), when the plan has one, is fixed words.
- **A planner chooses the id of each route entry it adds.** The id must be one that no other entry of the target state has, since [the id of an entry is used once in the whole state](navigation-state.md#the-state): a state that repeats one cannot be made, and the exception fails the navigation. So the same route shown a second time needs a new id, which is why the example makes one from a new `Guid`. An entry that a planner carries over from the current state keeps its id, which is what says that it is the same occurrence of its route.
- **A planner carries out the request's [disposition](requests.md#dispositions) as it understands it,** and marks the plan as a [contextual fallback](#contextual-fallback) when it shows the destination in its declared shape because what was asked for could not be done. A planner written by hand is given `Auto` as it is, and decides what it means.
- **A planner decides what a request's window means.** A request's `WindowId` can be that of a window that is not the active one, or of no window of the state, and the current state can have no window at all, as `NavigationState.Empty` has none. What to do then is the planner's to decide.
- **A planner that cannot plan a route throws.** It does not return a plan that leads nowhere. An exception a planner throws fails the navigation, and the state the app is in does not change. It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once. An exception from the `Equals` of a route or of a metadata value, which [making the context](#what-a-planner-is-given) can call, fails the navigation as well, before the planner is called.
- **The token is cancelled when the navigation is.** A planner that waits for anything passes it on. A planner that stops because of the token throws `OperationCanceledException`, or returns a task that is cancelled. That ends the navigation as any exception from a planner does: the navigation throws it, and the state does not change. A planner need not look at the token: one that returns a plan although the token is cancelled has done nothing wrong.
- **A router calls its planner for one operation at a time,** and for as long as the planner runs the state of the router is the current state of the context. The call can come from any thread. A planner that several routers share can be called by them at once. A planner must not start another operation on the router that called it and wait for it: operations run one at a time, so the two would wait for each other forever.

## What a planner is given

A `NavigationPlanningContext` is what a planner is given to plan one navigation. The code that runs a navigation makes it, and a test makes one to call a planner, as the example above does.

| Part | What it is |
| --- | --- |
| `Request` | the [request](requests.md#the-request) that is being planned: how the navigation was asked for, with its disposition, the window it is for, its source, its provenance and when it was made. It is the request as the steps before planning left it: a [request transformer](transformers.md) or a [request policy](policies.md) can have changed its target, its metadata, its disposition or its window. Its source, its time and its provenance equal those the navigation was asked with |
| `Route` | the route the request resolved to: where the navigation goes |
| `Metadata` | the [route metadata](routing.md#route-metadata) that travels with the route |
| `CurrentState` | the [state](navigation-state.md#the-state) the app is in, which a plan is made from |
| `OperationId` | the id of the operation, which ties together what is recorded of it, such as diagnostics. It is no part of where the navigation goes |

`Route` and `Metadata` are the destination the request resolved to.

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
