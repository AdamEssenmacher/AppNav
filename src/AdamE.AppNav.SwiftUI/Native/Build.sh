#!/bin/bash
set -eu
output="$1"
name=AppNavSwiftUI
mkdir -p "$output"
build() {
    xcrun --sdk "$1" swiftc -sdk "$(xcrun --sdk "$1" --show-sdk-path)" \
        -target "$2" -O -parse-as-library -emit-library -static -module-name "$name" \
        Native/Scene.swift -o "$output/$3.a"
}
build iphoneos arm64-apple-ios17.0 device
build iphonesimulator arm64-apple-ios17.0-simulator simulator-arm64
build iphonesimulator x86_64-apple-ios17.0-simulator simulator-x64
xcrun lipo -create "$output/simulator-arm64.a" "$output/simulator-x64.a" -output "$output/simulator.a"
rm -rf "${output:?}/$name.xcframework"
xcodebuild -create-xcframework -library "$output/device.a" -library "$output/simulator.a" -output "$output/$name.xcframework"
