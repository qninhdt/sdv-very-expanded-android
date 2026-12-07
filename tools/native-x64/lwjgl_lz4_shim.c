#include <stdint.h>
#include "lz4.h"

#define EXPORT __attribute__((visibility("default")))

EXPORT int32_t Java_org_lwjgl_util_lz4_LZ4_LZ4_1compressBound(void* env, void* clazz, int32_t inputSize) {
    (void)env; (void)clazz;
    return LZ4_compressBound(inputSize);
}

EXPORT int32_t Java_org_lwjgl_util_lz4_LZ4_nLZ4_1compress_1default(
    void* env, void* clazz, const char* src, char* dst, int32_t srcSize, int32_t dstCapacity) {
    (void)env; (void)clazz;
    return LZ4_compress_default(src, dst, srcSize, dstCapacity);
}

EXPORT int32_t Java_org_lwjgl_util_lz4_LZ4_nLZ4_1decompress_1safe(
    void* env, void* clazz, const char* src, char* dst, int32_t compressedSize, int32_t dstCapacity) {
    (void)env; (void)clazz;
    return LZ4_decompress_safe(src, dst, compressedSize, dstCapacity);
}
