# Internal SwiftUI scene host

The [iOS project](../src/AdamE.AppNav.SwiftUI) connects [screen hosting](screen-hosting.md) to a SwiftUI navigation stack and a single sheet. It supports the empty state and the existing [fixed topology](topology.md). It targets .NET 11 for iOS with an iOS 17 minimum. This is an internal implementation increment. The public API, package layout and broader native layouts remain open.

## Ownership and lifetime

Create one `SwiftUIHost<TModel>` per router. Give the router its `Presenter`. The model factory runs once per newly opened route-entry lease. Register resource cleanup with the lease. The screen factory returns a fresh, unmounted `UIViewController` for each mount. SwiftUI embeds these controllers as the root, destinations and sheet content. The screen surface owns the controllers. Refresh and scene recreation can replace them while retaining the models.

The application creates and retains a `UIWindow` for its `UIWindowScene`. On the main thread, await `host.AttachAsync(window)`, make the window visible and call `router.RefreshAsync()`. The host installs its own root controller and refuses a window already occupied by another root. Keep the returned attachment and await its `DisposeAsync` on the main thread when disconnecting. The application remains responsible for window visibility and disposal.

A presentation callback cannot attach a new scene or close the current one. This includes asynchronous work that inherits the callback context while the presentation is in progress. A rejected request leaves the current render alone. Outside the callback, concurrent closes share the same attempt, and the host can retry a failed close.

Attaching a replacement first closes the previous scene, including on the same window. Disconnect stops accepting callbacks and fails a pending render. An interrupted write whose window is closing cannot restore its frame. The [transaction engine](presentation-transactions.md) preserves both errors and keeps both sets of mounts until teardown. The native host waits for active transitions, dismisses its sheet and waits for the root to finish disappearing before releasing screens. Calling dispose again on an old attachment leaves the new root alone. Close the final attachment before awaiting router disposal.

## Native observation

The Swift bridge uses controller identity for path items and a separate render revision for each requested presentation, including rollback. A scene-level change counter also advances on user gestures. When the path diverges, the host can reuse controllers only through the unchanged stack prefix. A destination moved to or from a sheet needs a fresh controller, even when its lease stays the same. A sheet that stays in place can keep its own controller while the stack underneath changes. The scene waits for SwiftUI to consume the update, the expected top controller to enter the window and departing views and transitions to finish. Each acknowledgement has a ten-second deadline. Cancellation during a transition waits for settlement before restoring the previous frame.

The renderer reads controller identities from the native stack and sheet bindings. The presenter compares those entry ids and the acknowledged frame against the plan before releasing any mounts. A completed swipe-back or sheet dismissal reports a change on the current frame. A reconciliation verifies the observation again without redrawing. Native teardown disconnects the callback, and the old renderer ignores any late delivery.

## Run the simulator scenario

The [Apple workflow](../.github/workflows/swiftui.yml) builds the Swift static XCFramework for device and simulator architectures, links the .NET simulator application and runs it on a disposable simulator. The iOS projects stay outside the portable solution and produce no NuGet packages. On an Apple silicon Mac with Xcode 27.2 and the iOS 27.2 simulator runtime installed, run these commands from the repository root.

```sh
dotnet workload install ios --version 11.0.100.1
dotnet build tests/SwiftUI.Proof -c Release -r iossimulator-arm64
bash tests/SwiftUI.Proof/run.sh
```

The runner captures the simulator console on the Mac so a checkout under a temporary directory works too. It saves the output in `tests/SwiftUI.Proof/obj/<simulator-id>.log` and prints it when the scenario ends. After launch, the runner polls up to 135 times at one-second intervals. A failure marker, an early console exit or no result by the last poll fails the run. The runner removes its simulator on exit.

The [scenario](../tests/SwiftUI.Proof/Program.cs) uses a real router and checks rollback after a cancelled push, same-id replacement, refresh with a sheet, scene recreation, an interrupted same-window handoff and teardown. The app also has an interactive check. Launch it with the environment variable `APPNAV_GESTURES=1` on an open simulator. At `APPNAV DISMISS SHEET`, swipe the sheet down. At `APPNAV SWIPE BACK`, swipe from the left edge. The app checks both reconciliations, renders again after each and prints `APPNAV PASSED` on success.
