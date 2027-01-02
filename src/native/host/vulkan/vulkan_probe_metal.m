// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The rows of the Vulkan probe that ask Metal alone (vulkan_probe.h). M2 does what KosmicKrisp
// does for every map, and M3 what it does for every import, so that a failure of the driver can be
// told from a refusal of the system. Compiled with ARC.

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#include <TargetConditionals.h>

#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include <mach/mach.h>
#if TARGET_OS_IPHONE
#include <os/proc.h>
#endif

#include "vulkan/vulkan_probe_internal.h"

// By number, so that an older deployment target does not ask for availability checks.
#define PP_FAMILY_APPLE10 ((MTLGPUFamily)1010)
#define PP_FAMILY_METAL4 ((MTLGPUFamily)5002)

#define PP_METAL_BYTES 65536U

static void fill(uint32_t *words, uint32_t seed) {
    for (uint32_t i = 0U; i < PP_METAL_BYTES / 4U; i++) {
        words[i] = (i * 0x9E3779B1U) ^ seed;
    }
}

static bool holds(const uint32_t *words, uint32_t seed) {
    for (uint32_t i = 0U; i < PP_METAL_BYTES / 4U; i++) {
        if (words[i] != ((i * 0x9E3779B1U) ^ seed)) {
            return false;
        }
    }
    return true;
}

// A copy on the GPU with a limit on the wait, so that a hang is a failure.
static bool copy(id<MTLCommandQueue> queue, id<MTLBuffer> from, id<MTLBuffer> to,
                 pp_probe_t *probe) {
    id<MTLCommandBuffer> commands = [queue commandBuffer];
    id<MTLBlitCommandEncoder> blit = [commands blitCommandEncoder];
    [blit copyFromBuffer:from sourceOffset:0 toBuffer:to destinationOffset:0 size:PP_METAL_BYTES];
    [blit endEncoding];
    dispatch_semaphore_t done = dispatch_semaphore_create(0);
    [commands addCompletedHandler:^(id<MTLCommandBuffer> completed) {
      (void)completed;
      dispatch_semaphore_signal(done);
    }];
    [commands commit];
    if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 5LL * NSEC_PER_SEC)) != 0) {
        pp_probe_fail(probe, "gpu_copy=timeout");
        return false;
    }
    if (commands.status != MTLCommandBufferStatusCompleted) {
        pp_probe_fail(probe, "gpu_copy=error_%ld", (long)commands.error.code);
        return false;
    }
    return true;
}

static void row_m1(id<MTLDevice> device, pp_probe_t *probe) {
    pp_probe_fact(probe, "page=%d", (int)getpagesize());
    pp_probe_fact(probe, "device=\"%s\"", device.name.UTF8String);
    pp_probe_fact(probe, "metal4=%s apple10=%s",
                  [device supportsFamily:PP_FAMILY_METAL4] ? "yes" : "no",
                  [device supportsFamily:PP_FAMILY_APPLE10] ? "yes" : "no");
    pp_probe_fact(probe, "working_set_mb=%llu",
                  (unsigned long long)(device.recommendedMaxWorkingSetSize >> 20));
#if TARGET_OS_IPHONE
    pp_probe_fact(probe, "available_mb=%llu",
                  (unsigned long long)((uint64_t)os_proc_available_memory() >> 20));
#endif
}

// Reads and writes the buffer's memory through a second mapping of it, both ways.
static void check_alias(id<MTLCommandQueue> queue, id<MTLBuffer> buffer, id<MTLBuffer> other,
                        void *alias, const char *what, pp_probe_t *probe) {
    fill(alias, 0x11111111U);
    if (!holds(buffer.contents, 0x11111111U)) {
        pp_probe_fail(probe, "%s=not_the_same_memory", what);
        return;
    }
    if (!copy(queue, buffer, other, probe)) {
        return;
    }
    if (!holds(other.contents, 0x11111111U)) {
        pp_probe_fail(probe, "%s=gpu_read_wrong", what);
        return;
    }
    fill(other.contents, 0x22222222U);
    if (!copy(queue, other, buffer, probe)) {
        return;
    }
    if (!holds(alias, 0x22222222U)) {
        pp_probe_fail(probe, "%s=gpu_write_not_seen", what);
        return;
    }
    pp_probe_fact(probe, "%s=ok", what);
}

static void row_m2(id<MTLDevice> device, id<MTLCommandQueue> queue, pp_probe_t *probe) {
    const MTLSizeAndAlign need =
        [device heapBufferSizeAndAlignWithLength:PP_METAL_BYTES
                                         options:MTLResourceStorageModeShared];
    MTLHeapDescriptor *descriptor = [[MTLHeapDescriptor alloc] init];
    descriptor.type = MTLHeapTypePlacement;
    descriptor.storageMode = MTLStorageModeShared;
    descriptor.size = need.size;
    id<MTLHeap> heap = [device newHeapWithDescriptor:descriptor];
    id<MTLBuffer> buffer = [heap newBufferWithLength:PP_METAL_BYTES
                                             options:MTLResourceStorageModeShared
                                              offset:0];
    id<MTLBuffer> other = [device newBufferWithLength:PP_METAL_BYTES
                                              options:MTLResourceStorageModeShared];
    if (buffer == nil || other == nil) {
        pp_probe_fail(probe, "heap_buffer=nil");
        return;
    }
    const vm_address_t source = (vm_address_t)buffer.contents;
    vm_address_t anywhere = 0;
    vm_prot_t current = VM_PROT_NONE;
    vm_prot_t maximum = VM_PROT_NONE;
    kern_return_t result =
        vm_remap(mach_task_self(), &anywhere, PP_METAL_BYTES, 0, VM_FLAGS_ANYWHERE,
                 mach_task_self(), source, FALSE, &current, &maximum, VM_INHERIT_DEFAULT);
    if (result != KERN_SUCCESS) {
        pp_probe_fail(probe, "remap_anywhere=%d", result);
        return;
    }
    check_alias(queue, buffer, other, (void *)anywhere, "anywhere", probe);
    (void)vm_deallocate(mach_task_self(), anywhere, PP_METAL_BYTES);

    void *reservation = mmap(NULL, PP_METAL_BYTES, PROT_NONE, MAP_ANON | MAP_PRIVATE, -1, 0);
    if (reservation == MAP_FAILED) {
        pp_probe_fail(probe, "reservation=refused");
        return;
    }
    vm_address_t fixed = (vm_address_t)reservation;
    result =
        vm_remap(mach_task_self(), &fixed, PP_METAL_BYTES, 0, VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE,
                 mach_task_self(), source, FALSE, &current, &maximum, VM_INHERIT_DEFAULT);
    if (result != KERN_SUCCESS) {
        pp_probe_fail(probe, "remap_fixed=%d", result);
    } else {
        check_alias(queue, buffer, other, (void *)fixed, "fixed", probe);
    }
    (void)munmap(reservation, PP_METAL_BYTES);
}

static void row_m3(id<MTLDevice> device, id<MTLCommandQueue> queue, pp_probe_t *probe) {
    void *pages = mmap(NULL, PP_METAL_BYTES, PROT_READ | PROT_WRITE, MAP_ANON | MAP_PRIVATE, -1, 0);
    if (pages == MAP_FAILED) {
        pp_probe_fail(probe, "mmap=refused");
        return;
    }
    @autoreleasepool {
        id<MTLBuffer> buffer = [device newBufferWithBytesNoCopy:pages
                                                         length:PP_METAL_BYTES
                                                        options:MTLResourceStorageModeShared
                                                    deallocator:nil];
        id<MTLBuffer> other = [device newBufferWithLength:PP_METAL_BYTES
                                                  options:MTLResourceStorageModeShared];
        if (buffer == nil || other == nil) {
            pp_probe_fail(probe, "no_copy_buffer=nil");
        } else {
            check_alias(queue, buffer, other, pages, "own_pages", probe);
        }
    }
    (void)munmap(pages, PP_METAL_BYTES);
}

uint64_t pp_probe_metal_allocated(void) {
    @autoreleasepool {
        return (uint64_t)MTLCopyAllDevices().firstObject.currentAllocatedSize;
    }
}

bool pp_probe_metal_row(uint32_t row, pp_probe_t *probe) {
    @autoreleasepool {
        id<MTLDevice> device = MTLCopyAllDevices().firstObject;
        if (device == nil) {
            pp_probe_fail(probe, "no Metal device");
            return false;
        }
        if (row == PP_PROBE_M1) {
            row_m1(device, probe);
        } else {
            id<MTLCommandQueue> queue = [device newCommandQueue];
            if (queue == nil) {
                pp_probe_fail(probe, "no command queue");
            } else if (row == PP_PROBE_M2) {
                row_m2(device, queue, probe);
            } else {
                row_m3(device, queue, probe);
            }
        }
    }
    return !probe->failed;
}

// NOLINTEND
