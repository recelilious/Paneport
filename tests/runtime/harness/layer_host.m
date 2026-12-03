// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "layer_host.h"

#import <CoreGraphics/CoreGraphics.h>
#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>

#include <stdio.h>
#include <stdlib.h>

// What the host keeps between calls.
@interface PPLayerHost : NSObject
@property(nonatomic, strong) id<MTLDevice> device;
@property(nonatomic, strong) id<MTLCommandQueue> queue;
@property(nonatomic, strong) CALayer *root;
@property(nonatomic, strong) CAMetalLayer *layer;
@property(nonatomic, copy) NSString *deviceName;
@end

@implementation PPLayerHost
@end

struct pp_layer_host_t {
    // An owned reference to the PPLayerHost.
    void *state;
};

static PPLayerHost *state_of(const pp_layer_host_t *host) {
    return (__bridge PPLayerHost *)host->state;
}

void pp_layer_host_resize(pp_layer_host_t *host, double width, double height, double scale) {
    @autoreleasepool {
        PPLayerHost *state = state_of(host);
        [CATransaction begin];
        [CATransaction setDisableActions:YES];
        state.root.frame = CGRectMake(0.0, 0.0, width * scale, height * scale);
        state.layer.frame = state.root.bounds;
        state.layer.contentsScale = scale;
        state.layer.drawableSize = CGSizeMake(width * scale, height * scale);
        [CATransaction commit];
        [CATransaction flush];
    }
}

pp_layer_host_t *pp_layer_host_create(double width, double height, double scale, char *error,
                                      size_t error_size) {
    @autoreleasepool {
        id<MTLDevice> device = MTLCreateSystemDefaultDevice();
        id<MTLCommandQueue> queue = [device newCommandQueue];
        if (queue == nil) {
            (void)snprintf(error, error_size, "the system has no Metal device with a queue");
            return NULL;
        }
        pp_layer_host_t *host = calloc(1U, sizeof *host);
        if (host == NULL) {
            (void)snprintf(error, error_size, "out of memory");
            return NULL;
        }
        PPLayerHost *state = [[PPLayerHost alloc] init];
        state.device = device;
        state.queue = queue;
        state.deviceName = device.name;
        state.root = [CALayer layer];
        state.layer = [CAMetalLayer layer];
        state.layer.device = device;
        state.layer.pixelFormat = MTLPixelFormatBGRA8Unorm;
        state.layer.opaque = YES;
        [state.root addSublayer:state.layer];
        host->state = (void *)CFBridgingRetain(state);
        pp_layer_host_resize(host, width, height, scale);
        return host;
    }
}

void pp_layer_host_free(pp_layer_host_t *host) {
    if (host != NULL) {
        CFRelease(host->state);
        free(host);
    }
}

void *pp_layer_host_layer(const pp_layer_host_t *host) {
    return (__bridge void *)state_of(host).layer;
}

const char *pp_layer_host_device(const pp_layer_host_t *host) {
    return state_of(host).deviceName.UTF8String;
}

void pp_layer_point(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y) {
    const uint32_t left = width / 16U;
    const uint32_t top = height / 16U;
    const uint32_t right = width - 1U - left;
    const uint32_t bottom = height - 1U - top;
    *x = index == 0U ? width / 2U : (index % 2U == 1U ? left : right);
    *y = index == 0U ? height / 2U : (index <= 2U ? top : bottom);
}

bool pp_layer_host_read(pp_layer_host_t *host, pp_layer_color_t colors[PP_LAYER_POINTS],
                        char *error, size_t error_size) {
    @autoreleasepool {
        PPLayerHost *state = state_of(host);
        const CGRect bounds = state.root.bounds;
        const NSUInteger width = (NSUInteger)bounds.size.width;
        const NSUInteger height = (NSUInteger)bounds.size.height;
        MTLTextureDescriptor *descriptor =
            [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatBGRA8Unorm
                                                               width:width
                                                              height:height
                                                           mipmapped:NO];
        descriptor.usage = MTLTextureUsageRenderTarget | MTLTextureUsageShaderRead;
        descriptor.storageMode = MTLStorageModePrivate;
        id<MTLTexture> texture = [state.device newTextureWithDescriptor:descriptor];
        const NSUInteger pitch = width * 4U;
        id<MTLBuffer> buffer = [state.device newBufferWithLength:pitch * height
                                                         options:MTLResourceStorageModeShared];
        if (texture == nil || buffer == nil) {
            (void)snprintf(error, error_size, "the readback's texture or buffer was refused");
            return false;
        }
        CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
        CARenderer *renderer =
            [CARenderer rendererWithMTLTexture:texture
                                       options:@{
                                           kCARendererColorSpace : (__bridge id)space,
                                           kCARendererMetalCommandQueue : state.queue
                                       }];
        CGColorSpaceRelease(space);
        [CATransaction flush];
        renderer.layer = state.root;
        renderer.bounds = bounds;
        [renderer beginFrameAtTime:CACurrentMediaTime() timeStamp:NULL];
        [renderer addUpdateRect:bounds];
        [renderer render];
        [renderer endFrame];
        renderer.layer = nil;

        id<MTLCommandBuffer> commands = [state.queue commandBuffer];
        id<MTLBlitCommandEncoder> blit = [commands blitCommandEncoder];
        [blit copyFromTexture:texture
                         sourceSlice:0
                         sourceLevel:0
                        sourceOrigin:MTLOriginMake(0, 0, 0)
                          sourceSize:MTLSizeMake(width, height, 1)
                            toBuffer:buffer
                   destinationOffset:0
              destinationBytesPerRow:pitch
            destinationBytesPerImage:pitch * height];
        [blit endEncoding];
        [commands commit];
        [commands waitUntilCompleted];
        if (commands.status != MTLCommandBufferStatusCompleted) {
            (void)snprintf(error, error_size, "the readback's copy failed: %s",
                           commands.error.localizedDescription.UTF8String);
            return false;
        }
        const uint8_t *pixels = buffer.contents;
        for (uint32_t index = 0U; index < PP_LAYER_POINTS; index++) {
            uint32_t x = 0U;
            uint32_t y = 0U;
            pp_layer_point(index, (uint32_t)width, (uint32_t)height, &x, &y);
            const uint8_t *pixel = pixels + (y * pitch) + ((size_t)x * 4U);
            colors[index].blue = pixel[0];
            colors[index].green = pixel[1];
            colors[index].red = pixel[2];
            colors[index].alpha = pixel[3];
        }
        return true;
    }
}
