#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NDK="${ANDROID_NDK_HOME:-$HOME/Android/Sdk/ndk/27.2.12479018}"
CC="$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin/x86_64-linux-android28-clang"
SRC_CACHE="$ROOT/build/native-src"
OUT_DIR="$ROOT/launcher/Launcher/libs/x86_64"

if [ ! -x "$CC" ]; then
    echo "ERROR: Android NDK x86_64 clang not found at $CC"
    exit 1
fi

mkdir -p "$SRC_CACHE" "$OUT_DIR"

echo "=== [1/3] Building liblwjgl_lz4.so (x86_64) ==="
mkdir -p "$SRC_CACHE/lz4"
if [ ! -f "$SRC_CACHE/lz4/lz4.c" ]; then
    curl -fsSL "https://raw.githubusercontent.com/lz4/lz4/v1.10.0/lib/lz4.c" -o "$SRC_CACHE/lz4/lz4.c"
    curl -fsSL "https://raw.githubusercontent.com/lz4/lz4/v1.10.0/lib/lz4.h" -o "$SRC_CACHE/lz4/lz4.h"
fi
"$CC" -O3 -fPIC -shared -Wl,-soname,liblwjgl_lz4.so -Wl,-z,max-page-size=16384 \
    -I"$SRC_CACHE/lz4" \
    "$SRC_CACHE/lz4/lz4.c" \
    "$ROOT/tools/native-x64/lwjgl_lz4_shim.c" \
    -o "$OUT_DIR/liblwjgl_lz4.so"

echo "=== [2/3] Building libstb_png_writer.so (x86_64) ==="
mkdir -p "$SRC_CACHE/stb"
if [ ! -f "$SRC_CACHE/stb/stb_image_write.h" ]; then
    curl -fsSL "https://raw.githubusercontent.com/nothings/stb/master/stb_image_write.h" -o "$SRC_CACHE/stb/stb_image_write.h"
fi
"$CC" -O3 -fPIC -shared -Wl,-soname,libstb_png_writer.so -Wl,-z,max-page-size=16384 \
    -I"$SRC_CACHE/stb" \
    "$ROOT/tools/native-x64/stb_png_writer_shim.c" \
    -o "$OUT_DIR/libstb_png_writer.so"

echo "=== [3/3] Building libopenal32.so (x86_64 OpenAL Soft) ==="
if [ ! -d "$SRC_CACHE/openal-soft" ]; then
    git clone --depth 1 -b 1.23.1 https://github.com/kcat/openal-soft.git "$SRC_CACHE/openal-soft"
fi
OAL_BUILD="$SRC_CACHE/openal-soft-build-x86_64"
rm -rf "$OAL_BUILD"
cmake -S "$SRC_CACHE/openal-soft" -B "$OAL_BUILD" -G Ninja \
    -DCMAKE_POLICY_VERSION_MINIMUM=3.5 \
    -DCMAKE_TOOLCHAIN_FILE="$NDK/build/cmake/android.toolchain.cmake" \
    -DANDROID_ABI=x86_64 \
    -DANDROID_PLATFORM=android-28 \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_SHARED_LINKER_FLAGS="-Wl,-z,max-page-size=16384" \
    -DLIBTYPE=SHARED \
    -DALSOFT_UTILS=OFF \
    -DALSOFT_EXAMPLES=OFF \
    -DALSOFT_TESTS=OFF \
    -DALSOFT_BACKEND_OPENSL=ON \
    -DALSOFT_BACKEND_OBOE=OFF \
    -DALSOFT_BACKEND_WAVE=OFF
cmake --build "$OAL_BUILD" --parallel
cp "$OAL_BUILD/libopenal.so" "$OUT_DIR/libopenal32.so"

ls -lh "$OUT_DIR/"
file "$OUT_DIR/"*.so
echo "=== All 3 x86_64 helper libraries built cleanly! ==="
