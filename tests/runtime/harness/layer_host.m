// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "layer_host.h"

#import <CoreGraphics/CoreGraphics.h>
#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// The harness's layer. Its drawables are readable whatever the presenter asks for.
@interface PPCaptureLayer : CAMetalLayer
- (void)readImage:(pp_layer_image_t *)image;
@end

@implementation PPCaptureLayer {
    NSLock *_lock;
    id<MTLCommandQueue> _captureQueue;
    pp_layer_image_t _image;
    // The drawable of _image; the handlers may run in another order than the presents.
    NSUInteger _drawableID;
}

- (instancetype)init {
    self = [super init];
    if (self != nil) {
        _lock = [[NSLock alloc] init];
        super.framebufferOnly = NO;
    }
    return self;
}

- (void)setFramebufferOnly:(BOOL)framebufferOnly {
    (void)framebufferOnly;
    super.framebufferOnly = NO;
}

- (void)readImage:(pp_layer_image_t *)image {
    [_lock lock];
    *image = _image;
    [_lock unlock];
}

- (id<CAMetalDrawable>)nextDrawable {
    id<CAMetalDrawable> drawable = [super nextDrawable];
    // The handler gets the drawable as its argument, and the system reuses it only afterwards.
    [drawable addPresentedHandler:^(id<MTLDrawable> shown) {
      [self capture:(id<CAMetalDrawable>)shown];
    }];
    return drawable;
}

- (void)capture:(id<CAMetalDrawable>)drawable {
    @autoreleasepool {
        id<MTLTexture> texture = drawable.texture;
        const NSUInteger width = texture.width;
        const NSUInteger height = texture.height;
        const NSUInteger pitch = width * 4U;
        [_lock lock];
        if (_captureQueue == nil || _captureQueue.device != texture.device) {
            _captureQueue = [texture.device newCommandQueue];
        }
        id<MTLCommandQueue> queue = _captureQueue;
        [_lock unlock];
        id<MTLBuffer> buffer = [texture.device newBufferWithLength:pitch * height
                                                           options:MTLResourceStorageModeShared];
        id<MTLCommandBuffer> commands = [queue commandBuffer];
        id<MTLBlitCommandEncoder> blit = [commands blitCommandEncoder];
        if (texture.pixelFormat != MTLPixelFormatBGRA8Unorm || buffer == nil || blit == nil) {
            (void)fprintf(stderr, "harness: the layer's image is not readable (format %lu)\n",
                          (unsigned long)texture.pixelFormat);
            [blit endEncoding];
            return;
        }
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
            (void)fprintf(stderr, "harness: the copy of the layer's image failed: %s\n",
                          commands.error.localizedDescription.UTF8String);
            return;
        }
        pp_layer_image_t image = {
            .width = (uint32_t)width,
            .height = (uint32_t)height,
            .presented_time = drawable.presentedTime,
        };
        const uint8_t *pixels = buffer.contents;
        for (uint32_t index = 0U; index < PP_LAYER_POINTS; index++) {
            uint32_t x = 0U;
            uint32_t y = 0U;
            pp_layer_point(index, image.width, image.height, &x, &y);
            const uint8_t *pixel = pixels + (y * pitch) + ((size_t)x * 4U);
            image.colors[index] = (pp_layer_color_t){pixel[2], pixel[1], pixel[0], pixel[3]};
        }
        [_lock lock];
        image.count = _image.count + 1U;
        if (drawable.drawableID >= _drawableID) {
            _image = image;
            _drawableID = drawable.drawableID;
        } else {
            _image.count = image.count;
        }
        [_lock unlock];
    }
}

@end

// What the host keeps between calls.
@interface PPLayerHost : NSObject
@property(nonatomic, strong) CALayer *root;
@property(nonatomic, strong) PPCaptureLayer *layer;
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
        if (device == nil) {
            (void)snprintf(error, error_size, "the system has no Metal device");
            return NULL;
        }
        pp_layer_host_t *host = calloc(1U, sizeof *host);
        if (host == NULL) {
            (void)snprintf(error, error_size, "out of memory");
            return NULL;
        }
        PPLayerHost *state = [[PPLayerHost alloc] init];
        state.deviceName = device.name;
        state.root = [CALayer layer];
        state.layer = [[PPCaptureLayer alloc] init];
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
    if (index == 0U) {
        *x = width / 2U;
        *y = height / 2U;
        return;
    }
    const uint32_t left = width / 16U;
    const uint32_t top = height / 16U;
    *x = index % 2U == 1U ? left : width - 1U - left;
    *y = index <= 2U ? top : height - 1U - top;
}

void pp_layer_host_read(pp_layer_host_t *host, pp_layer_image_t *image) {
    (void)memset(image, 0, sizeof *image);
    [state_of(host).layer readImage:image];
}
