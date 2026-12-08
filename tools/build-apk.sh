#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
ANDROID_SDK="${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}"
JAVA_SDK="${JAVA_HOME:-$HOME/Android/jdk}"
CONFIG="${1:-Release}"
ARCH="${2:-arm64}"

case "$ARCH" in
    arm64)
        RID="android-arm64"
        ABI="arm64-v8a"
        LATEST_LINK="SDV-VeryExpanded-latest.apk"
        ;;
    x64|x86_64)
        RID="android-x64"
        ABI="x86_64"
        ARCH="x64"
        LATEST_LINK="SDV-VeryExpanded-latest-x64.apk"
        ;;
    *)
        echo "ERROR: Unsupported arch '$ARCH'. Use 'arm64' or 'x64'."
        exit 1
        ;;
esac

BUNDLE_SRC="$ROOT/build/bundle"
ASSETS_BUNDLE="$ROOT/launcher/Launcher/Assets/bundle"
ASSETS_I18N="$ROOT/launcher/Launcher/Assets/i18n"

if [ ! -f "$BUNDLE_SRC/smapi.zip" ] || [ ! -f "$BUNDLE_SRC/modpack.zip" ] || [ ! -f "$BUNDLE_SRC/i18n.zip" ] || [ ! -f "$BUNDLE_SRC/bundle-manifest.json" ]; then
    echo "ERROR: build/bundle/ incomplete. Run 'make bundle' first."
    exit 1
fi

if [ ! -f "$ROOT/launcher/SharedLibs/native/$ABI/libmm_exhelper.so" ]; then
    echo "ERROR: Missing libmm_exhelper.so for $ABI."
    exit 1
fi

echo "=== [1/3] Staging Assets/bundle/ and Assets/i18n/ into Launcher ==="
rm -rf "$ASSETS_BUNDLE" "$ASSETS_I18N"
mkdir -p "$ASSETS_BUNDLE" "$ASSETS_I18N"
ln "$BUNDLE_SRC/smapi.zip" "$ASSETS_BUNDLE/smapi.zip" 2>/dev/null || cp "$BUNDLE_SRC/smapi.zip" "$ASSETS_BUNDLE/smapi.zip"
ln "$BUNDLE_SRC/modpack.zip" "$ASSETS_BUNDLE/modpack.zip" 2>/dev/null || cp "$BUNDLE_SRC/modpack.zip" "$ASSETS_BUNDLE/modpack.zip"
ln "$BUNDLE_SRC/i18n.zip" "$ASSETS_BUNDLE/i18n.zip" 2>/dev/null || cp "$BUNDLE_SRC/i18n.zip" "$ASSETS_BUNDLE/i18n.zip"
ln "$BUNDLE_SRC/bundle-manifest.json" "$ASSETS_BUNDLE/bundle-manifest.json" 2>/dev/null || cp "$BUNDLE_SRC/bundle-manifest.json" "$ASSETS_BUNDLE/bundle-manifest.json"
for loc_file in "$ROOT"/i18n/*/_launcher.json; do
    [ -f "$loc_file" ] || continue
    loc="$(basename "$(dirname "$loc_file")")"
    mkdir -p "$ASSETS_I18N/$loc"
    cp "$loc_file" "$ASSETS_I18N/$loc/_launcher.json"
done

echo "=== [2/3] Building Launcher APK ($CONFIG, $RID / $ABI, abc.smapi.gameloader) ==="
SIGN_ARGS=()
if [ -f "$ROOT/signing/ve-release.keystore" ] && [ -f "$ROOT/signing/keystore.env" ]; then
    # shellcheck disable=SC1091
    source "$ROOT/signing/keystore.env"
    SIGN_ARGS=(
        -p:AndroidKeyStore=True
        -p:AndroidSigningKeyStore="$ROOT/signing/ve-release.keystore"
        -p:AndroidSigningStorePass="$STORE_PASS"
        -p:AndroidSigningKeyAlias="$KEY_ALIAS"
        -p:AndroidSigningKeyPass="$KEY_PASS"
    )
    echo "Using custom release keystore: signing/ve-release.keystore"
else
    echo "Using launcher/Launcher/debug.keystore (matches upstream SMAPI Launcher signature)"
fi

dotnet build "$ROOT/launcher/Launcher/Launcher.csproj" \
    -c "$CONFIG" \
    -p:LauncherRid="$RID" \
    -p:AndroidSdkDirectory="$ANDROID_SDK" \
    -p:JavaSdkDirectory="$JAVA_SDK" \
    "${SIGN_ARGS[@]}"

SIGNED_APK="$ROOT/launcher/Launcher/bin/$CONFIG/net11.0-android/abc.smapi.gameloader-Signed.apk"
if [ ! -f "$SIGNED_APK" ]; then
    echo "ERROR: Expected signed APK not found at $SIGNED_APK"
    exit 1
fi

echo "=== [3/3] Publishing single APK to dist/ ==="
mkdir -p "$ROOT/dist"
BUNDLE_ID=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["bundleId"])' "$BUNDLE_SRC/bundle-manifest.json")
OUT_APK="$ROOT/dist/SDV-VeryExpanded-${BUNDLE_ID}-${CONFIG}-${ARCH}.apk"
cp "$SIGNED_APK" "$OUT_APK"
ln -sf "$(basename "$OUT_APK")" "$ROOT/dist/$LATEST_LINK"

# Verify CoreCLR runtime (libcoreclr.so, libclrjit.so) and libmm_exhelper.so inside APK
python3 - "$OUT_APK" "$ABI" "$ROOT/launcher/SharedLibs/native/$ABI/libmm_exhelper.so" <<'PY'
import hashlib, sys, zipfile
apk, abi, expected_so = sys.argv[1], sys.argv[2], sys.argv[3]
exp = hashlib.sha256(open(expected_so, "rb").read()).hexdigest()
with zipfile.ZipFile(apk) as z:
    names = set(z.namelist())
    for req in (f"lib/{abi}/libcoreclr.so", f"lib/{abi}/libclrjit.so", f"lib/{abi}/libassembly-store.so"):
        assert req in names, f"Missing CoreCLR runtime artifact: {req}"
    got = hashlib.sha256(z.read(f"lib/{abi}/libmm_exhelper.so")).hexdigest()
assert got == exp, f"libmm_exhelper.so mismatch for {abi}: got {got}, expected {exp}"
print(f"Verified .NET 11 CoreCLR (libcoreclr.so + libclrjit.so + libassembly-store.so) & lib/{abi}/libmm_exhelper.so SHA256 = {got[:16]}...")
PY

ls -lh "$OUT_APK"
echo "=== SINGLE APK READY: $OUT_APK ==="
