// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Vulkan side of the probe: the driver that is open, and what the rows make with it. Every
// object that a row makes is noted and destroyed when the row ends, so that a row can return at
// its first failure.

#ifndef PANEPORT_HOST_VULKAN_PROBE_VK_H
#define PANEPORT_HOST_VULKAN_PROBE_VK_H

#define VK_NO_PROTOTYPES
#include <vulkan/vulkan_core.h>

#include "vulkan/vulkan_probe_internal.h"

#define PP_VK_SECONDS(n) ((uint64_t)(n) * 1000000000ULL)

#define PP_VK_INSTANCE_FUNCTIONS(X)                                                                \
    X(vkDestroyInstance)                                                                           \
    X(vkEnumeratePhysicalDevices)                                                                  \
    X(vkEnumerateDeviceExtensionProperties)                                                        \
    X(vkGetPhysicalDeviceProperties2)                                                              \
    X(vkGetPhysicalDeviceFeatures2)                                                                \
    X(vkGetPhysicalDeviceMemoryProperties)                                                         \
    X(vkGetPhysicalDeviceQueueFamilyProperties)                                                    \
    X(vkCreateDevice)                                                                              \
    X(vkGetDeviceProcAddr)

#define PP_VK_DEVICE_FUNCTIONS(X)                                                                  \
    X(vkDestroyDevice)                                                                             \
    X(vkGetDeviceQueue)                                                                            \
    X(vkQueueSubmit2)                                                                              \
    X(vkAllocateMemory)                                                                            \
    X(vkFreeMemory)                                                                                \
    X(vkMapMemory)                                                                                 \
    X(vkUnmapMemory)                                                                               \
    X(vkCreateBuffer)                                                                              \
    X(vkDestroyBuffer)                                                                             \
    X(vkGetBufferMemoryRequirements)                                                               \
    X(vkBindBufferMemory)                                                                          \
    X(vkCreateImage)                                                                               \
    X(vkDestroyImage)                                                                              \
    X(vkGetImageMemoryRequirements)                                                                \
    X(vkBindImageMemory)                                                                           \
    X(vkCreateImageView)                                                                           \
    X(vkDestroyImageView)                                                                          \
    X(vkCreateSampler)                                                                             \
    X(vkDestroySampler)                                                                            \
    X(vkCreateShaderModule)                                                                        \
    X(vkDestroyShaderModule)                                                                       \
    X(vkCreateDescriptorSetLayout)                                                                 \
    X(vkDestroyDescriptorSetLayout)                                                                \
    X(vkCreatePipelineLayout)                                                                      \
    X(vkDestroyPipelineLayout)                                                                     \
    X(vkCreateGraphicsPipelines)                                                                   \
    X(vkDestroyPipeline)                                                                           \
    X(vkCreateDescriptorPool)                                                                      \
    X(vkDestroyDescriptorPool)                                                                     \
    X(vkAllocateDescriptorSets)                                                                    \
    X(vkUpdateDescriptorSets)                                                                      \
    X(vkCreateCommandPool)                                                                         \
    X(vkDestroyCommandPool)                                                                        \
    X(vkAllocateCommandBuffers)                                                                    \
    X(vkBeginCommandBuffer)                                                                        \
    X(vkEndCommandBuffer)                                                                          \
    X(vkCreateFence)                                                                               \
    X(vkDestroyFence)                                                                              \
    X(vkResetFences)                                                                               \
    X(vkWaitForFences)                                                                             \
    X(vkCreateQueryPool)                                                                           \
    X(vkDestroyQueryPool)                                                                          \
    X(vkGetQueryPoolResults)                                                                       \
    X(vkCmdResetQueryPool)                                                                         \
    X(vkCmdWriteTimestamp2)                                                                        \
    X(vkCmdPipelineBarrier2)                                                                       \
    X(vkCmdFillBuffer)                                                                             \
    X(vkCmdCopyBuffer)                                                                             \
    X(vkCmdCopyBufferToImage)                                                                      \
    X(vkCmdCopyImageToBuffer)                                                                      \
    X(vkCmdBeginRendering)                                                                         \
    X(vkCmdEndRendering)                                                                           \
    X(vkCmdBindPipeline)                                                                           \
    X(vkCmdBindDescriptorSets)                                                                     \
    X(vkCmdBindVertexBuffers)                                                                      \
    X(vkCmdPushConstants)                                                                          \
    X(vkCmdSetViewport)                                                                            \
    X(vkCmdSetScissor)                                                                             \
    X(vkCmdDraw)

// Those of extensions, which a driver may not have: each row that needs one looks.
#define PP_VK_OPTIONAL_FUNCTIONS(X)                                                                \
    X(vkMapMemory2KHR)                                                                             \
    X(vkUnmapMemory2KHR)                                                                           \
    X(vkGetMemoryHostPointerPropertiesEXT)

#define PP_VK_MEMBER(name) PFN_##name name;

typedef struct pp_vk_t {
    char library[1024];
    void *handle;
    PFN_vkGetInstanceProcAddr get;
    VkInstance instance;
    VkDebugUtilsMessengerEXT messenger;
    VkPhysicalDevice physical;
    VkDevice device;
    VkQueue queue;
    uint32_t family;
    uint32_t timestamp_bits;
    float timestamp_period;
    VkDeviceSize placed_alignment;
    VkDeviceSize import_alignment;
    VkPhysicalDeviceMemoryProperties memory;
    // The device is lost or hangs: nothing of it is destroyed any more.
    bool lost;
    // A lost device was left behind, so the instance that owns it is not destroyed either.
    bool abandoned;
    PP_VK_INSTANCE_FUNCTIONS(PP_VK_MEMBER)
    PP_VK_DEVICE_FUNCTIONS(PP_VK_MEMBER)
    PP_VK_OPTIONAL_FUNCTIONS(PP_VK_MEMBER)
} pp_vk_t;

extern pp_vk_t pp_vk;

typedef enum pp_vk_kind_t {
    PP_VK_PAGES,
    PP_VK_MEMORY,
    PP_VK_BUFFER,
    PP_VK_IMAGE,
    PP_VK_VIEW,
    PP_VK_SAMPLER,
    PP_VK_SHADER,
    PP_VK_SET_LAYOUT,
    PP_VK_PIPELINE_LAYOUT,
    PP_VK_PIPELINE,
    PP_VK_DESCRIPTOR_POOL,
    PP_VK_COMMAND_POOL,
    PP_VK_FENCE,
    PP_VK_QUERY_POOL,
} pp_vk_kind_t;

// Notes an object for the end of the row. size is used for pages alone.
void pp_vk_keep(pp_vk_kind_t kind, void *object, size_t size);

// Destroys one noted object now.
void pp_vk_release(void *object);

const char *pp_vk_result_name(VkResult result);

// False, with the call and the result in the line, unless result is VK_SUCCESS.
bool pp_vk_check(pp_probe_t *probe, VkResult result, const char *call);

// Anonymous read and write pages of our own, noted; NULL with the failure in the line.
void *pp_vk_pages(pp_probe_t *probe, size_t size);

// Words that differ from each other, so that a shifted or stale copy cannot pass.
void pp_vk_fill(void *bytes, size_t size, uint32_t seed);
bool pp_vk_holds(const void *bytes, size_t size, uint32_t seed);

typedef struct pp_vk_buffer_t {
    VkBuffer buffer;
    VkDeviceMemory memory;
    // NULL for a buffer that the CPU does not reach.
    void *cpu;
} pp_vk_buffer_t;

// A buffer of the usage and for transfers, that only the GPU reaches.
bool pp_vk_device_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                         pp_vk_buffer_t *out);

// A buffer that the CPU reaches too: by a plain map, or by imported pages when a plain map fails
// or flags forbid it.
bool pp_vk_host_buffer(pp_probe_t *probe, uint32_t flags, VkDeviceSize size,
                       VkBufferUsageFlags usage, pp_vk_buffer_t *out);

// A buffer on pages of our own.
bool pp_vk_import_buffer(pp_probe_t *probe, VkDeviceSize size, VkBufferUsageFlags usage,
                         pp_vk_buffer_t *out);

// A memory of the first type, for a row that maps it itself.
bool pp_vk_memory(pp_probe_t *probe, VkDeviceSize size, VkDeviceMemory *out);

typedef struct pp_vk_image_t {
    VkImage image;
    VkImageView view;
} pp_vk_image_t;

bool pp_vk_image(pp_probe_t *probe, uint32_t width, uint32_t height, VkFormat format,
                 VkImageUsageFlags usage, pp_vk_image_t *out);

// A command pool with count command buffers.
bool pp_vk_commands(pp_probe_t *probe, uint32_t count, VkCommandBuffer *out);
bool pp_vk_begin(pp_probe_t *probe, VkCommandBuffer commands);
bool pp_vk_fence(pp_probe_t *probe, VkFence *out);
bool pp_vk_submit(pp_probe_t *probe, VkCommandBuffer commands, VkFence fence);
bool pp_vk_wait(pp_probe_t *probe, VkFence fence, uint32_t seconds);
// Ends, submits and waits.
bool pp_vk_run(pp_probe_t *probe, VkCommandBuffer commands, uint32_t seconds);

// Everything before is done and visible to everything after, the CPU included.
void pp_vk_barrier(VkCommandBuffer commands);
void pp_vk_transition(VkCommandBuffer commands, VkImage image, VkImageAspectFlags aspect,
                      VkImageLayout from, VkImageLayout to);

// The device of the library, made when it is missing; false with "no device" in the line.
bool pp_vk_ready(pp_probe_t *probe, const char *library);

// The rows.
void pp_vk_row_memory(pp_probe_t *probe, uint32_t row, uint32_t flags);
void pp_vk_row_render(pp_probe_t *probe, uint32_t row, uint32_t flags);

#endif // PANEPORT_HOST_VULKAN_PROBE_VK_H
