# Screen hosting

The internal [screen host](../src/AdamE.AppNav.Presenters/ScreenSurface.cs) connects [presentation transactions](presentation-transactions.md) to [route-entry leases](route-entry-leases.md). It handles the stack and optional modal supported by the transaction engine. The public API and native bindings are still open.

## What survives a refresh

A presenter keeps one `ScreenModels<TModel>` for the life of its router. Each native host gets its own `ScreenSurface<TModel, TScreen>` and renderer. For example, if a host is recreated while a detail screen is open, both hosts can briefly have a screen for that detail. They share one model. Each screen holds its own attachment to the lease.

The router compares entries and supplies their leases during presentation. The store keys models by the lease object. A changed route or metadata under an existing entry id gets a separate model, even while the previous screen is still visible. The factory runs once per newly opened lease on the UI dispatcher. Register each resource with `lease.Own` as soon as it is acquired. If setup fails partway through, the store still closes the lease and the router retires it.

Cleanup runs in reverse registration order on the thread pool after retirement, once all attachments and other holds have drained. For work that needs the UI thread, register a callback such as `lease.Own(() => dispatch(model.DisposeAsync))`. The callback must return the completion of the dispatched work. Keep the dispatcher usable until shutdown completes.

## What the renderer owns

Implement `IScreenRenderer<TModel, TScreen>` for the host. All its callbacks run on the UI dispatcher.

- `Read` observes the actual mounted stack and modal. Navigation and Back reuse the unchanged stack prefix, starting at the root. Each entry must have the same lease and still appear in the same position on the current frame. The first difference causes that screen and every screen above it to be rebuilt because their native containers may change. A modal is checked separately. An entry moving between the stack and the modal gets a new screen. Rebuilt screens for equal entries attach to the same models while the previous screens remain available for rollback. Refresh always creates new screens.
- `Mount` builds a separate disposable artifact from the entry and model without making it visible. The surface already holds an attachment. Clean up partial native work if creation fails. A retired lease refuses new mounts.
- `Prepare` gets the target layout and a read-only map of screens by entry id. Stage the native transaction without changing what is visible. If preparation fails, stop using the new screens before throwing. The surface discards all new mounts and keeps the previous ones.
- Wait for native transitions to finish before acknowledging a render or reporting a completed user gesture. After the presenter verifies a render and the native transaction commits, the surface disposes superseded screens. Verified native pops and dismissals release only the departed screens without another render.

If rendering fails or is cancelled, restore the previous presentation in `RollbackAsync`. Keep all mounts alive while the presenter reads the surface again. Only when that observation matches the original frame does the presenter call `CompleteRollback`. The native transaction finishes using the staged screens in this callback. The surface then disposes only those screens.

If restoration throws, the read fails or the observation differs, the presenter detaches the failed host. Its surface holds both sets of attachments until host teardown because either may still be visible. The router retires the new leases, but the attachments prevent their release. The failed surface refuses further writes even if the transaction staged no new screens. Attach a replacement and refresh to recover.

Screen disposal runs on the UI thread before the attachment is dropped. A disposal error cannot undo an accepted presentation. The surface records it on the lease so that `Released` and router shutdown can report it, and continues tearing down the remaining screens.

## Close a host

1. Await the host attachment's `DisposeAsync` to drain the active presentation.
2. Stop native use of the artifacts, including any outstanding transitions, and call the screen surface's `Dispose` on the UI thread.
3. For recreation, attach a new surface with the same model store and refresh the router. A replacement can also attach before the previous host completes teardown. Dispose each host's surface independently.
4. For shutdown, release all hosts' attachments and screens before awaiting router disposal. The router waits for lease release, so keeping a screen mounted while awaiting disposal would deadlock.

The [screen hosting tests](../tests/AdamE.AppNav.Presenters.Tests/ScreenHosting.cs) exercise these lifetimes with a real router and a controllable renderer.
