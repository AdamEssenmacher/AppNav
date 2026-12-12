#!/bin/bash
set -eu
cd "$(dirname "$0")"
simulator=$(xcrun simctl create AppNav-SwiftUI com.apple.CoreSimulator.SimDeviceType.iPhone-16 com.apple.CoreSimulator.SimRuntime.iOS-27-2)
launcher=
trap '
    if [[ -n "$launcher" ]]; then
        kill "$launcher" 2>/dev/null || true
    fi
    xcrun simctl shutdown "$simulator" || true
    xcrun simctl delete "$simulator"
' EXIT
xcrun simctl boot "$simulator"
xcrun simctl bootstatus "$simulator"
xcrun simctl install "$simulator" bin/Release/net11.0-ios/iossimulator-arm64/SwiftUI.Proof.app
log="$PWD/obj/$simulator.log"
# The host shell can write checkout paths that simctl's file redirection cannot.
: > "$log"
xcrun simctl launch --console "$simulator" org.appnav.proof >"$log" 2>&1 &
launcher=$!
for ((i=0; i<135; i++)); do
    sleep 1
    # Check output after the last sleep, even if the launcher has just exited.
    kill -0 "$launcher" 2>/dev/null || launcher=
    if grep -q 'APPNAV FAILED' "$log"; then
        cat "$log"
        exit 1
    fi
    if grep -q 'APPNAV PASSED' "$log"; then
        cat "$log"
        exit 0
    fi
    if [[ -z "$launcher" ]]; then
        echo "Simulator console exited before the scenario reported a result." >&2
        cat "$log"
        exit 1
    fi
done
echo "Timed out waiting for the simulator scenario after 135 polls at one-second intervals following launch." >&2
cat "$log"
exit 1
