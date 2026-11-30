# Planning

Planning turns a navigation request, and where the app is, into the state the app is to be in. [The path of one navigation](architecture.md#the-path-of-one-navigation) describes where it happens. For now this page describes [the plan](#the-plan), which is what planning produces; the planner that makes one, and what it is given, arrive with the code that builds them.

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

- **A plan holds the complete target state, not the steps to reach it.** The code that shows the state works out what has to change from the state the app is in now.
- **A plan always holds a valid state.** A navigation state that breaks a rule [cannot be made](navigation-state.md#the-state), so nothing checks the rules of that state again. Code that is given a plan can still refuse it for reasons of its own, as code that can show only some shapes of state does.
- **A plan can lead to the state the app is already in,** when there is nothing to change. Its target state then equals the current one.
- `new NavigationPlan(targetState)` is a plan for a navigation: its kind is `Navigate`, it is not a contextual fallback, and it has no reason. `new NavigationPlan(targetState, kind, contextualFallback, reason)` gives every part.

### Kinds

| Kind | The plan |
| --- | --- |
| `Navigate` | carries out a navigation request. A planner makes it. It is the default value |
| `Back` | carries out one Back from the current state. A back navigator makes it |
| `Reconcile` | takes in a change the user made directly on the navigation surface. The router makes it, and its target state is the state the host already shows |
| `Refresh` | reapplies the current state, as after the host has recreated what it shows. The router makes it, and its target state is the current state, unchanged |

Every operation that changes or reapplies the state is carried out from a plan, so that the code that shows a state is told in one way what it is to show and why. Nothing is planned for a reconciliation or a refresh: the router makes their plans itself, from a state it already has.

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
