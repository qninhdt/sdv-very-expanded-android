#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export IncludeSourceRevisionInInformationalVersion=false
export PATH="$DOTNET_ROOT:$PATH"

SDK_DIR="$ROOT/build/game-sdk"
OUT_DIR="$ROOT/build/mods-built"

if [ ! -f "$SDK_DIR/StardewValley.dll" ] || [ ! -f "$SDK_DIR/StardewModdingAPI.dll" ]; then
    echo "ERROR: build/game-sdk missing. Run tools/build-smapi.sh first."
    exit 1
fi

rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR"

echo "=== Building SpaceCore (Android 1.28.4-nrt.3) from mods-src/ ==="
SC_SOL="$ROOT/mods-src/StardewValleyMods-Android/"
SC_PROJ="$SC_SOL/framework/SpaceCore/SpaceCore.csproj"

dotnet build "$SC_PROJ" \
    -c Release \
    -p:SolutionDir="$SC_SOL" \
    -p:GamePath="$SDK_DIR" \
    -p:EnableModDeploy=false \
    -p:EnableModZip=false \
    -p:MinimumGameVersion_Behavior=Ignore \
    -p:MinimumApiVersion_Behavior=Ignore \
    -p:MinimumGameVersion=1.6.15 \
    -p:MinimumApiVersion=4.1.10 \
    -p:RunPostBuildEvent=Never \
    -p:PostBuildEvent=""

SC_SRC="$SC_SOL/framework/SpaceCore"
SC_BIN="$SC_SRC/bin/Release"
mkdir -p "$OUT_DIR/SpaceCore"
# Copy runtime mod files
cp "$SC_BIN/SpaceCore.dll" "$OUT_DIR/SpaceCore/"
cp "$SC_BIN/SpaceCore.Content.Engine.dll" "$OUT_DIR/SpaceCore/"
cp "$SC_BIN/SpaceCore.Content.Parser.dll" "$OUT_DIR/SpaceCore/"
cp "$SC_SRC/manifest.json" "$OUT_DIR/SpaceCore/"
[ -d "$SC_SRC/assets" ] && cp -r "$SC_SRC/assets" "$OUT_DIR/SpaceCore/"
[ -d "$SC_SRC/i18n" ] && cp -r "$SC_SRC/i18n" "$OUT_DIR/SpaceCore/"
[ -d "$SC_SRC/docs" ] && cp -r "$SC_SRC/docs" "$OUT_DIR/SpaceCore/"

# Copy any SpaceCore non-game third-party DLL dependencies (e.g. System.Reflection.Metadata if needed? .NET 9 BCL has it, check!)
ls -la "$OUT_DIR/SpaceCore/"

echo "=== Building SocialPageOrderRedux (Android mobile redesign) from mods-src/ ==="
SPOR_SRC="$ROOT/mods-src/SocialPageOrderRedux"
dotnet build "$SPOR_SRC/SocialPageOrderRedux.csproj" -c Release
mkdir -p "$OUT_DIR/SocialPageOrderRedux"
cp "$SPOR_SRC/bin/Release/net11.0/SocialPageOrderRedux.dll" "$OUT_DIR/SocialPageOrderRedux/"
cp "$SPOR_SRC/manifest.json" "$OUT_DIR/SocialPageOrderRedux/"
[ -d "$SPOR_SRC/assets" ] && cp -r "$SPOR_SRC/assets" "$OUT_DIR/SocialPageOrderRedux/"
[ -d "$SPOR_SRC/i18n" ] && cp -r "$SPOR_SRC/i18n" "$OUT_DIR/SocialPageOrderRedux/"
ls -la "$OUT_DIR/SocialPageOrderRedux/"

echo "=== Building CalendarAnniversary (Android mobile redesign) from mods-src/ ==="
CA_SRC="$ROOT/mods-src/CalendarAnniversary"
dotnet build "$CA_SRC/CalendarAnniversary.csproj" -c Release
mkdir -p "$OUT_DIR/CalendarAnniversary"
cp "$CA_SRC/bin/Release/net11.0/CalendarAnniversary.dll" "$OUT_DIR/CalendarAnniversary/"
cp "$CA_SRC/manifest.json" "$OUT_DIR/CalendarAnniversary/"
[ -d "$CA_SRC/assets" ] && cp -r "$CA_SRC/assets" "$OUT_DIR/CalendarAnniversary/"
[ -d "$CA_SRC/i18n" ] && cp -r "$CA_SRC/i18n" "$OUT_DIR/CalendarAnniversary/"
ls -la "$OUT_DIR/CalendarAnniversary/"

echo "=== Building AndroidUIFixes (Mobile UI polish pack) from mods-src/ ==="
AUIF_SRC="$ROOT/mods-src/AndroidUIFixes"
dotnet build "$AUIF_SRC/AndroidUIFixes.csproj" -c Release
mkdir -p "$OUT_DIR/AndroidUIFixes"
cp "$AUIF_SRC/bin/Release/net11.0/AndroidUIFixes.dll" "$OUT_DIR/AndroidUIFixes/"
cp "$AUIF_SRC/manifest.json" "$OUT_DIR/AndroidUIFixes/"
ls -la "$OUT_DIR/AndroidUIFixes/"

echo "=== Building ContentPatcher (2.9.1 parallelized) from mods-src/ ==="
CP_SRC="$ROOT/mods-src/ContentPatcher/ContentPatcher"
dotnet build "$CP_SRC/ContentPatcher.csproj" \
    -c Release \
    -p:GamePath="$SDK_DIR" \
    -p:EnableModDeploy=false \
    -p:EnableModZip=false \
    -p:MinimumGameVersion_Behavior=Ignore \
    -p:MinimumApiVersion_Behavior=Ignore \
    -p:MinimumGameVersion=1.6.15 \
    -p:MinimumApiVersion=4.1.10
mkdir -p "$OUT_DIR/ContentPatcher"
cp "$CP_SRC/bin/Release/ContentPatcher.dll" "$OUT_DIR/ContentPatcher/"
cp "$CP_SRC/manifest.json" "$OUT_DIR/ContentPatcher/"
[ -d "$CP_SRC/i18n" ] && cp -r "$CP_SRC/i18n" "$OUT_DIR/ContentPatcher/"
ls -la "$OUT_DIR/ContentPatcher/"

echo "=== Building QuickSave (Android built-in backup engine) from mods-src/ ==="
QS_SRC="$ROOT/mods-src/QuickSave/QuickSave"
dotnet build "$QS_SRC/QuickSave.csproj" \
    -c Release \
    -p:GamePath="$SDK_DIR" \
    -p:EnableModDeploy=false \
    -p:EnableModZip=false \
    -p:MinimumGameVersion_Behavior=Ignore \
    -p:MinimumApiVersion_Behavior=Ignore \
    -p:MinimumGameVersion=1.6.15 \
    -p:MinimumApiVersion=4.1.10
mkdir -p "$OUT_DIR/QuickSave"
cp "$QS_SRC/bin/Release/net11.0/QuickSave.dll" "$OUT_DIR/QuickSave/"
cp "$QS_SRC/manifest.json" "$OUT_DIR/QuickSave/"
[ -d "$QS_SRC/i18n" ] && cp -r "$QS_SRC/i18n" "$OUT_DIR/QuickSave/"
ls -la "$OUT_DIR/QuickSave/"

echo "=== Building PartOfTheCommunity (localized Android build) from mods-src/ ==="
POTC_SRC="$ROOT/mods-src/PartOfTheCommunity"
dotnet build "$POTC_SRC/PartOfTheCommunity.csproj" -c Release
mkdir -p "$OUT_DIR/PartOfTheCommunity"
cp "$POTC_SRC/bin/Release/net11.0/PartOfTheCommunity.dll" "$OUT_DIR/PartOfTheCommunity/"
cp "$POTC_SRC/manifest.json" "$OUT_DIR/PartOfTheCommunity/"
cp "$POTC_SRC/LICENSE" "$OUT_DIR/PartOfTheCommunity/"
cp -r "$POTC_SRC/Data" "$OUT_DIR/PartOfTheCommunity/"
ls -la "$OUT_DIR/PartOfTheCommunity/"

echo "=== Building HDPortraitScale (128x128 HD portrait auto-scaler) from mods-src/ ==="
HDPS_SRC="$ROOT/mods-src/HDPortraitScale"
dotnet build "$HDPS_SRC/HDPortraitScale.csproj" -c Release
mkdir -p "$OUT_DIR/HDPortraitScale"
cp "$HDPS_SRC/bin/Release/net11.0/HDPortraitScale.dll" "$OUT_DIR/HDPortraitScale/"
cp "$HDPS_SRC/manifest.json" "$OUT_DIR/HDPortraitScale/"
ls -la "$OUT_DIR/HDPortraitScale/"

echo "=== mods-src build complete ==="
