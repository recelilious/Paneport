// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S5.1.6: the harness's layer host without Wine. The test presents images that it knows into the
// layer from a thread of its own, as a guest's thread does, and the readback must find their
// colors at the fixed points.

#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>

#include <pthread.h>
#include <stdint.h>
#include <stdlib.h>

#include "layer_host.h"
#include "pp_check.h"

// The colors of the center, and of the corners from the top left to the bottom right.
static const pp_layer_color_t s_known[PP_LAYER_POINTS] = {
    {32U, 64U, 128U, 255U}, {255U, 0U, 0U, 255U},    {0U, 255U, 0U, 255U},
    {0U, 0U, 255U, 255U},   {200U, 150U, 50U, 255U},
};
static const pp_layer_color_t s_plain[PP_LAYER_POINTS] = {
    {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U},
    {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U},
};

typedef struct present_t {
    void *layer;
    const pp_layer_color_t *colors;
} present_t;

// Presents an image of five areas, a middle and four quarters, each in the color of its point.
static void *present(void *argument) {
    @autoreleasepool {
        const present_t *work = argument;
        CAMetalLayer *layer = (__bridge CAMetalLayer *)work->layer;
        layer.framebufferOnly = NO;
        id<CAMetalDrawable> drawable = [layer nextDrawable];
        PP_CHECK(drawable != nil);
        id<MTLTexture> texture = drawable.texture;
        const NSUInteger width = texture.width;
        const NSUInteger height = texture.height;
        const NSUInteger pitch = width * 4U;
        id<MTLBuffer> buffer = [layer.device newBufferWithLength:pitch * height
                                                         options:MTLResourceStorageModeShared];
        PP_CHECK(buffer != nil);
        uint8_t *pixels = buffer.contents;
        for (NSUInteger y = 0U; y < height; y++) {
            for (NSUInteger x = 0U; x < width; x++) {
                const bool middle = x >= width / 4U && x < width - (width / 4U) &&
                                    y >= height / 4U && y < height - (height / 4U);
                const size_t corner = (x < width / 2U ? 1U : 2U) + (y < height / 2U ? 0U : 2U);
                const pp_layer_color_t *color = &work->colors[middle ? 0U : corner];
                uint8_t *pixel = pixels + (y * pitch) + (x * 4U);
                pixel[0] = color->blue;
                pixel[1] = color->green;
                pixel[2] = color->red;
                pixel[3] = color->alpha;
            }
        }
        id<MTLCommandQueue> queue = [layer.device newCommandQueue];
        id<MTLCommandBuffer> commands = [queue commandBuffer];
        id<MTLBlitCommandEncoder> blit = [commands blitCommandEncoder];
        [blit copyFromBuffer:buffer
                   sourceOffset:0
              sourceBytesPerRow:pitch
            sourceBytesPerImage:pitch * height
                     sourceSize:MTLSizeMake(width, height, 1)
                      toTexture:texture
               destinationSlice:0
               destinationLevel:0
              destinationOrigin:MTLOriginMake(0, 0, 0)];
        [blit endEncoding];
        [drawable addPresentedHandler:^(id<MTLDrawable> shown) {
          (void)fprintf(stderr, "presented handler: presentedTime %f\n", shown.presentedTime);
        }];
        [commands presentDrawable:drawable];
        [commands commit];
        [commands waitUntilCompleted];
        PP_CHECK(commands.status == MTLCommandBufferStatusCompleted);
    }
    return NULL;
}

static void present_on_a_thread(pp_layer_host_t *host, const pp_layer_color_t *colors) {
    present_t work = {pp_layer_host_layer(host), colors};
    pthread_t thread;
    PP_CHECK_EQUAL(pthread_create(&thread, NULL, present, &work), 0);
    PP_CHECK_EQUAL(pthread_join(thread, NULL), 0);
}

static bool near(uint8_t left, uint8_t right) { return abs((int)left - (int)right) <= 2; }

// Reads until the image arrives, for two seconds at most: a presented drawable reaches the layer
// when the system took it, not when the command buffer completed.
static void expect_colors(pp_layer_host_t *host, const pp_layer_color_t *expected) {
    pp_layer_color_t colors[PP_LAYER_POINTS] = {{0U, 0U, 0U, 0U}};
    bool found = false;
    for (int attempt = 0; attempt < 40 && !found; attempt++) {
        char error[256] = "";
        if (!pp_layer_host_read(host, colors, error, sizeof error)) {
            (void)fprintf(stderr, "%s\n", error);
            abort();
        }
        found = true;
        for (size_t index = 0U; index < PP_LAYER_POINTS; index++) {
            found = found && near(colors[index].red, expected[index].red) &&
                    near(colors[index].green, expected[index].green) &&
                    near(colors[index].blue, expected[index].blue);
        }
        if (!found) {
            [NSThread sleepForTimeInterval:0.05];
        }
    }
    for (size_t index = 0U; index < PP_LAYER_POINTS; index++) {
        (void)fprintf(stderr, "point %zu: read %u %u %u %u, expected %u %u %u\n", index,
                      colors[index].red, colors[index].green, colors[index].blue,
                      colors[index].alpha, expected[index].red, expected[index].green,
                      expected[index].blue);
    }
    PP_CHECK(found);
}

static pp_layer_host_t *make_host(double width, double height, double scale) {
    char error[256] = "";
    pp_layer_host_t *host = pp_layer_host_create(width, height, scale, error, sizeof error);
    if (host == NULL) {
        (void)fprintf(stderr, "%s\n", error);
        abort();
    }
    (void)fprintf(stderr, "Metal device: %s\n", pp_layer_host_device(host));
    return host;
}

static void known_image(void) {
    pp_layer_host_t *host = make_host(400.0, 200.0, 2.0);
    present_on_a_thread(host, s_known);
    expect_colors(host, s_known);
    pp_layer_host_free(host);
}

// More images than the layer has drawables, so that a drawable that the readback kept would stop
// the presents, and the last image is the one that is read.
static void last_image(void) {
    pp_layer_host_t *host = make_host(320.0, 200.0, 1.0);
    for (int image = 0; image < 10; image++) {
        present_on_a_thread(host, image % 2 == 0 ? s_known : s_plain);
    }
    expect_colors(host, s_plain);
    present_on_a_thread(host, s_known);
    expect_colors(host, s_known);
    pp_layer_host_free(host);
}

static void resized(void) {
    pp_layer_host_t *host = make_host(320.0, 200.0, 1.0);
    present_on_a_thread(host, s_plain);
    expect_colors(host, s_plain);
    pp_layer_host_resize(host, 200.0, 320.0, 3.0);
    present_on_a_thread(host, s_known);
    expect_colors(host, s_known);
    pp_layer_host_free(host);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"known_image", known_image},
        {"last_image", last_image},
        {"resized", resized},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
