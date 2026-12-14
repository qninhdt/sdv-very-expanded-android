#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
ANDROID_SDK="${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}"
JAVA_SDK="${JAVA_HOME:-$HOME/Android/jdk}"
CONFIG="${1:-Release}"
SVVE_VERSION="${SVVE_VERSION:-1.0.0}"
SVVE_CONTENT_VERSION="${SVVE_CONTENT_VERSION:-1}"
SVVE_MIN_APP_CODE="${SVVE_MIN_APP_CODE:-1}"
SVVE_PUBLIC_KEY="${SVVE_UPDATE_PUBLIC_KEY:-$ROOT/signing/update-public.pem}"
ARCH="${2:-arm64}"

case "$ARCH" in
    arm64)
        RID="android-arm64"
        ABI="arm64-v8a"
        LATEST_LINK="SDV-VeryExpanded-latest.apk"
        ;;
    x64|x86_64)
        ARCH="x64"
        RID="android-x64"
        ABI="x86_64"
        LATEST_LINK="SDV-VeryExpanded-latest-x64.apk"
        ;;
    *)
        echo "ERROR: Unsupported arch '$ARCH'. Use 'arm64' (default) or 'x64' (KVM emulator)." >&2
        exit 1
        ;;
esac

BUNDLE_SRC="$ROOT/build/bundle"
ASSETS_ROOT="$ROOT/launcher/Launcher/Assets"
ASSETS_BUNDLE="$ASSETS_ROOT/bundle"
ASSETS_I18N="$ASSETS_ROOT/i18n"
GAME_APK_DIR="${SVVE_GAME_APK_DIR:-$ROOT/game-refs/official-apk}"

if [ ! -f "$BUNDLE_SRC/smapi.zip" ] || [ ! -f "$BUNDLE_SRC/modpack.zip" ] || [ ! -f "$BUNDLE_SRC/i18n.zip" ] || [ ! -f "$BUNDLE_SRC/bundle-manifest.json" ]; then
    echo "ERROR: build/bundle/ incomplete. Run 'make bundle' first."
    exit 1
fi

if [ ! -f "$ROOT/launcher/SharedLibs/native/$ABI/libmm_exhelper.so" ]; then
    echo "ERROR: Missing libmm_exhelper.so for $ABI."
    exit 1
fi

echo "=== [1/3] Staging Assets/bundle/ and Assets/i18n/ into Launcher ==="
rm -rf "$ASSETS_BUNDLE" "$ASSETS_I18N" "$ASSETS_ROOT/Content"
mkdir -p "$ASSETS_BUNDLE" "$ASSETS_I18N"
ln "$BUNDLE_SRC/smapi.zip" "$ASSETS_BUNDLE/smapi.zip" 2>/dev/null || cp "$BUNDLE_SRC/smapi.zip" "$ASSETS_BUNDLE/smapi.zip"
ln "$BUNDLE_SRC/bundle-manifest.json" "$ASSETS_BUNDLE/bundle-manifest.json" 2>/dev/null || cp "$BUNDLE_SRC/bundle-manifest.json" "$ASSETS_BUNDLE/bundle-manifest.json"
for loc_file in "$ROOT"/i18n/*/_launcher.json; do
    [ -f "$loc_file" ] || continue
    loc="$(basename "$(dirname "$loc_file")")"
    mkdir -p "$ASSETS_I18N/$loc"
    cp "$loc_file" "$ASSETS_I18N/$loc/_launcher.json"
done

python3 "$ROOT/tools/stage-game-assets.py" "$GAME_APK_DIR" "$ASSETS_ROOT"
python3 "$ROOT/tools/stage-mod-assets.py" "$BUNDLE_SRC" "$ASSETS_BUNDLE" "$SVVE_CONTENT_VERSION" "$SVVE_MIN_APP_CODE"

# Generate portable cold-boot seeds (boot-seed.zip for SMAPI Cecil rewrite cache + cpbin-seed.bin for ContentPatcher v3)
if [ -d "$ROOT/build/staging/Mods" ] && [ -f "$ROOT/build/staging/Mods/ContentPatcher/ContentPatcher.dll" ]; then
    echo "=== [1b/3] Generating boot-seed.zip & cpbin-seed.bin ==="
    dotnet build "$ROOT/tools/loading-bench/bench.csproj" -c Release -v minimal >/dev/null
    BENCH_DLL="$ROOT/tools/loading-bench/bin/Release/net11.0/bench.dll"
    SEED_TMP="$(mktemp -d)"
    trap 'rm -rf "$SEED_TMP"' EXIT
    BENCH_GAME_LIB="$ROOT/build/game-sdk"
    [ -d "$ROOT/build/lat/lib" ] && BENCH_GAME_LIB="$ROOT/build/lat/lib"
    LOADING_BENCH_GAME_LIB="$BENCH_GAME_LIB" dotnet "$BENCH_DLL" boot \
        "$ROOT/build/staging/Mods" "$SEED_TMP/rewrite-cache" \
        createSeed="$ASSETS_BUNDLE/boot-seed.zip"
    LOADING_BENCH_GAME_LIB="$BENCH_GAME_LIB" dotnet "$BENCH_DLL" cp \
        "$ROOT/build/staging/Mods/ContentPatcher/ContentPatcher.dll" \
        "$ASSETS_BUNDLE" 0 \
        cpbinDir="$SEED_TMP/cpbin-cache" \
        exportSeed="$ASSETS_BUNDLE/cpbin-seed.bin"
    rm -rf "$SEED_TMP"
fi

python3 "$ROOT/tools/release_inputs.py" "$ASSETS_BUNDLE"
if [ -f "$SVVE_PUBLIC_KEY" ]; then
    cp "$SVVE_PUBLIC_KEY" "$ASSETS_BUNDLE/update-public.pem"
fi
if [ -n "${SVVE_QA_RELEASE_URL:-}" ]; then
    cp "${SVVE_QA_RELEASE_URL}" "$ASSETS_BUNDLE/qa-release-url.txt"
fi

echo "=== [2/3] Building SVVE APK ($CONFIG, $ABI, com.qninhdt.svve) ==="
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
    echo "Using the development Android signing key"
fi

dotnet build "$ROOT/launcher/Launcher/Launcher.csproj" \
    -c "$CONFIG" \
    -p:LauncherRid="$RID" \
    -p:ApplicationDisplayVersion="$SVVE_VERSION" \
    ${SVVE_VERSION_CODE:+-p:ApplicationVersion="$SVVE_VERSION_CODE"} \
    -p:AndroidSdkDirectory="$ANDROID_SDK" \
    -p:JavaSdkDirectory="$JAVA_SDK" \
    "${SIGN_ARGS[@]}"

SIGNED_APK="$ROOT/launcher/Launcher/bin/$CONFIG/net11.0-android/com.qninhdt.svve-Signed.apk"
if [ ! -f "$SIGNED_APK" ]; then
    echo "ERROR: Expected signed APK not found at $SIGNED_APK"
    exit 1
fi

echo "=== [3/3] Publishing single APK to dist/ ==="
mkdir -p "$ROOT/dist"
BUNDLE_ID=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["bundleId"])' "$BUNDLE_SRC/bundle-manifest.json")
if [ -n "${SVVE_QA_RELEASE_URL:-}" ]; then
    OUT_APK="$ROOT/dist/SVVE-${SVVE_VERSION}-${BUNDLE_ID}-QA-${ARCH}.apk"
    LATEST_LINK="SVVE-QA-latest-${ARCH}.apk"
else
    OUT_APK="$ROOT/dist/SVVE-${SVVE_VERSION}-${BUNDLE_ID}-${CONFIG}-${ARCH}.apk"
fi
cp "$SIGNED_APK" "$OUT_APK"

# Verify CoreCLR runtime (libcoreclr.so, libclrjit.so) and libmm_exhelper.so inside APK
python3 - "$OUT_APK" "$ABI" "$ROOT/launcher/SharedLibs/native/$ABI/libmm_exhelper.so" <<'PY'
import hashlib, json, sys, zipfile
apk, abi, expected_so = sys.argv[1], sys.argv[2], sys.argv[3]
exp = hashlib.sha256(open(expected_so, "rb").read()).hexdigest()
with zipfile.ZipFile(apk) as z:
    names = set(z.namelist())
    assert names.isdisjoint(("assets/bundle/modpack.zip", "assets/bundle/i18n.zip"))
    layout = json.loads(z.read("assets/bundle/content-layout.json"))
    for entry in layout["files"].values():
        info = z.getinfo("assets/bundle/" + entry["name"])
        if entry["streamed"] and info.filename.endswith((".png", ".ogg", ".wav")):
            assert info.compress_type == zipfile.ZIP_STORED, f"Asset must be seekable: {info.filename}"
    for req in (
        "assets/bundle/game-assemblies.zip",
        "assets/bundle/content-index.json",
        "assets/bundle/content-layout.bin",
        "assets/bundle/i18n-en.bin",
        "assets/bundle/i18n-vi.bin",
        "assets/bundle/boot-seed.zip",
        "assets/bundle/cpbin-seed.bin",
        "assets/Content/Minigames/TitleButtons.xnb",
    ):
        assert req in names, f"Missing embedded game asset: {req}"
    for stored_req in (
        "assets/bundle/content-layout.bin",
        "assets/bundle/i18n-en.bin",
        "assets/bundle/i18n-vi.bin",
        "assets/bundle/cpbin-seed.bin",
    ):
        assert z.getinfo(stored_req).compress_type == zipfile.ZIP_STORED, f"Binary pack must be STORED: {stored_req}"
    for req in (f"lib/{abi}/libcoreclr.so", f"lib/{abi}/libclrjit.so", f"lib/{abi}/libassembly-store.so"):
        assert req in names, f"Missing CoreCLR runtime artifact: {req}"
    got = hashlib.sha256(z.read(f"lib/{abi}/libmm_exhelper.so")).hexdigest()
assert got == exp, f"libmm_exhelper.so mismatch for {abi}: got {got}, expected {exp}"
print(f"Verified .NET 11 CoreCLR (libcoreclr.so + libclrjit.so + libassembly-store.so) & lib/{abi}/libmm_exhelper.so SHA256 = {got[:16]}...")
PY

ln -sf "$(basename "$OUT_APK")" "$ROOT/dist/$LATEST_LINK"
ls -lh "$OUT_APK"
echo "=== SINGLE APK READY: $OUT_APK ==="
