#!/usr/bin/env bash
set -euo pipefail

apk="$(dirname "$0")/bin/Debug/net11.0-android/${1:-android-x64}/dev.adame.appnav.tests-Signed.apk"
run_id="$(date +%s)-$$"
adb install --no-incremental -r -t "$apk"
adb shell am start -W -n dev.adame.appnav.tests/.MainActivity --es testId "$run_id"
for attempt in {1..30}; do
    if adb logcat -d -s AppNavSmoke | grep "Passed $run_id"; then
        exit 0
    fi
    sleep 1
done
adb logcat -d -s AppNavSmoke AndroidRuntime
exit 1
