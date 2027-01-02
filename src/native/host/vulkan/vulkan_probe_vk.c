// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The driver's library, instance and device, which stay open between the rows, and the rows K0 to
// K3 about them (vulkan_probe.h). A row that finds one missing makes it, because the app may have
// ended in the row before.

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#include "vulkan/vulkan_probe_vk.h"

#include <dlfcn.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

pp_vk_t pp_vk;

#define PP_VK_NOTES 4096U

static struct {
    pp_vk_kind_t kind;
    void *object;
    size_t size;
} s_notes[PP_VK_NOTES];
static uint32_t s_note_count;

const char *pp_vk_result_name(VkResult result) {
    switch (result) {
#define PP_NAME(value)                                                                             \
    case value:                                                                                    \
        return #value;
        PP_NAME(VK_SUCCESS)
        PP_NAME(VK_NOT_READY)
        PP_NAME(VK_TIMEOUT)
        PP_NAME(VK_INCOMPLETE)
        PP_NAME(VK_ERROR_OUT_OF_HOST_MEMORY)
        PP_NAME(VK_ERROR_OUT_OF_DEVICE_MEMORY)
        PP_NAME(VK_ERROR_INITIALIZATION_FAILED)
        PP_NAME(VK_ERROR_DEVICE_LOST)
        PP_NAME(VK_ERROR_MEMORY_MAP_FAILED)
        PP_NAME(VK_ERROR_LAYER_NOT_PRESENT)
        PP_NAME(VK_ERROR_EXTENSION_NOT_PRESENT)
        PP_NAME(VK_ERROR_FEATURE_NOT_PRESENT)
        PP_NAME(VK_ERROR_INCOMPATIBLE_DRIVER)
        PP_NAME(VK_ERROR_TOO_MANY_OBJECTS)
        PP_NAME(VK_ERROR_FORMAT_NOT_SUPPORTED)
        PP_NAME(VK_ERROR_FRAGMENTED_POOL)
        PP_NAME(VK_ERROR_UNKNOWN)
        PP_NAME(VK_ERROR_OUT_OF_POOL_MEMORY)
        PP_NAME(VK_ERROR_INVALID_EXTERNAL_HANDLE)
        PP_NAME(VK_ERROR_INVALID_SHADER_NV)
#undef PP_NAME
    default:
        return "another_result";
    }
}

bool pp_vk_check(pp_probe_t *probe, VkResult result, const char *call) {
    if (result == VK_SUCCESS) {
        return true;
    }
    pp_probe_fail(probe, "%s=%s(%d)", call, pp_vk_result_name(result), (int)result);
    if (result == VK_ERROR_DEVICE_LOST) {
        pp_vk.lost = true;
    }
    return false;
}

void pp_vk_keep(pp_vk_kind_t kind, void *object, size_t size) {
    if (s_note_count < PP_VK_NOTES) {
        s_notes[s_note_count].kind = kind;
        s_notes[s_note_count].object = object;
        s_notes[s_note_count].size = size;
        s_note_count++;
    }
}

static void destroy_note(uint32_t at) {
    void *const object = s_notes[at].object;
    const pp_vk_kind_t kind = s_notes[at].kind;
    s_notes[at].object = NULL;
    if (object == NULL) {
        return;
    }
    if (kind == PP_VK_PAGES) {
        // A lost device may still use imported pages: they stay.
        if (!pp_vk.lost) {
            (void)munmap(object, s_notes[at].size);
        }
        return;
    }
    if (pp_vk.lost || pp_vk.device == NULL) {
        return;
    }
    const VkDevice device = pp_vk.device;
    switch (kind) {
    case PP_VK_MEMORY:
        pp_vk.vkFreeMemory(device, object, NULL);
        break;
    case PP_VK_BUFFER:
        pp_vk.vkDestroyBuffer(device, object, NULL);
        break;
    case PP_VK_IMAGE:
        pp_vk.vkDestroyImage(device, object, NULL);
        break;
    case PP_VK_VIEW:
        pp_vk.vkDestroyImageView(device, object, NULL);
        break;
    case PP_VK_SAMPLER:
        pp_vk.vkDestroySampler(device, object, NULL);
        break;
    case PP_VK_SHADER:
        pp_vk.vkDestroyShaderModule(device, object, NULL);
        break;
    case PP_VK_SET_LAYOUT:
        pp_vk.vkDestroyDescriptorSetLayout(device, object, NULL);
        break;
    case PP_VK_PIPELINE_LAYOUT:
        pp_vk.vkDestroyPipelineLayout(device, object, NULL);
        break;
    case PP_VK_PIPELINE:
        pp_vk.vkDestroyPipeline(device, object, NULL);
        break;
    case PP_VK_DESCRIPTOR_POOL:
        pp_vk.vkDestroyDescriptorPool(device, object, NULL);
        break;
    case PP_VK_COMMAND_POOL:
        pp_vk.vkDestroyCommandPool(device, object, NULL);
        break;
    case PP_VK_FENCE:
        pp_vk.vkDestroyFence(device, object, NULL);
        break;
    case PP_VK_QUERY_POOL:
        pp_vk.vkDestroyQueryPool(device, object, NULL);
        break;
    case PP_VK_PAGES:
        break;
    }
}

void pp_vk_release(void *object) {
    for (uint32_t i = s_note_count; i > 0U; i--) {
        if (s_notes[i - 1U].object == object) {
            destroy_note(i - 1U);
            return;
        }
    }
}

static void close_device(void) {
    if (pp_vk.device != NULL && !pp_vk.lost) {
        pp_vk.vkDestroyDevice(pp_vk.device, NULL);
    }
    pp_vk.device = NULL;
    pp_vk.queue = NULL;
    pp_vk.lost = false;
}

// Leaves the device behind without a call to it, and the instance with it.
static void abandon_device(void) {
    if (pp_vk.device != NULL) {
        pp_vk.abandoned = true;
        pp_vk.lost = true;
    }
    close_device();
}

// The driver learns of an error of the GPU apart from the fence, so a row may see wrong bytes and
// no lost device. The next row must not pay for it: after a failure it gets a device of its own.
static void end_row(bool failed) {
    while (s_note_count > 0U) {
        s_note_count--;
        destroy_note(s_note_count);
    }
    if (failed || pp_vk.lost) {
        abandon_device();
    }
}

static void close_instance(void) {
    close_device();
    if (pp_vk.instance != NULL) {
        if (pp_vk.messenger != VK_NULL_HANDLE) {
            const PFN_vkDestroyDebugUtilsMessengerEXT destroy =
                (PFN_vkDestroyDebugUtilsMessengerEXT)pp_vk.get(pp_vk.instance,
                                                               "vkDestroyDebugUtilsMessengerEXT");
            if (destroy != NULL) {
                destroy(pp_vk.instance, pp_vk.messenger, NULL);
            }
        }
        if (!pp_vk.abandoned && pp_vk.vkDestroyInstance != NULL) {
            pp_vk.vkDestroyInstance(pp_vk.instance, NULL);
        }
        pp_vk.abandoned = false;
    }
    pp_vk.messenger = VK_NULL_HANDLE;
    pp_vk.instance = NULL;
    pp_vk.physical = NULL;
}

// K0. The library of the earlier path stays loaded: unloading a driver is not what is asked here.
static bool open_library(pp_probe_t *probe, const char *library) {
    if (pp_vk.get != NULL && strcmp(pp_vk.library, library) == 0) {
        return true;
    }
    if (pp_vk.get != NULL) {
        close_instance();
        pp_vk.get = NULL;
    }
    // A build with asserts also validates its shader code after every pass, which would spoil the
    // times of K10. The driver reads the switch once.
    static bool environment_set = false;
    if (!environment_set) {
        (void)setenv("NIR_DEBUG", "novalidate", 1);
        environment_set = true;
    }
    pp_vk.handle = dlopen(library, RTLD_NOW | RTLD_LOCAL);
    if (pp_vk.handle == NULL) {
        const char *error = dlerror();
        pp_probe_fail(probe, "dlopen: %s", error != NULL ? error : "unknown");
        return false;
    }
    pp_vk.get = (PFN_vkGetInstanceProcAddr)dlsym(pp_vk.handle, "vk_icdGetInstanceProcAddr");
    if (pp_vk.get == NULL) {
        const char *error = dlerror();
        pp_probe_fail(probe, "dlsym: %s", error != NULL ? error : "unknown");
        return false;
    }
    (void)snprintf(pp_vk.library, sizeof pp_vk.library, "%s", library);
    return true;
}

// A release build of Mesa drops its messages unless a messenger takes them, and the reason of a
// failed map is such a message.
static VKAPI_ATTR VkBool32 VKAPI_CALL on_message(VkDebugUtilsMessageSeverityFlagBitsEXT severity,
                                                 VkDebugUtilsMessageTypeFlagsEXT types,
                                                 const VkDebugUtilsMessengerCallbackDataEXT *data,
                                                 void *user) {
    (void)types;
    (void)user;
    (void)fprintf(stderr, "vulkan %s: %s\n",
                  severity >= VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT ? "error" : "warning",
                  data->pMessage != NULL ? data->pMessage : "");
    return VK_FALSE;
}

static bool load_instance_functions(pp_probe_t *probe) {
#define PP_LOAD(name)                                                                              \
    pp_vk.name = (PFN_##name)pp_vk.get(pp_vk.instance, #name);                                     \
    if (pp_vk.name == NULL) {                                                                      \
        pp_probe_fail(probe, "missing=%s", #name);                                                 \
        return false;                                                                              \
    }
    PP_VK_INSTANCE_FUNCTIONS(PP_LOAD)
#undef PP_LOAD
    return true;
}

// K1.
static bool open_instance(pp_probe_t *probe, const char *library) {
    if (!open_library(probe, library)) {
        return false;
    }
    if (pp_vk.physical != NULL) {
        return true;
    }
    close_instance();
    const PFN_vkCreateInstance create = (PFN_vkCreateInstance)pp_vk.get(NULL, "vkCreateInstance");
    const PFN_vkEnumerateInstanceExtensionProperties extensions =
        (PFN_vkEnumerateInstanceExtensionProperties)pp_vk.get(
            NULL, "vkEnumerateInstanceExtensionProperties");
    if (create == NULL || extensions == NULL) {
        pp_probe_fail(probe, "missing=vkCreateInstance");
        return false;
    }
    static VkExtensionProperties properties[128];
    uint32_t count = 128U;
    bool debug = false;
    if (extensions(NULL, &count, properties) >= VK_SUCCESS) {
        for (uint32_t i = 0U; i < count; i++) {
            debug = debug ||
                    strcmp(properties[i].extensionName, VK_EXT_DEBUG_UTILS_EXTENSION_NAME) == 0;
        }
    }
    const VkDebugUtilsMessengerCreateInfoEXT messenger = {
        .sType = VK_STRUCTURE_TYPE_DEBUG_UTILS_MESSENGER_CREATE_INFO_EXT,
        .messageSeverity = VK_DEBUG_UTILS_MESSAGE_SEVERITY_WARNING_BIT_EXT |
                           VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT,
        .messageType = VK_DEBUG_UTILS_MESSAGE_TYPE_GENERAL_BIT_EXT |
                       VK_DEBUG_UTILS_MESSAGE_TYPE_VALIDATION_BIT_EXT |
                       VK_DEBUG_UTILS_MESSAGE_TYPE_PERFORMANCE_BIT_EXT,
        .pfnUserCallback = on_message,
    };
    const VkApplicationInfo application = {
        .sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
        .pApplicationName = "paneport-vulkan-probe",
        .apiVersion = VK_API_VERSION_1_3,
    };
    const char *const names[] = {VK_EXT_DEBUG_UTILS_EXTENSION_NAME};
    const VkInstanceCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
        .pNext = debug ? &messenger : NULL,
        .pApplicationInfo = &application,
        .enabledExtensionCount = debug ? 1U : 0U,
        .ppEnabledExtensionNames = names,
    };
    if (!pp_vk_check(probe, create(&info, NULL, &pp_vk.instance), "vkCreateInstance")) {
        pp_vk.instance = NULL;
        return false;
    }
    if (!load_instance_functions(probe)) {
        return false;
    }
    if (debug) {
        const PFN_vkCreateDebugUtilsMessengerEXT add =
            (PFN_vkCreateDebugUtilsMessengerEXT)pp_vk.get(pp_vk.instance,
                                                          "vkCreateDebugUtilsMessengerEXT");
        if (add != NULL) {
            (void)add(pp_vk.instance, &messenger, NULL, &pp_vk.messenger);
        }
    }
    uint32_t devices = 1U;
    VkPhysicalDevice physical = NULL;
    const VkResult result = pp_vk.vkEnumeratePhysicalDevices(pp_vk.instance, &devices, &physical);
    if (result != VK_INCOMPLETE && !pp_vk_check(probe, result, "vkEnumeratePhysicalDevices")) {
        return false;
    }
    if (devices == 0U) {
        pp_probe_fail(probe, "devices=0");
        return false;
    }
    pp_vk.physical = physical;
    return true;
}

// What the driver offers, asked in one go: K2 reads it, and the device is made with all of it, as
// DXVK would ask.
typedef struct pp_vk_offer_t {
    VkPhysicalDeviceFeatures2 core;
    VkPhysicalDeviceVulkan11Features v11;
    VkPhysicalDeviceVulkan12Features v12;
    VkPhysicalDeviceVulkan13Features v13;
    VkPhysicalDeviceDepthClipEnableFeaturesEXT depth_clip;
    VkPhysicalDeviceRobustness2FeaturesEXT robustness;
    VkPhysicalDeviceMaintenance5FeaturesKHR maintenance5;
    VkPhysicalDeviceMaintenance6FeaturesKHR maintenance6;
    VkPhysicalDeviceMapMemoryPlacedFeaturesEXT placed;
    const char *enabled[16];
    uint32_t enabled_count;
    bool has_swapchain;
    bool has_load_store;
    bool has_depth_clip;
    bool has_robustness;
    bool has_maintenance5;
    bool has_maintenance6;
    bool has_map2;
    bool has_placed;
    bool has_host;
} pp_vk_offer_t;

static bool query_offer(pp_probe_t *probe, pp_vk_offer_t *offer) {
    static VkExtensionProperties properties[512];
    uint32_t count = 512U;
    const VkResult result =
        pp_vk.vkEnumerateDeviceExtensionProperties(pp_vk.physical, NULL, &count, properties);
    if (result != VK_INCOMPLETE &&
        !pp_vk_check(probe, result, "vkEnumerateDeviceExtensionProperties")) {
        return false;
    }
    memset(offer, 0, sizeof *offer);
    offer->core.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2;
    offer->v11.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES;
    offer->v12.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES;
    offer->v13.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES;
    offer->depth_clip.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLIP_ENABLE_FEATURES_EXT;
    offer->robustness.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ROBUSTNESS_2_FEATURES_EXT;
    offer->maintenance5.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_5_FEATURES_KHR;
    offer->maintenance6.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_6_FEATURES_KHR;
    offer->placed.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_FEATURES_EXT;

    // A structure may be asked for only when its extension is there.
    void **next = &offer->core.pNext;
#define PP_CHAIN(member)                                                                           \
    do {                                                                                           \
        *next = &offer->member;                                                                    \
        next = &offer->member.pNext;                                                               \
    } while (0)
    PP_CHAIN(v11);
    PP_CHAIN(v12);
    PP_CHAIN(v13);

    for (uint32_t i = 0U; i < count; i++) {
        const char *const name = properties[i].extensionName;
#define PP_HAS(flag, extension, ...)                                                               \
    if (!offer->flag && strcmp(name, extension) == 0) {                                            \
        offer->flag = true;                                                                        \
        offer->enabled[offer->enabled_count++] = extension;                                        \
        __VA_ARGS__;                                                                               \
    }
        PP_HAS(has_swapchain, "VK_KHR_swapchain", (void)0)
        PP_HAS(has_load_store, "VK_KHR_load_store_op_none", (void)0)
        PP_HAS(has_depth_clip, "VK_EXT_depth_clip_enable", PP_CHAIN(depth_clip))
        PP_HAS(has_robustness, "VK_EXT_robustness2", PP_CHAIN(robustness))
        PP_HAS(has_maintenance5, "VK_KHR_maintenance5", PP_CHAIN(maintenance5))
        PP_HAS(has_maintenance6, "VK_KHR_maintenance6", PP_CHAIN(maintenance6))
        PP_HAS(has_map2, "VK_KHR_map_memory2", (void)0)
        PP_HAS(has_placed, "VK_EXT_map_memory_placed", PP_CHAIN(placed))
        PP_HAS(has_host, "VK_EXT_external_memory_host", (void)0)
#undef PP_HAS
    }
#undef PP_CHAIN
    // Swapchain is noted for K2 alone: without a window it is not to be enabled.
    for (uint32_t i = 0U; i < offer->enabled_count; i++) {
        if (strcmp(offer->enabled[i], "VK_KHR_swapchain") == 0) {
            offer->enabled[i] = offer->enabled[--offer->enabled_count];
            break;
        }
    }
    pp_vk.vkGetPhysicalDeviceFeatures2(pp_vk.physical, &offer->core);
    return true;
}

static bool load_device_functions(pp_probe_t *probe) {
#define PP_LOAD(name)                                                                              \
    pp_vk.name = (PFN_##name)pp_vk.vkGetDeviceProcAddr(pp_vk.device, #name);                       \
    if (pp_vk.name == NULL) {                                                                      \
        pp_probe_fail(probe, "missing=%s", #name);                                                 \
        return false;                                                                              \
    }
    PP_VK_DEVICE_FUNCTIONS(PP_LOAD)
#undef PP_LOAD
#define PP_LOAD(name) pp_vk.name = (PFN_##name)pp_vk.vkGetDeviceProcAddr(pp_vk.device, #name);
    PP_VK_OPTIONAL_FUNCTIONS(PP_LOAD)
#undef PP_LOAD
    return true;
}

static bool create_device(pp_probe_t *probe) {
    static VkQueueFamilyProperties families[16];
    uint32_t count = 16U;
    pp_vk.vkGetPhysicalDeviceQueueFamilyProperties(pp_vk.physical, &count, families);
    uint32_t family = count;
    for (uint32_t i = 0U; i < count; i++) {
        if ((families[i].queueFlags & VK_QUEUE_GRAPHICS_BIT) != 0U) {
            family = i;
            break;
        }
    }
    if (family == count) {
        pp_probe_fail(probe, "graphics_queue=none");
        return false;
    }
    static pp_vk_offer_t offer;
    if (!query_offer(probe, &offer)) {
        return false;
    }
    pp_vk.family = family;
    pp_vk.timestamp_bits = families[family].timestampValidBits;

    VkPhysicalDeviceExternalMemoryHostPropertiesEXT host = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_HOST_PROPERTIES_EXT,
    };
    VkPhysicalDeviceMapMemoryPlacedPropertiesEXT placed = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_PROPERTIES_EXT,
        .pNext = &host,
    };
    VkPhysicalDeviceProperties2 properties = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2,
        .pNext = &placed,
    };
    pp_vk.vkGetPhysicalDeviceProperties2(pp_vk.physical, &properties);
    pp_vk.timestamp_period = properties.properties.limits.timestampPeriod;
    pp_vk.placed_alignment = placed.minPlacedMemoryMapAlignment;
    pp_vk.import_alignment = host.minImportedHostPointerAlignment;
    pp_vk.vkGetPhysicalDeviceMemoryProperties(pp_vk.physical, &pp_vk.memory);

    const float priority = 1.0F;
    const VkDeviceQueueCreateInfo queue = {
        .sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
        .queueFamilyIndex = family,
        .queueCount = 1U,
        .pQueuePriorities = &priority,
    };
    const VkDeviceCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
        .pNext = &offer.core,
        .queueCreateInfoCount = 1U,
        .pQueueCreateInfos = &queue,
        .enabledExtensionCount = offer.enabled_count,
        .ppEnabledExtensionNames = offer.enabled,
    };
    if (!pp_vk_check(probe, pp_vk.vkCreateDevice(pp_vk.physical, &info, NULL, &pp_vk.device),
                     "vkCreateDevice")) {
        pp_vk.device = NULL;
        return false;
    }
    if (!load_device_functions(probe)) {
        pp_vk.device = NULL;
        return false;
    }
    pp_vk.vkGetDeviceQueue(pp_vk.device, family, 0U, &pp_vk.queue);
    return true;
}

bool pp_vk_ready(pp_probe_t *probe, const char *library) {
    if (open_instance(probe, library) && (pp_vk.device != NULL || create_device(probe))) {
        return true;
    }
    pp_probe_fail(probe, "no device");
    return false;
}

// K2: what DXVK requires of a device for Direct3D 9 (dxvk_device_info.cpp). fillModeNonSolid and
// VK_KHR_swapchain are the two known gaps, which are printed and not counted.
static void row_k2(pp_probe_t *probe) {
    static pp_vk_offer_t offer;
    if (!query_offer(probe, &offer)) {
        return;
    }
    VkPhysicalDeviceExternalMemoryHostPropertiesEXT host = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_HOST_PROPERTIES_EXT,
    };
    VkPhysicalDeviceMapMemoryPlacedPropertiesEXT placed = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_PROPERTIES_EXT,
        .pNext = &host,
    };
    VkPhysicalDeviceProperties2 properties = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2,
        .pNext = &placed,
    };
    pp_vk.vkGetPhysicalDeviceProperties2(pp_vk.physical, &properties);
    VkPhysicalDeviceMemoryProperties memory;
    pp_vk.vkGetPhysicalDeviceMemoryProperties(pp_vk.physical, &memory);
    const VkPhysicalDeviceProperties *const device = &properties.properties;
    pp_probe_fact(
        probe, "api=%u.%u.%u driver=%u.%u.%u", VK_API_VERSION_MAJOR(device->apiVersion),
        VK_API_VERSION_MINOR(device->apiVersion), VK_API_VERSION_PATCH(device->apiVersion),
        VK_API_VERSION_MAJOR(device->driverVersion), VK_API_VERSION_MINOR(device->driverVersion),
        VK_API_VERSION_PATCH(device->driverVersion));
    pp_probe_fact(probe, "heap_mb=%llu placed_alignment=%llu import_alignment=%llu",
                  (unsigned long long)(memory.memoryHeaps[0].size >> 20),
                  (unsigned long long)placed.minPlacedMemoryMapAlignment,
                  (unsigned long long)host.minImportedHostPointerAlignment);
    pp_probe_fact(probe, "fillModeNonSolid=%s swapchain=%s",
                  offer.core.features.fillModeNonSolid ? "yes" : "no",
                  offer.has_swapchain ? "yes" : "no");

    static char missing[2000];
    size_t used = 0U;
    missing[0] = '\0';
#define PP_NEED(have, name)                                                                        \
    if (!(have) && used + 64U < sizeof missing) {                                                  \
        used += (size_t)snprintf(missing + used, sizeof missing - used, " %s", name);              \
    }
#define PP_CORE(name) PP_NEED(offer.core.features.name, #name)
#define PP_V11(name) PP_NEED(offer.v11.name, #name)
#define PP_V12(name) PP_NEED(offer.v12.name, #name)
#define PP_V13(name) PP_NEED(offer.v13.name, #name)
    PP_NEED(device->apiVersion >= VK_API_VERSION_1_3, "Vulkan1.3")
    PP_NEED(device->limits.maxPushConstantsSize >= 256U, "pushConstants256")
    PP_CORE(depthBiasClamp)
    PP_CORE(depthClamp)
    PP_CORE(dualSrcBlend)
    PP_CORE(fragmentStoresAndAtomics)
    PP_CORE(fullDrawIndexUint32)
    PP_CORE(geometryShader)
    PP_CORE(imageCubeArray)
    PP_CORE(independentBlend)
    PP_CORE(multiDrawIndirect)
    PP_CORE(multiViewport)
    PP_CORE(occlusionQueryPrecise)
    PP_CORE(robustBufferAccess)
    PP_CORE(sampleRateShading)
    PP_CORE(samplerAnisotropy)
    PP_CORE(shaderClipDistance)
    PP_CORE(shaderCullDistance)
    PP_CORE(shaderImageGatherExtended)
    PP_CORE(shaderInt16)
    PP_CORE(shaderInt64)
    PP_CORE(shaderSampledImageArrayDynamicIndexing)
    PP_CORE(textureCompressionBC)
    PP_V11(shaderDrawParameters)
    PP_V11(storageBuffer16BitAccess)
    PP_V12(bufferDeviceAddress)
    PP_V12(descriptorIndexing)
    PP_V12(storageBuffer8BitAccess)
    PP_V12(descriptorBindingSampledImageUpdateAfterBind)
    PP_V12(descriptorBindingUpdateUnusedWhilePending)
    PP_V12(descriptorBindingPartiallyBound)
    PP_V12(hostQueryReset)
    PP_V12(runtimeDescriptorArray)
    PP_V12(samplerMirrorClampToEdge)
    PP_V12(scalarBlockLayout)
    PP_V12(shaderInt8)
    PP_V12(timelineSemaphore)
    PP_V12(uniformBufferStandardLayout)
    PP_V12(vulkanMemoryModel)
    PP_V13(inlineUniformBlock)
    PP_V13(computeFullSubgroups)
    PP_V13(dynamicRendering)
    PP_V13(maintenance4)
    PP_V13(shaderDemoteToHelperInvocation)
    PP_V13(shaderZeroInitializeWorkgroupMemory)
    PP_V13(subgroupSizeControl)
    PP_V13(synchronization2)
    PP_NEED(offer.depth_clip.depthClipEnable, "depthClipEnable")
    PP_NEED(offer.robustness.robustBufferAccess2, "robustBufferAccess2")
    PP_NEED(offer.robustness.nullDescriptor, "nullDescriptor")
    PP_NEED(offer.maintenance5.maintenance5, "maintenance5")
    PP_NEED(offer.maintenance6.maintenance6, "maintenance6")
    PP_NEED(offer.has_load_store, "VK_KHR_load_store_op_none")
#undef PP_V13
#undef PP_V12
#undef PP_V11
#undef PP_CORE
#undef PP_NEED
    if (used > 0U) {
        pp_probe_fail(probe, "missing:%s", missing);
    } else {
        pp_probe_fact(probe, "missing=nothing_else");
    }
}

// K3: the device twice, timed, as the driver compiles kernels of its own for each.
static void row_k3(pp_probe_t *probe) {
    close_device();
    double start = pp_probe_now_ms();
    if (!create_device(probe)) {
        return;
    }
    pp_probe_fact(probe, "first_ms=%.0f", pp_probe_now_ms() - start);
    close_device();
    start = pp_probe_now_ms();
    if (!create_device(probe)) {
        return;
    }
    pp_probe_fact(probe, "second_ms=%.0f", pp_probe_now_ms() - start);
}

void pp_probe_vulkan_row(const char *library, uint32_t row, uint32_t flags, pp_probe_t *probe) {
    if ((flags & PP_PROBE_FLAG_NEW_DEVICE) != 0U) {
        abandon_device();
    }
    switch (row) {
    case PP_PROBE_K0:
        if (open_library(probe, library)) {
            pp_probe_fact(probe, "loaded");
        }
        break;
    case PP_PROBE_K1:
        close_instance();
        if (open_instance(probe, library)) {
            pp_probe_fact(probe, "devices=1");
        }
        break;
    case PP_PROBE_K2:
        if (open_instance(probe, library)) {
            row_k2(probe);
        } else {
            pp_probe_fail(probe, "no device");
        }
        break;
    case PP_PROBE_K3:
        if (open_instance(probe, library)) {
            row_k3(probe);
        } else {
            pp_probe_fail(probe, "no device");
        }
        break;
    case PP_PROBE_K6:
    case PP_PROBE_K10:
    case PP_PROBE_K11:
        if (pp_vk_ready(probe, library)) {
            pp_vk_row_render(probe, row, flags);
        }
        break;
    default:
        if (pp_vk_ready(probe, library)) {
            pp_vk_row_memory(probe, row, flags);
        }
        break;
    }
    end_row(probe->failed);
}

// NOLINTEND
