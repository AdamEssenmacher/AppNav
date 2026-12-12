# Route-entry leases

A `RouteEntryLease` owns resources for one occurrence of a route, such as a screen model and its dependency injection scope. Removing the native view does not by itself end that ownership. The same entry may need another view later.

Each [router](router.md) owns a registry. During `INavigationPresenter.ApplyAsync`, use `context.Leases` to access its `RouteEntryLeases` scope. The types are in `AdamE.AppNav.Leases`. Every navigation, Back, refresh and reconciliation that reaches the presenter gets a fresh scope. The initial state opens nothing by itself. Call `RefreshAsync` to present it.

Both public constructors of `NavigationPresentationContext` leave `Leases` null. For a test that needs real leases, create a router with a test planner and presenter. A presenter that requires leases can reject a missing scope before changing its surface.

## During presentation

Call `GetOrOpen` on the presentation's scope with a [target entry's id](navigation-state.md). IDs are case-sensitive and unique across the state, including inactive windows, unselected branches, both columns of a split, and each modal and its content. Only the caller that gets `opened == true` initializes resources. It must call `Close` in a `finally` block even if initialization fails. Closing ends setup and allows later release.

For example, a presenter can use this pattern to register the cleanup of an asynchronously disposable scope.

```csharp
static RouteEntryLease PrepareScreen(
    NavigationPresentationContext context,
    string id,
    Func<IAsyncDisposable> createScope)
{
    var leases = context.Leases ?? throw new InvalidOperationException("A router is required.");
    RouteEntryLease lease = leases.GetOrOpen(id, out bool opened);
    if (opened)
    {
        try
        {
            IAsyncDisposable scope = createScope();
            lease.Own(scope.DisposeAsync);
        }
        finally
        {
            lease.Close();
        }
    }

    return lease;
}
```

The presenter owns the association between a lease and its model. Key it by the lease object so an outgoing view and its replacement can use different models under the same entry id. Remove the association during cleanup.

Let setup errors fail the presentation. Finish rollback before returning the error. The registry retires leases opened during the failed attempt and keeps the previous leases. Mutations of previously acquired resources are the presenter's responsibility. Stopping for cancellation follows the same rule. If the presenter succeeds despite cancellation, the router keeps the target leases. A successful refresh keeps newly opened leases without changing state or history. A refresh after a failed presentation can reuse the prior leases.

The scope accepts concurrent calls. Exactly one caller opens a given lease. Another caller can receive the same lease while setup is in progress. The lease stores cleanup callbacks and exposes no partial screen model. Serialize setup and access to the model per entry, or have other callers await setup before using it. The scope expires when presentation ends.

## What stays alive

The registry compares entries by [entry equality](navigation-state.md) before presentation. If route or metadata equality throws, the presenter is never called and the previous leases stay in place. A successful presentation keeps a lease for an equal entry even if the entry moved or was never drawn this time. A changed route or metadata under the same id gets a separate lease if opened. The prior lease retires on success. Dropping an entry and bringing it back later also gives it a new lease, even if the previous one is still releasing.

Call `TryAttach` before using a lease's resources for a native artifact. On success keep the returned attachment until the artifact finishes teardown, including animations. Dispose it once the artifact is done. Repeated disposal is harmless. During recreation, attach the new artifact separately.

To start work that uses the resources, acquire an attachment first. Register the task with `Track` before disposing that attachment, so retirement cannot free the resources in between. The task's owner still handles its result, cancellation or fault.

Pass a parent lease from the same target to `GetOrOpen` when a child depends on it. The relationship is fixed when opening the child. Moving an entry leaves the relationship intact. If a commit removes or replaces the parent, the child retires too, even when its own entry stays equal. Passing a replacement parent for the same child throws. Give the child a new occurrence id to open it under the new parent.

## Retirement and release

Retirement starts when the registry drops a lease, abandons a new one or shuts down. The application can also call `Retire`. Descendants retire with their parent. Retirement is immediate and idempotent. New attachments and children are refused. An equal entry that stays in state still returns the retired lease. If `TryAttach` fails, the presenter can show a placeholder until navigation removes or replaces the entry.

The lease cancels `RetiredToken` asynchronously. Release waits for callbacks invoked by cancellation, the opener's `Close`, the last attachment, all tracked tasks and the end of every child's cleanup. Registering a callback after cancellation begins can run it synchronously on the registering thread, outside that wait. Keep the opener or an attachment until registration returns. In the callback, use `Track` to register any asynchronous work before returning. The opener can still register resources after retirement. Once release starts, `Own` and `Track` throw.

Cleanup runs one callback at a time in reverse registration order. Each callback starts on the thread pool without inheriting the previous callback's execution context. A callback that needs the UI thread must dispatch to it and return a `ValueTask` that completes after the dispatched cleanup. Never wait inside a callback or tracked task for its own lease, an ancestor or shutdown to finish.

A callback failure does not skip later cleanup or undo a presentation. Awaiting `Released` throws the original exception for one failed callback or an `AggregateException` containing all errors on that lease for several. A failed child still allows the parent's cleanup to run. The router starts registry shutdown after all accepted operations finish. `DisposeAsync` waits for all outstanding releases, including earlier attempts still draining. It reports the first failed lease’s error or aggregate, even if it finished earlier. That bounds how many failed leases contribute errors to the registry. Observe each lease’s `Released` task to see other failures. If removing the presenter subscription also failed, disposal throws an `AggregateException` with the removal error first and the lease error second.

Arrange native teardown before awaiting shutdown, or in response to retirement. Waiting for shutdown before disposing the last attachment would deadlock.
