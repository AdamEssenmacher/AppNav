# Android activity hosting

The internal [Compose presenter](../src/AdamE.AppNav.Compose/ComposePresenter.cs) connects the [screen host](screen-hosting.md) to a Kotlin [Navigation 3 surface](../src/AdamE.AppNav.Compose/native/src/main/kotlin/NativeSurface.kt). It supports one root stack and one optional Compose dialog under the existing [topology](topology.md). The public presenter API and distribution of the shared layer are still open.

## Activity lifetime

Keep one presenter and router across activity recreation. Pass the presenter's `Presenter` to the router factory. The presenter retains a store of models keyed by route-entry lease. The model factory can register cleanup on its lease. The app supplies a fresh, unparented Android view for each mount. Navigation 3 displays it through `AndroidView`. A Kotlin screen can supply a `ComposeView` with its content already set.

On the main thread, call `AttachAsync` with the activity, router, view factory and a handler for Back failures. Await `RefreshAsync` on the router to draw the current state. The new host installs its content view on the first admitted render. Constructing a replacement on the same activity leaves the old content in place while the previous render finishes. Late disposal of the old host removes only its own root. Attach and dispose outside presentation callbacks. An operation that inherits an active callback is rejected before it can change the native host. The [test activity](../tests/AdamE.AppNav.Compose.Tests/MainActivity.cs) exercises this sequence with a real router.

Dispose the attachment on the main thread when its activity is leaving. Disposal stops native use of views, wakes a pending render, drains the presentation turn and releases the mounts. Keep the activity and its views out of long-lived models. Attach the replacement and refresh to get fresh views over the retained models. Await all attachment disposals before disposing the router.

## Rendering and Back

Every render and rollback gets a fresh revision. Navigation 3 retains entries by route-entry id, so each entry reads its view from the current frame even when all ids stay the same. The native bridge reports the stack and modal after the active entry resumes and the visible views have been laid out. A dialog also needs window focus. Programmatic pushes and pops use no transition animation. The presenter verifies the reported frame before it permits the screen host to release superseded mounts.

Navigation 3 Back and dialog dismissal request `BackAsync` with the host source and the visible modal entry id, when present. Only the attachment that owns the presenter can forward Back. A delayed attachment continuation cannot reclaim ownership from its replacement. The bridge leaves the stack and dialog in place until the router supplies a plan. It ignores Back while a write is unsettled. At a lone root without a modal, the activity retains its ordinary Back behavior.

Moving an entry between stack and dialog preserves its lease and model but creates a fresh view for the new parent. Cancellation restores the last committed views, including when replacement was requested before recomposition. Stopping during a write, destroying the activity or removing the root view closes the bridge and wakes the waiter immediately. Each render and rollback has a ten-second deadline as a last resort when a live activity stops producing usable frames without a lifecycle or detachment signal. A closed bridge cannot verify restoration. The presenter invalidates a failed restoration and the host keeps the mounts until disposal. Dispose the host, attach a fresh one and refresh the router to recover.

## Build and verify

The [Android workflow](../.github/workflows/android.yml) is separate from the cross-platform solution. It uses the .NET SDK in `global.json`, Android workload set `11.0.100.1`, JDK 21, Gradle 9.9.2, Android SDK platforms 36 and 37.0, and build tools 36.0.0. The managed projects target Android API 24 and later. Set `JAVA_HOME` and `ANDROID_HOME` and put Gradle and the Android platform tools on the path. Building the Android project invokes Gradle. The build exports only the two Navigation 3 AARs alongside the bridge. AndroidX and Kotlin runtime dependencies come from NuGet.

Run the following from the repository root with an API 36 x86-64 test emulator connected. For an Arm64 emulator use `android-arm64` for the runtime identifier and pass it as the argument to `smoke.sh`.

```sh
dotnet build tests/AdamE.AppNav.Compose.Tests -r android-x64 -p:EmbedAssembliesIntoApk=true
gradle -p src/AdamE.AppNav.Compose/native connectedDebugAndroidTest
bash tests/AdamE.AppNav.Compose.Tests/smoke.sh
```

The native tests exercise view replacement, modal Back, interrupted writes, external content removal and activity lifecycle events. The managed test covers render acknowledgement, cancellation, rollback, teardown, replacement on the same activity, activity recreation, router Back and lease release. CI also packs the three projects into a local test feed with a unique version and builds the test app against those packages. The presenter projects remain nonpackable by default.
