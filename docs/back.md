# Back navigation

An `IBackNavigator` proposes a [plan](planning.md) for one logical step from the current [navigation state](navigation-state.md). It returns `null` when there is no step. Back has no destination request or [disposition](requests.md#dispositions). It never walks the history of commits.

## Run a Back

Call `await router.BackAsync()` for an app command. For a system Back gesture or button, tell the [router](router.md) where it came from. Only an unhandled Back should fall through to the host.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Back;
using AdamE.AppNav.Requests;

static async Task<bool> HandleSystemBackAsync(IRouterNavigator router, CancellationToken token)
{
    var result = await router.BackAsync(source: NavigationRequestSource.HostBack, cancellationToken: token);
    return result.Status != BackNavigationStatus.Unhandled;
}
```

The router uses the state current when this operation reaches the front of the queue. Pass `windowId` to target a specific window. If the command belongs to a modal, pass its **route entry id** as `expectedModalEntryId`. For example, capture the id when opening an editor and call `await router.BackAsync("main", expectedModalEntryId: editorEntryId)` when saving finishes. If a different sheet now covers the editor, the router consumes the Back before calling even a custom navigator. A missing window or modal also fails this check. Use a fresh entry id for each new editor, even when reusing the same modal id. A match still lets the modal's content handle Back first.

Every `BackNavigationResult` carries an `OperationId` for [diagnostics](diagnostics.md#router-events) and a `Status`.

| Status | What happened |
| --- | --- |
| `Completed` | The presenter showed the plan. Read `NavigationResult.CommittedState` for the exact state committed by this operation. |
| `Canceled` | The modal check failed or a policy vetoed the candidate. Consume the Back. |
| `Unhandled` | The navigator returned no plan. The host may apply its own root behavior. |

Only a completed Back has a `NavigationResult` and adds a history entry when history is enabled. Its `ResolvedRoute` is null. No request transformer, resolver, request policy or request planner runs. Exceptions propagate, including `OperationCanceledException` for observed token cancellation. Successful presentation commits even if the token was cancelled during presentation.

Configure `RouterNavigatorFactoryOptions.BackNavigator` to replace the default navigator. Put [policies](#checking-a-candidate) in `BackPolicies` in the order to check them. The first veto stops the checks.

## Test a plan directly

A message has a list of attachments open above it. The first Back returns to the message. The next clears the selection and shows the inbox alone.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

StackNode inbox = new("list", [new RouteEntry("inbox", new InboxRoute())]);
StackNode detail = new("detail",
[
    new RouteEntry("message", new MessageRoute(7)),
    new RouteEntry("attachments", new AttachmentsRoute(7)),
]);
NavigationState state = new([new WindowNode("main", new SplitNode("mail", inbox, detail))]);
IBackNavigator navigator = new DefaultBackNavigator();

BackPlanningContext first = new(state, NavigationRequestSource.HostBack, "back-1");
NavigationPlan? plan = await navigator.CreatePlanAsync(first);
Console.WriteLine(plan?.Reason); // Pop stack

// A test can take the proposed state as the starting point for another Back.
BackPlanningContext second = new(plan!.TargetState, NavigationRequestSource.InAppCommand, "back-2");
Console.WriteLine((await navigator.CreatePlanAsync(second))?.Reason); // Clear secondary column

public sealed record InboxRoute : AppRoute;
public sealed record MessageRoute(int Id) : AppRoute;
public sealed record AttachmentsRoute(int Id) : AppRoute;
```

## What the default navigator does

`BackPlanningContext` keeps the complete `CurrentState`, the `Source`, the diagnostic `OperationId` and an optional `WindowId`. An app command uses `InAppCommand` and a system action uses `HostBack`. Other sources are rejected. Ids are kept exactly as given and cannot be empty or all white space.

`DefaultBackNavigator` uses the active window when `WindowId` is null. An explicit id matches exactly, including case, even for an inactive window. Back leaves the active window selection and every other window unchanged. An empty state or missing window leaves Back unhandled.

The navigator starts with the top modal, if any. It tries the modal's content first. If the modal has no content or that content yields, Back dismisses just that modal. Only a window with no modal passes Back to its root.

| Content | One step | When it yields to its parent |
| --- | --- | --- |
| Stack | Pop the top entry | Only the root entry remains |
| Branch host | Try the selected branch first. If it yields, select the declared default, keeping every branch's content | The selected branch yields and the default is absent or already selected |
| Split with compact secondary | Try the secondary first. If it yields, clear it and make primary compact | Never. Clearing the selection consumes one Back |
| Split with compact primary | Try the primary, retaining any secondary content | The primary yields |

A missing root or a root that yields leaves Back unhandled. In nested hosts the innermost one gets its turn first. The [compact column](navigation-state.md#split-layouts) determines the step at every window size so resizing cannot change its meaning. A detail shown only beside the primary stays intact when Back would otherwise pop an invisible stack on a narrow screen.

A successful step produces a plan of kind `Back` with `ContextualFallback` false. It keeps the ids and metadata of surviving entries. The plan's reason describes the single change in fixed words, safe for diagnostics. Code should inspect the state to decide what changed.

## Checking a candidate

An `IBackPolicy` receives a `BackPolicyContext` with the original `PlanningContext` and the candidate `Plan`. Its constructor rejects plans of other kinds. For example, a policy can protect an editor while still allowing Back inside the editor.

```csharp
using AdamE.AppNav.Back;
using AdamE.AppNav.State;

public sealed class ProtectEditor(Func<bool> hasUnsavedChanges) : IBackPolicy
{
    public ValueTask<bool> CanGoBackAsync(BackPolicyContext context, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var input = context.PlanningContext;
        WindowNode? window = input.WindowId is { } id
            ? input.CurrentState.FindWindow(id)
            : input.CurrentState.ActiveWindow;
        if (window?.TopModal is not { Id: "editor" } editor)
        {
            return ValueTask.FromResult(true);
        }

        var target = context.Plan.TargetState.FindWindow(window.Id);
        bool staysOpen = target?.TopModal?.RouteEntry.Id == editor.RouteEntry.Id;
        return ValueTask.FromResult(staysOpen || !hasUnsavedChanges());
    }
}
```

Returning `true` allows the candidate to proceed. Returning `false` cancels the Back and consumes it. Only an unhandled Back lets the host apply its own root behavior. An unhandled Back has no candidate to check.

Navigators and policies leave the current state unchanged. Neither can assume that a plan will be committed. They may run on any thread and instances shared across routers may be called concurrently. They must never wait for another operation on the same router. Pass the token to work that waits and propagate failures, including `OperationCanceledException`. The default navigator checks cancellation before looking up the window.
