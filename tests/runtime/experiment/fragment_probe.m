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
// Build: xcrun clang -fobjc-arc -Wall -framework Foundation -framework Metal

#import <Foundation/Foundation.h>
#import <Metal/Metal.h>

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

typedef struct {
    const char *name;
    const char *vertex_function;
    const char *fragment_function;
    int has_vertex_constants;
    int has_pixel_table;
    FullBind full_bind;
    LibraryKind library;
    TableOverride table_override;
} Variant;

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
    __unsafe_unretained id<MTLBuffer> vertexConstants;
    __unsafe_unretained id<MTLBuffer> pixelConstants;
} Resources;

static void EncodeDraw(id<MTLRenderCommandEncoder> encoder, id<MTLRenderPipelineState> pipeline,
                       const Variant *variant, const Resources *res) {
    id<MTLBuffer> arguments = res->arguments;

    // Pass start: the one argument buffer, bound once, at offset 0.
    [encoder setVertexBuffer:arguments offset:0 atIndex:2];
    [encoder setVertexBuffer:arguments offset:0 atIndex:0];
    [encoder setVertexBuffer:arguments offset:0 atIndex:1];
    [encoder setFragmentBuffer:arguments offset:0 atIndex:0];
    [encoder setFragmentBuffer:arguments offset:0 atIndex:1];

    [encoder setRenderPipelineState:pipeline];

    // Vertex-buffer table step.
    [encoder useResource:res->vertexData usage:MTLResourceUsageRead stages:MTLRenderStageVertex];
    if (variant->full_bind == kFullBindVertex2) {
        [encoder setVertexBuffer:arguments offset:kBase atIndex:2];
    } else {
        [encoder setVertexBufferOffset:kBase atIndex:2];
    }

    // Vertex constants step.
    if (variant->has_vertex_constants != 0) {
        [encoder useResource:res->vertexConstants
                       usage:MTLResourceUsageRead
                      stages:MTLRenderStageVertex];
        if (variant->full_bind == kFullBindVertex0) {
            [encoder setVertexBuffer:arguments offset:kBase + 32 atIndex:0];
        } else {
            [encoder setVertexBufferOffset:kBase + 32 atIndex:0];
        }
    }

    // Pixel table step.
    if (variant->has_pixel_table != 0) {
        [encoder useResource:res->pixelConstants
                       usage:MTLResourceUsageRead
                      stages:MTLRenderStageFragment];
        if (variant->full_bind == kFullBindFragment0) {
            [encoder setFragmentBuffer:arguments offset:kBase + 64 atIndex:0];
        } else {
            [encoder setFragmentBufferOffset:kBase + 64 atIndex:0];
        }
    }

    [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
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

// Writes the tables for one draw at base offset kBase: vertex buffers, vertex constants, pixel
// constants. The override of the variant then replaces one of the entries.
static void WriteTables(id<MTLBuffer> arguments, const Resources *res, TableOverride override) {
    memset([arguments contents], 0, 4096);
    uint8_t *tables = (uint8_t *)[arguments contents] + kBase;
    uint64_t vertexDataAddress = (uint64_t)[res->vertexData gpuAddress];
    uint64_t vertexConstantsAddress = (uint64_t)[res->vertexConstants gpuAddress];
    uint64_t pixelConstantsAddress = (uint64_t)[res->pixelConstants gpuAddress];
    uint32_t stride = 8;
    uint32_t length = 32;
    if (override == kOverrideVertexNull) {
        vertexConstantsAddress = 0;
    }
    if (override == kOverrideFragmentNull) {
        pixelConstantsAddress = 0;
    }
    if (override == kOverrideFragmentLow) {
        pixelConstantsAddress = 0x10000;
    }
    memcpy(tables, &vertexDataAddress, sizeof(vertexDataAddress));
    memcpy(tables + 8, &stride, sizeof(stride));
    memcpy(tables + 12, &length, sizeof(length));
    memcpy(tables + 32, &vertexConstantsAddress, sizeof(vertexConstantsAddress));
    memcpy(tables + 64, &pixelConstantsAddress, sizeof(pixelConstantsAddress));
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
        printf("probe: expected center 204 102 153; R G: 0 128 = vertex-buffer table read as "
               "constants, 77 77 = pixel table, 0 0 = zeros\n");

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
        id<MTLBuffer> arguments = [device newBufferWithLength:4096
                                                      options:MTLResourceStorageModeShared];
        if (vertexData == nil || vertexConstants == nil || pixelConstants == nil ||
            arguments == nil || queue == nil) {
            printf("probe: could not create the buffers or the queue\n");
            return 1;
        }

        Resources resources;
        resources.arguments = arguments;
        resources.vertexData = vertexData;
        resources.vertexConstants = vertexConstants;
        resources.pixelConstants = pixelConstants;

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
            }

            id<MTLLibrary> variantLibrary =
                variant->library == kLibraryMetal31 ? library31 : library;
            if (variantLibrary == nil) {
                printf("probe: %s: skipped, no metal 3.1 library\n", [name UTF8String]);
                continue;
            }

            WriteTables(arguments, &resources, variant->table_override);

            id<MTLFunction> vertexFunction = [variantLibrary
                newFunctionWithName:[NSString stringWithUTF8String:variant->vertex_function]];
            id<MTLFunction> fragmentFunction = [variantLibrary
                newFunctionWithName:[NSString stringWithUTF8String:variant->fragment_function]];
            MTLRenderPipelineDescriptor *pipelineDescriptor =
                [[MTLRenderPipelineDescriptor alloc] init];
            pipelineDescriptor.vertexFunction = vertexFunction;
            pipelineDescriptor.fragmentFunction = fragmentFunction;
            pipelineDescriptor.colorAttachments[0].pixelFormat = MTLPixelFormatBGRA8Unorm;
            NSError *pipelineError = nil;
            id<MTLRenderPipelineState> pipeline =
                [device newRenderPipelineStateWithDescriptor:pipelineDescriptor
                                                       error:&pipelineError];
            if (pipeline == nil) {
                printf("probe: %s: no pipeline: %s\n", [name UTF8String],
                       [[pipelineError description] UTF8String]);
                continue;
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
            EncodeDraw(encoder, pipeline, variant, &resources);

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
    }
    return 0;
}
