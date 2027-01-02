// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the probe's rows make with the device: memory, buffers, images and command buffers. Each is
// noted, and destroyed when the row ends (vulkan_probe_vk.h).

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#include "vulkan/vulkan_probe_vk.h"

#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

void *pp_vk_pages(pp_probe_t *probe, size_t size) {
    void *pages = mmap(NULL, size, PROT_READ | PROT_WRITE, MAP_ANON | MAP_PRIVATE, -1, 0);
    if (pages == MAP_FAILED) {
        pp_probe_fail(probe, "mmap=refused");
        return NULL;
    }
    pp_vk_keep(PP_VK_PAGES, pages, size);
    return pages;
}

void pp_vk_fill(void *bytes, size_t size, uint32_t seed) {
    uint32_t *const words = bytes;
    for (size_t i = 0U; i < size / 4U; i++) {
        words[i] = ((uint32_t)i * 0x9E3779B1U) ^ seed;
    }
}

bool pp_vk_holds(const void *bytes, size_t size, uint32_t seed) {
    const uint32_t *const words = bytes;
    for (size_t i = 0U; i < size / 4U; i++) {
        if (words[i] != (((uint32_t)i * 0x9E3779B1U) ^ seed)) {
            return false;
        }
    }
    return true;
}

static uint32_t memory_type(uint32_t bits, VkMemoryPropertyFlags wanted) {
    for (uint32_t i = 0U; i < pp_vk.memory.memoryTypeCount; i++) {
        if ((bits & (1U << i)) != 0U &&
            (pp_vk.memory.memoryTypes[i].propertyFlags & wanted) == wanted) {
            return i;
        }
    }
    return 0U;
}

static bool allocate(pp_probe_t *probe, VkDeviceSize size, uint32_t bits,
                     VkMemoryPropertyFlags wanted, const void *next, VkDeviceMemory *out) {
    const VkMemoryAllocateInfo info = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
        .pNext = next,
        .allocationSize = size,
        .memoryTypeIndex = memory_type(bits, wanted),
    };
    if (!pp_vk_check(probe, pp_vk.vkAllocateMemory(pp_vk.device, &info, NULL, out),
                     "vkAllocateMemory")) {
        return false;
    }
    pp_vk_keep(PP_VK_MEMORY, *out, 0U);
    return true;
}

bool pp_vk_memory(pp_probe_t *probe, VkDeviceSize size, VkDeviceMemory *out) {
    return allocate(probe, size, ~0U,
                    VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                    NULL, out);
}

static bool make_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                        const void *next, VkBuffer *out) {
    const VkBufferCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
        .pNext = next,
        .size = size,
        .usage = usage | VK_BUFFER_USAGE_TRANSFER_SRC_BIT | VK_BUFFER_USAGE_TRANSFER_DST_BIT,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateBuffer(pp_vk.device, &info, NULL, out),
                     "vkCreateBuffer")) {
        return false;
    }
    pp_vk_keep(PP_VK_BUFFER, *out, 0U);
    return true;
}

static bool bound_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                         VkMemoryPropertyFlags wanted, pp_vk_buffer_t *out) {
    memset(out, 0, sizeof *out);
    if (!make_buffer(probe, size, usage, NULL, &out->buffer)) {
        return false;
    }
    VkMemoryRequirements need;
    pp_vk.vkGetBufferMemoryRequirements(pp_vk.device, out->buffer, &need);
    return allocate(probe, need.size, need.memoryTypeBits, wanted, NULL, &out->memory) &&
           pp_vk_check(probe, pp_vk.vkBindBufferMemory(pp_vk.device, out->buffer, out->memory, 0U),
                       "vkBindBufferMemory");
}

bool pp_vk_device_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                         pp_vk_buffer_t *out) {
    return bound_buffer(probe, size, usage, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, out);
}

bool pp_vk_import_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                         pp_vk_buffer_t *out) {
    memset(out, 0, sizeof *out);
    if (pp_vk.vkGetMemoryHostPointerPropertiesEXT == NULL) {
        pp_probe_fail(probe, "external_memory_host=none");
        return false;
    }
    VkDeviceSize alignment = (VkDeviceSize)getpagesize();
    if (pp_vk.import_alignment > alignment) {
        alignment = pp_vk.import_alignment;
    }
    const VkDeviceSize length = (size + alignment - 1U) / alignment * alignment;
    void *const pages = pp_vk_pages(probe, (size_t)length);
    if (pages == NULL) {
        return false;
    }
    const VkExternalMemoryBufferCreateInfo external = {
        .sType = VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_BUFFER_CREATE_INFO,
        .handleTypes = VK_EXTERNAL_MEMORY_HANDLE_TYPE_HOST_ALLOCATION_BIT_EXT,
    };
    VkMemoryHostPointerPropertiesEXT properties = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_HOST_POINTER_PROPERTIES_EXT,
    };
    if (!make_buffer(probe, length, usage, &external, &out->buffer) ||
        !pp_vk_check(probe,
                     pp_vk.vkGetMemoryHostPointerPropertiesEXT(
                         pp_vk.device, VK_EXTERNAL_MEMORY_HANDLE_TYPE_HOST_ALLOCATION_BIT_EXT,
                         pages, &properties),
                     "vkGetMemoryHostPointerPropertiesEXT")) {
        return false;
    }
    const VkImportMemoryHostPointerInfoEXT import = {
        .sType = VK_STRUCTURE_TYPE_IMPORT_MEMORY_HOST_POINTER_INFO_EXT,
        .handleType = VK_EXTERNAL_MEMORY_HANDLE_TYPE_HOST_ALLOCATION_BIT_EXT,
        .pHostPointer = pages,
    };
    VkMemoryRequirements need;
    pp_vk.vkGetBufferMemoryRequirements(pp_vk.device, out->buffer, &need);
    if (!allocate(probe, length, need.memoryTypeBits & properties.memoryTypeBits, 0U, &import,
                  &out->memory) ||
        !pp_vk_check(probe, pp_vk.vkBindBufferMemory(pp_vk.device, out->buffer, out->memory, 0U),
                     "vkBindBufferMemory")) {
        return false;
    }
    out->cpu = pages;
    return true;
}

bool pp_vk_host_buffer(pp_probe_t *probe, uint32_t flags, VkDeviceSize size,
                       VkBufferUsageFlags usage, pp_vk_buffer_t *out) {
    if ((flags & PP_PROBE_FLAG_NO_PLAIN_MAP) == 0U) {
        if (!bound_buffer(
                probe, size, usage,
                VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT, out)) {
            return false;
        }
        const VkResult result =
            pp_vk.vkMapMemory(pp_vk.device, out->memory, 0U, VK_WHOLE_SIZE, 0U, &out->cpu);
        if (result == VK_SUCCESS) {
            return true;
        }
        // The row is about something else than the map, so it reads another way (K4 judges maps).
        pp_probe_fact(probe, "plain_map=%s", pp_vk_result_name(result));
        pp_vk_release(out->buffer);
        pp_vk_release(out->memory);
    }
    pp_probe_fact(probe, "read=import");
    return pp_vk_import_buffer(probe, size, usage, out);
}

bool pp_vk_image(pp_probe_t *probe, uint32_t width, uint32_t height, VkFormat format,
                 VkImageUsageFlags usage, pp_vk_image_t *out) {
    const VkImageCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
        .imageType = VK_IMAGE_TYPE_2D,
        .format = format,
        .extent = {width, height, 1U},
        .mipLevels = 1U,
        .arrayLayers = 1U,
        .samples = VK_SAMPLE_COUNT_1_BIT,
        .tiling = VK_IMAGE_TILING_OPTIMAL,
        .usage = usage,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateImage(pp_vk.device, &info, NULL, &out->image),
                     "vkCreateImage")) {
        return false;
    }
    pp_vk_keep(PP_VK_IMAGE, out->image, 0U);
    VkMemoryRequirements need;
    pp_vk.vkGetImageMemoryRequirements(pp_vk.device, out->image, &need);
    VkDeviceMemory memory = VK_NULL_HANDLE;
    if (!allocate(probe, need.size, need.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, NULL,
                  &memory) ||
        !pp_vk_check(probe, pp_vk.vkBindImageMemory(pp_vk.device, out->image, memory, 0U),
                     "vkBindImageMemory")) {
        return false;
    }
    const VkImageViewCreateInfo view = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
        .image = out->image,
        .viewType = VK_IMAGE_VIEW_TYPE_2D,
        .format = format,
        .subresourceRange = {format == VK_FORMAT_D32_SFLOAT ? VK_IMAGE_ASPECT_DEPTH_BIT
                                                            : VK_IMAGE_ASPECT_COLOR_BIT,
                             0U, 1U, 0U, 1U},
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateImageView(pp_vk.device, &view, NULL, &out->view),
                     "vkCreateImageView")) {
        return false;
    }
    pp_vk_keep(PP_VK_VIEW, out->view, 0U);
    return true;
}

bool pp_vk_commands(pp_probe_t *probe, uint32_t count, VkCommandBuffer *out) {
    const VkCommandPoolCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
        .flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
        .queueFamilyIndex = pp_vk.family,
    };
    VkCommandPool pool = VK_NULL_HANDLE;
    if (!pp_vk_check(probe, pp_vk.vkCreateCommandPool(pp_vk.device, &info, NULL, &pool),
                     "vkCreateCommandPool")) {
        return false;
    }
    pp_vk_keep(PP_VK_COMMAND_POOL, pool, 0U);
    const VkCommandBufferAllocateInfo buffers = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
        .commandPool = pool,
        .level = VK_COMMAND_BUFFER_LEVEL_PRIMARY,
        .commandBufferCount = count,
    };
    return pp_vk_check(probe, pp_vk.vkAllocateCommandBuffers(pp_vk.device, &buffers, out),
                       "vkAllocateCommandBuffers");
}

bool pp_vk_begin(pp_probe_t *probe, VkCommandBuffer commands) {
    const VkCommandBufferBeginInfo info = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
        .flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT,
    };
    return pp_vk_check(probe, pp_vk.vkBeginCommandBuffer(commands, &info), "vkBeginCommandBuffer");
}

bool pp_vk_fence(pp_probe_t *probe, VkFence *out) {
    const VkFenceCreateInfo info = {.sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO};
    if (!pp_vk_check(probe, pp_vk.vkCreateFence(pp_vk.device, &info, NULL, out), "vkCreateFence")) {
        return false;
    }
    pp_vk_keep(PP_VK_FENCE, *out, 0U);
    return true;
}

bool pp_vk_submit(pp_probe_t *probe, VkCommandBuffer commands, VkFence fence) {
    const VkCommandBufferSubmitInfo buffer = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_SUBMIT_INFO,
        .commandBuffer = commands,
    };
    const VkSubmitInfo2 submit = {
        .sType = VK_STRUCTURE_TYPE_SUBMIT_INFO_2,
        .commandBufferInfoCount = 1U,
        .pCommandBufferInfos = &buffer,
    };
    return pp_vk_check(probe, pp_vk.vkQueueSubmit2(pp_vk.queue, 1U, &submit, fence),
                       "vkQueueSubmit2");
}

bool pp_vk_wait(pp_probe_t *probe, VkFence fence, uint32_t seconds) {
    const VkResult result =
        pp_vk.vkWaitForFences(pp_vk.device, 1U, &fence, VK_TRUE, PP_VK_SECONDS(seconds));
    if (result == VK_TIMEOUT) {
        // The work may still run: nothing of this device is safe to destroy.
        pp_vk.lost = true;
    }
    return pp_vk_check(probe, result, "vkWaitForFences") &&
           pp_vk_check(probe, pp_vk.vkResetFences(pp_vk.device, 1U, &fence), "vkResetFences");
}

bool pp_vk_run(pp_probe_t *probe, VkCommandBuffer commands, uint32_t seconds) {
    VkFence fence = VK_NULL_HANDLE;
    if (!pp_vk_check(probe, pp_vk.vkEndCommandBuffer(commands), "vkEndCommandBuffer") ||
        !pp_vk_fence(probe, &fence) || !pp_vk_submit(probe, commands, fence) ||
        !pp_vk_wait(probe, fence, seconds)) {
        return false;
    }
    pp_vk_release(fence);
    return true;
}

void pp_vk_barrier(VkCommandBuffer commands) {
    const VkMemoryBarrier2 barrier = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER_2,
        .srcStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
        .srcAccessMask = VK_ACCESS_2_MEMORY_WRITE_BIT,
        .dstStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT | VK_PIPELINE_STAGE_2_HOST_BIT,
        .dstAccessMask =
            VK_ACCESS_2_MEMORY_READ_BIT | VK_ACCESS_2_MEMORY_WRITE_BIT | VK_ACCESS_2_HOST_READ_BIT,
    };
    const VkDependencyInfo dependency = {
        .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
        .memoryBarrierCount = 1U,
        .pMemoryBarriers = &barrier,
    };
    pp_vk.vkCmdPipelineBarrier2(commands, &dependency);
}

void pp_vk_transition(VkCommandBuffer commands, VkImage image, VkImageAspectFlags aspect,
                      VkImageLayout from, VkImageLayout to) {
    const VkImageMemoryBarrier2 barrier = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
        .srcStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
        .srcAccessMask = VK_ACCESS_2_MEMORY_WRITE_BIT,
        .dstStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
        .dstAccessMask = VK_ACCESS_2_MEMORY_READ_BIT | VK_ACCESS_2_MEMORY_WRITE_BIT,
        .oldLayout = from,
        .newLayout = to,
        .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .image = image,
        .subresourceRange = {aspect, 0U, 1U, 0U, 1U},
    };
    const VkDependencyInfo dependency = {
        .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
        .imageMemoryBarrierCount = 1U,
        .pImageMemoryBarriers = &barrier,
    };
    pp_vk.vkCmdPipelineBarrier2(commands, &dependency);
}

// NOLINTEND
