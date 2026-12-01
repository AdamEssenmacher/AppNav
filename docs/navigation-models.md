# Navigation models

A navigation model declares how a set of routes is shown: the shape each of them has when it is shown on its own, and how one of them is added to where the app is. A planner that works from models asks one for the state a navigation is to lead to, so an app that declares models does not write a [planner](planning.md#the-planner). This guide describes [the model](#the-model) and [what a model is asked](#what-a-model-is-asked). The types are in the `AdamE.AppNav.Planning` namespace.

The models the library supplies, for a stack and for a branch host such as tabs, and the standard planner that works from models, are not built yet. Until they are, this guide describes the contract they will keep, which is also the contract of a model an app writes itself.

## The model

An `INavigationModel` is the part of planning that knows shapes. The planner that asks it reads the request and decides what is asked for: it knows [dispositions](requests.md#dispositions), sources and [fallbacks](planning.md#contextual-fallback), and a model knows none of them. A model says which routes it shows, and is asked for one of two states: the canonical state, in which a route is shown in its declared shape whatever the window showed, or a contextual state, in which the route is added to where the app is or put in place of what is on top.

This model is for windows that each hold one stack whose root is home, with items over it.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

INavigationModel model = new ShopModel();

// A link to an item opens it over home, whatever the app showed: here, nothing.
NavigationState fromLink = model.CreateCanonicalState(
    NavigationState.Empty, new ItemRoute(7), RouteMetadata.Empty, windowId: null);
var linked = (StackNode)fromLink.ActiveWindow!.Root!;

Console.WriteLine(fromLink.ActiveWindowId);              // main
Console.WriteLine(linked.Entries.Count);                 // 2
Console.WriteLine(linked.Entries[0].Route);              // HomeRoute { }
Console.WriteLine(linked.Top.Route);                     // ItemRoute { Id = 7 }

// A button in the app pushes another item onto what is there.
NavigationState? pushed = model.TryCreateContextualState(
    fromLink, new ItemRoute(42), RouteMetadata.Empty, ContextualChange.Push);

Console.WriteLine(((StackNode)pushed!.ActiveWindow!.Root!).Entries.Count);   // 3
Console.WriteLine(linked.Entries.Count);                 // 2: the model changed nothing

// With no window there is nothing to add to, so the model declines.
NavigationState? declined = model.TryCreateContextualState(
    NavigationState.Empty, new ItemRoute(42), RouteMetadata.Empty, ContextualChange.Push);

Console.WriteLine(declined is null);                     // True
Console.WriteLine(model.Maps(new HelpRoute()));          // False

public sealed class ShopModel : INavigationModel
{
    public bool Maps(AppRoute route) => route is HomeRoute or ItemRoute;

    public NavigationState CreateCanonicalState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        string? windowId)
    {
        // The window the request names. With none named it is the active one, or a window of its own where the
        // state has no window.
        string id = windowId ?? currentState.ActiveWindowId ?? "main";

        // Ids that hold the id of the window, so that two windows can show the same route.
        List<RouteEntry> entries = route switch
        {
            HomeRoute => [new RouteEntry($"{id}:home", route, metadata)],
            ItemRoute item =>
            [
                new RouteEntry($"{id}:home", new HomeRoute()),
                new RouteEntry($"{id}:item:{item.Id}", item, metadata),
            ],
            _ => throw new NotSupportedException("This model does not map the route."),
        };

        // The window is made anew, so what it showed is gone, its modals included. The other windows are kept,
        // and the window the route is shown in is the active one.
        WindowNode window = new(id, new StackNode("root", entries));
        NavigationState state = currentState.FindWindow(id) is null
            ? currentState.AddWindow(window)
            : currentState.WithWindow(window);
        return state.WithActiveWindow(id);
    }

    public NavigationState? TryCreateContextualState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        ContextualChange change)
    {
        if (!Maps(route))
            throw new NotSupportedException("This model does not map the route.");

        // Where the app is, is the active window. This model adds only to a stack with no modal over it.
        if (currentState.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 } window)
            return null;

        // Home is not pushed. Asked for where it is on top, its entry stays, under its id, and is given the
        // metadata that came with the route. Asked for over an item, the model declines.
        if (route is HomeRoute)
        {
            if (stack.Top.Route is not HomeRoute)
                return null;

            RouteEntry home = stack.Top.WithMetadata(metadata);
            return currentState.WithWindow(window.WithRoot(stack.WithEntries([.. stack.Entries.SkipLast(1), home])));
        }

        // An id of its own for each entry, so that the same item can be shown twice.
        RouteEntry entry = new($"item-{Guid.NewGuid():N}", route, metadata);
        StackNode? changed = change switch
        {
            ContextualChange.Push => stack.Push(entry),
            ContextualChange.ReplaceTop when stack.Entries.Count > 1 => stack.Pop().Push(entry),
            _ => null,
        };

        return changed is null ? null : currentState.WithWindow(window.WithRoot(changed));
    }
}

public sealed record HomeRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
public sealed record HelpRoute : AppRoute;
```

- **A model decides; it changes nothing.** It reads what it is given and returns a state. Whether that state is ever shown is not its concern: the planner can choose another, and the navigation can fail or be cancelled. So a model must not keep a record of what it returned as if it had happened, and must not change the app's state as a side effect.
- **A model returns without waiting for anything.** Its methods are given no token and are not asynchronous.
- **`Maps` says whether the model shows a route.** Its answer depends on the route alone: equal routes get the same answer, every time. A planner asks a model for a state only for a route the model maps, and a model that is asked for another throws.
- **A model chooses the id of each route entry it adds.** The id must be one that no other entry of the state it returns has, since [the id of an entry is used once in the whole state](navigation-state.md#the-state): a state that repeats one cannot be made, and the exception fails the navigation. That counts the entries of the windows the model does not touch. The example puts the id of the window in the ids of its canonical entries, so that two windows it made can show the same route. That does not help against an entry that something else made under the same id in another window: the state cannot then be made, and the navigation fails.
- **An entry's id says which occurrence of its route it is.** An entry that a model carries over from the current state keeps its id. A model gives an entry it makes an id that the current state has only when it means that occurrence: the example's canonical state shows home under the same id each time it makes a window, so in a window this model made it is the same home, and gives each pushed item an id of its own, so the same item pushed twice is two occurrences.
- **The entry a model makes for the route, or goes back to, carries the metadata the model is given.** An entry that was there and that the model goes back to is put in again with the metadata given, under the id it had, as the example does for home. An entry a model makes for another route, as the example makes one for home under an item, does not carry it, since that metadata was meant for the route that was asked for. What metadata such an entry has is the model's to decide: the example gives it none.
- **A model that cannot make the canonical state for a route it maps throws.** It does not return a state that does not show the route. An exception a model throws fails the navigation, and the state the app is in does not change.
- **The calls can come from any thread,** and a model that several routers share can be called by them at once. A model that holds nothing that changes, as the example holds nothing at all, is safe to share.

## What a model is asked

| Method | What it returns |
| --- | --- |
| `Maps(route)` | whether the model shows the route |
| `CreateCanonicalState(currentState, route, metadata, windowId)` | the state in which the route is shown in the shape the model declares for it |
| `TryCreateContextualState(currentState, route, metadata, change)` | the current state with the route added to where the app is, or put in place of what is on top, or `null` when that cannot be done |

A model is never given a `null` state, route or metadata. `metadata` is the [route metadata](routing.md#route-metadata) that travels with the route.

### The canonical state

`CreateCanonicalState` returns the state in which the route is shown in its declared shape, whatever the window showed, so that a link opens its destination in the same shape whatever the user was looking at. It is what a request with the disposition `Canonical` asks for, and what a planner can [fall back](planning.md#contextual-fallback) to when a contextual change cannot be made.

- **It never returns `null`.** A model that cannot make the canonical state for a route it maps throws.
- **`windowId` is the id of the window the request names,** or `null` when the request names none, which is [how the active window is written](requests.md#the-request).
- **The route is shown in the window named** where the current state has it, whether or not it is the active one, and in the active window where none is named.
- **The window need not be there.** The id can name no window of the current state, and the current state can have no window at all, as `NavigationState.Empty` has none, so that there is no active window either. What the model does in these two cases is the model's to decide: the example adds a window under the id named, and makes a window of its own, `main`, where none is named and the state has none.
- **The state is the whole state.** The window the model shows the route in is the active window of the state it returns, and the other windows are kept as they are.

### The contextual state

`TryCreateContextualState` returns the current state with the route added to where the app is, or put in place of what is on top. Where the app is, is in the active window of the current state, which is the active window of the state returned as well.

| `ContextualChange` | What is asked | The disposition that asks for it |
| --- | --- | --- |
| `Push` | the route is added to where the app is, as pushing it onto the current stack does | `Contextual` |
| `ReplaceTop` | the route is put in place of what is on top | `ReplaceCurrent` |

- **A model is given the change, not the disposition.** What `Auto` means is decided by the planner that asks the model.
- **A model that cannot make the change returns `null`, and does not throw.** The current state can be one that another model made, or one with no window. The planner that asked can then ask for the canonical state instead, as the standard planner does. The example declines to put an item in place of its root, to change a window that shows a modal, and to change a root that is not a stack.
- **What a change does to the entries that are there is the model's to decide.** Where home is asked for and home is on top, the example adds nothing: it keeps the entry that is there, with the metadata given. Where home is asked for over an item, it declines.
- The numbers of the changes, `Push` 0 and `ReplaceTop` 1, are fixed once released; code that stores a change should store its name.
