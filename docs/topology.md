# Topology

A topology is the shape of navigation state that an app with a fixed shape shows: one window, whose root is one stack, and the modals that may be shown over that stack, one at a time. It is for a [presenter](presenters.md) that can show only that shape. This page describes [the topology](#the-topology) an app declares, [the modals](#modals) it declares, and [what a presenter supports](#what-a-presenter-supports) of it. The types are in the `AdamE.AppNav.Presentation` namespace.

The library is not finished here. Checking a state against a topology is not built yet. A topology can be declared and read, and nothing in the library holds a state to one so far: where this page says where a modal may stand, or what a presenter shows, it says what the check will hold a state to.

## The topology

A `NavigationTopology` has the ids that the window, the stack and the modals have in the states the app's [planner](planning.md#the-planner) makes. An app declares it once, for its presenter. An app that plans with a [stack model](navigation-models.md#the-stack-model) has the ids of the window and the stack from the model's builder; the models of the library make no modals, so the modals of a topology are those a planner the app writes makes.

This topology is for an app of quizzes. Its one window shows a stack of questions. A scanner can be shown over the first screen only, help over anything, and an answer sheet over the question it belongs to.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

RouteMetadataKey<string> question = new("question");

NavigationTopology topology = new NavigationTopology(windowId: "main", stackId: "root")
    .WithModal("scanner", NavigationModalPlacement.OverRoot)
    .WithModal("help", NavigationModalPlacement.OverAnyEntry)
    .WithOwnedModal("answer", entry => entry.Metadata.TryGet(question, out string? id) ? id : null);

Console.WriteLine(topology.WindowId);                              // main
Console.WriteLine(topology.StackId);                               // root
Console.WriteLine(topology.Modals.Count);                          // 3
Console.WriteLine(topology.Modals["scanner"].Placement);           // OverRoot
Console.WriteLine(topology.Modals["answer"].Placement);            // OverOwnerEntry
Console.WriteLine(topology.Modals.ContainsKey("settings"));        // False

// The function of an owned modal says which entry of the stack a modal belongs to, from the modal's own entry.
RouteEntry sheet = new("answer-7", new AnswerRoute(7), RouteMetadata.Empty.With(question, "question-7"));
Console.WriteLine(topology.Modals["answer"].OwnerEntryId!(sheet)); // question-7

// What one presenter can show of it is the presenter's own.
var support = new NavigationTopologySupport(maxStackEntries: 8);
Console.WriteLine(support.MaxStackEntries);                        // 8

public sealed record AnswerRoute(int QuestionId) : AppRoute;
```

- **A topology says nothing of one UI technology.** The same topology is for every presenter of the app. What a presenter itself can show of it is [the presenter's own](#what-a-presenter-supports).
- **The ids are those of the state.** `WindowId` is the id of the [window](navigation-state.md#windows) that is shown, `StackId` the id of the [stack](navigation-state.md#stacks) that is its root, and each modal is declared under the id of its [`ModalNode`](navigation-state.md#modals). Every id is kept exactly as given, and the ids of modals are compared ordinally and case-sensitively, as a state compares them. The same id can be given to the window, the stack and a modal, as in a state.
- `new NavigationTopology(windowId, stackId)` has no modals. An id that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`; the `ParamName` is `windowId` or `stackId`, the window id checked first.
- **A topology is immutable.** `WithModal` and `WithOwnedModal` return a new topology that also declares the modal, and leave the one they are called on as it was. A topology is safe to share across threads as far as the functions of its modals are.
- A topology is compared by reference: two topologies that declare the same are different topologies. Its `ToString` prints only its full type name, and the messages of the exceptions that its constructor, `WithModal` and `WithOwnedModal` raise contain no id.

## Modals

A topology declares each modal that may be shown, with where it may stand over the stack. The shape has at most one modal over the stack at a time, and a modal of this shape has no content of its own: it shows its route entry.

| Placement | The modal may stand |
| --- | --- |
| `OverRoot` | only while the stack holds its root entry alone. It is the default value |
| `OverAnyEntry` | over the stack whatever entries it holds |
| `OverOwnerEntry` | only while the entry it belongs to is the top of the stack |

- **`WithModal(modalId, placement)` declares a modal that stands `OverRoot` or `OverAnyEntry`.**
- **`WithOwnedModal(modalId, ownerEntryId)` declares a modal that belongs to one entry of the stack,** as an answer sheet belongs to its question. Its placement is `OverOwnerEntry`. `ownerEntryId` is a function that is given the modal's own route entry and returns the id of the stack entry the modal belongs to, or `null` for a modal that names no owner, which belongs to no entry and so may stand over none. An app usually reads that id from the [metadata](routing.md#route-metadata) of the entry, as the example does. The function must be safe to call from several threads at once.
- **The owner entry is an entry of the stack.** It is not the modal's own route entry, which [the state guide](navigation-state.md#modals) calls the owner of a modal's content.
- **A modal id names a kind of modal, not one sheet.** The example declares `answer` once, and the sheet of every question is a `ModalNode` with that id; which question a sheet is for is told by its route entry, whose id is its own, as `answer-7` is.
- **`Modals` has the declarations, each under the id of its modal.** A `NavigationModalDeclaration` has the `Placement`, and the `OwnerEntryId` function for an owned modal, the same function that was given; for any other modal `OwnerEntryId` is `null`. The order in which `Modals` is enumerated is not defined. It is a read-only dictionary and behaves as one: its indexer throws `KeyNotFoundException` for an id that is not declared, and the message of that exception contains the id, so code that looks up an id it was given uses `TryGetValue` or `ContainsKey`.
- **A modal is declared once.** An id that the topology already has, declared by either method, throws `ArgumentException` whose `ParamName` is `modalId`.
- **The checks of `WithModal` are made in order.** An id that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`, both with the `ParamName` `modalId`. Then the placement is checked: one that is not a value of `NavigationModalPlacement` throws `ArgumentOutOfRangeException`, and `OverOwnerEntry`, which needs the function that `WithOwnedModal` takes, throws `ArgumentException`, both with the `ParamName` `placement`. Whether the id is already declared is checked last.
- **The checks of `WithOwnedModal` are made in order:** the id for `null` and white space, as for `WithModal`, then a `null` function, which throws `ArgumentNullException` whose `ParamName` is `ownerEntryId`, then whether the id is already declared.
- The numbers of the placements, `OverRoot` 0, `OverAnyEntry` 1 and `OverOwnerEntry` 2, are fixed once released; code that stores a placement should store its name.

## What a presenter supports

A `NavigationTopologySupport` is what one presenter can show of a topology: a limit of the presenter, which can grow as the presenter does without a change to the topology an app declares.

- **`MaxStackEntries` is the number of entries of the deepest stack the presenter shows as the root of the window,** the root entry included. A presenter with no limit of its own gives `int.MaxValue`.
- `new NavigationTopologySupport(maxStackEntries)` takes it. A number less than 1 throws `ArgumentOutOfRangeException` whose `ParamName` is `maxStackEntries`, since a stack always holds its root entry.
- A support is immutable and safe to share across threads. It is compared by reference: two supports made with the same limits are different supports.
