#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#include "stb_image_write.h"

#define EXPORT __attribute__((visibility("default")))

typedef void* (*alloc_fn)(size_t);
typedef void* (*realloc_fn)(void*, size_t);
typedef void (*free_fn)(void*);

static alloc_fn g_malloc = malloc;
static realloc_fn g_realloc = realloc;
static free_fn g_free = free;

typedef struct {
    unsigned char* data;
    int32_t length;
} StbPngHandle;

EXPORT void StbPngWriter__set_malloc(alloc_fn fn) { if (fn) g_malloc = fn; }
EXPORT void StbPngWriter__set_realloc(realloc_fn fn) { if (fn) g_realloc = fn; }
EXPORT void StbPngWriter__set_free(free_fn fn) { if (fn) g_free = fn; }

EXPORT void* StbPngWriter__png__create(int32_t w, int32_t h, int32_t comp, const void* data, int32_t stride_in_bytes) {
    int out_len = 0;
    unsigned char* png = stbi_write_png_to_mem((const unsigned char*)data, stride_in_bytes, w, h, comp, &out_len);
    if (!png || out_len <= 0) {
        if (png) STBIW_FREE(png);
        return NULL;
    }
    StbPngHandle* handle = (StbPngHandle*)g_malloc(sizeof(StbPngHandle));
    if (!handle) {
        STBIW_FREE(png);
        return NULL;
    }
    handle->data = png;
    handle->length = (int32_t)out_len;
    return handle;
}

EXPORT void StbPngWriter__png__destroy(void* ptr) {
    if (!ptr) return;
    StbPngHandle* handle = (StbPngHandle*)ptr;
    if (handle->data) STBIW_FREE(handle->data);
    g_free(handle);
}

EXPORT int32_t StbPngWriter__png__get_length(void* ptr) {
    if (!ptr) return 0;
    return ((StbPngHandle*)ptr)->length;
}

EXPORT const void* StbPngWriter__png__get_data(void* ptr) {
    if (!ptr) return NULL;
    return ((StbPngHandle*)ptr)->data;
}
