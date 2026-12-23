// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S5.1.6: the harness's layer host without Wine. The test presents images that it knows into the
// layer from a thread of its own, as a guest's thread does, and the readback must find their
// colors at the fixed points. The host counts the threads of the layer's changes and drawables,
// and the harness's wait on the main thread runs the main dispatch queue (main_loop.h).

#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>

#include <dispatch/dispatch.h>
#include <pthread.h>
#include <stdint.h>
#include <stdlib.h>
#include <time.h>

#include "layer_host.h"
#include "main_loop.h"
#include "pp_check.h"

// The colors of the center, of the corners from the top left to the bottom right, and of the points
// near the middles of the left, the right, the top and the bottom edge, which lie in the areas of
// the corners as area_of cuts them.
static const pp_layer_color_t s_known[PP_LAYER_POINTS] = {
    {32U, 64U, 128U, 255U},  {255U, 0U, 0U, 255U},    {0U, 255U, 0U, 255U},
    {0U, 0U, 255U, 255U},    {200U, 150U, 50U, 255U}, {0U, 0U, 255U, 255U},
    {200U, 150U, 50U, 255U}, {0U, 255U, 0U, 255U},    {200U, 150U, 50U, 255U},
};
static const pp_layer_color_t s_plain[PP_LAYER_POINTS] = {
    {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U},
    {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U},
    {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U}, {10U, 200U, 90U, 255U},
};

typedef struct present_t {
    void *layer;
    const pp_layer_color_t *colors;
} present_t;

// Which of the five areas of an image holds a pixel, by the index of the area's point.
static size_t area_of(size_t x, size_t y, size_t width, size_t height) {
    if (x >= width / 4U && x < width - (width / 4U) && y >= height / 4U &&
        y < height - (height / 4U)) {
        return 0U;
    }
    return (x < width / 2U ? 1U : 2U) + (y < height / 2U ? 0U : 2U);
}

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
                const pp_layer_color_t *color = &work->colors[area_of(x, y, width, height)];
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

static bool matches(const pp_layer_image_t *image, const pp_layer_color_t *expected) {
    for (size_t index = 0U; index < PP_LAYER_POINTS; index++) {
        if (!near(image->colors[index].red, expected[index].red) ||
            !near(image->colors[index].green, expected[index].green) ||
            !near(image->colors[index].blue, expected[index].blue)) {
            return false;
        }
    }
    return true;
}

// Waits for the image, for five seconds at most: the system takes a presented drawable on its own
// time, not when the command buffer completes.
static void expect_image(pp_layer_host_t *host, uint32_t count, uint32_t width, uint32_t height,
                         const pp_layer_color_t *expected) {
    pp_layer_image_t image;
    pp_layer_host_read(host, &image);
    for (int attempt = 0; attempt < 100 && image.count < count; attempt++) {
        [NSThread sleepForTimeInterval:0.05];
        pp_layer_host_read(host, &image);
    }
    (void)fprintf(stderr, "image %u of %u: %u x %u, presentedTime %f\n", image.count, count,
                  image.width, image.height, image.presented_time);
    for (size_t index = 0U; index < PP_LAYER_POINTS; index++) {
        (void)fprintf(stderr, "point %zu: read %u %u %u %u, expected %u %u %u\n", index,
                      image.colors[index].red, image.colors[index].green, image.colors[index].blue,
                      image.colors[index].alpha, expected[index].red, expected[index].green,
                      expected[index].blue);
    }
    PP_CHECK_EQUAL(image.count, count);
    PP_CHECK_EQUAL(image.width, width);
    PP_CHECK_EQUAL(image.height, height);
    PP_CHECK(matches(&image, expected));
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
    expect_image(host, 1U, 800U, 400U, s_known);
    pp_layer_host_free(host);
}

// More images than the layer has drawables, so that a drawable that the readback kept would stop
// the presents, and the last image is the one that is read.
static void last_image(void) {
    pp_layer_host_t *host = make_host(320.0, 200.0, 1.0);
    for (int image = 0; image < 10; image++) {
        present_on_a_thread(host, image % 2 == 0 ? s_known : s_plain);
    }
    expect_image(host, 10U, 320U, 200U, s_plain);
    present_on_a_thread(host, s_known);
    expect_image(host, 11U, 320U, 200U, s_known);
    pp_layer_host_free(host);
}

static void resized(void) {
    pp_layer_host_t *host = make_host(320.0, 200.0, 1.0);
    present_on_a_thread(host, s_plain);
    expect_image(host, 1U, 320U, 200U, s_plain);
    pp_layer_host_resize(host, 200.0, 320.0, 3.0);
    present_on_a_thread(host, s_known);
    expect_image(host, 2U, 600U, 960U, s_known);
    pp_layer_host_free(host);
}

static uint64_t now_nanoseconds(void) {
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    return ((uint64_t)now.tv_sec * 1000000000U) + (uint64_t)now.tv_nsec;
}

static void print_threads(const pp_layer_threads_t *threads) {
    for (uint32_t index = 0U; index < PP_LAYER_CHANGES; index++) {
        (void)fprintf(stderr, "%s: %llu on the main thread, %llu on others\n",
                      pp_layer_change_name(index), (unsigned long long)threads->changes_main[index],
                      (unsigned long long)threads->changes_other[index]);
    }
    (void)fprintf(stderr, "nextDrawable: %llu on the main thread, %llu on others\n",
                  (unsigned long long)threads->next_drawable_main,
                  (unsigned long long)threads->next_drawable_other);
    (void)fprintf(stderr, "the sentinel's layouts: %llu on the main thread, %llu on others\n",
                  (unsigned long long)threads->layouts_main,
                  (unsigned long long)threads->layouts_other);
}

// The host counts its own changes of the layer on the main thread, when it makes and resizes the
// layer, and the presenter's change of framebufferOnly and its drawable on the presenter's thread.
// The test's presenter changes the layer on its thread, as the driver no longer does, and its
// thread commits that change when it ends; the sentinel's layouts are only printed, because
// whether Core Animation lays out a tree in no window at a commit is the system's business.
static void threads_are_counted(void) {
    pp_layer_host_t *host = make_host(320.0, 200.0, 1.0);
    pp_layer_threads_t threads;
    pp_layer_host_threads(host, &threads);
    print_threads(&threads);
    for (uint32_t index = 0U; index < PP_LAYER_CHANGES; index++) {
        PP_CHECK_EQUAL(threads.changes_other[index], 0U);
    }
    PP_CHECK(threads.changes_main[PP_LAYER_SET_DEVICE] >= 1U);
    PP_CHECK(threads.changes_main[PP_LAYER_SET_DRAWABLE_SIZE] >= 1U);
    PP_CHECK_EQUAL(threads.next_drawable_main, 0U);
    PP_CHECK_EQUAL(threads.next_drawable_other, 0U);
    const uint64_t sizes = threads.changes_main[PP_LAYER_SET_DRAWABLE_SIZE];
    pp_layer_host_mark(host);
    present_on_a_thread(host, s_known);
    expect_image(host, 1U, 320U, 200U, s_known);
    pp_layer_host_resize(host, 200.0, 320.0, 1.0);
    pp_layer_host_mark(host);
    pp_main_loop_wait(20000000L);
    pp_layer_host_threads(host, &threads);
    print_threads(&threads);
    PP_CHECK(threads.changes_other[PP_LAYER_SET_FRAMEBUFFER_ONLY] >= 1U);
    PP_CHECK(threads.changes_main[PP_LAYER_SET_DRAWABLE_SIZE] > sizes);
    PP_CHECK_EQUAL(threads.next_drawable_main, 0U);
    PP_CHECK_EQUAL(threads.next_drawable_other, 1U);
    PP_CHECK_TEXT(pp_layer_change_name(PP_LAYER_SET_DRAWABLE_SIZE), "setDrawableSize:");
    PP_CHECK_TEXT(pp_layer_change_name(PP_LAYER_CHANGES), "?");
    pp_layer_host_free(host);
}

// A job on the main dispatch queue, as the display driver posts them, and what it saw.
typedef struct main_job_t {
    bool ran;
    bool on_main;
} main_job_t;

static void post_to_main(main_job_t *job) {
    dispatch_async(dispatch_get_main_queue(), ^{
      job->on_main = pthread_main_np() != 0;
      job->ran = true;
    });
}

static void *wait_off_main(void *argument) {
    uint64_t *elapsed = argument;
    const uint64_t before = now_nanoseconds();
    pp_main_loop_wait(20000000L);
    *elapsed = now_nanoseconds() - before;
    return NULL;
}

// The wait of the main thread runs the jobs of the main dispatch queue and lasts as long as it was
// asked to; on another thread it only sleeps, and the jobs wait for the main thread.
static void main_loop_runs_the_main_queue(void) {
    PP_CHECK(pthread_main_np() != 0);
    main_job_t job = {false, false};
    post_to_main(&job);
    uint64_t elapsed = 0U;
    pthread_t thread;
    PP_CHECK_EQUAL(pthread_create(&thread, NULL, wait_off_main, &elapsed), 0);
    PP_CHECK_EQUAL(pthread_join(thread, NULL), 0);
    PP_CHECK(elapsed >= 20000000U);
    PP_CHECK(!job.ran);
    const uint64_t before = now_nanoseconds();
    pp_main_loop_wait(50000000L);
    PP_CHECK(now_nanoseconds() - before >= 50000000U);
    PP_CHECK(job.ran);
    PP_CHECK(job.on_main);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"known_image", known_image},
        {"last_image", last_image},
        {"resized", resized},
        {"threads_are_counted", threads_are_counted},
        {"main_loop_runs_the_main_queue", main_loop_runs_the_main_queue},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
