// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Temporary probe of the S6.0.1 image experiment, never merged. It uses native Metal only, with
// no Wine and no DXMT, to tell whether the CI runner's device loses all fragments of a draw
// whose pixel shader loads a buffer address from a table in an argument buffer and then reads
// data through it. Each variant draws one triangle into a 64x64 target and prints the pixel at
// the center, which is the background color when every fragment was lost.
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
     "struct Table { constant float4 *cb0; };\n"
     "struct PositionOnly { float4 position [[position]]; };\n"
     "struct Varyings { float4 position [[position]]; float4 color; };\n"
     "constant float2 corners[3] = {float2(-0.5, -0.5), float2(0.0, 0.5), float2(0.5, -0.5)};\n"
     "vertex PositionOnly vs_plain(uint vertex_id [[vertex_id]]) {\n"
     "    PositionOnly out;\n"
     "    out.position = float4(corners[vertex_id], 0.0, 1.0);\n"
     "    return out;\n"
     "}\n"
     "vertex Varyings vs_table(uint vertex_id [[vertex_id]], constant Table &table [[buffer(0)]]) {\n"
     "    Varyings out;\n"
     "    out.position = float4(corners[vertex_id], 0.0, 1.0);\n"
     "    out.color = table.cb0[1];\n"
     "    return out;\n"
     "}\n"
     "fragment float4 fs_constant() { return float4(40.0 / 255.0, 200.0 / 255.0, 90.0 / 255.0, 1.0); }\n"
     "fragment float4 fs_direct(constant float4 *cb0 [[buffer(1)]]) { return cb0[1]; }\n"
     "fragment float4 fs_table(constant Table &table [[buffer(0)]]) { return table.cb0[1]; }\n"
     "fragment float4 fs_varying(Varyings in [[stage_in]]) { return in.color; }\n";

typedef enum {
    kBindNone,           // nothing bound
    kBindDirect,         // data_shared at fragment buffer 1
    kBindTableShared,    // table_shared at fragment buffer 0, data_shared made resident
    kBindTablePrivate,   // table_private at fragment buffer 0, data_private made resident
    kBindTableNotResident,
    kBindVertexShared,   // table_shared at vertex buffer 0
    kBindVertexPrivate,  // table_private at vertex buffer 0
    kBindPassTable       // pass_table at vertex buffer 0 (offset 0) and fragment buffer 0 (offset 64)
} BindKind;

typedef struct {
    const char *name;
    const char *vertex_function;
    const char *fragment_function;
    BindKind bind;
    int residency_stages;  // 0 none, 1 vertex, 2 fragment, 3 both
} Variant;

static const Variant kVariants[] = {
    {"constant", "vs_plain", "fs_constant", kBindNone, 0},
    {"direct", "vs_plain", "fs_direct", kBindDirect, 0},
    {"table-fragment", "vs_plain", "fs_table", kBindTableShared, 2},
    {"table-fragment-private", "vs_plain", "fs_table", kBindTablePrivate, 2},
    {"table-both-stages", "vs_plain", "fs_table", kBindTableShared, 3},
    {"table-not-resident", "vs_plain", "fs_table", kBindTableNotResident, 0},
    {"table-vertex", "vs_table", "fs_varying", kBindVertexShared, 1},
    {"table-vertex-private", "vs_table", "fs_varying", kBindVertexPrivate, 1},
    {"pass-table", "vs_table", "fs_table", kBindPassTable, 3},
};

static const NSUInteger kSize = 64;
static const NSUInteger kRowBytes = 256;

static MTLRenderStages StagesOf(int stages) {
    MTLRenderStages result = 0;
    if ((stages & 1) != 0) {
        result |= MTLRenderStageVertex;
    }
    if ((stages & 2) != 0) {
        result |= MTLRenderStageFragment;
    }
    return result;
}

int main(void) {
    @autoreleasepool {
        id<MTLDevice> device = MTLCreateSystemDefaultDevice();
        if (device == nil) {
            printf("probe: no Metal device\n");
            return 1;
        }
        printf("probe: device %s, argument buffers tier %d, Apple7 %d, Mac2 %d, Metal3 %d, unified memory %d\n",
               [[device name] UTF8String], (int)[device argumentBuffersSupport] + 1,
               [device supportsFamily:MTLGPUFamilyApple7] ? 1 : 0,
               [device supportsFamily:MTLGPUFamilyMac2] ? 1 : 0,
               [device supportsFamily:MTLGPUFamilyMetal3] ? 1 : 0,
               [device hasUnifiedMemory] ? 1 : 0);

        NSError *error = nil;
        id<MTLLibrary> library = [device newLibraryWithSource:kSource options:nil error:&error];
        if (library == nil) {
            printf("probe: library failed: %s\n", [[error description] UTF8String]);
            return 1;
        }

        id<MTLCommandQueue> queue = [device newCommandQueue];

        const float values[8] = {0.0f, 0.0f, 0.0f, 0.0f, 40.0f / 255.0f, 200.0f / 255.0f, 90.0f / 255.0f, 1.0f};
        id<MTLBuffer> dataShared = [device newBufferWithBytes:values
                                                       length:sizeof(values)
                                                      options:MTLResourceStorageModeShared];
        id<MTLBuffer> dataPrivate = [device newBufferWithLength:32 options:MTLResourceStorageModePrivate];
        if (dataShared == nil || dataPrivate == nil || queue == nil) {
            printf("probe: could not create the data buffers or the queue\n");
            return 1;
        }

        {
            id<MTLCommandBuffer> fill = [queue commandBuffer];
            id<MTLBlitCommandEncoder> blit = [fill blitCommandEncoder];
            [blit copyFromBuffer:dataShared sourceOffset:0 toBuffer:dataPrivate destinationOffset:0 size:32];
            [blit endEncoding];
            [fill commit];
            [fill waitUntilCompleted];
        }

        id<MTLBuffer> tableShared = [device newBufferWithLength:256 options:MTLResourceStorageModeShared];
        id<MTLBuffer> tablePrivate = [device newBufferWithLength:256 options:MTLResourceStorageModeShared];
        id<MTLBuffer> passTable = [device newBufferWithLength:256 options:MTLResourceStorageModeShared];
        if (tableShared == nil || tablePrivate == nil || passTable == nil) {
            printf("probe: could not create the table buffers\n");
            return 1;
        }
        memset([tableShared contents], 0, 256);
        memset([tablePrivate contents], 0, 256);
        memset([passTable contents], 0, 256);
        uint64_t addressShared = (uint64_t)[dataShared gpuAddress];
        uint64_t addressPrivate = (uint64_t)[dataPrivate gpuAddress];
        memcpy([tableShared contents], &addressShared, sizeof(addressShared));
        memcpy([tablePrivate contents], &addressPrivate, sizeof(addressPrivate));
        memcpy([passTable contents], &addressShared, sizeof(addressShared));
        memcpy((uint8_t *)[passTable contents] + 64, &addressShared, sizeof(addressShared));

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

        size_t count = sizeof(kVariants) / sizeof(kVariants[0]);
        for (size_t i = 0; i < count; i++) {
            const Variant *variant = &kVariants[i];
            NSString *name = [NSString stringWithUTF8String:variant->name];

            id<MTLFunction> vertexFunction =
                [library newFunctionWithName:[NSString stringWithUTF8String:variant->vertex_function]];
            id<MTLFunction> fragmentFunction =
                [library newFunctionWithName:[NSString stringWithUTF8String:variant->fragment_function]];
            MTLRenderPipelineDescriptor *pipelineDescriptor = [[MTLRenderPipelineDescriptor alloc] init];
            pipelineDescriptor.vertexFunction = vertexFunction;
            pipelineDescriptor.fragmentFunction = fragmentFunction;
            pipelineDescriptor.colorAttachments[0].pixelFormat = MTLPixelFormatBGRA8Unorm;
            NSError *pipelineError = nil;
            id<MTLRenderPipelineState> pipeline =
                [device newRenderPipelineStateWithDescriptor:pipelineDescriptor error:&pipelineError];
            if (pipeline == nil) {
                printf("probe: %s: no pipeline: %s\n", [name UTF8String],
                       [[pipelineError description] UTF8String]);
                continue;
            }

            memset([readback contents], 0, kRowBytes * kSize);

            MTLCommandBufferDescriptor *bufferDescriptor = [[MTLCommandBufferDescriptor alloc] init];
            bufferDescriptor.errorOptions = MTLCommandBufferErrorOptionEncoderExecutionStatus;
            id<MTLCommandBuffer> buffer = [queue commandBufferWithDescriptor:bufferDescriptor];

            MTLRenderPassDescriptor *pass = [MTLRenderPassDescriptor renderPassDescriptor];
            pass.colorAttachments[0].texture = target;
            pass.colorAttachments[0].loadAction = MTLLoadActionClear;
            pass.colorAttachments[0].clearColor = MTLClearColorMake(20.0 / 255.0, 40.0 / 255.0, 90.0 / 255.0, 1.0);
            pass.colorAttachments[0].storeAction = MTLStoreActionStore;

            id<MTLRenderCommandEncoder> encoder = [buffer renderCommandEncoderWithDescriptor:pass];
            [encoder setRenderPipelineState:pipeline];

            id<MTLBuffer> residentBuffer = dataShared;
            switch (variant->bind) {
            case kBindNone:
                break;
            case kBindDirect:
                [encoder setFragmentBuffer:dataShared offset:0 atIndex:1];
                break;
            case kBindTableShared:
            case kBindTableNotResident:
                [encoder setFragmentBuffer:tableShared offset:0 atIndex:0];
                break;
            case kBindTablePrivate:
                [encoder setFragmentBuffer:tablePrivate offset:0 atIndex:0];
                residentBuffer = dataPrivate;
                break;
            case kBindVertexShared:
                [encoder setVertexBuffer:tableShared offset:0 atIndex:0];
                break;
            case kBindVertexPrivate:
                [encoder setVertexBuffer:tablePrivate offset:0 atIndex:0];
                residentBuffer = dataPrivate;
                break;
            case kBindPassTable:
                [encoder setVertexBuffer:passTable offset:0 atIndex:0];
                [encoder setFragmentBuffer:passTable offset:64 atIndex:0];
                break;
            }
            if (variant->residency_stages != 0) {
                [encoder useResource:residentBuffer
                               usage:MTLResourceUsageRead
                              stages:StagesOf(variant->residency_stages)];
            }
            [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
            [encoder endEncoding];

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

            [buffer commit];
            [buffer waitUntilCompleted];

            const uint8_t *pixels = (const uint8_t *)[readback contents];
            const uint8_t *center = pixels + 32 * kRowBytes + 32 * 4;
            int blue = center[0];
            int green = center[1];
            int red = center[2];
            if ([buffer error] != nil) {
                printf("probe: %s: center %d %d %d, status %d, error: %s\n", [name UTF8String], red, green,
                       blue, (int)[buffer status], [[[buffer error] localizedDescription] UTF8String]);
            } else {
                printf("probe: %s: center %d %d %d, status %d\n", [name UTF8String], red, green, blue,
                       (int)[buffer status]);
            }
            for (id entry in buffer.logs) {
                printf("probe: %s: log: %s\n", [name UTF8String], [[entry description] UTF8String]);
            }
        }
    }
    return 0;
}
