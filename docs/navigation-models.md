# Navigation models

A navigation model declares how a set of routes is shown: the shape each of them has when it is shown on its own, and how one of them is added to where the app is. A planner that works from models asks one for the state a navigation is to lead to, so an app that declares models does not write a [planner](planning.md#the-planner). This guide describes [the model](#the-model), [what a model is asked](#what-a-model-is-asked), the two models the library supplies, [the stack model](#the-stack-model) and [the branch-host model](#the-branch-host-model), and [the standard planner](#the-standard-planner), which plans from models. The types are in the `AdamE.AppNav.Planning` namespace.

The contract this guide describes is the one the models of the library keep, and also the contract of a model an app writes itself.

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
        WindowNode? shown = currentState.FindWindow(id);

        // Where the window shows a stack of this model's shape, its root is carried over, under its id: it is the
        // same home. Otherwise a home is made, under an id of its own, as every item is.
        RouteEntry root = shown is { Root: StackNode stack } && IsShopStack(stack)
            ? stack.Entries[0]
            : new RouteEntry($"home-{Guid.NewGuid():N}", new HomeRoute());

        List<RouteEntry> entries = route switch
        {
            HomeRoute => [root.WithMetadata(metadata)],
            ItemRoute => [root, new RouteEntry($"item-{Guid.NewGuid():N}", route, metadata)],
            _ => throw new NotSupportedException("This model does not map the route."),
        };

        // The window is made anew, so whatever else it showed is gone, its modals included. The other windows are
        // kept, and the window the route is shown in is the active one.
        WindowNode window = new(id, new StackNode("root", entries));
        NavigationState state = shown is null ? currentState.AddWindow(window) : currentState.WithWindow(window);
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

        // Where the app is, is the active window. This model changes only a stack of its own shape, with no modal
        // over it. A stack of another shape is not its to change.
        if (currentState.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 } window || !IsShopStack(stack))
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

    // The shape this model declares: home as the root, and nothing but items over it.
    private static bool IsShopStack(StackNode stack) =>
        stack.Entries[0].Route is HomeRoute && stack.Entries.Skip(1).All(entry => entry.Route is ItemRoute);
}

public sealed record HomeRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
public sealed record HelpRoute : AppRoute;
```

- **A model decides; it changes nothing.** It reads what it is given and returns a state. Whether that state is ever shown is not its concern: the planner can choose another, and the navigation can fail or be cancelled. So a model must not keep a record of what it returned as if it had happened, and must not change the app's state as a side effect.
- **A model returns without waiting for anything.** Its methods are given no token and are not asynchronous.
- **`Maps` says whether the model shows a route.** Its answer depends on the route alone: equal routes get the same answer, every time. A planner asks a model for a state only for a route the model maps, and a model that is asked for another throws.
- **A model chooses the id of each route entry it adds.** The id must be one that no other entry of the state it returns has, since [the id of an entry is used once in the whole state](navigation-state.md#the-state): a state that repeats one cannot be made, and the exception fails the navigation. That counts the entries of the windows the model does not touch. The example makes each id from a new `Guid`, so that none it makes is used anywhere else.
- **An entry's id says which occurrence of its route it is.** An entry that a model carries over from the current state keeps its id. A model gives an entry it makes an id that the current state has only when it means that occurrence, and never the id of an entry for another route. The example gives a new entry a new id: for a canonical state it carries over the home that is the root of the window's stack, where that stack has the model's shape, so it is the same home, and makes every other entry under a new id, so the same item shown twice is two occurrences. The home it carries over or goes back to keeps its id, also where it is put in again with other metadata.
- **The entry a model makes for the route, or goes back to, carries the metadata the model is given.** An entry that was there and that the model goes back to is put in again with the metadata given, under the id it had, as the example does for home. An entry a model makes or keeps for another route, as the example has home under an item, does not carry it, since that metadata was meant for the route that was asked for. What metadata such an entry has is the model's to decide: the example leaves a home it carries over the metadata it had, and gives a home it makes none.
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
- **A model that cannot make the change returns `null`, and does not throw.** The current state can be one that another model made, or one with no window. The planner that asked can then ask for the canonical state instead, as the standard planner does. Declining is for a change that cannot be made where the app is: a model that finds a mistake in what it was set up with, as in the ids it gives its entries, throws, as it does for a canonical state. The example declines to put an item in place of its root, to change a window that shows a modal, and to change a root that does not have its shape: one that is not a stack, or a stack that is not home with nothing but items over it.
- **What a change does to the entries that are there is the model's to decide.** Where home is asked for and home is on top, the example adds nothing: it keeps the entry that is there, with the metadata given. Where home is asked for over an item, it declines.
- The numbers of the changes, `Push` 0 and `ReplaceTop` 1, are fixed once released; code that stores a change should store its name.

## The stack model

A `StackNavigationModel` is a model for routes that are shown in one stack. An app declares it with a `StackNavigationModelBuilder`: the ids of the window and of the stack the model makes, and a recipe for each route type, which says how the id of the route's entry is made, which route it is shown under, and how it is added to a stack.

This model is for an app of games. Home is the root, a game is shown over home, and a mission over its game.

```csharp
using System.Globalization;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

StackNavigationModel model = new StackNavigationModelBuilder(windowId: "main", stackId: "main-stack")
    .Map<HomeRoute>(_ => "home")
    .Map<GameRoute>(game => $"game/{Id(game.GameId)}", recipe => recipe.Under(_ => new HomeRoute()))
    .Map<MissionRoute>(
        mission => $"mission/{Id(mission.GameId)}/{Id(mission.MissionId)}",
        recipe => recipe.Under(mission => new GameRoute(mission.GameId)))
    .Build();

// A value goes into an id after its length, so that it cannot run into the next part, whatever it holds.
static string Id(string value) => $"{value.Length.ToString(CultureInfo.InvariantCulture)}:{value}";

// A link to a mission opens it over its game, over home, whatever the app showed: here, nothing.
NavigationState state = model.CreateCanonicalState(
    NavigationState.Empty, new MissionRoute("7", "3"), RouteMetadata.Empty, windowId: null);
var stack = (StackNode)state.ActiveWindow!.Root!;

Console.WriteLine(state.ActiveWindowId);                 // main
Console.WriteLine(stack.Id);                             // main-stack
foreach (RouteEntry entry in stack.Entries)
    Console.WriteLine($"{entry.Id} = {entry.Route}");
// home = HomeRoute { }
// game/1:7 = GameRoute { GameId = 7 }
// mission/1:7/1:3 = MissionRoute { GameId = 7, MissionId = 3 }

Console.WriteLine(model.Maps(new HelpRoute()));          // False

public sealed record HomeRoute : AppRoute;
public sealed record GameRoute(string GameId) : AppRoute;
public sealed record MissionRoute(string GameId, string MissionId) : AppRoute;
public sealed record HelpRoute : AppRoute;
```

### Declaring a model

- **`new StackNavigationModelBuilder(windowId, stackId)` names what the model makes:** the window it adds where the state has no window and the request names none, and the stack it makes as the root of a window. An id that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`; the `ParamName` is `windowId` or `stackId`, the window id checked first. The model has both, as `WindowId` and `StackId`.
- **`Map<TRoute>(entryId)` maps a route type that is a root,** one that is shown under no other route. `entryId` is a function that returns the id of the entry that shows a route.
- **`Map<TRoute>(entryId, configure)` maps a route type with the rest of its recipe,** which `configure` declares on the `StackRouteRecipeBuilder<TRoute>` it is given. A `null` `configure` declares nothing more, as the shorter call does.
- **`Under(parent)` declares the route a route is shown under.** `parent` is a function that returns the parent of a route, as the example returns the game of a mission. A `null` function throws `ArgumentNullException` whose `ParamName` is `parent`, and a second `Under` on the same recipe throws `InvalidOperationException`.
- **`Scope(scope)`, `FromAnyScope()`, `Slot(slot)`, `ResetsStack()` and `PushesWithParent()` declare how a route is added to a stack,** as [Contextual changes of a stack model](#contextual-changes-of-a-stack-model) describes. `scope` and `slot` are functions of the route that return a text or `null`. A `null` function throws `ArgumentNullException` whose `ParamName` is `scope` or `slot`, and a second `Scope` or a second `Slot` on the same recipe throws `InvalidOperationException`. The three that take no function can be declared more than once, which is the same as once.
- **A recipe that declares `PushesWithParent` declares its parent too,** with `Under`, before or after. One that does not is rejected once `configure` has returned: `Map` throws `InvalidOperationException`, and the route type is not mapped.
- **A route is mapped by its exact type.** A route of a type derived from a mapped type is not mapped by that, and `Maps` is `false` for it unless its own type is mapped as well. So an abstract type cannot be mapped, since no route is exactly of it, and a type cannot be mapped twice: both throw `ArgumentException` whose `ParamName` is `TRoute`, and whose message names the type. A `null` `entryId` throws `ArgumentNullException` and is checked first; all three are checked before `configure` is called. A `configure` that itself maps the same type on the same builder makes the outer call the second mapping, which throws the same exception once `configure` has returned.
- **A mapping that fails is not made.** An exception that `configure` throws comes out unchanged, and the call that was given that `configure` maps nothing. A mapping that `configure` itself made on the builder before it threw is another call's, and stays. So the route type can be mapped again, unless `configure` mapped it itself.
- **`Build` makes an immutable model.** Mappings made on the builder afterwards are not in it; `Build` can be called again for a model that has them. A model with no mappings is valid and maps no route. A builder is for one thread; a model is safe to share across threads and routers as far as the functions of its recipes are.

### The declared shape

The declared shape of a route is one stack. A route with no parent is a root, and its stack is the route alone. The stack of a route with a parent is the stack of the parent with the route on top, so the entries are the route's ancestors, the root first, and the route last.

- **The route's entry carries the metadata the model is given, and its ancestors' entries carry none.** The metadata was meant for the route that was asked for.
- **Whether a parent is mapped is found when an entry is made for it,** not when the model is built, since the parent is not known until there is a route.
- **The functions of a recipe are called each time the model is asked for a state,** as far as that state needs them, and can be called from several threads at once. An exception one of them throws is not the model's: it comes out unchanged.

A recipe that breaks a rule fails the navigation: making the entries for a route, for its declared shape or for a contextual change, throws `InvalidOperationException`.

| Mistake | What the message says |
| --- | --- |
| an entry id function returns `null`, an empty id or one of only white space | that the function returned such an id |
| a parent function returns `null` | that the function returned no route |
| a parent function returns a route the model does not map | that the route is not mapped |
| more than 64 entries would be made for one route, as when recipes name each other as parents in a circle | that more than 64 entries would be made |

The messages contain no id and no part of a route.

### The canonical state of a stack model

`CreateCanonicalState` shows the declared shape of a route in a window, as [every model's canonical state](#the-canonical-state) does.

- **The window is the one the request names, or the active window when it names none.** Where the id names no window of the current state, the model adds a window under that id, after the others. Where none is named and the state has no window, it adds one under its `WindowId`. Window ids are compared ordinally and case-sensitively, as a state compares them.
- **The root of the window is a stack** with the model's `StackId` and the entries of the declared shape, and the window has no modals. Whatever else the window showed is gone.
- **The window is the active window of the state returned,** and the other windows are kept, the same windows.
- **Equal arguments give equal states,** as long as the functions of the recipes return the same for the same arguments. The state depends on nothing of the current state but its windows and which of them is active.
- A `null` state, route or metadata throws `ArgumentNullException`. A window id that is empty or only white space, and a route the model does not map, throw `ArgumentException` whose `ParamName` is `windowId` or `route`. The arguments are checked in the order they are given, and whether the route is mapped last.

### Entry ids

The id of each entry the model makes, for a declared shape or for a contextual change, is what the entry id function of its recipe returns for the route. [An id says which occurrence of a route an entry is](#the-model), so the function returns the same id for equal routes and different ids for routes that are not equal: the example makes a game's id from its `GameId`, and gives home, which has no values, one fixed id. To keep routes that are not equal from being given the same id, the example begins the ids of each route type with a word of its own, and writes each value after its length, as `1:7` for `7`, so that where a value ends does not depend on what it holds. The word keeps two route types that have the same values apart, and the lengths keep the values of one route apart: without them, the mission `1` of the game `7/3` and the mission `3/1` of the game `7` would be given one id. The value itself is written as it is, so two values that differ in any character give different ids, as ids are compared. Ids are compared ordinally and case-sensitively, as a state compares them.

- **An entry that the window showed under the same id, for an equal route, is the same occurrence.** That is no mistake: the navigation goes on, and the entry is put in again with the metadata the model gives it. Showing the same game again in the same window is such a case.
- **An id that the window uses for a route that is not equal is refused,** wherever in the window that entry is: in its root, whatever kind of node that is, in a modal or in the content of one. Whether the routes are equal is asked of the route of the entry that is there, with its `Equals`, given the route of the entry that is made, and an exception it throws comes out unchanged. An entry that is carried over into the state returned, the same entry, is not asked.
- **An id that two of the entries made for one route share is refused.**
- **An id that an entry of another window has is refused,** also where that entry shows an equal route, since [an id is used once in the whole state](navigation-state.md#the-state).

Each of the three refusals throws `InvalidOperationException`, whose message contains no id and no part of a route, and fails the navigation.

An app whose windows can show the same route gives `Map` a function that also takes the id of the window, and puts that id in the id it returns. Every route type of a declared shape needs it, the ancestors too: a game in a second window is shown over a home of that window.

```csharp
using System.Globalization;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

StackNavigationModel model = new StackNavigationModelBuilder(windowId: "main", stackId: "main-stack")
    .Map<HomeRoute>((_, windowId) => $"home/{Id(windowId)}")
    .Map<GameRoute>(
        (game, windowId) => $"game/{Id(windowId)}/{Id(game.GameId)}",
        recipe => recipe.Under(_ => new HomeRoute()))
    .Build();

NavigationState one = model.CreateCanonicalState(
    NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null);
NavigationState two = model.CreateCanonicalState(one, new GameRoute("7"), RouteMetadata.Empty, windowId: "second");

foreach (WindowNode window in two.Windows)
    Console.WriteLine(string.Join(", ", ((StackNode)window.Root!).Entries.Select(entry => entry.Id)));
// home/4:main, game/4:main/1:7
// home/6:second, game/6:second/1:7

Console.WriteLine(two.ActiveWindowId);                   // second

static string Id(string value) => $"{value.Length.ToString(CultureInfo.InvariantCulture)}:{value}";

public sealed record HomeRoute : AppRoute;
public sealed record GameRoute(string GameId) : AppRoute;
```

The function is given the id of the window the route is shown in, which is never `null`, for the route and for each of its ancestors.

### Contextual changes of a stack model

`TryCreateContextualState` changes the stack of the active window, as [every model's contextual state](#the-contextual-state) is made where the app is. This model is for games. A game is a root, and it and its missions have the game as their scope. Help can be shown from anywhere. Navigating to home leaves only home in the stack.

```csharp
using System.Globalization;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

StackNavigationModel model = new StackNavigationModelBuilder(windowId: "main", stackId: "main-stack")
    .Map<HomeRoute>(_ => "home", recipe => recipe.FromAnyScope().ResetsStack())
    .Map<HelpRoute>(_ => "help", recipe => recipe.FromAnyScope())
    .Map<GameRoute>(game => $"game/{Id(game.GameId)}", recipe => recipe.Scope(game => game.GameId))
    .Map<MissionRoute>(
        mission => $"mission/{Id(mission.GameId)}/{Id(mission.MissionId)}",
        recipe => recipe.Under(mission => new GameRoute(mission.GameId)).Scope(mission => mission.GameId))
    .Build();

NavigationState game = model.CreateCanonicalState(
    NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null);
Show(game);                                               // game/1:7

// A mission of the game is pushed onto the stack, and help over it.
NavigationState mission = Push(game, new MissionRoute("7", "3"))!;
NavigationState help = Push(mission, new HelpRoute())!;
Show(help);                                               // game/1:7, mission/1:7/1:3, help

// A mission of another game is of another scope: the model declines, and a planner falls back.
Console.WriteLine(Push(help, new MissionRoute("8", "1")) is null);   // True

// The game is in the stack already, so the stack goes back to it.
Show(Push(help, new GameRoute("7"))!);                    // game/1:7

// Home resets the stack to its declared shape, which is home alone.
Show(Push(help, new HomeRoute())!);                       // home

// Replacing puts the route in place of the top.
Show(model.TryCreateContextualState(
    mission, new MissionRoute("7", "4"), RouteMetadata.Empty, ContextualChange.ReplaceTop)!);
// game/1:7, mission/1:7/1:4

NavigationState? Push(NavigationState state, AppRoute route) =>
    model.TryCreateContextualState(state, route, RouteMetadata.Empty, ContextualChange.Push);

static void Show(NavigationState state) =>
    Console.WriteLine(string.Join(", ", ((StackNode)state.ActiveWindow!.Root!).Entries.Select(entry => entry.Id)));

static string Id(string value) => $"{value.Length.ToString(CultureInfo.InvariantCulture)}:{value}";

public sealed record HomeRoute : AppRoute;
public sealed record HelpRoute : AppRoute;
public sealed record GameRoute(string GameId) : AppRoute;
public sealed record MissionRoute(string GameId, string MissionId) : AppRoute;
```

**Where a change is made.**

- **The model changes only a stack of its own with no modal over it.** The root of the active window must be a stack whose id is the model's `StackId`, compared ordinally and case-sensitively, every entry of which shows a route the model maps, and the window must have no modals. Anywhere else, and where the current state has no window, the model declines by returning `null`. What the other windows show does not make it decline.
- **The state returned is the current state with the entries of that stack changed.** The stack keeps its id, the window is still the active one, and every other window is kept, the same window. The entries that stay in the stack are carried over, the same entries.
- **The arguments are checked first.** A `null` state, route or metadata throws `ArgumentNullException`, a change that is not a value of `ContextualChange` throws `ArgumentOutOfRangeException` whose `ParamName` is `change`, and a route the model does not map throws `ArgumentException` whose `ParamName` is `route`, in that order, also where the model would decline.

**Scopes.** A recipe can declare the scope of a route, with `Scope`: what the route belongs to, as the game of a mission.

- **The scope of a stack is the scope of the route of its root,** as the recipe of that route declares it. What is over the root does not change it.
- **The incoming route must match the scope of the stack unless its recipe declares `FromAnyScope`.** The model compares scopes ordinally and case-sensitively.
- **Having no scope is a scope like any other.** A route whose recipe declares no scope has none, as one whose scope function returns `null` has none, and the routes that have none are in one scope together. When no recipe declares a scope, the route and stack always pass the scope check. A route with no scope is declined in a stack that has one unless it declares `FromAnyScope`. An empty scope is a scope, and not the same as none.
- **A route whose recipe declares `FromAnyScope` is added whatever the scope of the stack.** The scope its recipe declares still counts where such a route is the root of a stack: it is the scope of that stack.

**What is added.** The entry of the route is added, with the metadata the model is given.

- **For `Push`, the entry is put in place of the lowest entry of the stack that has its id or its slot, and every entry above that one is gone.** Where no entry has either, it is added on top. An entry is found by its id or its slot, never by its route. So a route that is in the stack already, under the id its recipe gives it, is not added a second time. Its entry is put in again with the metadata given, under that id. Where no lower entry matches, the stack goes back to it. Where a lower entry has its slot, it takes the place of that entry, and the entries between the two are gone as well. An entry that shows an equal route under another id, as in a state the model did not make, is another occurrence, and is treated as any other entry is. It is gone where it has the slot of an entry that is added, and where it is above the entry whose place they take. Otherwise it stays, and the route is added as well.
- **For `ReplaceTop`, the top entry is taken off first,** also where it is the only one. The entry is then put in the same way. The scope is asked of the root before the top is taken off, so a route replaces a root only where its scope is that of the root, or where its recipe declares `FromAnyScope`.
- **A recipe can use `Slot` to match a route against entries already in the stack.** For example, a shop can give every product detail route the same slot so opening a new product replaces the previous detail entry. When a parent and child are pushed together, each matches against the existing stack. Both entries are added even if they share a slot. Slots are compared ordinally and case-sensitively, and an empty slot is a slot. A route whose recipe declares no slot has none, as one whose slot function returns `null` has none, and takes no entry's place by a slot.
- **A route whose recipe declares `PushesWithParent` brings its parent along.** The entry of the parent is added with the route's, under it and with no metadata. Where the parent's own recipe declares the same, the parent of the parent is added under both, and so on, as far as the recipes say. These entries are put in together: in place of the lowest entry of the stack that has the id or the slot of one of them, with every entry above that one gone, or on top where no entry has either. So the parent comes along also where the route takes the place of an entry that was there. A parent that is in the stack already, under the id its recipe gives it, is put in again with no metadata, and is not added a second time. The stack goes back to it only where no lower entry has the id or the slot of one of the entries that are added.
- **A route whose recipe declares `ResetsStack` gives the stack its declared shape:** the entries of the stack become those of [the declared shape](#the-declared-shape) of the route, whatever the stack held and whichever change was asked for. It is still a contextual change, and the model declines it where it would decline another.

The [rules for entry ids](#entry-ids) hold for the entries a contextual change makes as for those of a declared shape, and so do the mistakes of a recipe: both throw, where a change that cannot be made where the app is, is declined. An exception from a scope function or a slot function is not the model's: it comes out unchanged.

## The branch-host model

A `BranchHostNavigationModel` is a model for routes that are shown in a [branch host](navigation-state.md#branch-hosts), such as tabs. An app declares it with a `BranchHostNavigationModelBuilder`: the ids of the window and of the host the model makes, the branches of the host, and a recipe for each route type, which says which branch a route is shown in, how the id of the route's entry is made, which route it is shown under, and how it is added to the stack of its branch.

This model is for a shop with three tabs. Every route is of a store. A product is shown over the catalog of its store.

```csharp
using System.Globalization;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

BranchHostNavigationModel model = new BranchHostNavigationModelBuilder(windowId: "main", hostId: "tabs")
    .Branch("home", route => new StoreRoute(StoreOf(route)))
    .Branch("catalog", route => new CatalogRoute(StoreOf(route)))
    .Branch("cart", route => new CartRoute(StoreOf(route)))
    .DefaultBranch("home")
    .Map<StoreRoute>("home", store => $"store/{Id(store.StoreId)}")
    .Map<CatalogRoute>("catalog", catalog => $"catalog/{Id(catalog.StoreId)}")
    .Map<ProductRoute>(
        "catalog",
        product => $"product/{Id(product.StoreId)}/{Id(product.ProductId)}",
        recipe => recipe.Under(product => new CatalogRoute(product.StoreId)))
    .Map<CartRoute>("cart", cart => $"cart/{Id(cart.StoreId)}")
    .Build();

// A link to a product opens it over the catalog of its store, in the catalog tab, whatever the app showed: here,
// nothing. The other tabs show their roots, of the same store.
NavigationState state = model.CreateCanonicalState(
    NavigationState.Empty, new ProductRoute("north", "42"), RouteMetadata.Empty, windowId: null);
var host = (BranchHostNode)state.ActiveWindow!.Root!;

Console.WriteLine(state.ActiveWindowId);                 // main
Console.WriteLine(host.Id);                              // tabs
Console.WriteLine(host.SelectedBranchId);                // catalog
Console.WriteLine(host.DefaultBranchId);                 // home
foreach (NavigationBranch branch in host.Branches)
{
    var stack = (StackNode)branch.Content;
    Console.WriteLine($"{stack.Id}: {string.Join(", ", stack.Entries.Select(entry => entry.Id))}");
}
// home: store/5:north
// catalog: catalog/5:north, product/5:north/2:42
// cart: cart/5:north

Console.WriteLine(model.Maps(new HelpRoute()));          // False

// The root of each tab is of the store of the route that is asked for, and every route of this model has one.
static string StoreOf(AppRoute route) => ((ShopRoute)route).StoreId;

// A value goes into an id after its length, so that it cannot run into the next part, whatever it holds.
static string Id(string value) => $"{value.Length.ToString(CultureInfo.InvariantCulture)}:{value}";

public abstract record ShopRoute(string StoreId) : AppRoute;
public sealed record StoreRoute(string StoreId) : ShopRoute(StoreId);
public sealed record CatalogRoute(string StoreId) : ShopRoute(StoreId);
public sealed record ProductRoute(string StoreId, string ProductId) : ShopRoute(StoreId);
public sealed record CartRoute(string StoreId) : ShopRoute(StoreId);
public sealed record HelpRoute : AppRoute;
```

### Declaring a branch-host model

- **`new BranchHostNavigationModelBuilder(windowId, hostId)` names what the model makes:** the window it adds where the state has no window and the request names none, and the branch host it makes as the root of a window. An id that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`; the `ParamName` is `windowId` or `hostId`, the window id checked first. The model has both, as `WindowId` and `HostId`.
- **`Branch(branchId, root)` declares a branch of the host,** after those declared before it. The id of the branch is also the id of the stack the branch holds. `root` is a function that returns [the root of the branch](#the-roots-of-the-branches). An id that is `null` throws `ArgumentNullException` and one that is empty or only white space throws `ArgumentException`, then a `null` function throws `ArgumentNullException` whose `ParamName` is `root`, then an id that a branch of the builder already has throws `ArgumentException`. For the id the `ParamName` is `branchId`. Ids are compared ordinally and case-sensitively, and kept exactly as given.
- **A branch is declared before it is named.** `DefaultBranch` and `Map` take the id of a branch that the builder already has. An id that is `null` throws `ArgumentNullException`, and one that is empty, only white space or not the id of a declared branch throws `ArgumentException`, both with the `ParamName` `branchId`. A branch that is declared afterwards does not make an earlier call good.
- **`DefaultBranch(branchId)` names the [default branch](navigation-state.md#branch-hosts) of the host.** A model for which none is named makes a host with no default branch. A second `DefaultBranch` on the same builder throws `InvalidOperationException`, also for the same branch; the id is checked first.
- **`Map<TRoute>(branchId, entryId)` maps a route type that is the root of a branch,** one that is shown under no other route. `entryId` is a function that returns the id of the entry that shows a route.
- **`Map<TRoute>(branchId, entryId, configure)` maps a route type with the rest of its recipe,** which `configure` declares on the `BranchHostRouteRecipeBuilder<TRoute>` it is given. A `null` `configure` declares nothing more, as the shorter call does.
- **`Under(parent)` declares the route a route is shown under,** in the same branch. `parent` is a function that returns the parent of a route, as the example returns the catalog of a product. A `null` function throws `ArgumentNullException` whose `ParamName` is `parent`, and a second `Under` on the same recipe throws `InvalidOperationException`.
- **`Slot(slot)` and `PushesWithParent()` declare how a route is added to the stack of its branch,** as [Contextual changes of a branch-host model](#contextual-changes-of-a-branch-host-model) describes. `slot` is a function of the route that returns a text or `null`. A `null` function throws `ArgumentNullException` whose `ParamName` is `slot`, and a second `Slot` on the same recipe throws `InvalidOperationException`. `PushesWithParent` can be declared more than once, which is the same as once.
- **A recipe that declares `PushesWithParent` declares its parent too,** with `Under`, before or after. One that does not is rejected once `configure` has returned: `Map` throws `InvalidOperationException`, and the route type is not mapped.
- **A route is mapped by its exact type, to one branch.** A route of a type derived from a mapped type is not mapped by that, and `Maps` is `false` for it unless its own type is mapped as well. So an abstract type cannot be mapped, since no route is exactly of it, and a type cannot be mapped twice, to the same branch or to another: both throw `ArgumentException` whose `ParamName` is `TRoute`, and whose message names the type. The checks of `Map` are made in this order: the branch id for `null` and white space, a `null` `entryId`, which throws `ArgumentNullException`, whether the branch is declared, whether the type is abstract, whether it is mapped. All are made before `configure` is called. A `configure` that itself maps the same type on the same builder makes the outer call the second mapping, which throws the same exception once `configure` has returned.
- **A mapping that fails is not made.** An exception that `configure` throws comes out unchanged, and the call that was given that `configure` maps nothing. What `configure` itself declared on the builder before it threw is another call's, and stays. So the route type can be mapped again, unless `configure` mapped it itself.
- **`Build` makes an immutable model.** What is declared on the builder afterwards is not in it; `Build` can be called again for a model that has it. A builder with no branch throws `InvalidOperationException`, since a host has at least one branch. A model with no mappings is valid and maps no route. A builder is for one thread; a model is safe to share across threads and routers as far as its functions are.
- **The messages of the exceptions that are about a branch id do not contain the id.**

### The declared shape of a branch-host model

The declared shape of a route is a branch host with the branches the model declares, in the order they were declared. Each branch holds one stack, which has the id of the branch.

- **The branch the route is mapped to is the selected one.** Its stack is the route's ancestors, the root first, and the route last: a route with no parent is alone, and the stack of a route with a parent is the stack of the parent with the route on top.
- **Every other branch holds its root alone.**
- **The route's entry carries the metadata the model is given, and every other entry carries none.** The metadata was meant for the route that was asked for. That holds for an entry the window already showed as well: a root that was shown with metadata is put in again with none when another route is asked for.
- **A route and the routes it is shown under are mapped to one branch.**
- **The default branch of the host is the one named on the builder,** whichever branch is selected.

### The roots of the branches

The root of a branch is what the root function of the branch returns for the route the model is asked to show. The roots of a model often depend on that route: the example shows the cart of the store whose product is asked for. A root that does not, as a settings tab has, ignores the route it is given.

- **The function is given the route that is asked for,** the same route, which can be a route of any branch the model maps.
- **For a canonical state the function of every branch is called,** the branch the route is mapped to as well. For a contextual change only the function of the branch the route is mapped to is called. A function can be called from several threads at once.
- **The root is a route that is mapped to that branch with no parent.**
- **A route with no parent is shown only as the root of its branch.** Two route types can both be mapped to one branch with no parent, and `Build` accepts that. A route of either is then shown, as the root, only where the root function returns an equal route for it. Otherwise a canonical state for it is refused, and a contextual change for it is declined or refused, as [The root a change needs](#contextual-changes-of-a-branch-host-model) describes.
- **The stack of the route begins with the root of its branch.** The route at the bottom of that stack, which is the route itself or the last of its ancestors, must be equal to the root the function of its branch returns. Whether it is equal is asked of the route at the bottom of the stack, with its `Equals`, given the root the function returned. It is the route at the bottom of the stack that is shown.

### The canonical state of a branch-host model

`CreateCanonicalState` shows the declared shape of a route in a window, as [every model's canonical state](#the-canonical-state) does.

- **The window is the one the request names, or the active window when it names none.** Where the id names no window of the current state, the model adds a window under that id, after the others. Where none is named and the state has no window, it adds one under its `WindowId`. Window ids are compared ordinally and case-sensitively, as a state compares them.
- **The root of the window is a branch host** with the model's `HostId` and the declared shape, and the window has no modals. Whatever else the window showed is gone. Where it showed a host of the model, that counts what the other branches held: each is at its root again.
- **The window is the active window of the state returned,** and the other windows are kept, the same windows.
- **Equal arguments give equal states,** as long as the functions of the model return the same for the same arguments. The state depends on nothing of the current state but its windows and which of them is active.
- A `null` state, route or metadata throws `ArgumentNullException`. A window id that is empty or only white space, and a route the model does not map, throw `ArgumentException` whose `ParamName` is `windowId` or `route`. The arguments are checked in the order they are given, and whether the route is mapped last.

The [rules for entry ids](#entry-ids) are those of the stack model, for every entry the model makes: those of the route's stack and the root of each other branch. An id that two of them share is refused, in one branch or in two. **An app with more than one window of this model gives `Map` a function that also takes the id of the window,** for every route type. Each window has every branch, so two windows share an id as soon as a root of one is equal to a root of the other, also where the routes they were asked for differ. The model of the example makes its ids from the route alone: a second window for the store `north` is refused, since the first has its roots under the same ids.

A recipe or a branch that breaks a rule fails the navigation: making the state throws `InvalidOperationException`.

| Mistake | What the message says |
| --- | --- |
| an entry id function returns `null`, an empty id or one of only white space | that the function returned such an id |
| a parent function returns `null` | that the function returned no route |
| a parent function returns a route the model does not map | that the route is not mapped |
| a parent function returns a route that is mapped to another branch | that the route is mapped to another branch |
| more than 64 entries would be made for the stack of one route, as when recipes name each other as parents in a circle | that more than 64 entries would be made |
| a root function returns `null` | that the function returned no route |
| a root function returns a route the model does not map | that the route is not mapped |
| a root function returns a route that is mapped to another branch | that the route is mapped to another branch |
| a root function returns a route whose recipe names a parent | that the recipe of the route names a parent |
| the stack of the route does not begin with the root of its branch | that the stack does not begin with the root |

The messages contain no id and no part of a route. An exception that a function of the model throws, or the `Equals` of a route, is not the model's: it comes out unchanged.

### Contextual changes of a branch-host model

`TryCreateContextualState` changes the host of the active window, as [every model's contextual state](#the-contextual-state) is made where the app is. This model is the shop again. A product has a slot, so that one product is shown at a time, and the checkout is shown over the cart.

```csharp
using System.Globalization;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

BranchHostNavigationModel model = new BranchHostNavigationModelBuilder(windowId: "main", hostId: "tabs")
    .Branch("home", route => new StoreRoute(StoreOf(route)))
    .Branch("catalog", route => new CatalogRoute(StoreOf(route)))
    .Branch("cart", route => new CartRoute(StoreOf(route)))
    .Map<StoreRoute>("home", store => $"store/{Id(store.StoreId)}")
    .Map<CatalogRoute>("catalog", catalog => $"catalog/{Id(catalog.StoreId)}")
    .Map<ProductRoute>(
        "catalog",
        product => $"product/{Id(product.StoreId)}/{Id(product.ProductId)}",
        recipe => recipe.Under(product => new CatalogRoute(product.StoreId)).Slot(_ => "product"))
    .Map<CartRoute>("cart", cart => $"cart/{Id(cart.StoreId)}")
    .Map<CheckoutRoute>(
        "cart",
        checkout => $"checkout/{Id(checkout.StoreId)}",
        recipe => recipe.Under(checkout => new CartRoute(checkout.StoreId)))
    .Build();

NavigationState catalog = model.CreateCanonicalState(
    NavigationState.Empty, new CatalogRoute("north"), RouteMetadata.Empty, windowId: null);
Show(catalog);
// catalog: store/5:north | catalog/5:north | cart/5:north

// A product is pushed onto the stack of the catalog tab.
NavigationState product = Change(catalog, new ProductRoute("north", "42"), ContextualChange.Push)!;
Show(product);
// catalog: store/5:north | catalog/5:north, product/5:north/2:42 | cart/5:north

// Another product has the same slot, and takes the place of the first.
Show(Change(product, new ProductRoute("north", "43"), ContextualChange.Push)!);
// catalog: store/5:north | catalog/5:north, product/5:north/2:43 | cart/5:north

// The checkout is of the cart tab: it is added there, and that tab is selected. The catalog tab keeps its product.
Show(Change(product, new CheckoutRoute("north"), ContextualChange.Push)!);
// cart: store/5:north | catalog/5:north, product/5:north/2:42 | cart/5:north, checkout/5:north

// Replacing with the checkout also takes the product off the tab the app was in.
Show(Change(product, new CheckoutRoute("north"), ContextualChange.ReplaceTop)!);
// cart: store/5:north | catalog/5:north | cart/5:north, checkout/5:north

// The root of a tab leaves that tab at its root.
Show(Change(product, new CatalogRoute("north"), ContextualChange.Push)!);
// catalog: store/5:north | catalog/5:north | cart/5:north

// These tabs are of the store north. A product of another store is declined, and a planner falls back.
Console.WriteLine(Change(product, new ProductRoute("south", "1"), ContextualChange.Push) is null);   // True

NavigationState? Change(NavigationState state, AppRoute route, ContextualChange change) =>
    model.TryCreateContextualState(state, route, RouteMetadata.Empty, change);

// The selected tab, and the entries of each tab.
static void Show(NavigationState state)
{
    var host = (BranchHostNode)state.ActiveWindow!.Root!;
    IEnumerable<string> stacks = host.Branches.Select(
        branch => string.Join(", ", ((StackNode)branch.Content).Entries.Select(entry => entry.Id)));
    Console.WriteLine($"{host.SelectedBranchId}: {string.Join(" | ", stacks)}");
}

static string StoreOf(AppRoute route) => ((ShopRoute)route).StoreId;

static string Id(string value) => $"{value.Length.ToString(CultureInfo.InvariantCulture)}:{value}";

public abstract record ShopRoute(string StoreId) : AppRoute;
public sealed record StoreRoute(string StoreId) : ShopRoute(StoreId);
public sealed record CatalogRoute(string StoreId) : ShopRoute(StoreId);
public sealed record ProductRoute(string StoreId, string ProductId) : ShopRoute(StoreId);
public sealed record CartRoute(string StoreId) : ShopRoute(StoreId);
public sealed record CheckoutRoute(string StoreId) : ShopRoute(StoreId);
```

**Where a change is made.**

- **The model changes only a host of its own with no modal over it.** The root of the active window must be a branch host whose id is the model's `HostId`. It must have the branches the model declares, under their ids and in their order, and no others. Each branch must hold a stack that has the id of the branch, every entry of which shows a route the model maps to that branch. Only the bottom entry of a stack can show a route with no parent, since such a route is the root of its branch: a stack that has one over its bottom entry is not the model's. The window must have no modals. Ids are compared ordinally and case-sensitively. Anywhere else, and where the current state has no window, the model declines by returning `null`. What the other windows show does not make it decline, and neither does which branch is selected or which is the default one.
- **The change is made in the branch the route is mapped to,** whichever branch is selected, and that branch is the selected one of the state returned.
- **The state returned is the current state with that host changed.** The host keeps its id and its default branch, the window is still the active one, and every other window is kept, the same window. Every branch but the one the route is mapped to is kept, the same branch, except that a replacement from another branch also takes the top entry off the branch that was selected, unless that branch shows only its root, as **A change in another branch** below describes. The entries that stay in a stack are carried over, the same entries.
- **The arguments are checked first.** A `null` state, route or metadata throws `ArgumentNullException`, a change that is not a value of `ContextualChange` throws `ArgumentOutOfRangeException` whose `ParamName` is `change`, and a route the model does not map throws `ArgumentException` whose `ParamName` is `route`, in that order, also where the model would decline.

**The root a change needs.** A host is made for the roots of one route, as the tabs of the example are of one store. A change is made only for a route that those roots are right for.

- **The stack of the route's branch must begin with the root of that branch for the route.** The model calls the root function of the branch with the route, and asks the route at the bottom of the stack, with its `Equals`, whether it is equal to what the function returned. Where it is not, the model declines.
- **Only the root function of that one branch is called.** What the other branches hold is not compared.
- **A route with no parent is the root of its branch.** Where one is among the entries that are added, as the route that is asked for or as a parent that comes along, it is itself asked, with its `Equals`, whether it is equal to what the function returned. One that is not is a mistake of the recipes, and the model throws `InvalidOperationException`.
- **A branch-host model has no scopes.** The root functions say what a route belongs to, so a recipe declares nothing more for it.

**What is added.** The entry of the route is added, with the metadata the model is given.

- **A route whose recipe declares `PushesWithParent` brings its parent along.** The entry of the parent is added with the route's, under it and with no metadata. Where the parent's own recipe declares the same, the parent of the parent is added under both, and so on, as far as the recipes say.
- **Where the root of the branch is among the entries that are added, they become the whole stack,** whichever change was asked for and whatever the stack held. A route with no parent is the root itself, so asking for it leaves the root alone in its branch, with the metadata given. Where parents come along as far as the root, the stack is the root, with no metadata, and the entries over it.
- **Otherwise, for `Push`, the entries are put in together: in place of the lowest entry over the root that has the id or the slot of one of them, and every entry above that one is gone.** Where there is no such entry, they are added on top. An entry is found by its id or its slot, never by its route. So a route that is in the stack already, under the id its recipe gives it, is not added a second time. Its entry is put in again with the metadata given, under that id. Where no lower entry matches, the stack goes back to it. An entry that shows an equal route under another id, as in a state the model did not make, is another occurrence, and is treated as any other entry is. It is gone where it has the slot of an entry that is added, and where it is above the entry whose place they take. Otherwise it stays, and the route is added as well. Where a lower entry has its slot, it takes the place of that entry, and the entries between the two are gone as well. A parent that comes along and is in the stack already is put in again with no metadata.
- **For `ReplaceTop` in the selected branch, the top entry is taken off first,** unless it is the root, which stays. The entries are then put in the same way. Where the top was the parent that comes along, it is added again with the route.
- **A recipe can use `Slot` to match a route against entries already in the stack,** as the example gives every product one slot. Slots are compared ordinally and case-sensitively, and an empty slot is a slot. A route whose recipe declares no slot has none, as one whose slot function returns `null` has none, and takes no entry's place by a slot.
- **The root of a branch has no slot.** The slot function of a recipe is not called for a route that is the root of its branch, so no entry takes the place of the root by a slot, and the root takes no entry's place by one.

**A change in another branch.** Where the route is mapped to a branch that is not the selected one, the change is made in the route's branch, which becomes the selected one.

- **The entries are put into the stack of the route's branch as for `Push`,** whichever change was asked for. The top of that stack is not taken off.
- **For `Push`, the branch that was selected is kept as it is.**
- **For `ReplaceTop`, the top entry of the stack of the branch that was selected is taken off,** unless it is the root of that branch. The app leaves what it showed there, as a replacement in one stack leaves what was on top.

**Declining and throwing.** Declining is for a change that cannot be made where the app is. A mistake of a recipe or of a branch, and an entry id that breaks a rule, throw `InvalidOperationException`, with the messages of [the canonical state](#the-canonical-state-of-a-branch-host-model). A mistake is found only as far as the change gets:

1. The arguments are checked.
2. The model looks at what the active window shows. Where that is not a host of its own with no modal over it, it declines, and calls no function of the model.
3. It calls the root function of the route's branch. A mistake of that function throws. Where the stack does not begin with the root, the model declines.
4. It makes the entries. A mistake of an entry id function or a parent function throws, and so does a route with no parent that is not the root. A parent that does not come along is not asked for, so a mistake of its parent function is not found.
5. It puts the entries into the stack, and calls the slot functions it needs for that: of the entries it made, and of the entries over the root that it compares them with. An exception from a slot function comes out unchanged. Where the root is among the entries it made, they are the whole stack, and no slot function is called.
6. It checks the ids of the entries it made, by the [rules for entry ids](#entry-ids). So where a slot function throws, a mistake in those ids is not found.

Two rules for ids are a branch host's own. An id that an entry of another branch of the host has is refused whatever route that entry shows, since a route is mapped to one branch. So is the id of the root of the route's branch, where the root is not among the entries that are added. The routes of those entries are not asked whether they are equal.

An exception from a root function, a slot function, another function of the model or the `Equals` of a route is not the model's: it comes out unchanged.

## The standard planner

A `NavigationModelPlanner` is the standard planner: an [`IAppNavigationPlanner`](planning.md#the-planner) that plans every navigation from models. It finds the model that shows the route, and asks it for the state the request's [disposition](requests.md#dispositions) calls for.

This planner has two models: a stack model for the screens an app shows before sign-in, and a branch-host model for its tabs.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

StackNavigationModel welcome = new StackNavigationModelBuilder(windowId: "main", stackId: "welcome")
    .Map<WelcomeRoute>(_ => "welcome")
    .Map<SignInRoute>(_ => "sign-in", recipe => recipe.Under(_ => new WelcomeRoute()))
    .Build();
BranchHostNavigationModel tabs = new BranchHostNavigationModelBuilder(windowId: "main", hostId: "tabs")
    .Branch("feed", _ => new FeedRoute())
    .Branch("profile", _ => new ProfileRoute())
    .Map<FeedRoute>("feed", _ => "feed")
    .Map<PostRoute>("feed", post => $"post/{post.Id}", recipe => recipe.Under(_ => new FeedRoute()))
    .Map<ProfileRoute>("profile", _ => "profile")
    .Build();

var planner = new NavigationModelPlanner(welcome, tabs);

// A link from outside the app opens its destination in its declared shape, whatever the app showed.
NavigationPlan link = await Plan(NavigationState.Empty, new PostRoute(7), NavigationRequestSource.AppLink);
Show(link);   // feed: feed, post/7 | fallback: False

// A button in the app pushes onto where the app is.
NavigationPlan button = await Plan(link.TargetState, new PostRoute(8), NavigationRequestSource.InAppCommand);
Show(button);   // feed: feed, post/7, post/8 | fallback: False

// The sign-in screen is of the other model, which cannot add it to the tabs. The planner falls back to its
// declared shape, and the plan says so.
NavigationPlan signIn = await Plan(button.TargetState, new SignInRoute(), NavigationRequestSource.InAppCommand);
Show(signIn);   // welcome: welcome, sign-in | fallback: True
Console.WriteLine(signIn.Reason);
// Canonical state, because the model declined the contextual change

async Task<NavigationPlan> Plan(NavigationState current, AppRoute route, NavigationRequestSource source)
{
    RouterNavigationRequest request = RouterNavigationRequest.FromRoute(route, source);
    return await planner.CreatePlanAsync(
        new NavigationPlanningContext(request, route, request.Metadata, current, operationId: "operation-1"));
}

// The stack that is shown, and whether the plan is a contextual fallback.
static void Show(NavigationPlan plan)
{
    NavigationNode root = plan.TargetState.ActiveWindow!.Root!;
    var stack = (StackNode)(root is BranchHostNode host ? host.SelectedBranch.Content : root);
    string entries = string.Join(", ", stack.Entries.Select(entry => entry.Id));
    Console.WriteLine($"{stack.Id}: {entries} | fallback: {plan.ContextualFallback}");
}

public sealed record WelcomeRoute : AppRoute;
public sealed record SignInRoute : AppRoute;
public sealed record FeedRoute : AppRoute;
public sealed record ProfileRoute : AppRoute;
public sealed record PostRoute(int Id) : AppRoute;
```

### The models of a planner

- **`new NavigationModelPlanner(models)` takes the models in an order,** as separate arguments or as one array, and copies them: a change to the array afterwards does not change the planner. `Models` has them, in that order.
- **The model that plans a route is the first that maps it.** The planner asks each model, in order, whether it [maps](#the-model) the route, and stops at the first that does. The models after it are not asked. So where two models map the same route, the earlier one plans it, in every state.
- **A route that no model maps cannot be planned.** The planner throws `InvalidOperationException`, which fails the navigation. Its message names the type of the route, and no value of it.
- **A planner has at least one model.** A `null` array throws `ArgumentNullException`, and one with no models, or with a model that is `null`, throws `ArgumentException`, each with the `ParamName` `models`; the message for a `null` model gives the position of the first, counted from zero. A model that is given more than once is in `Models` at each of its places, and plans from the first of them.

### What the planner asks for

The planner reads where the navigation goes from the `Route` and `Metadata` of [the context](planning.md#what-a-planner-is-given), and how it was asked for from the request.

| The request's disposition | What the planner asks the model for |
| --- | --- |
| `Canonical` | [the canonical state](#the-canonical-state) |
| `Contextual` | [the contextual state](#the-contextual-state) of `Push` |
| `ReplaceCurrent` | the contextual state of `ReplaceTop` |
| `Auto` | what its source says: the contextual state of `Push` from inside the app, and the canonical state from outside |

- **`Auto` is taken by the [source](requests.md#sources) of the request.** From `InAppCommand` and `Test` it is taken as `Contextual`, and from `Unknown`, `AppLink`, `Push` and `QrCode` as `Canonical`. So a button in the app pushes, and a link opens its destination the same way whatever the user was looking at.
- **The source does not change a disposition that a request names.** `Contextual`, `Canonical` and `ReplaceCurrent` mean the same from any source.
- **A request that a router makes itself is not planned from `Auto`.** Its source is `HostReconciliation` or `HostBack`, and a router does not ask a planner for it. A planner that is given one with `Auto` all the same throws `InvalidOperationException`, after it has found the model of the route. One that names its disposition is planned as from any other source.
- **For the canonical state the model is given the window id of the request,** which is `null` for the active window. What the model does with a window that the state does not have is [the model's to decide](#the-canonical-state).

### The fallback

A contextual state is made where the app is, which is the active window. When it cannot be made, the planner asks the same model for the canonical state instead, and the plan is a [contextual fallback](planning.md#contextual-fallback). That happens in two cases.

- **The request names a window that is not the active one.** The planner compares the request's window id with the id of the active window of the current state, ordinally and case-sensitively, and does not ask the model for a contextual state where they differ. That holds also where the id names no window of the state, and where the state has no window. A request that names no window is for the active one.
- **The model declines,** by returning `null`. The models of the library decline, for example, where the active window does not show their shape, where it shows a modal, and where the state has no window; their sections give every case.

A request that asked for the canonical state, by `Canonical` or by an `Auto` that was taken so, is not a fallback. An `Auto` that was taken as `Contextual` and could not be carried out so is one.

- **The first navigation of an app can be a fallback.** From a state with no window there is nothing to add to, so the models of the library decline every contextual change there. A request that asks for a contextual state is then planned as a fallback: one with `Contextual` or `ReplaceCurrent`, or one with `Auto` from inside the app. A request that asks for the canonical state, as one with `Canonical` does from any source, opens the first window with a plan that is not a fallback.
- **A fallback is planned by the rules of the canonical state, and can fail by them.** The model is asked for the canonical state in the window the request names, and an exception it throws fails the navigation. With the models of the library, a route that another window already shows under the same id is refused, as [Entry ids](#entry-ids) describes: an app with more than one window makes its ids from the window id as well.

### The plan of the standard planner

- **The plan is of the kind `Navigate`, and its target state is the state the model returned.** The planner does not look into that state.
- **The reason is one of five fixed texts,** which say which state the model was asked for and, for a fallback, why. They do not say what a contextual change did, which is the model's to decide. With the models of the library, a push need not add an entry on top: as the recipes say, it can go back to an entry that is in the stack already, take the place of an entry by a slot, or give the stack the declared shape of the route. With a model that gives every entry a new id, as the example of [The model](#the-model) does, a push for a route that is in the stack adds a second entry. The reason is that of a push in each of these cases.

| The plan | Its reason |
| --- | --- |
| a contextual state of `Push` | `Contextual push` |
| a contextual state of `ReplaceTop` | `Contextual replacement` |
| the canonical state, as asked for | `Canonical state` |
| a fallback, for a window that is not the active one | `Canonical state, because the request names a window that is not the active one` |
| a fallback, where the model declined | `Canonical state, because the model declined the contextual change` |

- **An exception a model throws is not the planner's.** It comes out unchanged and fails the navigation, as a mistake of a recipe does. A model that returns no canonical state breaks [its contract](#the-canonical-state), and the planner throws `InvalidOperationException`.
- **The planner looks at the token once,** after it has checked that the context is not `null` and before it asks a model anything, and throws `OperationCanceledException` where the token is cancelled. It waits for nothing, so the task it returns is complete.
- **A planner holds nothing that changes.** It is safe to share across threads and routers as far as its models are.
