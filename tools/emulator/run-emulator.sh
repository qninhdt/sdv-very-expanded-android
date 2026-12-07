#!/usr/bin/env bash
set -euo pipefail

ANDROID_SDK="${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}"
AVD_NAME="${1:-RedmiNote13ProPlus_API35_x86_64}"
EXTRA_ARGS=("${@:2}")

EMU="$ANDROID_SDK/emulator/emulator"
if [ ! -x "$EMU" ]; then
    echo "ERROR: Android emulator not installed. Run ./tools/emulator/setup-emulator.sh first."
    exit 1
fi

export ANDROID_SDK_ROOT="$ANDROID_SDK"
export ANDROID_HOME="$ANDROID_SDK"
# Android Emulator Qt UI requires XWayland (xcb) on Wayland sessions
export QT_QPA_PLATFORM="${QT_QPA_PLATFORM:-xcb}"

exec "$EMU" \
    -avd "$AVD_NAME" \
    -gpu host \
    -no-snapshot-save \
    "${EXTRA_ARGS[@]}"
