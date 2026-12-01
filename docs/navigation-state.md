# Navigation state

[Navigation state](architecture.md#the-central-idea) is where the app is, in application terms, held as immutable values rather than as pages, controls or view models. It is a tree:

- a [`NavigationState`](#the-state) holds windows, and says which is active;
- a [`WindowNode`](#windows) holds the content at its root and the [modals](#modals) over it;
- content is a [stack](#stacks) of route entries, a [branch host](#branch-hosts), such as tabs, or a [split layout](#split-layouts) of two columns;
- the leaves are [route entries](#route-entries), each one occurrence of a route.

Every part is valid from the moment it exists, because a part that breaks a rule cannot be made: its constructor throws. A change is a new value, and each type has methods that [make a changed copy](#making-a-changed-copy).

A path through the content of a window or modal can contain at most 64 navigation nodes. A stack counts as one node regardless of its number of entries. Each enclosing branch host or split adds one node. Windows, modals and the branches that name a host's content do not add levels.

## Route entries

A `RouteEntry` is one occurrence of a route in the navigation state: a [route](architecture.md#the-central-idea), the [metadata](routing.md#route-metadata) that travels with it, and an id that names this occurrence. The id tells one occurrence from another of the same route, so the same route shown twice is two entries; the app chooses it.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

RouteMetadataKey<string> campaign = new("campaign");

ItemRoute route = new(42);
RouteEntry first = new("item-1", route);
RouteEntry second = new("item-2", route, RouteMetadata.Empty.With(campaign, "spring"));

Console.WriteLine(first.Id);                                             // item-1
Console.WriteLine(first.Route);                                          // ItemRoute { Id = 42 }
Console.WriteLine(first.Metadata.Count);                                 // 0
Console.WriteLine(second.Metadata.TryGet(campaign, out string? code));   // True
Console.WriteLine(code);                                                 // spring
Console.WriteLine(first == second);                                      // False: the same route, two entries
Console.WriteLine(first == new RouteEntry("item-1", new ItemRoute(42))); // True
Console.WriteLine(first);                                                // AdamE.AppNav.State.RouteEntry

public sealed record ItemRoute(int Id) : AppRoute;
```

- `new RouteEntry(id, route)` has no metadata, so its `Metadata` has no entries, and `new RouteEntry(id, route, metadata)` has the metadata given.
- An id is any text that is not empty and not only white space. A `null` id throws `ArgumentNullException`, and an empty or blank one throws `ArgumentException`, both with the `ParamName` `id`. White space is what `char.IsWhiteSpace` says it is, so an id of other characters that cannot be seen, such as a zero-width space, is accepted. The id is kept exactly as given: it is not trimmed, so leading and trailing white space are part of it, and its case is not changed.
- A `null` route or metadata throws `ArgumentNullException` whose `ParamName` is `route` or `metadata`. The arguments are checked in order: id, route, metadata.
- The messages of these exceptions never contain the id or anything from the route, since an id is often built from route values, which can come from a link.
- `Id`, `Route` and `Metadata` are get-only and never hold `null`. A route entry is a class, not a record, so there is no `with` expression to copy it; the methods that [make a changed copy](#making-a-changed-copy) do that.
- Two entries are equal when their ids are equal, compared ordinally and case-sensitively, their routes are equal and their metadata are equal, as [route metadata](routing.md#route-metadata) compares, so two entries can be equal although their metadata hold values that differ in a way their type's equality ignores, such as the scale of a `decimal`. Equal entries have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` entries are equal.
- An entry's `ToString` does not print its id, its route or its metadata: it prints only its full type name.
- An entry is immutable and safe to share across threads, provided its route and the values of its metadata are immutable too, as a route whose members cannot be set is. An entry compares and hashes by its route and by the values of its metadata, so changing a member of a route that allows it, or a metadata value that can be changed, changes what the entry equals, and an entry kept in a set or as a dictionary key is then no longer found. Prefer routes and metadata values that cannot be changed: records with members that cannot be set, strings, numbers and enums.

## Stacks

A `StackNode` is a stack of route entries: one or more entries in order, from the root of the stack to its top. The top is the entry the stack shows; the entries under it are what going back returns to. A stack has an id of its own, which names it in the structure of the state, such as `main` for the stack of a window; the app chooses it.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

StackNode stack = new("main",
[
    new RouteEntry("items", new ItemsRoute()),
    new RouteEntry("item-42", new ItemRoute(42)),
]);

Console.WriteLine(stack.Id);                // main
Console.WriteLine(stack.Entries.Count);     // 2
Console.WriteLine(stack.Entries[0].Route);  // ItemsRoute { }
Console.WriteLine(stack.Top.Id);            // item-42
Console.WriteLine(stack.Top.Route);         // ItemRoute { Id = 42 }

StackNode same = new("main",
[
    new RouteEntry("items", new ItemsRoute()),
    new RouteEntry("item-42", new ItemRoute(42)),
]);
Console.WriteLine(stack == same);           // True

public sealed record ItemsRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

A stack is valid from the moment it exists, because a stack that breaks a rule cannot be made: the constructor throws.

- A stack has at least one entry, so `Top` is never `null`. An empty collection of entries throws `ArgumentException`. A place in the state that shows nothing has no stack rather than an empty one.
- The ids of a stack's entries are distinct, compared ordinally and case-sensitively, so that an id names one entry of the stack. Two entries with the same id throw `ArgumentException`, whether or not their routes are equal. The same route can be in a stack more than once, under different ids.
- A `null` collection of entries throws `ArgumentNullException`, and a `null` entry in it throws `ArgumentException`. For all of these the `ParamName` is `entries`.
- The id follows the rules of an entry's id: any text that is not empty and not only white space, kept exactly as given. A `null` id throws `ArgumentNullException`, and an empty or blank one throws `ArgumentException`, both with the `ParamName` `id`. The id is checked before the entries.
- The messages of these exceptions never contain an id, of the stack or of an entry, or anything from a route, since an entry's id is often built from route values, which can come from a link. They name an entry by its position, counted from zero, as in `The entries at positions 0 and 2 of a stack have the same id.`
- The entries are enumerated once, one at a time, and copied when the stack is made, so a later change to the collection they came from does not change the stack, and the collection never receives anything of the stack's that it could change. An exception the collection throws while it is enumerated propagates unchanged; a default `ImmutableArray<RouteEntry>`, which is neither `null` nor empty, throws `InvalidOperationException` that way. `Entries` is a read-only list in the order given, and cannot be cast to a collection that can be changed.
- Two stacks are equal when their ids are equal, compared ordinally and case-sensitively, and they have equal entries in the same order. Equal stacks have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` stacks are equal.
- A stack's `ToString` does not print its id or its entries: it prints only its full type name.
- A stack is a class, not a record, so there is no `with` expression to copy it; a different stack is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). It is immutable and safe to share across threads as far as its entries are, as [route entries](#route-entries) describes.

`StackNode` derives from `NavigationNode`, the base of the parts of the state that hold content and have an id. Only the node types of the library derive from it, so code that receives a node can know every type it may be. Two variables of type `NavigationNode` compare by content too: `==` and `!=` give the same answer as `Equals` for variables of type `NavigationNode` or of a node type such as `StackNode`. For variables of another type, such as `object` or an interface, `==` compares references, as it does for any class, and only `Equals` compares content.

## Branch hosts

A `BranchHostNode` is a host of branches, such as a set of tabs: one or more branches, each keeping content of its own, of which exactly one is selected. A `NavigationBranch` is one of them: an id that names the branch in its host, and its content, which is a `NavigationNode` such as a stack. Every branch keeps its content whether or not it is selected, so selecting another branch and coming back finds the first as it was left.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

BranchHostNode tabs = new(
    "tabs",
    [
        new NavigationBranch("home", new StackNode("home-stack", [new RouteEntry("home", new HomeRoute())])),
        new NavigationBranch("items", new StackNode("items-stack",
        [
            new RouteEntry("items", new ItemsRoute()),
            new RouteEntry("item-42", new ItemRoute(42)),
        ])),
    ],
    selectedBranchId: "items",
    defaultBranchId: "home");

Console.WriteLine(tabs.Branches.Count);                           // 2
Console.WriteLine(tabs.SelectedBranchId);                         // items
Console.WriteLine(tabs.SelectedBranch.Content is StackNode);      // True
Console.WriteLine(((StackNode)tabs.SelectedBranch.Content).Top.Id); // item-42
Console.WriteLine(tabs.DefaultBranchId);                          // home

public sealed record HomeRoute : AppRoute;
public sealed record ItemsRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

The selected branch is the one the host shows. The default branch, when the host has one, is the branch a Back returns the host to when the selected branch has nothing left to go back from. `new BranchHostNode(id, branches, selectedBranchId)` makes a host with no default branch, whose `DefaultBranchId` is `null`; such a host has no such step.

A host is valid from the moment it exists, because a host that breaks a rule cannot be made: the constructor throws.

- A host counts the deepest content among all its branches, including unselected branches. Constructing a host over branch content that is already 64 nodes deep throws `ArgumentException` with `ParamName` set to `branches`.
- A host has at least one branch. An empty collection of branches throws `ArgumentException`.
- The ids of a host's branches are distinct, compared ordinally and case-sensitively, so that an id names one branch. Two branches with the same id throw `ArgumentException`, whatever their content.
- A `null` collection of branches throws `ArgumentNullException`, and a `null` branch in it throws `ArgumentException`. For all of these the `ParamName` is `branches`.
- The selected branch id is the id of one of the branches, so `SelectedBranch` is never `null`. A `null` one throws `ArgumentNullException`, and one that names no branch throws `ArgumentException`, both with the `ParamName` `selectedBranchId`.
- The default branch id is `null` or the id of one of the branches. One that names no branch throws `ArgumentException` whose `ParamName` is `defaultBranchId`. It need not be the selected branch.
- Ids are compared exactly as given: nothing is trimmed and case counts, so `Home` does not select the branch `home`.
- The arguments are checked in order: the id, the branches, the selected branch id, the default branch id. The id of a host, and of a branch, follows the rules of an entry's id: any text that is not empty and not only white space, kept exactly as given.
- The messages of these exceptions never contain an id. They name a branch by its position, counted from zero, as in `The branches at positions 0 and 2 of a branch host have the same id.`
- The branches are enumerated once, one at a time, and copied when the host is made, so a later change to the collection they came from does not change the host, and the collection never receives anything of the host's that it could change. An exception the collection throws while it is enumerated propagates unchanged, as for a stack's entries. `Branches` is a read-only list in the order given, and cannot be cast to a collection that can be changed.
- The content of a branch can be any `NavigationNode`, another branch host included. A `null` content throws `ArgumentNullException` whose `ParamName` is `content`.
- Two hosts are equal when their ids are equal, they have equal branches in the same order, the same branch is selected and they have the same default branch or none. Two branches are equal when their ids are equal and their content is equal. A host never equals a stack, whatever their ids. Equal values have equal hash codes, and `==` and `!=` agree with `Equals`.
- `ToString` of a host or a branch prints only its full type name.
- A host and a branch are classes, not records, so there is no `with` expression to copy one; a different host is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). Both are immutable and safe to share across threads as far as their content is.

### What a host shows for a branch

A branch has no title, icon or badge. What a host shows for a branch, such as the label of a tab, is not part of where the app is: it can change with the language or with a count of unread items while the app stays where it is. So it is not in the state, and two states never differ only in a label. A presenter finds what to show for a branch from the id of the host and the id of the branch, by means it provides itself.

## Split layouts

A `SplitNode` is a split layout: two columns side by side. The primary column always has content, such as a list of messages. The secondary column has content when something is selected, such as the message chosen from the list, and none when nothing is. The content of a column is a `NavigationNode`: a stack or a branch host.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

StackNode list = new("list", [new RouteEntry("inbox", new InboxRoute())]);
StackNode message = new("message", [new RouteEntry("message-7", new MessageRoute(7))]);

SplitNode nothingSelected = new("mail", list);
Console.WriteLine(nothingSelected.Secondary is null);     // True
Console.WriteLine(nothingSelected.CompactColumn);         // Primary

SplitNode selected = new("mail", list, message);
Console.WriteLine(selected.Secondary == message);         // True
Console.WriteLine(selected.CompactColumn);                // Secondary

SplitNode beside = new("mail", list, message, SplitColumn.Primary);
Console.WriteLine(beside.CompactColumn);                  // Primary

public sealed record InboxRoute : AppRoute;
public sealed record MessageRoute(int Id) : AppRoute;
```

A split says where the app is, not how much room there is to show it. With room for both, the columns are shown side by side. Without, they are shown as one, and `CompactColumn` names the column that is then on top:

| Secondary content | `CompactColumn` | With room for both | As one column |
| --- | --- | --- | --- |
| none | `Primary` | The primary column, beside an empty place | The primary column |
| some | `Secondary` | Both columns | The secondary column, over the primary one |
| some | `Primary` | Both columns | The primary column alone |

The last row is a split that shows something beside the list when there is room, such as the first message, without covering the list when there is not. A change in the room there is, as when a window is resized or a device is turned, changes only how the split is shown, never the split, so showing it narrow and then wide again shows the same content.

A split differs from a [branch host](#branch-hosts). A host shows one branch at a time, and which one is part of the state; its branches are peers. A split's columns are both part of what is shown, whether they are seen together depends only on the room there is, and the secondary column belongs to what the primary column shows.

A split is valid from the moment it exists, because a split that breaks a rule cannot be made: the constructor throws.

- `new SplitNode(id, primary)` has nothing selected: no secondary content, and `Primary` as its compact column. `new SplitNode(id, primary, secondary)` has something selected, and `Secondary` as its compact column; a `null` secondary content there throws `ArgumentNullException`. `new SplitNode(id, primary, secondary, compactColumn)` takes both, and there `secondary` can be `null`.
- A split always has primary content. A `null` one throws `ArgumentNullException` whose `ParamName` is `primary`.
- The compact column is `Secondary` only when the split has secondary content. `SplitColumn.Secondary` with no secondary content throws `ArgumentException`, and a value that is not a column throws `ArgumentOutOfRangeException`, both with the `ParamName` `compactColumn`.
- The split counts both columns, whichever column is shown in compact mode. Constructing a split over content that is already 64 nodes deep throws `ArgumentException` with `ParamName` set to the offending column, `primary` or `secondary`.
- Neither column is a split or holds one at any depth, in a branch of a host that the column holds, for example, selected or not. Such content throws `ArgumentException` whose `ParamName` is `primary` or `secondary`. What showing a split inside a split as one column means is not defined, so it is refused rather than left for each presenter to decide. A split can be inside a branch of a host, as long as that host is not inside another split or a [modal](#modals).
- The arguments are checked in order: the id, the primary content, the secondary content, the compact column. The id follows the rules of an entry's id: any text that is not empty and not only white space, kept exactly as given.
- The messages of these exceptions never contain an id.
- Two splits are equal when their ids are equal, compared ordinally and case-sensitively, their primary content is equal, their secondary content is equal or both have none, and they have the same compact column. A split never equals a stack or a host, whatever their ids. Equal splits have equal hash codes, and `==` and `!=` agree with `Equals`.
- A split's `ToString` prints only its full type name.
- A split is a class, not a record, so there is no `with` expression to copy it; a different split is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). It is immutable and safe to share across threads as far as the content of its columns is.

A split has two columns. Layouts of three or more are not part of the state.

## Modals

A `ModalNode` is a modal, such as a sheet or a dialog shown over a window: an id that names the modal, the route entry the modal is for, and, for a modal with navigation of its own, the content it holds.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

ModalNode scanner = new("scanner-modal", new RouteEntry("scanner", new ScannerRoute()));
Console.WriteLine(scanner.RouteEntry.Route);    // ScannerRoute { }
Console.WriteLine(scanner.Content is null);     // True

ModalNode checkout = new(
    "checkout-modal",
    new RouteEntry("checkout", new CheckoutRoute()),
    new StackNode("checkout-steps",
    [
        new RouteEntry("cart", new CartRoute()),
        new RouteEntry("payment", new PaymentRoute()),
    ]));
Console.WriteLine(checkout.RouteEntry.Id);                   // checkout
Console.WriteLine(((StackNode)checkout.Content!).Top.Id);    // payment

public sealed record ScannerRoute : AppRoute;
public sealed record CheckoutRoute : AppRoute;
public sealed record CartRoute : AppRoute;
public sealed record PaymentRoute : AppRoute;
```

A modal always has a route entry. A modal without content shows that entry, as a sheet with one screen does. A modal with content, such as a stack for a flow of several steps, shows the content, and the entry is the modal's owner: it stays for as long as the modal does, whatever its content shows, so what belongs to the whole modal rather than to one of its screens belongs to it.

- `new ModalNode(id, routeEntry)` has no content. `new ModalNode(id, routeEntry, content)` has the content given, and a `null` content there is a modal with none.
- A `null` route entry throws `ArgumentNullException` whose `ParamName` is `routeEntry`.
- The content is a `NavigationNode` that is not a split and holds none at any depth, in a branch of a host, for example, selected or not. Such content throws `ArgumentException` whose `ParamName` is `content`. What showing a [split layout](#split-layouts) inside a modal means is not defined, so it is refused rather than left for each presenter to decide.
- A modal is not a `NavigationNode`, so it cannot be the content of a branch, of a column of a split or of another modal, and code that takes content never receives one. A window holds its modals.
- The id names the modal among the modals of its window, and follows the rules of an entry's id: any text that is not empty and not only white space, kept exactly as given. A `null` id throws `ArgumentNullException`, and an empty or blank one throws `ArgumentException`, both with the `ParamName` `id`. The arguments are checked in order: the id, the route entry, the content.
- The messages of these exceptions never contain an id.
- Two modals are equal when their ids are equal, compared ordinally and case-sensitively, their route entries are equal, and their content is equal or both have none. Equal modals have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` modals are equal.
- A modal's `ToString` prints only its full type name.
- A modal is a class, not a record, so there is no `with` expression to copy it; a different modal is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). It is immutable and safe to share across threads as far as its entry and its content are.

## Windows

A `WindowNode` is a window: an id that names the window, the content at its root, when it has any, and the modals shown over it.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

WindowNode window = new(
    "main",
    new StackNode("root", [new RouteEntry("home", new HomeRoute())]),
    [new ModalNode("scanner-modal", new RouteEntry("scanner", new ScannerRoute()))]);

Console.WriteLine(window.Root is StackNode);    // True
Console.WriteLine(window.Modals.Count);         // 1
Console.WriteLine(window.TopModal?.Id);         // scanner-modal

WindowNode empty = new("second");
Console.WriteLine(empty.Root is null);          // True
Console.WriteLine(empty.TopModal is null);      // True

public sealed record HomeRoute : AppRoute;
public sealed record ScannerRoute : AppRoute;
```

The root is what the window shows under any modals: a stack, a branch host or a split layout. A window that shows nothing has no root, which is how a place with nothing in it is written, since a stack is never empty. The modals are in the order they were shown, so the last is the one on top, and `TopModal` gives it, or `null` when there are none.

- `new WindowNode(id)` has no root and no modals. `new WindowNode(id, root)` has the root given and no modals, and `new WindowNode(id, root, modals)` has both. A `null` root is a window with none, and it can still have modals, as a window with only a sign-in sheet does.
- The ids of a window's modals are distinct, compared ordinally and case-sensitively, so that an id names one modal. Two modals with the same id throw `ArgumentException`, whatever else they hold.
- A `null` collection of modals throws `ArgumentNullException`, and a `null` modal in it throws `ArgumentException`. For all of these the `ParamName` is `modals`. An empty collection is a window with no modals.
- The id names the window among the windows of the state, and follows the rules of an entry's id: any text that is not empty and not only white space, kept exactly as given. A `null` id throws `ArgumentNullException`, and an empty or blank one throws `ArgumentException`, both with the `ParamName` `id`. The id is checked before the modals.
- The messages of these exceptions never contain an id. They name a modal by its position, counted from zero, as in `The modals at positions 0 and 2 of a window have the same id.`
- The modals are enumerated once, one at a time, and copied when the window is made, so a later change to the collection they came from does not change the window, and the collection never receives anything of the window's that it could change. An exception the collection throws while it is enumerated propagates unchanged, as for a stack's entries. `Modals` is a read-only list in the order given, and cannot be cast to a collection that can be changed.
- A window is not a `NavigationNode`, so it cannot be the content of a branch, a column or a modal. The navigation state holds its windows.
- Two windows are equal when their ids are equal, compared ordinally and case-sensitively, their roots are equal or both have none, and they have equal modals in the same order. Equal windows have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` windows are equal.
- A window's `ToString` prints only its full type name.
- A window is a class, not a record, so there is no `with` expression to copy it; a different window is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). It is immutable and safe to share across threads as far as its root and its modals are.

## The state

A `NavigationState` is the whole of where the app is: its windows, and which of them is the active one.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

NavigationState state = new(
[
    new WindowNode("main", new StackNode("root", [new RouteEntry("home", new HomeRoute())])),
    new WindowNode("second", new StackNode("root", [new RouteEntry("item-42", new ItemRoute(42))])),
]);

Console.WriteLine(state.Windows.Count);              // 2
Console.WriteLine(state.ActiveWindowId);             // main: the first window, since none was named
Console.WriteLine(state.FindWindow("second")?.Id);   // second

NavigationState other = state.WithActiveWindow("second");
Console.WriteLine(other.ActiveWindowId);             // second
Console.WriteLine(state.ActiveWindowId);             // main: the original is unchanged

Console.WriteLine(NavigationState.Empty.ActiveWindow is null);   // True

public sealed record HomeRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

Switching the active window reuses the validated windows and their contents. If the named window is already active, `WithActiveWindow` returns the same state instance.

A state is valid from the moment it exists. Three rules hold for every state, and a state that would break one cannot be made:

- **The ids of its windows are distinct**, so that an id names one window.
- **When it has windows, exactly one is the active window.** `new NavigationState(windows)` makes the first window active, and `new NavigationState(windows, activeWindowId)` the one named, which must be one of the windows. So `ActiveWindow` and `ActiveWindowId` are `null` only for a state with no windows, and there is one way to write a state whose first window is active: the two constructors give equal states for it.
- **The id of every route entry is used once in the whole state.** That counts every entry of every window: in the root and in the modals, in every branch of a host, selected or not, in both columns of a split, and a modal's own entry as well as those of its content. So the id of a route entry names one occurrence of a route, wherever it is, and whatever is kept for an entry, by its id, is kept for exactly one. The same route can be in a state any number of times, under different entry ids.

All ids are compared ordinally and case-sensitively. The ids of stacks, hosts, splits and modals need not be distinct across a state: only a stack's entries, a host's branches, a window's modals and a state's windows are told apart by them, each within what holds them.

- `NavigationState.Empty` is the state with no windows. `new NavigationState([])` equals it. An active window id cannot be given with no windows: it throws `ArgumentException` whose `ParamName` is `activeWindowId`, as an id that names no window does.
- A `null` collection of windows throws `ArgumentNullException`, and a `null` window in it, two windows with the same id, or a route-entry id used twice throws `ArgumentException`. For all of these the `ParamName` is `windows`. The windows are checked before the active window id.
- The messages of these exceptions never contain an id. They name a window by its position, counted from zero, as in `The windows at positions 0 and 2 of a navigation state both use the id of a route entry.` or `The window at position 1 of a navigation state uses the id of a route entry twice.`
- A window on its own does not check that its route-entry ids are used once: two branches of a host, or a root and a modal, can share one until the window is in a state. A stack does check its own entries. So a window that no state would accept can exist, but no state can hold it.
- The constructor enumerates the source once and copies all its windows before checking them. An exception from the source propagates unchanged, even if the windows it already yielded contain a duplicate. A later change to the source does not change the state. `Windows` is a read-only list in the order given, and cannot be cast to a collection that can be changed.
- The constructor checks the copied windows for nulls and duplicate window ids, then checks their route-entry ids. The route-entry check stops at the first repeated entry id.
- `FindWindow(id)` returns the window with an id, or `null` when the state has none with it.
- Two states are equal when they have equal windows in the same order and the same active window. Equal states have equal hash codes; `==` and `!=` agree with `Equals`, and two `null` states are equal.
- A state's `ToString` prints only its full type name.
- A state is a class, not a record, so there is no `with` expression to copy it; a different state is a new one, made with its constructor or with the methods that [make a changed copy](#making-a-changed-copy). It is immutable and safe to share across threads as far as the routes and metadata values of its entries are.

## Making a changed copy

Every part of the state is immutable, so a change is a new value. Each type has methods that return a copy with one thing changed and leave the original as it was:

| Type | Method | The copy |
| --- | --- | --- |
| `RouteEntry` | `WithRoute(route)` | has another route, and the same id and metadata |
| | `WithMetadata(metadata)` | has other metadata, and the same id and route |
| `StackNode` | `Push(entry)` | has the entry on top |
| | `Pop()` | has every entry but the top |
| | `WithEntries(entries)` | has the entries given, and the same id |
| `NavigationBranch` | `WithContent(content)` | has other content, and the same id |
| `BranchHostNode` | `WithSelectedBranch(id)` | has another branch selected |
| | `WithBranch(branch)` | has the branch of the same id replaced, in the same place |
| | `WithBranches(branches)` | has the branches given, and the same selected and default branch ids |
| `SplitNode` | `WithPrimary(content)` | has other primary content |
| | `WithSecondary(content)` | has something selected, with `Secondary` as its compact column |
| | `WithSecondary(content, column)` | has the secondary content and the compact column given |
| | `WithoutSecondary()` | has nothing selected, with `Primary` as its compact column |
| | `WithCompactColumn(column)` | has another compact column |
| `ModalNode` | `WithRouteEntry(entry)` | has another route entry |
| | `WithContent(content)` | has other content, or none for `null` |
| `WindowNode` | `WithRoot(root)` | has another root, or none for `null` |
| | `PushModal(modal)` | has the modal on top |
| | `PopModal()` | has every modal but the one on top |
| | `WithModals(modals)` | has the modals given, or none for an empty collection |
| `NavigationState` | `WithWindow(window)` | has the window of the same id replaced, in the same place |
| | `AddWindow(window)` | has the window after the others |
| | `WithActiveWindow(id)` | has another window active |

```csharp
using AdamE.AppNav;
using AdamE.AppNav.State;

BranchHostNode tabs = new(
    "tabs",
    [
        new NavigationBranch("home", new StackNode("home-stack", [new RouteEntry("home", new HomeRoute())])),
        new NavigationBranch("items", new StackNode("items-stack", [new RouteEntry("items", new ItemsRoute())])),
    ],
    selectedBranchId: "home");

// Select the items tab and push an item onto its stack.
NavigationBranch items = tabs.Branches[1];
var stack = (StackNode)items.Content;
BranchHostNode opened = tabs
    .WithBranch(items.WithContent(stack.Push(new RouteEntry("item-42", new ItemRoute(42)))))
    .WithSelectedBranch("items");

Console.WriteLine(opened.SelectedBranchId);                             // items
Console.WriteLine(((StackNode)opened.SelectedBranch.Content).Top.Id);   // item-42
Console.WriteLine(tabs.SelectedBranchId);                               // home: the original is unchanged
Console.WriteLine(((StackNode)tabs.Branches[1].Content).Top.Id);        // items

public sealed record HomeRoute : AppRoute;
public sealed record ItemsRoute : AppRoute;
public sealed record ItemRoute(int Id) : AppRoute;
```

- `WithActiveWindow` returns the same state if the requested window is already active. When the selection changes, it shares the validated windows with the original state. Other copy methods use the type's constructor to enforce its rules. The exception is the one the constructor throws, except where a method can name the mistake in its own terms, as the next points say. Nothing can make a part of the state that its constructor would refuse.
- A copy keeps the id of the original. An id names a place in the structure, so a part with another id is a new part: make it with the constructor.
- `Push` throws `ArgumentException` whose `ParamName` is `entry` for an entry whose id an entry of the stack already has, and `ArgumentNullException` with the same `ParamName` for a `null` one. `Pop` throws `InvalidOperationException` for a stack of one entry, since a stack always has at least one: check `Entries.Count` first, and where the last entry goes, remove the stack from what holds it. `PushModal` and `PopModal` are their counterparts for the modals of a window: `PushModal` throws `ArgumentException` whose `ParamName` is `modal` for a modal whose id the window already has, and `ArgumentNullException` with the same `ParamName` for a `null` one, and `PopModal` throws `InvalidOperationException` for a window with no modals.
- `WithBranch` replaces the branch with the given id. It throws `ArgumentException` with `ParamName` set to `branch` if the host has no branch with that id or if the replacement would make the host deeper than 64 nodes. `WithBranches` keeps the selected and default branch ids. If the supplied branches omit either id, it throws `ArgumentException` with `ParamName` set to `branches`. To change the branches and the selection together, make a new host.
- `WithSecondary(content)` and `WithoutSecondary()` set the compact column as the constructors with the same arguments do, whatever it was: selecting something shows it, and clearing the selection shows the primary column. Use `WithSecondary(content, column)` or `WithCompactColumn(column)` to choose. Both overloads of `WithSecondary` throw `ArgumentNullException` for a `null` content, although the constructor that takes a compact column accepts one: use `WithoutSecondary()` to clear the selection.
- `WithWindow` replaces the window that has the id of the one given, keeps the active window id, and throws `ArgumentException` when the state has no such window; `AddWindow` throws it for a window whose id the state already has. A window added to a state with no windows becomes the active one. Both check the new window against the rest of the state, so one that uses a route-entry id already used throws `ArgumentException` whose `ParamName` is `window`, and whose message says whether the window uses the id twice itself or shares it with another window, which it names by its position. To remove a window, make a new state from the windows that stay, and say which is active.
- The messages of the exceptions these methods throw never contain an id.
- A copy shares the parts it did not change with the original, which is safe because they are immutable.
