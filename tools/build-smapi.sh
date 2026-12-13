#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
ANDROID_SDK="${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}"
JAVA_SDK="${JAVA_HOME:-$HOME/Android/jdk}"

echo "=== [1/3] Building SMAPI Android 4.5.2.1 (AnyCPU Android Release) ==="
# Rebuilding unchanged sources must not force a runtime download.
BUILD_ID=$(python3 "$ROOT/tools/release_inputs.py" smapi)
dotnet build "$ROOT/smapi/src/SMAPI/SMAPI.csproj" \
    -c "Android Release" \
    -p:SmapiBuildCode="$BUILD_ID" -p:IncludeSourceRevisionInInformationalVersion=false -p:Platform=AnyCPU \
    -p:CopyToGameFolder=false \
    -p:AndroidSdkDirectory="$ANDROID_SDK" \
    -p:JavaSdkDirectory="$JAVA_SDK"

SMAPI_BIN="$ROOT/smapi/src/SMAPI/bin/Android Release"
if [ ! -f "$SMAPI_BIN/StardewModdingAPI.dll" ]; then
    echo "ERROR: StardewModdingAPI.dll not found at $SMAPI_BIN"
    exit 1
fi

echo "=== [2/3] Assembling build/game-sdk (for compiling mods-src/) ==="
SDK_DIR="$ROOT/build/game-sdk"
rm -rf "$SDK_DIR"
mkdir -p "$SDK_DIR/smapi-internal"
cp "$ROOT/game-refs/"*.dll "$SDK_DIR/"
# Pathoschild.Stardew.ModBuildConfig expects "Stardew Valley.dll" filename
cp "$ROOT/game-refs/StardewValley.dll" "$SDK_DIR/Stardew Valley.dll"
cp "$SMAPI_BIN/0Harmony.dll" "$SDK_DIR/smapi-internal/"
cp "$SMAPI_BIN/MonoMod."*.dll "$SDK_DIR/smapi-internal/"
cp "$SMAPI_BIN/StardewModdingAPI.dll" "$SDK_DIR/"
cp "$SMAPI_BIN/StardewModdingAPI.xml" "$SDK_DIR/" 2>/dev/null || true
cp "$SMAPI_BIN/SMAPI.Toolkit.dll" "$SDK_DIR/smapi-internal/"
cp "$SMAPI_BIN/SMAPI.Toolkit.CoreInterfaces.dll" "$SDK_DIR/smapi-internal/"
cp "$SMAPI_BIN/Newtonsoft.Json.dll" "$SDK_DIR/smapi-internal/" 2>/dev/null || true
cp "$SMAPI_BIN/TMXTile.dll" "$SDK_DIR/smapi-internal/" 2>/dev/null || true
# Also copy SMAPI Toolkit DLLs to root of SDK_DIR for ModBuildConfig discovery
cp "$SMAPI_BIN/SMAPI.Toolkit.dll" "$SDK_DIR/"
cp "$SMAPI_BIN/SMAPI.Toolkit.CoreInterfaces.dll" "$SDK_DIR/"
cp "$SMAPI_BIN/DeepCloner.dll" "$SDK_DIR/"
cp "$SMAPI_BIN/0Harmony.dll" "$SDK_DIR/"

echo "=== [3/3] Packaging build/bundle/smapi.zip ==="
METADATA_CACHE="$ROOT/build/SMAPI.metadata.json"
if [ ! -f "$METADATA_CACHE" ]; then
    echo "Downloading SMAPI.metadata.json..."
    curl -fsSL "https://raw.githubusercontent.com/Pathoschild/SMAPI/develop/src/SMAPI.Web/wwwroot/SMAPI.metadata.json" -o "$METADATA_CACHE" \
        || cp "$ROOT/smapi/src/SMAPI/SMAPI.metadata.json" "$METADATA_CACHE"
fi

STAGE="$ROOT/build/smapi-stage/SMAPI-Android-4.5.2.1"
rm -rf "$ROOT/build/smapi-stage"
mkdir -p "$STAGE/smapi-internal"

while IFS= read -r dll; do
    dll="${dll//$'\r'/}"
    [ -z "$dll" ] && continue
    # VdfConverter.dll is Windows-only in SMAPI.Toolkit.csproj
    if [ "$dll" = "VdfConverter.dll" ]; then
        continue
    fi
    cp "$SMAPI_BIN/$dll" "$STAGE/$dll"
done < "$ROOT/smapi/build/android-dependencies.txt"

cp -r "$SMAPI_BIN/i18n" "$STAGE/smapi-internal/i18n"
cp "$SMAPI_BIN/SMAPI.config.json" "$STAGE/smapi-internal/config.json"
cp "$SMAPI_BIN/SMAPI.blacklist.json" "$STAGE/smapi-internal/blacklist.json"
cp "$METADATA_CACHE" "$STAGE/smapi-internal/metadata.json"

mkdir -p "$ROOT/build/bundle"
python3 - "$ROOT/build/smapi-stage" "$ROOT/build/bundle/smapi.zip" <<'PY'
import os, sys, zipfile
src_dir, out_zip = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for root, dirs, files in os.walk(src_dir):
        dirs.sort()
        for f in sorted(files):
            full = os.path.join(root, f)
            rel = os.path.relpath(full, src_dir)
            zi = zipfile.ZipInfo(rel)
            zi.external_attr = (0o100644 << 16)
            with open(full, "rb") as fp:
                z.writestr(zi, fp.read(), compress_type=zipfile.ZIP_DEFLATED)
print(f"Packed {out_zip} ({os.path.getsize(out_zip)/1024/1024:.2f} MB)")
PY
