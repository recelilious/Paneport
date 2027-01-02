// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The rows that draw, all off screen (vulkan_probe.h): K6, one picture with a depth test; K10,
// what a new pipeline costs in time and memory; K11, a scene of the size that an old game draws.

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#include "vulkan/vulkan_probe_vk.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <malloc/malloc.h>
#include <unistd.h>

#include "vulkan_probe_shaders.h"

#define PP_COLOR VK_FORMAT_R8G8B8A8_UNORM
#define PP_DEPTH VK_FORMAT_D32_SFLOAT
#define PP_TARGET_USAGE (VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT)

static bool shader(pp_probe_t *probe, const uint32_t *code, size_t size, VkShaderModule *out) {
    const VkShaderModuleCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
        .codeSize = size,
        .pCode = code,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateShaderModule(pp_vk.device, &info, NULL, out),
                     "vkCreateShaderModule")) {
        return false;
    }
    pp_vk_keep(PP_VK_SHADER, *out, 0U);
    return true;
}

static bool layouts(pp_probe_t *probe, const VkDescriptorSetLayoutBinding *bindings, uint32_t count,
                    uint32_t push_bytes, VkDescriptorSetLayout *set, VkPipelineLayout *layout) {
    if (set != NULL) {
        const VkDescriptorSetLayoutCreateInfo info = {
            .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
            .bindingCount = count,
            .pBindings = bindings,
        };
        if (!pp_vk_check(probe, pp_vk.vkCreateDescriptorSetLayout(pp_vk.device, &info, NULL, set),
                         "vkCreateDescriptorSetLayout")) {
            return false;
        }
        pp_vk_keep(PP_VK_SET_LAYOUT, *set, 0U);
    }
    const VkPushConstantRange push = {VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT, 0U,
                                      push_bytes};
    const VkPipelineLayoutCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
        .setLayoutCount = set != NULL ? 1U : 0U,
        .pSetLayouts = set,
        .pushConstantRangeCount = push_bytes > 0U ? 1U : 0U,
        .pPushConstantRanges = &push,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreatePipelineLayout(pp_vk.device, &info, NULL, layout),
                     "vkCreatePipelineLayout")) {
        return false;
    }
    pp_vk_keep(PP_VK_PIPELINE_LAYOUT, *layout, 0U);
    return true;
}

typedef struct pipeline_t {
    VkShaderModule vertex;
    VkShaderModule fragment;
    VkPipelineLayout layout;
    // The bytes of one vertex, 0 for a shader that reads none.
    uint32_t stride;
    uint32_t attribute_count;
    VkVertexInputAttributeDescription attributes[4];
} pipeline_t;

// seed is the value of the specialization constant 0 of both shaders. The pipeline is not noted.
static bool pipeline(pp_probe_t *probe, const pipeline_t *from, uint32_t seed, VkPipeline *out) {
    const VkSpecializationMapEntry entry = {0U, 0U, sizeof seed};
    const VkSpecializationInfo constants = {1U, &entry, sizeof seed, &seed};
    const VkPipelineShaderStageCreateInfo stages[] = {
        {
            .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
            .stage = VK_SHADER_STAGE_VERTEX_BIT,
            .module = from->vertex,
            .pName = "main",
            .pSpecializationInfo = &constants,
        },
        {
            .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
            .stage = VK_SHADER_STAGE_FRAGMENT_BIT,
            .module = from->fragment,
            .pName = "main",
            .pSpecializationInfo = &constants,
        },
    };
    const VkVertexInputBindingDescription binding = {0U, from->stride, VK_VERTEX_INPUT_RATE_VERTEX};
    const VkPipelineVertexInputStateCreateInfo input = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO,
        .vertexBindingDescriptionCount = from->stride > 0U ? 1U : 0U,
        .pVertexBindingDescriptions = &binding,
        .vertexAttributeDescriptionCount = from->attribute_count,
        .pVertexAttributeDescriptions = from->attributes,
    };
    const VkPipelineInputAssemblyStateCreateInfo assembly = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
        .topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST,
    };
    const VkPipelineViewportStateCreateInfo viewport = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
        .viewportCount = 1U,
        .scissorCount = 1U,
    };
    const VkPipelineRasterizationStateCreateInfo raster = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
        .polygonMode = VK_POLYGON_MODE_FILL,
        .cullMode = VK_CULL_MODE_NONE,
        .lineWidth = 1.0F,
    };
    const VkPipelineMultisampleStateCreateInfo samples = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
        .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT,
    };
    const VkPipelineDepthStencilStateCreateInfo depth = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
        .depthTestEnable = VK_TRUE,
        .depthWriteEnable = VK_TRUE,
        .depthCompareOp = VK_COMPARE_OP_LESS,
    };
    const VkPipelineColorBlendAttachmentState attachment = {.colorWriteMask = 0xFU};
    const VkPipelineColorBlendStateCreateInfo blend = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
        .attachmentCount = 1U,
        .pAttachments = &attachment,
    };
    const VkDynamicState states[] = {VK_DYNAMIC_STATE_VIEWPORT, VK_DYNAMIC_STATE_SCISSOR};
    const VkPipelineDynamicStateCreateInfo dynamic = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
        .dynamicStateCount = 2U,
        .pDynamicStates = states,
    };
    const VkFormat color = PP_COLOR;
    const VkPipelineRenderingCreateInfo rendering = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
        .colorAttachmentCount = 1U,
        .pColorAttachmentFormats = &color,
        .depthAttachmentFormat = PP_DEPTH,
    };
    const VkGraphicsPipelineCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
        .pNext = &rendering,
        .stageCount = 2U,
        .pStages = stages,
        .pVertexInputState = &input,
        .pInputAssemblyState = &assembly,
        .pViewportState = &viewport,
        .pRasterizationState = &raster,
        .pMultisampleState = &samples,
        .pDepthStencilState = &depth,
        .pColorBlendState = &blend,
        .pDynamicState = &dynamic,
        .layout = from->layout,
    };
    return pp_vk_check(
        probe, pp_vk.vkCreateGraphicsPipelines(pp_vk.device, VK_NULL_HANDLE, 1U, &info, NULL, out),
        "vkCreateGraphicsPipelines");
}

// Starts drawing into a colour and a depth image, both cleared.
static void begin_drawing(VkCommandBuffer commands, const pp_vk_image_t *color,
                          const pp_vk_image_t *depth, uint32_t width, uint32_t height,
                          const float *clear) {
    pp_vk_transition(commands, color->image, VK_IMAGE_ASPECT_COLOR_BIT, VK_IMAGE_LAYOUT_UNDEFINED,
                     VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
    pp_vk_transition(commands, depth->image, VK_IMAGE_ASPECT_DEPTH_BIT, VK_IMAGE_LAYOUT_UNDEFINED,
                     VK_IMAGE_LAYOUT_DEPTH_ATTACHMENT_OPTIMAL);
    VkRenderingAttachmentInfo color_attachment = {
        .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = color->view,
        .imageLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
        .loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
    };
    memcpy(color_attachment.clearValue.color.float32, clear, 4U * sizeof(float));
    const VkRenderingAttachmentInfo depth_attachment = {
        .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = depth->view,
        .imageLayout = VK_IMAGE_LAYOUT_DEPTH_ATTACHMENT_OPTIMAL,
        .loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR,
        .storeOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
        .clearValue.depthStencil = {1.0F, 0U},
    };
    const VkRenderingInfo info = {
        .sType = VK_STRUCTURE_TYPE_RENDERING_INFO,
        .renderArea = {{0, 0}, {width, height}},
        .layerCount = 1U,
        .colorAttachmentCount = 1U,
        .pColorAttachments = &color_attachment,
        .pDepthAttachment = &depth_attachment,
    };
    pp_vk.vkCmdBeginRendering(commands, &info);
    const VkViewport viewport = {0.0F, 0.0F, (float)width, (float)height, 0.0F, 1.0F};
    const VkRect2D scissor = {{0, 0}, {width, height}};
    pp_vk.vkCmdSetViewport(commands, 0U, 1U, &viewport);
    pp_vk.vkCmdSetScissor(commands, 0U, 1U, &scissor);
}

static void read_back(VkCommandBuffer commands, const pp_vk_image_t *color, VkBuffer to,
                      uint32_t width, uint32_t height) {
    pp_vk_transition(commands, color->image, VK_IMAGE_ASPECT_COLOR_BIT,
                     VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
                     VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    const VkBufferImageCopy region = {
        .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0U, 0U, 1U},
        .imageExtent = {width, height, 1U},
    };
    pp_vk.vkCmdCopyImageToBuffer(commands, color->image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, to,
                                 1U, &region);
    pp_vk_barrier(commands);
}

// Whether the pixel has the colour, alpha aside, with the rounding that a GPU may do.
static bool is_color(const uint8_t *pixel, const uint8_t *rgb) {
    for (int i = 0; i < 3; i++) {
        if (abs((int)pixel[i] - (int)rgb[i]) > 2) {
            return false;
        }
    }
    return true;
}

static void expect(pp_probe_t *probe, const uint8_t *picture, uint32_t width, uint32_t x,
                   uint32_t y, const uint8_t *rgb, const char *what) {
    const uint8_t *const pixel = picture + ((((size_t)y * width) + x) * 4U);
    if (!is_color(pixel, rgb)) {
        pp_probe_fail(probe, "%s@%u,%u=%u/%u/%u_wanted_%u/%u/%u", what, x, y, pixel[0], pixel[1],
                      pixel[2], rgb[0], rgb[1], rgb[2]);
    }
}

// The red triangle is near and drawn first, the green one far and drawn over it, so that only a
// working depth test leaves the overlap red. The counts follow from the corners in k6.vert.
static void row_k6(pp_probe_t *probe, uint32_t flags) {
    const uint32_t side = 256U;
    pp_vk_image_t color;
    pp_vk_image_t depth;
    pp_vk_buffer_t picture;
    VkCommandBuffer commands = NULL;
    pipeline_t from;
    memset(&from, 0, sizeof from);
    VkPipeline drawn = VK_NULL_HANDLE;
    if (!pp_vk_image(probe, side, side, PP_COLOR, PP_TARGET_USAGE, &color) ||
        !pp_vk_image(probe, side, side, PP_DEPTH, VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT,
                     &depth) ||
        !pp_vk_host_buffer(probe, flags, (VkDeviceSize)side * side * 4U, 0U, &picture) ||
        !shader(probe, pp_shader_k6_vert, sizeof pp_shader_k6_vert, &from.vertex) ||
        !shader(probe, pp_shader_k6_frag, sizeof pp_shader_k6_frag, &from.fragment) ||
        !layouts(probe, NULL, 0U, 0U, NULL, &from.layout) || !pipeline(probe, &from, 0U, &drawn)) {
        return;
    }
    pp_vk_keep(PP_VK_PIPELINE, drawn, 0U);
    if (!pp_vk_commands(probe, 1U, &commands) || !pp_vk_begin(probe, commands)) {
        return;
    }
    const float clear[4] = {0.0F, 0.0F, 1.0F, 1.0F};
    begin_drawing(commands, &color, &depth, side, side, clear);
    pp_vk.vkCmdBindPipeline(commands, VK_PIPELINE_BIND_POINT_GRAPHICS, drawn);
    pp_vk.vkCmdDraw(commands, 6U, 1U, 0U, 0U);
    pp_vk.vkCmdEndRendering(commands);
    read_back(commands, &color, picture.buffer, side, side);
    if (!pp_vk_run(probe, commands, 5U)) {
        return;
    }
    static const uint8_t red[3] = {255U, 0U, 0U};
    static const uint8_t green[3] = {0U, 255U, 0U};
    static const uint8_t blue[3] = {0U, 0U, 255U};
    expect(probe, picture.cpu, side, 0U, 0U, blue, "corner");
    expect(probe, picture.cpu, side, 128U, 128U, red, "overlap");
    expect(probe, picture.cpu, side, 51U, 51U, red, "near");
    expect(probe, picture.cpu, side, 205U, 205U, green, "far");
    uint32_t reds = 0U;
    uint32_t greens = 0U;
    uint32_t blues = 0U;
    const uint8_t *const pixels = picture.cpu;
    for (uint32_t i = 0U; i < side * side; i++) {
        reds += is_color(pixels + ((size_t)i * 4U), red) ? 1U : 0U;
        greens += is_color(pixels + ((size_t)i * 4U), green) ? 1U : 0U;
        blues += is_color(pixels + ((size_t)i * 4U), blue) ? 1U : 0U;
    }
    pp_probe_fact(probe, "red=%u green=%u blue=%u", reds, greens, blues);
    // By the pixel centres that the corners cover: red 31990, green 13630, blue 19916.
    if (abs((int)reds - 31990) > 300 || abs((int)greens - 13630) > 300 ||
        abs((int)blues - 19916) > 300) {
        pp_probe_fail(probe, "counts=wrong");
    }
}

static int by_value(const void *a, const void *b) {
    const double left = *(const double *)a;
    const double right = *(const double *)b;
    return left < right ? -1 : left > right ? 1 : 0;
}

#define PP_PIPELINES 500U

static void row_k10(pp_probe_t *probe) {
    VkDescriptorSetLayoutBinding bindings[7];
    memset(bindings, 0, sizeof bindings);
    for (uint32_t i = 0U; i < 7U; i++) {
        bindings[i].binding = i;
        bindings[i].descriptorType =
            i == 0U ? VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER : VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
        bindings[i].descriptorCount = 1U;
        bindings[i].stageFlags = VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT;
    }
    VkDescriptorSetLayout set = VK_NULL_HANDLE;
    pipeline_t from = {
        .stride = 32U,
        .attribute_count = 3U,
        .attributes =
            {
                {0U, 0U, VK_FORMAT_R32G32B32_SFLOAT, 0U},
                {1U, 0U, VK_FORMAT_R32G32B32_SFLOAT, 12U},
                {2U, 0U, VK_FORMAT_R32G32_SFLOAT, 24U},
            },
    };
    if (!shader(probe, pp_shader_k10_vert, sizeof pp_shader_k10_vert, &from.vertex) ||
        !shader(probe, pp_shader_k10_frag, sizeof pp_shader_k10_frag, &from.fragment) ||
        !layouts(probe, bindings, 7U, 0U, &set, &from.layout)) {
        return;
    }
    static VkPipeline made[PP_PIPELINES];
    static double times[PP_PIPELINES];
    // From the clock, so that nothing that a run before left behind can be taken again.
    const uint32_t seed = (uint32_t)(uint64_t)(pp_probe_now_ms() * 1000.0);
    // Free memory that the allocator keeps would be used again and hide what the pipelines take,
    // and so would memory of the device before that goes back late.
    (void)usleep(300000U);
    (void)malloc_zone_pressure_relief(NULL, 0U);
    const uint64_t metal_before = pp_probe_metal_allocated();
    const uint64_t before = pp_probe_footprint();
    const double start = pp_probe_now_ms();
    const char *stopped = "no";
    uint32_t count = 0U;
    while (count < PP_PIPELINES) {
        const double from_ms = pp_probe_now_ms();
        if (!pipeline(probe, &from, seed + count, &made[count])) {
            break;
        }
        times[count] = pp_probe_now_ms() - from_ms;
        count++;
        if (pp_probe_footprint() > 1536ULL * 1024ULL * 1024ULL) {
            stopped = "memory";
            break;
        }
        if (pp_probe_now_ms() - start > 120000.0) {
            stopped = "time";
            break;
        }
    }
    const uint64_t after = pp_probe_footprint();
    const uint64_t metal_after = pp_probe_metal_allocated();
    for (uint32_t i = 0U; i < count; i++) {
        pp_vk.vkDestroyPipeline(pp_vk.device, made[i], NULL);
    }
    if (count == 0U) {
        pp_probe_fail(probe, "count=0");
        return;
    }
    qsort(times, count, sizeof times[0], by_value);
    const double growth = after > before ? (double)(after - before) : 0.0;
    const double metal_growth =
        metal_after > metal_before ? (double)(metal_after - metal_before) : 0.0;
    pp_probe_fact(probe,
                  "count=%u stopped=%s median_ms=%.2f p95_ms=%.2f max_ms=%.2f kb_each=%.1f "
                  "metal_kb_each=%.1f destroyed_mb=%llu",
                  count, stopped, times[count / 2U], times[(count * 95U) / 100U], times[count - 1U],
                  growth / 1024.0 / (double)count, metal_growth / 1024.0 / (double)count,
                  (unsigned long long)(pp_probe_footprint() >> 20));
    // Pipelines that take nothing do not exist: the number would be green and mean nothing.
    if (growth <= 0.0) {
        pp_probe_fail(probe, "growth=none");
    }
}

// The scene of K11.
#define PP_WIDTH 1280U
#define PP_HEIGHT 720U
#define PP_DRAWS 1500U
#define PP_FRAMES 600U
// From here to the last frame the memory must not grow: the frames are all alike. The growth from
// PP_WARM to there is printed too, because a driver that still fills its caches grows less and
// less.
#define PP_WARM 200U
#define PP_SETTLED 400U
#define PP_SCENE_PIPELINES 20U
#define PP_TEXTURES 8U
#define PP_TEXTURE_SIDE 256U

// As k11.vert and k11.frag declare it.
typedef struct push_t {
    float rect[4];
    float uv[4];
    float tint[4];
    float depth;
} push_t;

typedef struct scene_t {
    pp_vk_image_t color[2];
    pp_vk_image_t depth[2];
    pp_vk_image_t textures[PP_TEXTURES];
    VkDescriptorSet sets[PP_TEXTURES];
    VkPipeline pipelines[PP_SCENE_PIPELINES];
    VkPipelineLayout layout;
    pp_vk_buffer_t vertices;
    pp_vk_buffer_t picture;
    VkCommandBuffer commands[2];
    VkFence fences[2];
    VkQueryPool queries;
} scene_t;

// The corners of {0,1} per channel: eight colours that cannot be taken for each other.
static void texture_color(uint32_t index, uint8_t *rgb) {
    rgb[0] = (index & 1U) != 0U ? 255U : 0U;
    rgb[1] = (index & 2U) != 0U ? 255U : 0U;
    rgb[2] = (index & 4U) != 0U ? 255U : 0U;
}

// Texture i has its colour on the left half and that of i + 4 on the right.
static bool scene_textures(pp_probe_t *probe, uint32_t flags, scene_t *scene) {
    const VkDeviceSize bytes = (VkDeviceSize)PP_TEXTURE_SIDE * PP_TEXTURE_SIDE * 4U;
    pp_vk_buffer_t staging;
    VkCommandBuffer commands = NULL;
    if (!pp_vk_host_buffer(probe, flags, bytes * PP_TEXTURES, 0U, &staging) ||
        !pp_vk_commands(probe, 1U, &commands)) {
        return false;
    }
    uint8_t *texel = staging.cpu;
    for (uint32_t i = 0U; i < PP_TEXTURES; i++) {
        uint8_t left[3];
        uint8_t right[3];
        texture_color(i, left);
        texture_color((i + 4U) % PP_TEXTURES, right);
        for (uint32_t n = 0U; n < PP_TEXTURE_SIDE * PP_TEXTURE_SIDE; n++) {
            memcpy(texel, n % PP_TEXTURE_SIDE < PP_TEXTURE_SIDE / 2U ? left : right, 3U);
            texel[3] = 255U;
            texel += 4;
        }
    }
    if (!pp_vk_begin(probe, commands)) {
        return false;
    }
    for (uint32_t i = 0U; i < PP_TEXTURES; i++) {
        if (!pp_vk_image(probe, PP_TEXTURE_SIDE, PP_TEXTURE_SIDE, PP_COLOR,
                         VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT,
                         &scene->textures[i])) {
            return false;
        }
        pp_vk_transition(commands, scene->textures[i].image, VK_IMAGE_ASPECT_COLOR_BIT,
                         VK_IMAGE_LAYOUT_UNDEFINED, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
        const VkBufferImageCopy region = {
            .bufferOffset = bytes * i,
            .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0U, 0U, 1U},
            .imageExtent = {PP_TEXTURE_SIDE, PP_TEXTURE_SIDE, 1U},
        };
        pp_vk.vkCmdCopyBufferToImage(commands, staging.buffer, scene->textures[i].image,
                                     VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1U, &region);
        pp_vk_transition(commands, scene->textures[i].image, VK_IMAGE_ASPECT_COLOR_BIT,
                         VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                         VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
    }
    return pp_vk_run(probe, commands, 5U);
}

static bool scene_sets(pp_probe_t *probe, VkDescriptorSetLayout layout, scene_t *scene) {
    const VkSamplerCreateInfo sampling = {.sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO};
    VkSampler sampler = VK_NULL_HANDLE;
    if (!pp_vk_check(probe, pp_vk.vkCreateSampler(pp_vk.device, &sampling, NULL, &sampler),
                     "vkCreateSampler")) {
        return false;
    }
    pp_vk_keep(PP_VK_SAMPLER, sampler, 0U);
    const VkDescriptorPoolSize size = {VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, PP_TEXTURES};
    const VkDescriptorPoolCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,
        .maxSets = PP_TEXTURES,
        .poolSizeCount = 1U,
        .pPoolSizes = &size,
    };
    VkDescriptorPool pool = VK_NULL_HANDLE;
    if (!pp_vk_check(probe, pp_vk.vkCreateDescriptorPool(pp_vk.device, &info, NULL, &pool),
                     "vkCreateDescriptorPool")) {
        return false;
    }
    pp_vk_keep(PP_VK_DESCRIPTOR_POOL, pool, 0U);
    for (uint32_t i = 0U; i < PP_TEXTURES; i++) {
        const VkDescriptorSetAllocateInfo allocation = {
            .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
            .descriptorPool = pool,
            .descriptorSetCount = 1U,
            .pSetLayouts = &layout,
        };
        if (!pp_vk_check(probe,
                         pp_vk.vkAllocateDescriptorSets(pp_vk.device, &allocation, &scene->sets[i]),
                         "vkAllocateDescriptorSets")) {
            return false;
        }
        const VkDescriptorImageInfo image = {sampler, scene->textures[i].view,
                                             VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL};
        const VkWriteDescriptorSet write = {
            .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            .dstSet = scene->sets[i],
            .descriptorCount = 1U,
            .descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            .pImageInfo = &image,
        };
        pp_vk.vkUpdateDescriptorSets(pp_vk.device, 1U, &write, 0U, NULL);
    }
    return true;
}

static bool scene_make(pp_probe_t *probe, uint32_t flags, scene_t *scene) {
    const VkDescriptorSetLayoutBinding binding = {0U, VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, 1U,
                                                  VK_SHADER_STAGE_FRAGMENT_BIT, NULL};
    VkDescriptorSetLayout set = VK_NULL_HANDLE;
    pipeline_t from = {
        .stride = 8U,
        .attribute_count = 1U,
        .attributes = {{0U, 0U, VK_FORMAT_R32G32_SFLOAT, 0U}},
    };
    if (!shader(probe, pp_shader_k11_vert, sizeof pp_shader_k11_vert, &from.vertex) ||
        !shader(probe, pp_shader_k11_frag, sizeof pp_shader_k11_frag, &from.fragment) ||
        !layouts(probe, &binding, 1U, sizeof(push_t), &set, &from.layout)) {
        return false;
    }
    scene->layout = from.layout;
    for (uint32_t i = 0U; i < PP_SCENE_PIPELINES; i++) {
        if (!pipeline(probe, &from, i, &scene->pipelines[i])) {
            return false;
        }
        pp_vk_keep(PP_VK_PIPELINE, scene->pipelines[i], 0U);
    }
    for (uint32_t slot = 0U; slot < 2U; slot++) {
        if (!pp_vk_image(probe, PP_WIDTH, PP_HEIGHT, PP_COLOR, PP_TARGET_USAGE,
                         &scene->color[slot]) ||
            !pp_vk_image(probe, PP_WIDTH, PP_HEIGHT, PP_DEPTH,
                         VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT, &scene->depth[slot]) ||
            !pp_vk_fence(probe, &scene->fences[slot])) {
            return false;
        }
    }
    if (!pp_vk_commands(probe, 2U, scene->commands) ||
        !pp_vk_host_buffer(probe, flags, 6U * 2U * sizeof(float), VK_BUFFER_USAGE_VERTEX_BUFFER_BIT,
                           &scene->vertices) ||
        !pp_vk_host_buffer(probe, flags, (VkDeviceSize)PP_WIDTH * PP_HEIGHT * 4U, 0U,
                           &scene->picture) ||
        !scene_textures(probe, flags, scene) || !scene_sets(probe, set, scene)) {
        return false;
    }
    static const float corners[] = {0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 1.0F,
                                    0.0F, 1.0F, 1.0F, 0.0F, 1.0F, 1.0F};
    memcpy(scene->vertices.cpu, corners, sizeof corners);
    if (pp_vk.timestamp_bits > 0U) {
        const VkQueryPoolCreateInfo info = {
            .sType = VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO,
            .queryType = VK_QUERY_TYPE_TIMESTAMP,
            .queryCount = 4U,
        };
        if (!pp_vk_check(probe, pp_vk.vkCreateQueryPool(pp_vk.device, &info, NULL, &scene->queries),
                         "vkCreateQueryPool")) {
            return false;
        }
        pp_vk_keep(PP_VK_QUERY_POOL, scene->queries, 0U);
    }
    return true;
}

// A rectangle in pixels as the shader takes it, in clip space.
static void set_rect(push_t *push, float x, float y, float width, float height) {
    push->rect[0] = (x / (float)PP_WIDTH * 2.0F) - 1.0F;
    push->rect[1] = (y / (float)PP_HEIGHT * 2.0F) - 1.0F;
    push->rect[2] = width / (float)PP_WIDTH * 2.0F;
    push->rect[3] = height / (float)PP_HEIGHT * 2.0F;
}

// Draw 0 is a near square in the middle; the tiles of 50 by 30 come after it, so that the depth
// test must hide them there; the last draw is the last tile but one place, which no tile covers.
static void draw_push(uint32_t draw, push_t *push) {
    const float tile_width = (float)PP_WIDTH / 50.0F;
    const float tile_height = (float)PP_HEIGHT / 30.0F;
    memset(push, 0, sizeof *push);
    push->uv[2] = 1.0F;
    push->uv[3] = 1.0F;
    push->tint[0] = 1.0F;
    push->tint[1] = 1.0F;
    push->tint[2] = 1.0F;
    push->tint[3] = 1.0F;
    push->depth = 0.5F;
    if (draw == 0U) {
        set_rect(push, 540.0F, 260.0F, 200.0F, 200.0F);
        push->uv[0] = 0.25F;
        push->uv[2] = 0.0F;
        push->tint[1] = 0.2F;
        push->tint[2] = 0.0F;
        push->depth = 0.1F;
    } else if (draw == PP_DRAWS - 1U) {
        set_rect(push, 49.0F * tile_width, 29.0F * tile_height, tile_width, tile_height);
        push->uv[0] = 0.25F;
        push->uv[2] = 0.0F;
        push->tint[0] = 0.2F;
        push->tint[1] = 0.4F;
        push->depth = 0.05F;
    } else {
        const uint32_t tile = draw - 1U;
        set_rect(push, (float)(tile % 50U) * tile_width, (float)(tile / 50U) * tile_height,
                 tile_width, tile_height);
    }
}

// The squares of draws 0 and the last use the white texture, 7.
static uint32_t draw_texture(uint32_t draw) {
    return draw == 0U || draw == PP_DRAWS - 1U ? 7U : (draw - 1U) % PP_TEXTURES;
}

static bool record(pp_probe_t *probe, scene_t *scene, uint32_t slot, bool last) {
    VkCommandBuffer commands = scene->commands[slot];
    if (!pp_vk_begin(probe, commands)) {
        return false;
    }
    if (scene->queries != VK_NULL_HANDLE) {
        pp_vk.vkCmdResetQueryPool(commands, scene->queries, slot * 2U, 2U);
        pp_vk.vkCmdWriteTimestamp2(commands, VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT, scene->queries,
                                   slot * 2U);
    }
    const float grey = 64.0F / 255.0F;
    const float clear[4] = {grey, grey, grey, 1.0F};
    begin_drawing(commands, &scene->color[slot], &scene->depth[slot], PP_WIDTH, PP_HEIGHT, clear);
    const VkDeviceSize offset = 0U;
    pp_vk.vkCmdBindVertexBuffers(commands, 0U, 1U, &scene->vertices.buffer, &offset);
    for (uint32_t draw = 0U; draw < PP_DRAWS; draw++) {
        // State changes before nearly every draw, as a Direct3D 9 game makes them.
        pp_vk.vkCmdBindPipeline(commands, VK_PIPELINE_BIND_POINT_GRAPHICS,
                                scene->pipelines[draw % PP_SCENE_PIPELINES]);
        pp_vk.vkCmdBindDescriptorSets(commands, VK_PIPELINE_BIND_POINT_GRAPHICS, scene->layout, 0U,
                                      1U, &scene->sets[draw_texture(draw)], 0U, NULL);
        push_t push;
        draw_push(draw, &push);
        pp_vk.vkCmdPushConstants(commands, scene->layout,
                                 VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT, 0U,
                                 sizeof push, &push);
        pp_vk.vkCmdDraw(commands, 6U, 1U, 0U, 0U);
    }
    pp_vk.vkCmdEndRendering(commands);
    if (scene->queries != VK_NULL_HANDLE) {
        pp_vk.vkCmdWriteTimestamp2(commands, VK_PIPELINE_STAGE_2_BOTTOM_OF_PIPE_BIT, scene->queries,
                                   (slot * 2U) + 1U);
    }
    if (last) {
        read_back(commands, &scene->color[slot], scene->picture.buffer, PP_WIDTH, PP_HEIGHT);
    }
    return pp_vk_check(probe, pp_vk.vkEndCommandBuffer(commands), "vkEndCommandBuffer");
}

static void check_scene(pp_probe_t *probe, const uint8_t *picture) {
    static const uint8_t near_color[3] = {255U, 51U, 0U};
    static const uint8_t last_color[3] = {51U, 102U, 255U};
    static const uint8_t grey[3] = {64U, 64U, 64U};
    expect(probe, picture, PP_WIDTH, 640U, 360U, near_color, "depth");
    expect(probe, picture, PP_WIDTH, 590U, 310U, near_color, "depth");
    // The last tile of all is the last draw's; the one before it stays clear.
    expect(probe, picture, PP_WIDTH, 1267U, 708U, last_color, "last_draw");
    expect(probe, picture, PP_WIDTH, 1241U, 708U, grey, "clear");
    uint8_t rgb[3];
    static const uint32_t tiles[] = {0U, 1U, 7U, 55U, 742U, 1446U};
    for (size_t i = 0U; i < sizeof tiles / sizeof tiles[0]; i++) {
        const uint32_t tile = tiles[i];
        const uint32_t x = (tile % 50U * PP_WIDTH) / 50U;
        const uint32_t y = (tile / 50U * PP_HEIGHT) / 30U;
        texture_color(tile % PP_TEXTURES, rgb);
        expect(probe, picture, PP_WIDTH, tile == 0U ? 0U : x + 6U, tile == 0U ? 0U : y + 12U, rgb,
               "texture_left");
        texture_color((tile + 4U) % PP_TEXTURES, rgb);
        expect(probe, picture, PP_WIDTH, x + 19U, y + 12U, rgb, "texture_right");
    }
}

static void row_k11(pp_probe_t *probe, uint32_t flags) {
    static scene_t scene;
    memset(&scene, 0, sizeof scene);
    if (!scene_make(probe, flags, &scene)) {
        return;
    }
    static double frames[PP_FRAMES];
    double cpu = 0.0;
    double gpu = 0.0;
    uint32_t gpu_count = 0U;
    const double start = pp_probe_now_ms();
    double previous = start;
    uint64_t warm = 0U;
    uint64_t settled = 0U;
    uint64_t grown = 0U;
    for (uint32_t frame = 0U; frame < PP_FRAMES + 2U; frame++) {
        // Two frames in flight: a slot is used again when its frame two back is done.
        const uint32_t slot = frame % 2U;
        if (frame >= 2U) {
            if (!pp_vk_wait(probe, scene.fences[slot], 30U)) {
                return;
            }
            uint64_t stamps[2];
            if (scene.queries != VK_NULL_HANDLE &&
                pp_vk.vkGetQueryPoolResults(pp_vk.device, scene.queries, slot * 2U, 2U,
                                            sizeof stamps, stamps, sizeof stamps[0],
                                            VK_QUERY_RESULT_64_BIT) == VK_SUCCESS) {
                gpu += (double)(stamps[1] - stamps[0]) * (double)pp_vk.timestamp_period / 1e6;
                gpu_count++;
            }
            const double now = pp_probe_now_ms();
            frames[frame - 2U] = now - previous;
            previous = now;
        }
        if (frame >= PP_FRAMES) {
            continue;
        }
        if (pp_probe_now_ms() - start > 120000.0) {
            pp_probe_fail(probe, "stopped=time frames=%u", frame);
            // What runs must end before the row's objects go.
            pp_vk.lost = true;
            return;
        }
        if (frame == PP_WARM) {
            warm = pp_probe_footprint();
        } else if (frame == PP_SETTLED) {
            settled = pp_probe_footprint();
        } else if (frame == PP_FRAMES - 1U) {
            // Before the last frame, whose picture touches new pages.
            grown = pp_probe_footprint();
        }
        const double before = pp_probe_now_ms();
        if (!record(probe, &scene, slot, frame == PP_FRAMES - 1U) ||
            !pp_vk_submit(probe, scene.commands[slot], scene.fences[slot])) {
            return;
        }
        cpu += pp_probe_now_ms() - before;
    }
    const double total = pp_probe_now_ms() - start;
    qsort(frames, PP_FRAMES, sizeof frames[0], by_value);
    double slowest = 0.0;
    for (uint32_t i = PP_FRAMES - (PP_FRAMES / 100U); i < PP_FRAMES; i++) {
        slowest += frames[i];
    }
    slowest /= (double)(PP_FRAMES / 100U);
    char gpu_text[32] = "none";
    if (gpu_count > 0U) {
        (void)snprintf(gpu_text, sizeof gpu_text, "%.2f", gpu / (double)gpu_count);
    }
    pp_probe_fact(probe,
                  "frames=%u fps=%.1f low1_fps=%.1f cpu_ms=%.2f gpu_ms=%s kb_per_frame=%.1f "
                  "warm_kb_per_frame=%.1f",
                  PP_FRAMES, (double)PP_FRAMES * 1000.0 / total, 1000.0 / slowest,
                  cpu / (double)PP_FRAMES, gpu_text,
                  ((double)grown - (double)settled) / 1024.0 /
                      (double)(PP_FRAMES - 1U - PP_SETTLED),
                  ((double)settled - (double)warm) / 1024.0 / (double)(PP_SETTLED - PP_WARM));
    check_scene(probe, scene.picture.cpu);
}

void pp_vk_row_render(pp_probe_t *probe, uint32_t row, uint32_t flags) {
    if (row == PP_PROBE_K6) {
        row_k6(probe, flags);
    } else if (row == PP_PROBE_K10) {
        row_k10(probe);
    } else {
        row_k11(probe, flags);
    }
}

// NOLINTEND
