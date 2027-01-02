// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The rows about memory, K4, K5 and K7 to K9 (vulkan_probe.h). Old 32-bit games need their memory
// at addresses below 4 GiB, so the map at a chosen address (K7) and its substitute, the import of
// our own pages (K9), matter as much as the plain map (K4).

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#include "vulkan/vulkan_probe_vk.h"

#include <stdio.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include <mach/mach.h>

#define PP_SMALL (64U * 1024U)
#define PP_LARGE (256U * 1024U * 1024U)

// The protection of the page at the address, or -1 when nothing is mapped there.
static int protection(uintptr_t address) {
    vm_address_t start = (vm_address_t)address;
    vm_size_t length = 0;
    vm_region_basic_info_data_64_t info;
    mach_msg_type_number_t count = VM_REGION_BASIC_INFO_COUNT_64;
    mach_port_t object = MACH_PORT_NULL;
    if (vm_region_64(mach_task_self(), &start, &length, VM_REGION_BASIC_INFO_64,
                     (vm_region_info_t)&info, &count, &object) != KERN_SUCCESS ||
        (uintptr_t)start > address) {
        return -1;
    }
    return (int)info.protection;
}

static bool map_plain(pp_probe_t *probe, VkDeviceMemory memory, void **out) {
    return pp_vk_check(probe, pp_vk.vkMapMemory(pp_vk.device, memory, 0U, VK_WHOLE_SIZE, 0U, out),
                       "vkMapMemory");
}

static bool map_twice(pp_probe_t *probe, size_t size, const char *what, bool footprints) {
    const uint64_t before = pp_probe_footprint();
    VkDeviceMemory memory = VK_NULL_HANDLE;
    void *bytes = NULL;
    if (!pp_vk_memory(probe, size, &memory)) {
        return false;
    }
    const uint64_t allocated = pp_probe_footprint();
    if (!map_plain(probe, memory, &bytes)) {
        return false;
    }
    pp_vk_fill(bytes, size, 0x4B340000U);
    const uint64_t written = pp_probe_footprint();
    pp_vk.vkUnmapMemory(pp_vk.device, memory);
    if (!map_plain(probe, memory, &bytes)) {
        return false;
    }
    const bool kept = pp_vk_holds(bytes, size, 0x4B340000U);
    pp_vk.vkUnmapMemory(pp_vk.device, memory);
    pp_vk_release(memory);
    if (footprints) {
        pp_probe_fact(probe, "before_mb=%llu allocated_mb=%llu written_mb=%llu freed_mb=%llu",
                      (unsigned long long)(before >> 20), (unsigned long long)(allocated >> 20),
                      (unsigned long long)(written >> 20),
                      (unsigned long long)(pp_probe_footprint() >> 20));
    }
    if (!kept) {
        pp_probe_fail(probe, "%s=data_lost", what);
        return false;
    }
    pp_probe_fact(probe, "%s=kept", what);
    return true;
}

static void row_k4(pp_probe_t *probe) {
    if (map_twice(probe, PP_SMALL, "64k", false)) {
        (void)map_twice(probe, PP_LARGE, "256m", true);
    }
}

// Copies from one buffer to another and waits.
static bool copy(pp_probe_t *probe, VkCommandBuffer commands, VkBuffer from, VkBuffer to,
                 VkDeviceSize size) {
    if (!pp_vk_begin(probe, commands)) {
        return false;
    }
    const VkBufferCopy region = {0U, 0U, size};
    pp_vk.vkCmdCopyBuffer(commands, from, to, 1U, &region);
    pp_vk_barrier(commands);
    return pp_vk_run(probe, commands, 5U);
}

static void row_k5(pp_probe_t *probe, uint32_t flags) {
    const VkDeviceSize size = 256U * 1024U;
    pp_vk_buffer_t source;
    pp_vk_buffer_t gpu;
    pp_vk_buffer_t target;
    VkCommandBuffer commands = NULL;
    if (!pp_vk_host_buffer(probe, flags, size, 0U, &source) ||
        !pp_vk_device_buffer(probe, size, 0U, &gpu) ||
        !pp_vk_host_buffer(probe, flags, size, 0U, &target) ||
        !pp_vk_commands(probe, 1U, &commands) || !pp_vk_begin(probe, commands)) {
        return;
    }
    const uint32_t word = 0x50414E45U;
    pp_vk.vkCmdFillBuffer(commands, gpu.buffer, 0U, VK_WHOLE_SIZE, word);
    pp_vk_barrier(commands);
    const VkBufferCopy region = {0U, 0U, size};
    pp_vk.vkCmdCopyBuffer(commands, gpu.buffer, target.buffer, 1U, &region);
    pp_vk_barrier(commands);
    if (!pp_vk_run(probe, commands, 5U)) {
        return;
    }
    for (size_t i = 0U; i < size / 4U; i++) {
        if (((const uint32_t *)target.cpu)[i] != word) {
            pp_probe_fail(probe, "gpu_fill=wrong");
            return;
        }
    }
    pp_probe_fact(probe, "gpu_fill=ok");
    // Twice with other words, so that stale memory of the first round cannot pass the second.
    for (uint32_t round = 1U; round <= 2U; round++) {
        const uint32_t seed = 0x5A000000U + (round * 0x1111U);
        pp_vk_fill(source.cpu, size, seed);
        if (!copy(probe, commands, source.buffer, gpu.buffer, size) ||
            !copy(probe, commands, gpu.buffer, target.buffer, size)) {
            return;
        }
        if (!pp_vk_holds(target.cpu, size, seed)) {
            pp_probe_fail(probe, "round%u=wrong", round);
            return;
        }
        pp_probe_fact(probe, "round%u=ok", round);
    }
}

static bool placed_supported(pp_probe_t *probe) {
    if (pp_vk.vkMapMemory2KHR == NULL || pp_vk.vkUnmapMemory2KHR == NULL ||
        pp_vk.placed_alignment == 0U) {
        pp_probe_fail(probe, "map_memory_placed=none");
        return false;
    }
    return true;
}

static bool map_placed(pp_probe_t *probe, VkDeviceMemory memory, void *at, void **out) {
    const VkMemoryMapPlacedInfoEXT placed = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_MAP_PLACED_INFO_EXT,
        .pPlacedAddress = at,
    };
    const VkMemoryMapInfoKHR info = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_MAP_INFO_KHR,
        .pNext = &placed,
        .flags = VK_MEMORY_MAP_PLACED_BIT_EXT,
        .memory = memory,
        .size = VK_WHOLE_SIZE,
    };
    *out = NULL;
    return pp_vk_check(probe, pp_vk.vkMapMemory2KHR(pp_vk.device, &info, out), "vkMapMemory2KHR");
}

static bool unmap_reserve(pp_probe_t *probe, VkDeviceMemory memory) {
    const VkMemoryUnmapInfoKHR info = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_UNMAP_INFO_KHR,
        .flags = VK_MEMORY_UNMAP_RESERVE_BIT_EXT,
        .memory = memory,
    };
    return pp_vk_check(probe, pp_vk.vkUnmapMemory2KHR(pp_vk.device, &info), "vkUnmapMemory2KHR");
}

typedef struct placed_t {
    VkDeviceMemory memory;
    VkBuffer buffer;
    pp_vk_buffer_t source;
    pp_vk_buffer_t target;
    VkCommandBuffer commands;
} placed_t;

static bool placed_objects(pp_probe_t *probe, uint32_t flags, placed_t *out) {
    const VkBufferCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
        .size = PP_SMALL,
        .usage = VK_BUFFER_USAGE_TRANSFER_SRC_BIT | VK_BUFFER_USAGE_TRANSFER_DST_BIT,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateBuffer(pp_vk.device, &info, NULL, &out->buffer),
                     "vkCreateBuffer")) {
        return false;
    }
    pp_vk_keep(PP_VK_BUFFER, out->buffer, 0U);
    return pp_vk_memory(probe, PP_SMALL, &out->memory) &&
           pp_vk_check(probe, pp_vk.vkBindBufferMemory(pp_vk.device, out->buffer, out->memory, 0U),
                       "vkBindBufferMemory") &&
           pp_vk_host_buffer(probe, flags, PP_SMALL, 0U, &out->source) &&
           pp_vk_host_buffer(probe, flags, PP_SMALL, 0U, &out->target) &&
           pp_vk_commands(probe, 1U, &out->commands);
}

// A neighbour page of the mapping: our own memory with a pattern, or NULL outside the reservation.
static bool set_neighbour(pp_probe_t *probe, uint8_t *page, size_t size) {
    if (mmap(page, size, PROT_READ | PROT_WRITE, MAP_ANON | MAP_PRIVATE | MAP_FIXED, -1, 0) ==
        MAP_FAILED) {
        pp_probe_fail(probe, "neighbour=refused");
        return false;
    }
    pp_vk_fill(page, size, 0x4E454947U);
    return true;
}

// One site: map, data both ways through the GPU, unmap with reserve, protections and neighbours.
static bool site(pp_probe_t *probe, const placed_t *objects, uint8_t *at, const char *what,
                 size_t page) {
    uint8_t *const before = at - page;
    uint8_t *const after = at + PP_SMALL;
    void *bytes = NULL;
    if (!set_neighbour(probe, before, page) || !set_neighbour(probe, after, page) ||
        !map_placed(probe, objects->memory, at, &bytes)) {
        return false;
    }
    if (bytes != (void *)at) {
        pp_probe_fail(probe, "%s=another_address", what);
        return false;
    }
    const int mapped = protection((uintptr_t)at);
    const int mapped_end = protection((uintptr_t)at + PP_SMALL - 1U);
    const int wanted = VM_PROT_READ | VM_PROT_WRITE;
    if (mapped < 0 || (mapped & wanted) != wanted || mapped_end < 0 ||
        (mapped_end & wanted) != wanted) {
        pp_probe_fail(probe, "%s=not_readable_and_writable(%d,%d)", what, mapped, mapped_end);
        return false;
    }
    pp_vk_fill(bytes, PP_SMALL, 0x70000001U);
    if (!copy(probe, objects->commands, objects->buffer, objects->target.buffer, PP_SMALL)) {
        return false;
    }
    if (!pp_vk_holds(objects->target.cpu, PP_SMALL, 0x70000001U)) {
        pp_probe_fail(probe, "%s=gpu_read_wrong", what);
        return false;
    }
    pp_vk_fill(objects->source.cpu, PP_SMALL, 0x70000002U);
    if (!copy(probe, objects->commands, objects->source.buffer, objects->buffer, PP_SMALL)) {
        return false;
    }
    if (!pp_vk_holds(bytes, PP_SMALL, 0x70000002U)) {
        pp_probe_fail(probe, "%s=gpu_write_not_seen", what);
        return false;
    }
    if (!unmap_reserve(probe, objects->memory)) {
        return false;
    }
    const int gone = protection((uintptr_t)at);
    const int gone_end = protection((uintptr_t)at + PP_SMALL - 1U);
    if (gone != VM_PROT_NONE || gone_end != VM_PROT_NONE) {
        pp_probe_fail(probe, "%s=after_unmap_not_reserved(%d,%d)", what, gone, gone_end);
        return false;
    }
    const int first = protection((uintptr_t)before);
    const int second = protection((uintptr_t)after);
    if (first != wanted || second != wanted || !pp_vk_holds(before, page, 0x4E454947U) ||
        !pp_vk_holds(after, page, 0x4E454947U)) {
        pp_probe_fail(probe, "%s=neighbours_touched", what);
        return false;
    }
    pp_probe_fact(probe, "%s=ok", what);
    return true;
}

static void rounds(pp_probe_t *probe, const placed_t *objects, uint8_t *at) {
    const uint64_t before = pp_probe_footprint();
    for (uint32_t i = 0U; i < 500U; i++) {
        void *bytes = NULL;
        if (!map_placed(probe, objects->memory, at, &bytes) || bytes != (void *)at) {
            pp_probe_fail(probe, "round=%u", i);
            return;
        }
        pp_vk_fill(bytes, PP_SMALL, i);
        if (i % 50U == 0U) {
            if (!copy(probe, objects->commands, objects->buffer, objects->target.buffer,
                      PP_SMALL)) {
                return;
            }
            if (!pp_vk_holds(objects->target.cpu, PP_SMALL, i)) {
                pp_probe_fail(probe, "round=%u_wrong", i);
                return;
            }
        }
        if (!unmap_reserve(probe, objects->memory)) {
            return;
        }
    }
    pp_probe_fact(probe, "rounds=500 footprint_before_mb=%llu after_mb=%llu",
                  (unsigned long long)(before >> 20),
                  (unsigned long long)(pp_probe_footprint() >> 20));
}

static void row_k7(pp_probe_t *probe, uint32_t flags) {
    if (!placed_supported(probe)) {
        return;
    }
    const size_t page = (size_t)getpagesize();
    size_t length = (size_t)4U * 1024U * 1024U * 1024U;
    // A guard page at each end: the sites at the start and the end have neighbours too.
    uint8_t *base = mmap(NULL, length + (2U * page), PROT_NONE, MAP_ANON | MAP_PRIVATE, -1, 0);
    if (base == MAP_FAILED) {
        length = (size_t)256U * 1024U * 1024U;
        base = mmap(NULL, length + (2U * page), PROT_NONE, MAP_ANON | MAP_PRIVATE, -1, 0);
    }
    if (base == MAP_FAILED) {
        pp_probe_fail(probe, "reservation=refused");
        return;
    }
    // Noted first, so that it goes after the memory that is mapped into it.
    pp_vk_keep(PP_VK_PAGES, base, length + (2U * page));
    pp_probe_fact(probe, "reserved_mb=%llu alignment=%llu", (unsigned long long)(length >> 20),
                  (unsigned long long)pp_vk.placed_alignment);
    placed_t objects;
    memset(&objects, 0, sizeof objects);
    if (!placed_objects(probe, flags, &objects)) {
        return;
    }
    const size_t alignment =
        (size_t)pp_vk.placed_alignment > page ? (size_t)pp_vk.placed_alignment : page;
    uint8_t *const inside = base + page;
    uint8_t *const first =
        (uint8_t *)(((uintptr_t)inside + alignment - 1U) / alignment * alignment);
    uint8_t *const middle = first + (length / 2U / alignment * alignment);
    uint8_t *const last =
        (uint8_t *)(((uintptr_t)inside + length - PP_SMALL) / alignment * alignment);
    if (site(probe, &objects, first, "start", page) &&
        site(probe, &objects, middle, "middle", page) && site(probe, &objects, last, "end", page)) {
        rounds(probe, &objects, middle);
    }
}

// K8, which the specification does not allow: a size that is no whole number of pages. It only
// measures how much of the address space such a map takes.
static void row_k8(pp_probe_t *probe) {
    if (!placed_supported(probe)) {
        return;
    }
    const size_t page = (size_t)getpagesize();
    const size_t length = (size_t)8U * 1024U * 1024U;
    uint8_t *const region = pp_vk_pages(probe, length);
    if (region == NULL) {
        return;
    }
    uint8_t *const at = region + ((size_t)2U * 1024U * 1024U);
    static const size_t sizes[] = {5000U, 20000U, 1048577U};
    for (size_t n = 0U; n < sizeof sizes / sizeof sizes[0]; n++) {
        if (mmap(region, length, PROT_READ | PROT_WRITE, MAP_ANON | MAP_PRIVATE | MAP_FIXED, -1,
                 0) == MAP_FAILED) {
            pp_probe_fail(probe, "mmap=refused");
            return;
        }
        pp_vk_fill(region, length, 0x4B380000U);
        VkDeviceMemory memory = VK_NULL_HANDLE;
        void *bytes = NULL;
        if (!pp_vk_memory(probe, sizes[n], &memory) || !map_placed(probe, memory, at, &bytes)) {
            return;
        }
        if (bytes != (void *)at) {
            pp_probe_fail(probe, "size%zu=another_address", sizes[n]);
            return;
        }
        size_t replaced = 0U;
        const uint32_t *const words = (const uint32_t *)region;
        for (size_t offset = (size_t)(at - region); offset < length; offset += page) {
            bool same = true;
            for (size_t i = offset / 4U; i < (offset + page) / 4U; i++) {
                same = same && words[i] == (((uint32_t)i * 0x9E3779B1U) ^ 0x4B380000U);
            }
            if (same) {
                break;
            }
            replaced += page;
        }
        const bool before_kept = pp_vk_holds(region, (size_t)(at - region), 0x4B380000U);
        if (!unmap_reserve(probe, memory)) {
            return;
        }
        size_t reserved = 0U;
        while (reserved < length / 2U && protection((uintptr_t)at + reserved) == VM_PROT_NONE) {
            reserved += page;
        }
        pp_vk_release(memory);
        pp_probe_fact(probe, "size%zu=replaced_%zu_reserved_%zu%s", sizes[n], replaced, reserved,
                      before_kept ? "" : "_and_before");
    }
}

static void row_k9(pp_probe_t *probe) {
    // The driver does not look whether Metal returned a buffer, so a refusal would end the app.
    static pp_probe_t metal;
    memset(&metal, 0, sizeof metal);
    if (!pp_probe_metal_row(PP_PROBE_M3, &metal)) {
        pp_probe_skip(probe, "Metal refuses a buffer without a copy: %s", metal.facts);
        return;
    }
    pp_vk_buffer_t source;
    pp_vk_buffer_t gpu;
    pp_vk_buffer_t target;
    VkCommandBuffer commands = NULL;
    if (!pp_vk_import_buffer(probe, PP_SMALL, 0U, &source) ||
        !pp_vk_device_buffer(probe, PP_SMALL, 0U, &gpu) ||
        !pp_vk_import_buffer(probe, PP_SMALL, 0U, &target) ||
        !pp_vk_commands(probe, 1U, &commands)) {
        return;
    }
    pp_vk_fill(source.cpu, PP_SMALL, 0x4B390000U);
    if (!copy(probe, commands, source.buffer, gpu.buffer, PP_SMALL) ||
        !copy(probe, commands, gpu.buffer, target.buffer, PP_SMALL)) {
        return;
    }
    if (!pp_vk_holds(target.cpu, PP_SMALL, 0x4B390000U)) {
        pp_probe_fail(probe, "import_copy=wrong");
        return;
    }
    pp_probe_fact(probe, "import_copy=ok");
}

void pp_vk_row_memory(pp_probe_t *probe, uint32_t row, uint32_t flags) {
    switch (row) {
    case PP_PROBE_K4:
        row_k4(probe);
        break;
    case PP_PROBE_K5:
        row_k5(probe, flags);
        break;
    case PP_PROBE_K7:
        row_k7(probe, flags);
        break;
    case PP_PROBE_K8:
        row_k8(probe);
        break;
    case PP_PROBE_K9:
        row_k9(probe);
        break;
    default:
        break;
    }
}

// NOLINTEND
