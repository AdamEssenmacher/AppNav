#!/bin/bash
set -eu
cd "$(dirname "$0")"
simulator=$(xcrun simctl create AppNav-SwiftUI com.apple.CoreSimulator.SimDeviceType.iPhone-16 com.apple.CoreSimulator.SimRuntime.iOS-27-2)
trap '
    xcrun simctl shutdown "$simulator" || true
    xcrun simctl delete "$simulator"
' EXIT
xcrun simctl boot "$simulator"
xcrun simctl bootstatus "$simulator"
xcrun simctl install "$simulator" bin/Release/net11.0-ios/iossimulator-arm64/SwiftUI.Proof.app
log="$PWD/obj/$simulator.log"
xcrun simctl launch --stdout="$log" --stderr="$log" "$simulator" org.appnav.proof
for ((i=0; i<135; i++)); do
    if grep -q 'APPNAV PASSED' "$log"; then
        cat "$log"
        exit 0
    fi
    if grep -q 'APPNAV FAILED' "$log"; then
        break
    fi
    sleep 1
done
cat "$log"
exit 1
