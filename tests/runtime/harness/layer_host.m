// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "layer_host.h"

#import <CoreFoundation/CoreFoundation.h>
#import <CoreGraphics/CoreGraphics.h>
#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>

#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// The order of the main run loop's observer that marks the sentinel. Core Animation commits the
// main thread's implicit transaction from an observer of the same points of a turn, before
// waiting and at the exit, whose order is 2000000 by observation, not by any documentation; this
// one comes after it, so that the commit leaves the sentinel marked. The harness's child marks it
// after each of its waits too (pp_layer_host_mark), whatever the order.
#define PP_LAYER_MARK_ORDER 2100000L

// The z position of the driver's layer of the windows above a swapchain's (overlay_ios.m of the
// Wine fork); the cursor's is 1000000.
#define PP_LAYER_BOX_Z 999999.0

// Counts a call on the thread that makes it. The counters are atomic integers that need no
// initializer: a setter may run from inside [super init], before the subclass's init, and the
// allocation of the object has zeroed them by then.
static void count_on_thread(_Atomic uint64_t *on_main, _Atomic uint64_t *off_main) {
    if (pthread_main_np() != 0) {
        (void)atomic_fetch_add_explicit(on_main, 1U, memory_order_relaxed);
    } else {
        (void)atomic_fetch_add_explicit(off_main, 1U, memory_order_relaxed);
    }
}

// The harness's layer. Its drawables are readable whatever the presenter asks for, and it counts
// where its changes of PP_LAYER_CHANGES and its nextDrawable calls ran.
@interface PPCaptureLayer : CAMetalLayer
- (void)readImage:(pp_layer_image_t *)image;
- (void)readThreads:(pp_layer_threads_t *)threads;
@end

@implementation PPCaptureLayer {
    NSLock *_lock;
    id<MTLCommandQueue> _captureQueue;
    pp_layer_image_t _image;
    // The drawable of _image; the handlers may run in another order than the presents.
    NSUInteger _drawableID;
    // The counts of count_on_thread, by the index of the change.
    _Atomic uint64_t _changesMain[PP_LAYER_CHANGES];
    _Atomic uint64_t _changesOther[PP_LAYER_CHANGES];
    _Atomic uint64_t _nextDrawableMain;
    _Atomic uint64_t _nextDrawableOther;
}

- (instancetype)init {
    self = [super init];
    if (self != nil) {
        _lock = [[NSLock alloc] init];
        super.framebufferOnly = NO;
    }
    return self;
}

- (void)noteChange:(uint32_t)change {
    count_on_thread(&_changesMain[change], &_changesOther[change]);
}

- (void)addSublayer:(CALayer *)layer {
    [self noteChange:PP_LAYER_ADD_SUBLAYER];
    [super addSublayer:layer];
}

- (void)insertSublayer:(CALayer *)layer atIndex:(unsigned)position {
    [self noteChange:PP_LAYER_INSERT_SUBLAYER_AT_INDEX];
    [super insertSublayer:layer atIndex:position];
}

- (void)insertSublayer:(CALayer *)layer below:(CALayer *)sibling {
    [self noteChange:PP_LAYER_INSERT_SUBLAYER_BELOW];
    [super insertSublayer:layer below:sibling];
}

- (void)insertSublayer:(CALayer *)layer above:(CALayer *)sibling {
    [self noteChange:PP_LAYER_INSERT_SUBLAYER_ABOVE];
    [super insertSublayer:layer above:sibling];
}

- (void)setDevice:(id<MTLDevice>)device {
    [self noteChange:PP_LAYER_SET_DEVICE];
    [super setDevice:device];
}

- (void)setPixelFormat:(MTLPixelFormat)pixelFormat {
    [self noteChange:PP_LAYER_SET_PIXEL_FORMAT];
    [super setPixelFormat:pixelFormat];
}

- (void)setColorspace:(CGColorSpaceRef)colorspace {
    [self noteChange:PP_LAYER_SET_COLORSPACE];
    [super setColorspace:colorspace];
}

- (void)setDrawableSize:(CGSize)drawableSize {
    [self noteChange:PP_LAYER_SET_DRAWABLE_SIZE];
    [super setDrawableSize:drawableSize];
}

- (void)setOpaque:(BOOL)opaque {
    [self noteChange:PP_LAYER_SET_OPAQUE];
    [super setOpaque:opaque];
}

- (void)setFramebufferOnly:(BOOL)framebufferOnly {
    (void)framebufferOnly;
    [self noteChange:PP_LAYER_SET_FRAMEBUFFER_ONLY];
    super.framebufferOnly = NO;
}

- (void)setPresentsWithTransaction:(BOOL)presentsWithTransaction {
    [self noteChange:PP_LAYER_SET_PRESENTS_WITH_TRANSACTION];
    [super setPresentsWithTransaction:presentsWithTransaction];
}

- (void)readImage:(pp_layer_image_t *)image {
    [_lock lock];
    *image = _image;
    [_lock unlock];
}

- (void)readThreads:(pp_layer_threads_t *)threads {
    for (uint32_t index = 0U; index < PP_LAYER_CHANGES; index++) {
        threads->changes_main[index] =
            atomic_load_explicit(&_changesMain[index], memory_order_relaxed);
        threads->changes_other[index] =
            atomic_load_explicit(&_changesOther[index], memory_order_relaxed);
    }
    threads->next_drawable_main = atomic_load_explicit(&_nextDrawableMain, memory_order_relaxed);
    threads->next_drawable_other = atomic_load_explicit(&_nextDrawableOther, memory_order_relaxed);
}

- (id<CAMetalDrawable>)nextDrawable {
    count_on_thread(&_nextDrawableMain, &_nextDrawableOther);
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
        for (uint32_t index = 0U; index < PP_LAYER_QUARTERS; index++) {
            uint32_t x = 0U;
            uint32_t y = 0U;
            pp_layer_quarter(index, image.width, image.height, &x, &y);
            const uint8_t *pixel = pixels + (y * pitch) + ((size_t)x * 4U);
            image.quarters[index] = (pp_layer_color_t){pixel[2], pixel[1], pixel[0], pixel[3]};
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

// The delegate of the sentinel, as a view is the delegate of its layer in the app. Core Animation
// asks it to lay the sentinel out on the thread that commits.
@interface PPSentinelDelegate : NSObject <CALayerDelegate>
- (void)readLayoutsOnMain:(uint64_t *)onMain offMain:(uint64_t *)offMain;
@end

@implementation PPSentinelDelegate {
    _Atomic uint64_t _layoutsMain;
    _Atomic uint64_t _layoutsOther;
}

- (void)layoutSublayersOfLayer:(CALayer *)layer {
    (void)layer;
    count_on_thread(&_layoutsMain, &_layoutsOther);
}

- (void)readLayoutsOnMain:(uint64_t *)onMain offMain:(uint64_t *)offMain {
    *onMain = atomic_load_explicit(&_layoutsMain, memory_order_relaxed);
    *offMain = atomic_load_explicit(&_layoutsOther, memory_order_relaxed);
}

@end

// What the host keeps between calls.
@interface PPLayerHost : NSObject
@property(nonatomic, strong) CALayer *root;
@property(nonatomic, strong) PPCaptureLayer *layer;
@property(nonatomic, copy) NSString *deviceName;
// The sentinel beside the layer, and its delegate, which the sentinel holds weakly.
@property(nonatomic, strong) CALayer *sentinel;
@property(nonatomic, strong) PPSentinelDelegate *sentinelDelegate;
@end

@implementation PPLayerHost
@end

struct pp_layer_host_t {
    // An owned reference to the PPLayerHost.
    void *state;
    // The observer of the main run loop that marks the sentinel, an owned reference.
    CFRunLoopObserverRef observer;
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

// Puts the sentinel into the root, below the layer, with its delegate, and returns it.
static CALayer *add_sentinel(PPLayerHost *state) {
    CALayer *sentinel = [CALayer layer];
    state.sentinelDelegate = [[PPSentinelDelegate alloc] init];
    sentinel.delegate = state.sentinelDelegate;
    state.sentinel = sentinel;
    [state.root insertSublayer:sentinel atIndex:0U];
    return sentinel;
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
        CALayer *sentinel = add_sentinel(state);
        host->observer = CFRunLoopObserverCreateWithHandler(
            kCFAllocatorDefault, kCFRunLoopBeforeWaiting | kCFRunLoopExit, true,
            PP_LAYER_MARK_ORDER, ^(CFRunLoopObserverRef observer, CFRunLoopActivity activity) {
              (void)observer;
              (void)activity;
              [sentinel setNeedsLayout];
            });
        if (host->observer == NULL) {
            (void)snprintf(error, error_size, "out of memory");
            free(host);
            return NULL;
        }
        CFRunLoopAddObserver(CFRunLoopGetMain(), host->observer, kCFRunLoopCommonModes);
        host->state = (void *)CFBridgingRetain(state);
        pp_layer_host_resize(host, width, height, scale);
        return host;
    }
}

void pp_layer_host_free(pp_layer_host_t *host) {
    if (host != NULL) {
        // The observer's block holds the sentinel; it is gone once the observer is invalidated.
        CFRunLoopObserverInvalidate(host->observer);
        CFRelease(host->observer);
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

void pp_layer_quarter(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y) {
    const uint32_t beside = width / 8U;
    const uint32_t below = height / 4U;
    *x = index % 2U == 0U ? (width / 2U) - beside : (width / 2U) + beside;
    *y = index < 2U ? (height / 2U) - below : (height / 2U) + below;
}

void pp_layer_point(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y) {
    if (index == 0U) {
        *x = width / 2U;
        *y = height / 2U;
        return;
    }
    if (index >= PP_LAYER_IMAGE_POINTS) {
        // The left, the right, the top and the bottom edge, in this order.
        const uint32_t edge = index - PP_LAYER_IMAGE_POINTS;
        const uint32_t beside = width / 32U;
        const uint32_t below = height / 32U;
        *x = width / 2U;
        *y = height / 2U;
        if (edge < 2U) {
            *x = edge == 0U ? beside : width - 1U - beside;
        } else {
            *y = edge == 2U ? below : height - 1U - below;
        }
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

// The pixel in the middle of an image, drawn into a bitmap of the image's size.
static bool read_center(CGImageRef image, pp_layer_color_t *color) {
    const size_t width = CGImageGetWidth(image);
    const size_t height = CGImageGetHeight(image);
    CGColorSpaceRef space = CGImageGetColorSpace(image);
    uint8_t *pixels = calloc(width * height, 4U);
    if (pixels == NULL) {
        return false;
    }
    CGContextRef bitmap = CGBitmapContextCreate(pixels, width, height, 8U, width * 4U, space,
                                                (CGBitmapInfo)kCGImageAlphaPremultipliedLast |
                                                    kCGBitmapByteOrder32Big);
    if (bitmap == NULL) {
        free(pixels);
        return false;
    }
    CGContextDrawImage(bitmap, CGRectMake(0.0, 0.0, (CGFloat)width, (CGFloat)height), image);
    CGContextRelease(bitmap);
    const uint8_t *pixel = pixels + ((((height / 2U) * width) + (width / 2U)) * 4U);
    *color = (pp_layer_color_t){pixel[0], pixel[1], pixel[2], pixel[3]};
    free(pixels);
    return true;
}

void pp_layer_host_read_box(const pp_layer_host_t *host, pp_layer_box_t *box) {
    (void)memset(box, 0, sizeof *box);
    CAMetalLayer *layer = state_of(host).layer;
    const CGRect bounds = layer.bounds;
    // The driver has two layers here, both far above the picture: this one below the cursor's.
    for (CALayer *above in layer.sublayers) {
        CFTypeRef contents = (__bridge CFTypeRef)above.contents;
        if (above.hidden || above.zPosition != PP_LAYER_BOX_Z || contents == NULL ||
            CFGetTypeID(contents) != CGImageGetTypeID()) {
            continue;
        }
        if (!read_center((CGImageRef)contents, &box->center)) {
            return;
        }
        const CGRect frame = above.frame;
        // The y axis points up on macOS unless the layer or one above it is flipped.
        const CGFloat top = layer.contentsAreFlipped ? CGRectGetMinY(frame)
                                                     : bounds.size.height - CGRectGetMaxY(frame);
        box->left = CGRectGetMinX(frame) / bounds.size.width;
        box->top = top / bounds.size.height;
        box->width = frame.size.width / bounds.size.width;
        box->height = frame.size.height / bounds.size.height;
        box->shown = true;
        return;
    }
}

const char *pp_layer_change_name(uint32_t change) {
    static const char *const k_names[PP_LAYER_CHANGES] = {
        "addSublayer:",
        "insertSublayer:atIndex:",
        "insertSublayer:below:",
        "insertSublayer:above:",
        "setDevice:",
        "setPixelFormat:",
        "setColorspace:",
        "setDrawableSize:",
        "setOpaque:",
        "setFramebufferOnly:",
        "setPresentsWithTransaction:",
    };
    return change < PP_LAYER_CHANGES ? k_names[change] : "?";
}

void pp_layer_host_threads(const pp_layer_host_t *host, pp_layer_threads_t *threads) {
    (void)memset(threads, 0, sizeof *threads);
    PPLayerHost *state = state_of(host);
    [state.layer readThreads:threads];
    [state.sentinelDelegate readLayoutsOnMain:&threads->layouts_main
                                      offMain:&threads->layouts_other];
}

void pp_layer_host_mark(pp_layer_host_t *host) { [state_of(host).sentinel setNeedsLayout]; }
