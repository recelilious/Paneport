// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Temporary probe of the S6.0.1 binding experiment (version 3), never merged. It uses native Metal
// only, with no Wine and no DXMT. It copies the binding sequence of DXMT: one argument buffer
// bound once per pass at fixed indices, with each draw's tables written at a base offset, and for
// each table a useResource call followed by a buffer-offset call. Each variant swaps one offset
// call for a full bind, or leaves one table out, to tell whether the device mishandles the offset
// calls when both stages have tables, and which call breaks it.
//
// Version 3 adds a second library, compiled from the same source for Metal 3.1 as DXMT does, and
// risky variants that point one table entry at address 0 or at a low address, to see whether the
// device drops such a draw silently. Each variant waits at most 5 seconds for its command buffer.
// With no argument the probe runs every variant except the risky ones; with one argument it runs
// only the variant of that name.
//
// Version 4 uses DXMT's table layout. Under DXMT on this device, when the tables of a pass total
// more than 64 bytes, the tables in the first 64 bytes of the slice read as zeros on the GPU,
// while the tables from byte 64 on read correctly. The older variants put their tables at 128 and
// beyond, so they never exercised the first 64 bytes. The new variants are named
// <kind>-<storage>-<slice offset>, with storage shared, managed, nocopy-aligned or
// nocopy-offset64 and a slice offset of 0 or
// 4096 in an argument buffer of 8192 bytes (4 MB for the no-copy ones):
//   layout: vertex-buffer table at +0, vertex constants at +32, pixel constants at +64.
//   late:   the same three tables at +64, +96 and +128.
//   small:  two tables only, vertex buffers at +0 and vertex constants at +32, no pixel table.
//   two-draws: one pass, two draws. The first has two tables at +0 and +32 and draws a small
//           triangle in a corner from a second vertex buffer. The second is the three-table
//           draw at +64, +96 and +128. A missing first triangle shows as about 512 pixels in
//           the normal box, a drawn one as more pixels and a wider box.
// A managed buffer gets didModifyRange over the 256 bytes of its slice after the tables are
// written. The nocopy modes copy DXMT: a vm_allocate block, wrapped by newBufferWithBytesNoCopy
// at its base (aligned) or 64 bytes past it (offset64), with the tables written through the
// pointer that was passed in, not through contents. If Metal refuses the unaligned pointer, the
// offset64 variants are skipped.
//
// Experiment 10 adds the ring variants, which run with no argument or by name; see kRingNames.
//
// Build: xcrun clang -fobjc-arc -Wall -framework Foundation -framework Metal

#import <Foundation/Foundation.h>
#import <Metal/Metal.h>

#include <mach/mach.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

static NSString *const kSource =
    @"#include <metal_stdlib>\n"
     "using namespace metal;\n"
     "struct VertexBufferEntry { device const float2 *data; uint stride; uint length; };\n"
     "struct VertexBufferTable { VertexBufferEntry entries[2]; };\n"
     "struct ConstantTable { constant float4 *cb0; };\n"
     "struct Varyings { float4 position [[position]]; float4 color; };\n"
     "vertex Varyings vs_tables(uint vertex_id [[vertex_id]],\n"
     "                          constant ConstantTable &constants [[buffer(0)]],\n"
     "                          constant VertexBufferTable &vertex_buffers [[buffer(2)]]) {\n"
     "    Varyings out;\n"
     "    out.position = float4(vertex_buffers.entries[0].data[vertex_id], 0.0, 1.0);\n"
     "    out.color = constants.cb0[1];\n"
     "    return out;\n"
     "}\n"
     "vertex Varyings vs_vertex_buffers_only(uint vertex_id [[vertex_id]],\n"
     "                                       constant VertexBufferTable &vertex_buffers "
     "[[buffer(2)]]) {\n"
     "    Varyings out;\n"
     "    out.position = float4(vertex_buffers.entries[0].data[vertex_id], 0.0, 1.0);\n"
     "    out.color = float4(0.8, 0.4, 0.2, 1.0);\n"
     "    return out;\n"
     "}\n"
     "fragment float4 fs_mix(Varyings in [[stage_in]], constant ConstantTable &constants "
     "[[buffer(0)]]) {\n"
     "    return float4(in.color.r, in.color.g, constants.cb0[1].b, 1.0);\n"
     "}\n"
     "fragment float4 fs_varying(Varyings in [[stage_in]]) {\n"
     "    return float4(in.color.r, in.color.g, 0.6, 1.0);\n"
     "}\n";

typedef enum {
    kFullBindNone,      // every table step uses an offset call
    kFullBindFragment0, // pixel table step binds the whole buffer at fragment index 0
    kFullBindVertex0,   // vertex constants step binds the whole buffer at vertex index 0
    kFullBindVertex2    // vertex-buffer step binds the whole buffer at vertex index 2
} FullBind;

typedef enum {
    kLibraryDefault, // compiled with the default options
    kLibraryMetal31  // compiled for Metal 3.1
} LibraryKind;

typedef enum {
    kOverrideNone,         // the tables are correct
    kOverrideFragmentNull, // the pixel table entry at kBase+64 holds 0
    kOverrideFragmentLow,  // the pixel table entry at kBase+64 holds 0x10000
    kOverrideVertexNull    // the vertex constants entry at kBase+32 holds 0
} TableOverride;

typedef enum {
    kLayoutLegacy,   // tables at 128, 160 and 192 in a slice at 0
    kLayoutDxmt,     // tables at O+0, O+32 and O+64
    kLayoutLate,     // tables at O+64, O+96 and O+128
    kLayoutSmall,    // two tables at O+0 and O+32, no pixel table
    kLayoutTwoDraws, // draw one: O+0, O+32; draw two: O+64, O+96, O+128
} TableLayout;

typedef struct {
    const char *name;
    const char *vertex_function;
    const char *fragment_function;
    int has_vertex_constants;
    int has_pixel_table;
    FullBind full_bind;
    LibraryKind library;
    TableOverride table_override;
    TableLayout layout;
    NSUInteger slice; // the slice offset O, 0 or 4096
    int storage;      // 0 shared, 1 managed, 2 nocopy-aligned, 3 nocopy-offset64
} Variant;

#define LAYOUT_VARIANT(name, kind, slice, storage)                                                 \
    {name,          "vs_tables", "fs_mix", 1,      1, kFullBindNone, kLibraryDefault,              \
     kOverrideNone, kind,        slice,    storage}
#define SMALL_VARIANT(name, slice, storage)                                                        \
    {name,          "vs_tables",  "fs_varying", 1,      0, kFullBindNone, kLibraryDefault,         \
     kOverrideNone, kLayoutSmall, slice,        storage}

static const Variant kVariants[] = {
    {"dxmt-sequence", "vs_tables", "fs_mix", 1, 1, kFullBindNone, kLibraryDefault, kOverrideNone},
    {"full-bind-fragment-0", "vs_tables", "fs_mix", 1, 1, kFullBindFragment0, kLibraryDefault,
     kOverrideNone},
    {"full-bind-vertex-0", "vs_tables", "fs_mix", 1, 1, kFullBindVertex0, kLibraryDefault,
     kOverrideNone},
    {"full-bind-vertex-2", "vs_tables", "fs_mix", 1, 1, kFullBindVertex2, kLibraryDefault,
     kOverrideNone},
    {"no-pixel-table", "vs_tables", "fs_varying", 1, 0, kFullBindNone, kLibraryDefault,
     kOverrideNone},
    {"no-vertex-constants", "vs_vertex_buffers_only", "fs_mix", 0, 1, kFullBindNone,
     kLibraryDefault, kOverrideNone},
    {"dxmt-sequence-metal31", "vs_tables", "fs_mix", 1, 1, kFullBindNone, kLibraryMetal31,
     kOverrideNone},
    {"no-pixel-table-metal31", "vs_tables", "fs_varying", 1, 0, kFullBindNone, kLibraryMetal31,
     kOverrideNone},
    // DXMT's layout, with the tables in the first 64 bytes of a slice.
    LAYOUT_VARIANT("layout-shared-0", kLayoutDxmt, 0, 0),
    LAYOUT_VARIANT("late-shared-0", kLayoutLate, 0, 0),
    SMALL_VARIANT("small-shared-0", 0, 0),
    LAYOUT_VARIANT("two-draws-shared-0", kLayoutTwoDraws, 0, 0),
    LAYOUT_VARIANT("layout-shared-4096", kLayoutDxmt, 4096, 0),
    LAYOUT_VARIANT("late-shared-4096", kLayoutLate, 4096, 0),
    SMALL_VARIANT("small-shared-4096", 4096, 0),
    LAYOUT_VARIANT("two-draws-shared-4096", kLayoutTwoDraws, 4096, 0),
    LAYOUT_VARIANT("layout-managed-0", kLayoutDxmt, 0, 1),
    LAYOUT_VARIANT("late-managed-0", kLayoutLate, 0, 1),
    SMALL_VARIANT("small-managed-0", 0, 1),
    LAYOUT_VARIANT("two-draws-managed-0", kLayoutTwoDraws, 0, 1),
    LAYOUT_VARIANT("layout-managed-4096", kLayoutDxmt, 4096, 1),
    LAYOUT_VARIANT("late-managed-4096", kLayoutLate, 4096, 1),
    SMALL_VARIANT("small-managed-4096", 4096, 1),
    LAYOUT_VARIANT("two-draws-managed-4096", kLayoutTwoDraws, 4096, 1),
    LAYOUT_VARIANT("layout-nocopy-aligned-0", kLayoutDxmt, 0, 2),
    LAYOUT_VARIANT("late-nocopy-aligned-0", kLayoutLate, 0, 2),
    SMALL_VARIANT("small-nocopy-aligned-0", 0, 2),
    LAYOUT_VARIANT("two-draws-nocopy-aligned-0", kLayoutTwoDraws, 0, 2),
    LAYOUT_VARIANT("layout-nocopy-aligned-4096", kLayoutDxmt, 4096, 2),
    LAYOUT_VARIANT("late-nocopy-aligned-4096", kLayoutLate, 4096, 2),
    SMALL_VARIANT("small-nocopy-aligned-4096", 4096, 2),
    LAYOUT_VARIANT("two-draws-nocopy-aligned-4096", kLayoutTwoDraws, 4096, 2),
    LAYOUT_VARIANT("layout-nocopy-offset64-0", kLayoutDxmt, 0, 3),
    LAYOUT_VARIANT("late-nocopy-offset64-0", kLayoutLate, 0, 3),
    SMALL_VARIANT("small-nocopy-offset64-0", 0, 3),
    LAYOUT_VARIANT("two-draws-nocopy-offset64-0", kLayoutTwoDraws, 0, 3),
    LAYOUT_VARIANT("layout-nocopy-offset64-4096", kLayoutDxmt, 4096, 3),
    LAYOUT_VARIANT("late-nocopy-offset64-4096", kLayoutLate, 4096, 3),
    SMALL_VARIANT("small-nocopy-offset64-4096", 4096, 3),
    LAYOUT_VARIANT("two-draws-nocopy-offset64-4096", kLayoutTwoDraws, 4096, 3),
    // The risky variants come last and run only when asked for by name.
    {"fragment-null-address", "vs_tables", "fs_mix", 1, 1, kFullBindNone, kLibraryDefault,
     kOverrideFragmentNull},
    {"fragment-low-address", "vs_tables", "fs_mix", 1, 1, kFullBindNone, kLibraryDefault,
     kOverrideFragmentLow},
    {"vertex-null-address", "vs_tables", "fs_mix", 1, 1, kFullBindNone, kLibraryDefault,
     kOverrideVertexNull},
};

static const NSUInteger kSize = 64;
static const NSUInteger kRowBytes = 256;
static const NSUInteger kBase = 128;

typedef struct {
    __unsafe_unretained id<MTLBuffer> arguments;
    __unsafe_unretained id<MTLBuffer> vertexData;
    __unsafe_unretained id<MTLBuffer> cornerVertexData;
    __unsafe_unretained id<MTLBuffer> vertexConstants;
    __unsafe_unretained id<MTLBuffer> pixelConstants;
    __unsafe_unretained id<MTLBuffer> sentinelVertexData;
    __unsafe_unretained id<MTLBuffer> sentinelConstants;
} Resources;

// The byte offsets of the tables of one variant. A table that the variant does not use is not
// written and not bound.
typedef struct {
    NSUInteger vertexBuffers;
    NSUInteger vertexConstants;
    NSUInteger pixelConstants;
    int hasPixelConstants;
    int hasCornerDraw; // a first draw with two tables, for the two-draws layout
    NSUInteger cornerVertexBuffers;
    NSUInteger cornerVertexConstants;
} Layout;

static const NSUInteger kSliceBytes = 256;
static const NSUInteger kArgumentBytes = 8192;

static Layout LayoutOf(const Variant *variant) {
    Layout layout;
    memset(&layout, 0, sizeof(layout));
    NSUInteger o = variant->slice;
    layout.hasPixelConstants = 1;
    switch (variant->layout) {
    case kLayoutLegacy:
        layout.vertexBuffers = kBase;
        layout.vertexConstants = kBase + 32;
        layout.pixelConstants = kBase + 64;
        break;
    case kLayoutDxmt:
        layout.vertexBuffers = o;
        layout.vertexConstants = o + 32;
        layout.pixelConstants = o + 64;
        break;
    case kLayoutLate:
        layout.vertexBuffers = o + 64;
        layout.vertexConstants = o + 96;
        layout.pixelConstants = o + 128;
        break;
    case kLayoutSmall:
        layout.vertexBuffers = o;
        layout.vertexConstants = o + 32;
        layout.hasPixelConstants = 0;
        break;
    case kLayoutTwoDraws:
        layout.hasCornerDraw = 1;
        layout.cornerVertexBuffers = o;
        layout.cornerVertexConstants = o + 32;
        layout.vertexBuffers = o + 64;
        layout.vertexConstants = o + 96;
        layout.pixelConstants = o + 128;
        break;
    }
    return layout;
}

// One draw, bound as DXMT does: the pipeline, then for each table a useResource call followed by
// a buffer-offset call (or a full bind, for the variants that swap one).
static void EncodeOneDraw(id<MTLRenderCommandEncoder> encoder, id<MTLRenderPipelineState> pipeline,
                          const Variant *variant, const Resources *res, id<MTLBuffer> vertexData,
                          NSUInteger vertexBuffersOffset, int hasVertexConstants,
                          NSUInteger vertexConstantsOffset, int hasPixelTable,
                          NSUInteger pixelOffset) {
    id<MTLBuffer> arguments = res->arguments;

    [encoder setRenderPipelineState:pipeline];

    // Vertex-buffer table step.
    [encoder useResource:vertexData usage:MTLResourceUsageRead stages:MTLRenderStageVertex];
    if (variant->full_bind == kFullBindVertex2) {
        [encoder setVertexBuffer:arguments offset:vertexBuffersOffset atIndex:2];
    } else {
        [encoder setVertexBufferOffset:vertexBuffersOffset atIndex:2];
    }

    // Vertex constants step.
    if (hasVertexConstants != 0) {
        [encoder useResource:res->vertexConstants
                       usage:MTLResourceUsageRead
                      stages:MTLRenderStageVertex];
        if (variant->full_bind == kFullBindVertex0) {
            [encoder setVertexBuffer:arguments offset:vertexConstantsOffset atIndex:0];
        } else {
            [encoder setVertexBufferOffset:vertexConstantsOffset atIndex:0];
        }
    }

    // Pixel table step.
    if (hasPixelTable != 0) {
        [encoder useResource:res->pixelConstants
                       usage:MTLResourceUsageRead
                      stages:MTLRenderStageFragment];
        if (variant->full_bind == kFullBindFragment0) {
            [encoder setFragmentBuffer:arguments offset:pixelOffset atIndex:0];
        } else {
            [encoder setFragmentBufferOffset:pixelOffset atIndex:0];
        }
    }

    [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
}

// One pass. The pipeline cornerPipeline is used for the first draw of the two-draws layout.
static void EncodeDraw(id<MTLRenderCommandEncoder> encoder, id<MTLRenderPipelineState> pipeline,
                       id<MTLRenderPipelineState> cornerPipeline, const Variant *variant,
                       const Resources *res) {
    id<MTLBuffer> arguments = res->arguments;
    Layout layout = LayoutOf(variant);

    // Pass start: the one argument buffer, bound once, at offset 0.
    [encoder setVertexBuffer:arguments offset:0 atIndex:2];
    [encoder setVertexBuffer:arguments offset:0 atIndex:0];
    [encoder setVertexBuffer:arguments offset:0 atIndex:1];
    [encoder setFragmentBuffer:arguments offset:0 atIndex:0];
    [encoder setFragmentBuffer:arguments offset:0 atIndex:1];

    if (layout.hasCornerDraw != 0) {
        EncodeOneDraw(encoder, cornerPipeline, variant, res, res->cornerVertexData,
                      layout.cornerVertexBuffers, 1, layout.cornerVertexConstants, 0, 0);
    }
    EncodeOneDraw(encoder, pipeline, variant, res, res->vertexData, layout.vertexBuffers,
                  variant->has_vertex_constants, layout.vertexConstants, variant->has_pixel_table,
                  layout.pixelConstants);
    [encoder endEncoding];
}

// Counts the pixels that differ from the clear color (20 40 90) and finds their bounding box.
// The center pixel comes back as red, green and blue.
static void ScanPixels(const uint8_t *pixels, int *red, int *green, int *blue, int *drawn, int *x0,
                       int *y0, int *x1, int *y1) {
    const uint8_t *center = pixels + 32 * kRowBytes + 32 * 4;
    *blue = center[0];
    *green = center[1];
    *red = center[2];
    *drawn = 0;
    *x0 = (int)kSize;
    *y0 = (int)kSize;
    *x1 = -1;
    *y1 = -1;
    for (NSUInteger y = 0; y < kSize; y++) {
        for (NSUInteger x = 0; x < kSize; x++) {
            const uint8_t *p = pixels + y * kRowBytes + x * 4;
            if (p[2] == 20 && p[1] == 40 && p[0] == 90) {
                continue;
            }
            *drawn += 1;
            if ((int)x < *x0) {
                *x0 = (int)x;
            }
            if ((int)y < *y0) {
                *y0 = (int)y;
            }
            if ((int)x > *x1) {
                *x1 = (int)x;
            }
            if ((int)y > *y1) {
                *y1 = (int)y;
            }
        }
    }
}

// Writes a vertex-buffer table: one entry of {u64 address, u32 stride, u32 length}.
static void WriteVertexBufferTable(uint8_t *table, uint64_t address) {
    uint32_t stride = 8;
    uint32_t length = 32;
    memcpy(table, &address, sizeof(address));
    memcpy(table + 8, &stride, sizeof(stride));
    memcpy(table + 12, &length, sizeof(length));
}

// Writes the tables of one variant at the offsets of its layout: vertex buffers, vertex
// constants and, when it has one, pixel constants. The override of the variant then replaces one
// of the entries of the main draw. The tables are written through bytes, which is the pointer
// that DXMT would hold. For a managed buffer the whole slice is then flushed.
static void WriteTables(id<MTLBuffer> arguments, uint8_t *bytes, const Resources *res,
                        const Variant *variant) {
    Layout layout = LayoutOf(variant);
    memset(bytes, 0, kArgumentBytes);
    uint64_t vertexDataAddress = (uint64_t)[res->vertexData gpuAddress];
    uint64_t vertexConstantsAddress = (uint64_t)[res->vertexConstants gpuAddress];
    uint64_t pixelConstantsAddress = (uint64_t)[res->pixelConstants gpuAddress];
    if (variant->table_override == kOverrideVertexNull) {
        vertexConstantsAddress = 0;
    }
    if (variant->table_override == kOverrideFragmentNull) {
        pixelConstantsAddress = 0;
    }
    if (variant->table_override == kOverrideFragmentLow) {
        pixelConstantsAddress = 0x10000;
    }
    if (layout.hasCornerDraw != 0) {
        uint64_t cornerAddress = (uint64_t)[res->cornerVertexData gpuAddress];
        WriteVertexBufferTable(bytes + layout.cornerVertexBuffers, cornerAddress);
        memcpy(bytes + layout.cornerVertexConstants, &vertexConstantsAddress,
               sizeof(vertexConstantsAddress));
    }
    WriteVertexBufferTable(bytes + layout.vertexBuffers, vertexDataAddress);
    memcpy(bytes + layout.vertexConstants, &vertexConstantsAddress, sizeof(vertexConstantsAddress));
    if (layout.hasPixelConstants != 0) {
        memcpy(bytes + layout.pixelConstants, &pixelConstantsAddress,
               sizeof(pixelConstantsAddress));
    }
    if (variant->storage == 1) {
        [arguments didModifyRange:NSMakeRange(variant->slice, kSliceBytes)];
    }
}

static id<MTLRenderPipelineState> MakePipeline(id<MTLDevice> device, id<MTLLibrary> library,
                                               const char *vertexName, const char *fragmentName,
                                               NSError **error) {
    MTLRenderPipelineDescriptor *descriptor = [[MTLRenderPipelineDescriptor alloc] init];
    descriptor.vertexFunction =
        [library newFunctionWithName:[NSString stringWithUTF8String:vertexName]];
    descriptor.fragmentFunction =
        [library newFunctionWithName:[NSString stringWithUTF8String:fragmentName]];
    descriptor.colorAttachments[0].pixelFormat = MTLPixelFormatBGRA8Unorm;
    return [device newRenderPipelineStateWithDescriptor:descriptor error:error];
}

// The ring variants of the vertex-shift experiment (S6.0.1, experiment 10). The buffer is made as
// DXMT makes its ring buffer: a vm_allocate block of 0x400000 + 0x8000 bytes, the base rounded up
// to 16 KiB and 64 added, wrapped without a copy with length 0x400000. The slice S is 0x2000. The
// real tables sit at S+128 (vertex buffers), S+160 (vertex constants) and S+192 (pixel
// constants). Sentinel tables sit 64 bytes before them: a vertex-buffer entry at S+64 pointing to a
// sentinel triangle and a constants entry at S+96 pointing to sentinel constants.
//   Correct reads: center 204 102 153 and about 512 pixels drawn.
//   A vertex stage that reads 64 bytes early takes the sentinel triangle (about 614 pixels, a
//   wider box) and the sentinel constants (center red and green 77 230).
//   Each variant has three bases: -aligned (the 16 KiB-aligned base), -off64 (plus 64, as DXMT) and
//   -off128 (plus 128). If the vertex stage's shift follows the in-page offset (none, -64, -128),
//   the device mishandles an unaligned no-copy base; if all draw correctly, the base and the bind
//   order are cleared. Only the aligned ones run without an argument.
//   ring-exact binds the buffer at offset 0 before setRenderPipelineState; ring-pipeline-first
//   sets the pipeline first; ring-two-draws adds a corner draw first, with its tables at S+128 and
//   S+160 and the main draw's at S+192, S+224 and S+256, so an early read of the main draw takes
//   the corner draw's tables.
static const NSUInteger kRingSlice = 0x2000;
static const NSUInteger kRingBytes = 0x400000;
static const char *const kRingNames[] = {
    "ring-exact-aligned",          "ring-exact-off64",          "ring-exact-off128",
    "ring-pipeline-first-aligned", "ring-pipeline-first-off64", "ring-pipeline-first-off128",
    "ring-two-draws-aligned",      "ring-two-draws-off64",      "ring-two-draws-off128",
};

static void WriteRingTables(uint8_t *ring, const Resources *res, int twoDraws) {
    uint8_t *slice = ring + kRingSlice;
    memset(slice, 0, 0x200);
    uint64_t mainAddress = (uint64_t)[res->vertexData gpuAddress];
    uint64_t cornerAddress = (uint64_t)[res->cornerVertexData gpuAddress];
    uint64_t vertexConstants = (uint64_t)[res->vertexConstants gpuAddress];
    uint64_t pixelConstants = (uint64_t)[res->pixelConstants gpuAddress];
    uint64_t sentinelVertices = (uint64_t)[res->sentinelVertexData gpuAddress];
    uint64_t sentinelConstants = (uint64_t)[res->sentinelConstants gpuAddress];
    WriteVertexBufferTable(slice + 64, sentinelVertices);
    memcpy(slice + 96, &sentinelConstants, sizeof(sentinelConstants));
    if (twoDraws != 0) {
        WriteVertexBufferTable(slice + 128, cornerAddress);
        memcpy(slice + 160, &vertexConstants, sizeof(vertexConstants));
        WriteVertexBufferTable(slice + 192, mainAddress);
        memcpy(slice + 224, &vertexConstants, sizeof(vertexConstants));
        memcpy(slice + 256, &pixelConstants, sizeof(pixelConstants));
    } else {
        WriteVertexBufferTable(slice + 128, mainAddress);
        memcpy(slice + 160, &vertexConstants, sizeof(vertexConstants));
        memcpy(slice + 192, &pixelConstants, sizeof(pixelConstants));
    }
}

// One ring draw: useResource calls and per-draw offsets. A pipeline that is not nil is set first.
static void RingDraw(id<MTLRenderCommandEncoder> encoder, id<MTLRenderPipelineState> pipeline,
                     const Resources *res, id<MTLBuffer> vertexData, NSUInteger tables,
                     int hasPixel) {
    if (pipeline != nil) {
        [encoder setRenderPipelineState:pipeline];
    }
    [encoder useResource:vertexData usage:MTLResourceUsageRead stages:MTLRenderStageVertex];
    [encoder useResource:res->vertexConstants
                   usage:MTLResourceUsageRead
                  stages:MTLRenderStageVertex];
    [encoder useResource:res->sentinelVertexData
                   usage:MTLResourceUsageRead
                  stages:MTLRenderStageVertex];
    [encoder useResource:res->sentinelConstants
                   usage:MTLResourceUsageRead
                  stages:MTLRenderStageVertex];
    [encoder setVertexBufferOffset:kRingSlice + tables atIndex:2];
    [encoder setVertexBufferOffset:kRingSlice + tables + 32 atIndex:0];
    if (hasPixel != 0) {
        [encoder useResource:res->pixelConstants
                       usage:MTLResourceUsageRead
                      stages:MTLRenderStageFragment];
        [encoder setFragmentBufferOffset:kRingSlice + tables + 64 atIndex:0];
    }
    [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
}

static void EncodeRing(id<MTLRenderCommandEncoder> encoder, id<MTLRenderPipelineState> pipeline,
                       id<MTLRenderPipelineState> cornerPipeline, const Resources *res,
                       int pipelineFirst, int twoDraws) {
    id<MTLRenderPipelineState> first = twoDraws != 0 ? cornerPipeline : pipeline;
    if (pipelineFirst != 0) {
        [encoder setRenderPipelineState:first];
    }
    [encoder setVertexBuffer:res->arguments offset:0 atIndex:2];
    [encoder setVertexBuffer:res->arguments offset:0 atIndex:0];
    [encoder setVertexBuffer:res->arguments offset:0 atIndex:1];
    [encoder setFragmentBuffer:res->arguments offset:0 atIndex:0];
    [encoder setFragmentBuffer:res->arguments offset:0 atIndex:1];
    if (pipelineFirst == 0) {
        [encoder setRenderPipelineState:first];
    }
    if (twoDraws != 0) {
        RingDraw(encoder, nil, res, res->cornerVertexData, 128, 0);
        RingDraw(encoder, pipeline, res, res->vertexData, 192, 1);
    } else {
        RingDraw(encoder, nil, res, res->vertexData, 128, 1);
    }
    [encoder endEncoding];
}

static void RunRing(id<MTLDevice> device, id<MTLLibrary> library, id<MTLCommandQueue> queue,
                    id<MTLTexture> target, id<MTLBuffer> readback, Resources *res, uint8_t *ring,
                    const char *name) {
    int twoDraws = strstr(name, "ring-two-draws") != NULL ? 1 : 0;
    int pipelineFirst = strstr(name, "ring-pipeline-first") != NULL ? 1 : 0;
    WriteRingTables(ring, res, twoDraws);
    NSError *error = nil;
    id<MTLRenderPipelineState> pipeline =
        MakePipeline(device, library, "vs_tables", "fs_mix", &error);
    id<MTLRenderPipelineState> cornerPipeline =
        MakePipeline(device, library, "vs_tables", "fs_varying", &error);
    if (pipeline == nil || cornerPipeline == nil) {
        printf("probe: %s: no pipeline\n", name);
        return;
    }
    memset([readback contents], 0, kRowBytes * kSize);
    MTLCommandBufferDescriptor *bufferDescriptor = [[MTLCommandBufferDescriptor alloc] init];
    bufferDescriptor.errorOptions = MTLCommandBufferErrorOptionEncoderExecutionStatus;
    id<MTLCommandBuffer> buffer = [queue commandBufferWithDescriptor:bufferDescriptor];
    MTLRenderPassDescriptor *pass = [MTLRenderPassDescriptor renderPassDescriptor];
    pass.colorAttachments[0].texture = target;
    pass.colorAttachments[0].loadAction = MTLLoadActionClear;
    pass.colorAttachments[0].clearColor =
        MTLClearColorMake(20.0 / 255.0, 40.0 / 255.0, 90.0 / 255.0, 1.0);
    pass.colorAttachments[0].storeAction = MTLStoreActionStore;
    id<MTLRenderCommandEncoder> encoder = [buffer renderCommandEncoderWithDescriptor:pass];
    EncodeRing(encoder, pipeline, cornerPipeline, res, pipelineFirst, twoDraws);
    id<MTLBlitCommandEncoder> blit = [buffer blitCommandEncoder];
    [blit copyFromTexture:target
                     sourceSlice:0
                     sourceLevel:0
                    sourceOrigin:MTLOriginMake(0, 0, 0)
                      sourceSize:MTLSizeMake(kSize, kSize, 1)
                        toBuffer:readback
               destinationOffset:0
          destinationBytesPerRow:kRowBytes
        destinationBytesPerImage:kRowBytes * kSize];
    [blit endEncoding];
    dispatch_semaphore_t done = dispatch_semaphore_create(0);
    [buffer addCompletedHandler:^(id<MTLCommandBuffer> finished) {
      dispatch_semaphore_signal(done);
    }];
    [buffer commit];
    if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 5 * NSEC_PER_SEC)) != 0) {
        printf("probe: %s: no completion after 5 s\n", name);
        return;
    }
    int red = 0;
    int green = 0;
    int blue = 0;
    int drawn = 0;
    int x0 = 0;
    int y0 = 0;
    int x1 = 0;
    int y1 = 0;
    ScanPixels((const uint8_t *)[readback contents], &red, &green, &blue, &drawn, &x0, &y0, &x1,
               &y1);
    printf("probe: %s: center %d %d %d, %d pixels drawn, box (%d, %d)-(%d, %d), status %d\n", name,
           red, green, blue, drawn, x0, y0, x1, y1, (int)[buffer status]);
}

// Each ring variant gets a block of its own. The base is the 16 KiB-aligned address (aligned), or
// that plus 64 (off64) or 128 (off128). Only the aligned ones run with no argument, because an
// unaligned no-copy creation may abort the process; the others run by name, each in its own
// process.
static void RunRingVariants(id<MTLDevice> device, id<MTLLibrary> library, id<MTLCommandQueue> queue,
                            id<MTLTexture> target, id<MTLBuffer> readback, Resources *res,
                            const char *selected) {
    if (library == nil) {
        printf("probe: ring variants skipped, no metal 3.1 library\n");
        return;
    }
    for (size_t i = 0; i < sizeof(kRingNames) / sizeof(kRingNames[0]); i++) {
        const char *name = kRingNames[i];
        if (selected != NULL) {
            if (strcmp(selected, name) != 0) {
                continue;
            }
        } else if (strstr(name, "-aligned") == NULL) {
            continue;
        }
        NSUInteger shift = 0;
        if (strstr(name, "-off64") != NULL) {
            shift = 64;
        }
        if (strstr(name, "-off128") != NULL) {
            shift = 128;
        }
        vm_address_t block = 0;
        if (vm_allocate(mach_task_self(), &block, kRingBytes + 0x8000, VM_FLAGS_ANYWHERE) !=
            KERN_SUCCESS) {
            printf("probe: %s: vm_allocate failed, skipped\n", name);
            continue;
        }
        uint8_t *ring = (uint8_t *)((((uintptr_t)block + 0x3fff) & ~(uintptr_t)0x3fff) + shift);
        const MTLResourceOptions options = MTLResourceStorageModeShared |
                                           MTLResourceCPUCacheModeWriteCombined |
                                           MTLResourceHazardTrackingModeUntracked;
        id<MTLBuffer> ringBuffer = [device newBufferWithBytesNoCopy:ring
                                                             length:kRingBytes
                                                            options:options
                                                        deallocator:nil];
        if (ringBuffer == nil) {
            printf("probe: %s: creation result nil, skipped\n", name);
            continue;
        }
        printf("probe: %s: creation result created, contents minus pointer %ld, gpuAddress & "
               "0x3fff = %lu\n",
               name, (long)((char *)[ringBuffer contents] - (char *)ring),
               (unsigned long)([ringBuffer gpuAddress] & 0x3fffU));
        res->arguments = ringBuffer;
        RunRing(device, library, queue, target, readback, res, ring, name);
    }
}

int main(int argc, char **argv) {
    setvbuf(stdout, NULL, _IOLBF, 0);
    @autoreleasepool {
        id<MTLDevice> device = MTLCreateSystemDefaultDevice();
        if (device == nil) {
            printf("probe: no Metal device\n");
            return 1;
        }
        printf("probe: device %s, argument buffers tier %d, Apple7 %d, Mac2 %d, Metal3 %d, unified "
               "memory %d\n",
               [[device name] UTF8String], (int)[device argumentBuffersSupport] + 1,
               [device supportsFamily:MTLGPUFamilyApple7] ? 1 : 0,
               [device supportsFamily:MTLGPUFamilyMac2] ? 1 : 0,
               [device supportsFamily:MTLGPUFamilyMetal3] ? 1 : 0,
               [device hasUnifiedMemory] ? 1 : 0);
        printf(
            "probe: expected center 204 102 153; R G: 0 128 = vertex-buffer table read as "
            "constants, 77 77 = pixel table, 0 0 = zeros; a full triangle is about 512 pixels\n");
        printf("probe: variants layout, late, small and two-draws, each shared, managed, "
               "nocopy-aligned or nocopy-offset64, at slice "
               "offset 0 or 4096; layout is DXMT's, tables at +0 +32 +64; late is +64 +96 +128; "
               "small has two tables; two-draws adds a corner triangle first\n");
        printf(
            "probe: ring variants (ring-exact, ring-pipeline-first, ring-two-draws) use DXMT's "
            "ring buffer; correct is center 204 102 153 with about 512 pixels; a vertex read 64 "
            "bytes early shows the sentinel triangle (about 614 pixels) and the sentinel constants "
            "(center red and green 77 230); each has -aligned, -off64 and -off128 bases, where a "
            "shift that follows the in-page offset (none, -64, -128) means the device mishandles "
            "an unaligned no-copy base, and all correct clears the base and the bind order\n");
        printf(
            "probe: if layout and two-draws go wrong only in nocopy-offset64, the cause is DXMT's "
            "unaligned no-copy pointer\n");
        printf("probe: zeros or a missing triangle in layout and two-draws but not in late and "
               "small = the device loses the first 64 bytes of a slice; two-draws with the corner "
               "triangle drawn adds pixels and widens the box\n");

        size_t count = sizeof(kVariants) / sizeof(kVariants[0]);
        const char *selected = NULL;
        if (argc > 1) {
            selected = argv[1];
            int found = 0;
            for (size_t i = 0; i < count; i++) {
                if (strcmp(kVariants[i].name, selected) == 0) {
                    found = 1;
                }
            }
            for (size_t i = 0; i < sizeof(kRingNames) / sizeof(kRingNames[0]); i++) {
                if (strcmp(kRingNames[i], selected) == 0) {
                    found = 1;
                }
            }
            if (found == 0) {
                printf("probe: no variant named %s\n", selected);
                return 2;
            }
        }

        NSError *error = nil;
        id<MTLLibrary> library = [device newLibraryWithSource:kSource options:nil error:&error];
        if (library == nil) {
            printf("probe: library failed: %s\n", [[error description] UTF8String]);
            return 1;
        }

        MTLCompileOptions *options31 = [[MTLCompileOptions alloc] init];
        options31.languageVersion = MTLLanguageVersion3_1;
        NSError *error31 = nil;
        id<MTLLibrary> library31 = [device newLibraryWithSource:kSource
                                                        options:options31
                                                          error:&error31];
        if (library31 == nil) {
            printf("probe: metal 3.1 library failed: %s\n", [[error31 description] UTF8String]);
        }

        id<MTLCommandQueue> queue = [device newCommandQueue];

        const float vertexValues[8] = {-0.5f, -0.5f, 0.5f, -0.5f, 0.0f, 0.5f, 0.25f, 1.0f};
        const float vertexConstantValues[8] = {0.1f, 0.1f, 0.1f, 0.1f, 0.8f, 0.4f, 0.2f, 1.0f};
        const float pixelConstantValues[8] = {0.1f, 0.1f, 0.1f, 0.1f, 0.3f, 0.3f, 0.6f, 1.0f};
        id<MTLBuffer> vertexData = [device newBufferWithBytes:vertexValues
                                                       length:sizeof(vertexValues)
                                                      options:MTLResourceStorageModeShared];
        id<MTLBuffer> vertexConstants = [device newBufferWithBytes:vertexConstantValues
                                                            length:sizeof(vertexConstantValues)
                                                           options:MTLResourceStorageModeShared];
        id<MTLBuffer> pixelConstants = [device newBufferWithBytes:pixelConstantValues
                                                           length:sizeof(pixelConstantValues)
                                                          options:MTLResourceStorageModeShared];
        // A second vertex buffer: a small triangle in the top left corner, clear of the main one.
        const float cornerValues[8] = {-0.9f, 0.6f, -0.6f, 0.6f, -0.9f, 0.9f, 0.0f, 0.0f};
        id<MTLBuffer> cornerVertexData = [device newBufferWithBytes:cornerValues
                                                             length:sizeof(cornerValues)
                                                            options:MTLResourceStorageModeShared];
        // The sentinels of the ring variants: a wider triangle that has (0.2, 0.6) as a vertex, and
        // constants whose cb0[1] differs from the real ones.
        const float sentinelValues[8] = {-0.6f, -0.4f, 0.6f, -0.4f, 0.2f, 0.6f, 0.0f, 0.0f};
        const float sentinelConstantValues[8] = {0.1f, 0.1f, 0.1f, 0.1f, 0.3f, 0.9f, 0.2f, 0.5f};
        id<MTLBuffer> sentinelVertexData = [device newBufferWithBytes:sentinelValues
                                                               length:sizeof(sentinelValues)
                                                              options:MTLResourceStorageModeShared];
        id<MTLBuffer> sentinelConstants = [device newBufferWithBytes:sentinelConstantValues
                                                              length:sizeof(sentinelConstantValues)
                                                             options:MTLResourceStorageModeShared];
        id<MTLBuffer> argumentsShared = [device newBufferWithLength:kArgumentBytes
                                                            options:MTLResourceStorageModeShared];
        id<MTLBuffer> argumentsManaged = [device newBufferWithLength:kArgumentBytes
                                                             options:MTLResourceStorageModeManaged];
        if (argumentsManaged == nil) {
            printf("probe: the managed argument buffer could not be created, its variants are "
                   "skipped\n");
        }
        printf("probe: buffers, gpuAddress & 0x3fff: vertexData %lu, vertexConstants %lu, "
               "pixelConstants %lu, cornerVertexData %lu, sentinelVertexData %lu, "
               "sentinelConstants %lu, argumentsShared %lu\n",
               (unsigned long)([vertexData gpuAddress] & 0x3fffU),
               (unsigned long)([vertexConstants gpuAddress] & 0x3fffU),
               (unsigned long)([pixelConstants gpuAddress] & 0x3fffU),
               (unsigned long)([cornerVertexData gpuAddress] & 0x3fffU),
               (unsigned long)([sentinelVertexData gpuAddress] & 0x3fffU),
               (unsigned long)([sentinelConstants gpuAddress] & 0x3fffU),
               (unsigned long)([argumentsShared gpuAddress] & 0x3fffU));
        if (vertexData == nil || vertexConstants == nil || pixelConstants == nil ||
            cornerVertexData == nil || sentinelVertexData == nil || sentinelConstants == nil ||
            argumentsShared == nil || queue == nil) {
            printf("probe: could not create the buffers or the queue\n");
            return 1;
        }

        // DXMT's way: a page-aligned vm_allocate block, wrapped without a copy at its base or 64
        // bytes past it. The tables are later written through the pointer passed in.
        const NSUInteger noCopyBytes = 4u * 1024u * 1024u;
        vm_address_t block = 0;
        uint8_t *alignedPointer = NULL;
        uint8_t *offsetPointer = NULL;
        id<MTLBuffer> noCopyAligned = nil;
        id<MTLBuffer> noCopyOffset = nil;
        if (vm_allocate(mach_task_self(), &block, noCopyBytes + vm_page_size, VM_FLAGS_ANYWHERE) ==
            KERN_SUCCESS) {
            alignedPointer = (uint8_t *)block;
            offsetPointer = alignedPointer + 64;
            const MTLResourceOptions noCopyOptions = MTLResourceStorageModeShared |
                                                     MTLResourceCPUCacheModeWriteCombined |
                                                     MTLResourceHazardTrackingModeUntracked;
            noCopyAligned = [device newBufferWithBytesNoCopy:alignedPointer
                                                      length:noCopyBytes
                                                     options:noCopyOptions
                                                 deallocator:nil];
            if (selected != NULL && strstr(selected, "nocopy-offset64") != NULL) {
                noCopyOffset = [device newBufferWithBytesNoCopy:offsetPointer
                                                         length:noCopyBytes
                                                        options:noCopyOptions
                                                    deallocator:nil];
            }
        } else {
            printf("probe: vm_allocate failed, the no-copy variants are skipped\n");
        }
        printf("probe: nocopy-aligned: %s, contents minus pointer %ld, gpuAddress & 0x3fff = %lu\n",
               noCopyAligned == nil ? "nil, its variants are skipped" : "created",
               noCopyAligned == nil
                   ? 0L
                   : (long)((char *)[noCopyAligned contents] - (char *)alignedPointer),
               noCopyAligned == nil ? 0UL : (unsigned long)([noCopyAligned gpuAddress] & 0x3fffU));
        printf(
            "probe: nocopy-offset64: %s, contents minus pointer %ld, gpuAddress & 0x3fff = %lu\n",
            noCopyOffset == nil ? "nil, its variants are skipped" : "created",
            noCopyOffset == nil ? 0L
                                : (long)((char *)[noCopyOffset contents] - (char *)offsetPointer),
            noCopyOffset == nil ? 0UL : (unsigned long)([noCopyOffset gpuAddress] & 0x3fffU));

        Resources resources;
        resources.arguments = argumentsShared;
        resources.cornerVertexData = cornerVertexData;
        resources.vertexData = vertexData;
        resources.vertexConstants = vertexConstants;
        resources.pixelConstants = pixelConstants;
        resources.sentinelVertexData = sentinelVertexData;
        resources.sentinelConstants = sentinelConstants;

        MTLTextureDescriptor *textureDescriptor =
            [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatBGRA8Unorm
                                                               width:kSize
                                                              height:kSize
                                                           mipmapped:NO];
        textureDescriptor.usage = MTLTextureUsageRenderTarget;
        textureDescriptor.storageMode = MTLStorageModePrivate;
        id<MTLTexture> target = [device newTextureWithDescriptor:textureDescriptor];
        id<MTLBuffer> readback = [device newBufferWithLength:kRowBytes * kSize
                                                     options:MTLResourceStorageModeShared];
        if (target == nil || readback == nil) {
            printf("probe: could not create the target or the readback buffer\n");
            return 1;
        }

        for (size_t i = 0; i < count; i++) {
            const Variant *variant = &kVariants[i];
            NSString *name = [NSString stringWithUTF8String:variant->name];

            if (selected != NULL) {
                if (strcmp(variant->name, selected) != 0) {
                    continue;
                }
            } else if (variant->table_override != kOverrideNone) {
                continue;
            } else if (strstr(variant->name, "nocopy-offset64") != NULL) {
                continue;
            }

            id<MTLLibrary> variantLibrary =
                variant->library == kLibraryMetal31 ? library31 : library;
            if (variantLibrary == nil) {
                printf("probe: %s: skipped, no metal 3.1 library\n", [name UTF8String]);
                continue;
            }

            id<MTLBuffer> argumentsBuffer = argumentsShared;
            uint8_t *argumentsPointer = (uint8_t *)[argumentsShared contents];
            if (variant->storage == 1) {
                argumentsBuffer = argumentsManaged;
                argumentsPointer = (uint8_t *)[argumentsManaged contents];
            } else if (variant->storage == 2) {
                argumentsBuffer = noCopyAligned;
                argumentsPointer = alignedPointer;
            } else if (variant->storage == 3) {
                argumentsBuffer = noCopyOffset;
                argumentsPointer = offsetPointer;
            }
            if (argumentsBuffer == nil) {
                printf("probe: %s: skipped, no argument buffer for this storage mode\n",
                       [name UTF8String]);
                continue;
            }
            resources.arguments = argumentsBuffer;
            WriteTables(argumentsBuffer, argumentsPointer, &resources, variant);

            NSError *pipelineError = nil;
            id<MTLRenderPipelineState> pipeline =
                MakePipeline(device, variantLibrary, variant->vertex_function,
                             variant->fragment_function, &pipelineError);
            if (pipeline == nil) {
                printf("probe: %s: no pipeline: %s\n", [name UTF8String],
                       [[pipelineError description] UTF8String]);
                continue;
            }
            id<MTLRenderPipelineState> cornerPipeline = nil;
            if (variant->layout == kLayoutTwoDraws) {
                cornerPipeline = MakePipeline(device, variantLibrary, variant->vertex_function,
                                              "fs_varying", &pipelineError);
                if (cornerPipeline == nil) {
                    printf("probe: %s: no corner pipeline: %s\n", [name UTF8String],
                           [[pipelineError description] UTF8String]);
                    continue;
                }
            }

            memset([readback contents], 0, kRowBytes * kSize);

            MTLCommandBufferDescriptor *bufferDescriptor =
                [[MTLCommandBufferDescriptor alloc] init];
            bufferDescriptor.errorOptions = MTLCommandBufferErrorOptionEncoderExecutionStatus;
            id<MTLCommandBuffer> buffer = [queue commandBufferWithDescriptor:bufferDescriptor];

            MTLRenderPassDescriptor *pass = [MTLRenderPassDescriptor renderPassDescriptor];
            pass.colorAttachments[0].texture = target;
            pass.colorAttachments[0].loadAction = MTLLoadActionClear;
            pass.colorAttachments[0].clearColor =
                MTLClearColorMake(20.0 / 255.0, 40.0 / 255.0, 90.0 / 255.0, 1.0);
            pass.colorAttachments[0].storeAction = MTLStoreActionStore;

            id<MTLRenderCommandEncoder> encoder = [buffer renderCommandEncoderWithDescriptor:pass];
            EncodeDraw(encoder, pipeline, cornerPipeline, variant, &resources);

            id<MTLBlitCommandEncoder> blit = [buffer blitCommandEncoder];
            [blit copyFromTexture:target
                             sourceSlice:0
                             sourceLevel:0
                            sourceOrigin:MTLOriginMake(0, 0, 0)
                              sourceSize:MTLSizeMake(kSize, kSize, 1)
                                toBuffer:readback
                       destinationOffset:0
                  destinationBytesPerRow:kRowBytes
                destinationBytesPerImage:kRowBytes * kSize];
            [blit endEncoding];

            dispatch_semaphore_t done = dispatch_semaphore_create(0);
            [buffer addCompletedHandler:^(id<MTLCommandBuffer> finished) {
              dispatch_semaphore_signal(done);
            }];
            [buffer commit];
            if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 5 * NSEC_PER_SEC)) !=
                0) {
                printf("probe: %s: no completion after 5 s\n", [name UTF8String]);
                return 3;
            }

            int red = 0;
            int green = 0;
            int blue = 0;
            int drawn = 0;
            int x0 = 0;
            int y0 = 0;
            int x1 = 0;
            int y1 = 0;
            ScanPixels((const uint8_t *)[readback contents], &red, &green, &blue, &drawn, &x0, &y0,
                       &x1, &y1);

            char summary[256];
            if (drawn > 0) {
                snprintf(summary, sizeof(summary),
                         "center %d %d %d, %d pixels drawn, box (%d, %d)-(%d, %d), status %d", red,
                         green, blue, drawn, x0, y0, x1, y1, (int)[buffer status]);
            } else {
                snprintf(summary, sizeof(summary), "center %d %d %d, no pixel drawn, status %d",
                         red, green, blue, (int)[buffer status]);
            }
            if ([buffer error] != nil) {
                printf("probe: %s: %s, error: %s\n", [name UTF8String], summary,
                       [[[buffer error] localizedDescription] UTF8String]);
            } else {
                printf("probe: %s: %s\n", [name UTF8String], summary);
            }
            for (id entry in buffer.logs) {
                printf("probe: %s: log: %s\n", [name UTF8String], [[entry description] UTF8String]);
            }
        }

        int selectedIsRing = 0;
        for (size_t i = 0; i < sizeof(kRingNames) / sizeof(kRingNames[0]); i++) {
            if (selected != NULL && strcmp(kRingNames[i], selected) == 0) {
                selectedIsRing = 1;
            }
        }
        if (selected == NULL || selectedIsRing != 0) {
            // The ring variants use the Metal 3.1 library, as DXMT does (S6.0.1 experiment).
            RunRingVariants(device, library31, queue, target, readback, &resources, selected);
        }
    }
    return 0;
}
