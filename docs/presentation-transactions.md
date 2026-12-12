# Presentation transactions

This is an implementation guide for contributors. The .NET 11 project in [src/AdamE.AppNav.Presenters](../src/AdamE.AppNav.Presenters) is internal and produces no package. It uses only public core APIs. The public integration API, package layout and range of native layouts remain open.

The engine implements the [presenter contract](presenters.md) for the existing [topology](topology.md) of a window with a stack and at most one declared modal. It also renders the empty state. The [tests](../tests/AdamE.AppNav.Presenters.Tests) use a controllable surface, including a dispatcher on a dedicated thread. They exercise the router and its [lease scopes](route-entry-leases.md) without a mobile SDK.

## Attach a surface

A host keeps one `NavigationSurfacePresenter` with its router. It supplies the topology, the stack limit and a dispatcher. The dispatcher must invoke its callback exactly once on the UI synchronization context, await completion and propagate the outcome unchanged. That context must resume asynchronous work on the UI thread. Surface callbacks must never wait for work on the same presenter or router.

1. Call `AttachAsync(surface)` and keep the returned `NavigationSurfaceAttachment` with the native view. Attaching waits for any active presentation to finish. A replacement invalidates the old attachment, even if the same surface object is attached again.
2. Call the router's `RefreshAsync` to show its current state. Attaching by itself draws nothing. A plan without an attached surface fails.
3. Await the attachment's `DisposeAsync` before destroying the surface. An obsolete attachment cannot detach the current surface. The host owns native teardown. If a closing host can no longer acknowledge a render, arrange for the pending render to fail and allow rollback to finish. Blocking the UI thread while waiting for detachment can deadlock.

## Apply a plan

The presenter serializes surface changes with attachment, detachment and observations. It checks the plan against the topology before accessing the host. Navigation, Back and refresh each get a fresh `NavigationSurfaceFrame`. A frame identifies a render by reference. A stale acknowledgement cannot confirm a replacement that reused all the same entry ids.

1. `INavigationSurface.Read()` returns the actual frame, stack entry ids in root-first order and optional modal **entry** id. The snapshot copies the ids. A surface that has never rendered returns null. A successful render of empty state has a frame with an empty stack.
2. `Prepare(frame, plan, context, target)` captures what is actually mounted and stages the new presentation. The context's committed state can differ from the surface. A refresh rebuilds everything, even for identical ids. If preparation fails, the host discards staged resources and leaves the surface unchanged. Keep the lease scope within the call to the presenter.
3. The transaction's `ApplyAsync` waits for the native host to acknowledge the requested frame. Associate native keys with the exact frame and mounted entries. Read observations from what the host mounted. Copying the request directly into the observation would make verification meaningless.
4. The presenter reads the surface again and compares the frame, every stack id and the modal entry id. It checks cancellation and interruptions before calling `Commit`. This synchronous callback releases superseded mounts when safe and must not throw. The router publishes its state after the presenter succeeds, even if cancellation arrives during commit.

Keep input disabled throughout the transaction. A completed user change reported during rendering interrupts the write even if the target later reappears. The callback signals the interruption immediately, so it can return while the renderer is waiting. The renderer must still finish or fail its pending work.

If a prepared write fails, the presenter awaits `RollbackAsync` without cancellation and verifies the original observation. Successful rollback guarantees that staged screens are no longer in use. The router then abandons new leases. A failed rollback, including a mismatched observation, detaches the surface and preserves both failures in an `AggregateException`. Keep any mounts the failed host still uses alive until teardown. Attach a replacement and refresh to recover.

## Adopt a native change

Use the router's [Back operation](back.md) for a request the host can intercept before anything changes. For a completed native change, call `attachment.ReportChangeAsync(frame)` with the frame from the view that changed. Exclude transition previews, cancelled gestures and programmatic callbacks. Acknowledgements of a requested render belong to the transaction.

The presenter reads the live stack and modal. A pop can remove one or more entries while keeping the root and the remaining entries in order. A modal can disappear alone or together with a pop. When its owner leaves, an owned modal must already have disappeared in that observation. A changed root, reordered stack or unexpected modal fails observation. The host can refresh to restore the router's state.

A report describes the entire observed state relative to the last successful plan. An obsolete attachment or frame is ignored. The router decides whether to process the [report](router.md#presenter-reports) after event handlers return. The presenter accepts only the exact latest report, with its original base and target, while a new read still matches it. Then `AcceptReconciliation(target)` releases departed mounts without rendering again. This callback runs synchronously on the UI thread and must not throw. A rejected reconciliation leaves the user's changes visible.
