#!/usr/bin/env bash
set -euo pipefail

# Sets up Android Emulator AVD profiled after Xiaomi Redmi Note 13 Pro+ 5G:
#   - 1220x2712, 446 dpi, Android 15 (API 35), 4 GB RAM, 12 GB userdata
# Usage:
#   ./tools/emulator/setup-emulator.sh          # Fast x86_64 + KVM + libndk_translation (default)
#   ./tools/emulator/setup-emulator.sh --arm64  # Pure ARM64 QEMU fallback (slower, 100% native ARM64)

ANDROID_SDK="${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}"
JAVA_HOME="${JAVA_HOME:-$HOME/Android/jdk}"
export ANDROID_SDK_ROOT="$ANDROID_SDK"
export ANDROID_HOME="$ANDROID_SDK"
export JAVA_HOME

SDKM="$(find "$ANDROID_SDK/cmdline-tools" -maxdepth 3 -name sdkmanager | head -n 1)"
AVDM="$(find "$ANDROID_SDK/cmdline-tools" -maxdepth 3 -name avdmanager | head -n 1)"

if [ -z "$SDKM" ] || [ -z "$AVDM" ]; then
    echo "ERROR: sdkmanager/avdmanager not found under $ANDROID_SDK/cmdline-tools"
    exit 1
fi

ARCH="x86_64"
TAG="google_apis_playstore"
AVD_NAME="RedmiNote13ProPlus_API35_x86_64"
if [ "${1:-}" = "--arm64" ]; then
    ARCH="arm64-v8a"
    TAG="google_apis"
    AVD_NAME="RedmiNote13ProPlus_API35_arm64"
fi

IMG="system-images;android-35;${TAG};${ARCH}"

echo "=== [1/3] Installing Android Emulator + $IMG ==="
set +o pipefail
yes | "$SDKM" --sdk_root="$ANDROID_SDK" "emulator" "$IMG" >/dev/null
set -o pipefail

echo "=== [2/3] Creating AVD: $AVD_NAME ==="
set +o pipefail
echo "no" | "$AVDM" create avd --force \
    --name "$AVD_NAME" \
    --package "$IMG" \
    --device "pixel_7_pro"
set -o pipefail

echo "=== [3/3] Configuring Redmi Note 13 Pro+ 5G hardware profile ==="
AVD_CFG="$HOME/.android/avd/${AVD_NAME}.avd/config.ini"
python3 - "$AVD_CFG" <<'PY'
import sys
from pathlib import Path

cfg_path = Path(sys.argv[1])
lines = cfg_path.read_text().splitlines()
overrides = {
    "hw.lcd.width": "1220",
    "hw.lcd.height": "2712",
    "hw.lcd.density": "446",
    "hw.ramSize": "4096",
    "hw.cpu.ncore": "4",
    "vm.heapSize": "512",
    "disk.dataPartition.size": "12G",
    "hw.gpu.enabled": "yes",
    "hw.gpu.mode": "auto",
    "hw.keyboard": "yes",
    "hw.audioInput": "no",
}
seen = set()
out = []
for line in lines:
    if "=" in line:
        k = line.split("=", 1)[0].strip()
        if k in overrides:
            out.append(f"{k}={overrides[k]}")
            seen.add(k)
            continue
    out.append(line)
for k, v in overrides.items():
    if k not in seen:
        out.append(f"{k}={v}")
cfg_path.write_text("\n".join(out) + "\n")
print(f"Updated {cfg_path}")
PY

echo "=== AVD READY: $AVD_NAME ==="
echo "Start with: ./tools/emulator/run-emulator.sh $AVD_NAME"
