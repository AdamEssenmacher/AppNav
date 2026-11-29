# Navigation state

[Navigation state](architecture.md#the-central-idea) is where the app is, in application terms, held as immutable values rather than as pages, controls or view models. For now this page describes [route entries](#route-entries), the leaves of the state, [stacks](#stacks) of them, and [branch hosts](#branch-hosts); the rest of the state arrives with the code that builds it.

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
- `Id`, `Route` and `Metadata` are get-only and never hold `null`. A route entry is a class, not a record, so there is no `with` expression to copy it.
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
- A stack is a class, not a record, so there is no `with` expression to copy it; a different stack is a new one. It is immutable and safe to share across threads as far as its entries are, as [route entries](#route-entries) describes.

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
- A host and a branch are classes, not records, so there is no `with` expression to copy one; a different host is a new one. Both are immutable and safe to share across threads as far as their content is.

### What a host shows for a branch

A branch has no title, icon or badge. What a host shows for a branch, such as the label of a tab, is not part of where the app is: it can change with the language or with a count of unread items while the app stays where it is. So it is not in the state, and two states never differ only in a label. A presenter finds what to show for a branch from the id of the host and the id of the branch, by means it provides itself.
