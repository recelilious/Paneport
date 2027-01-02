// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A driver library of our own for the trial of the Vulkan probe on a Mac, where KosmicKrisp finds
// no device: it opens the library that PP_STAND_IN_LIBRARY names (Mesa's software driver
// lavapipe), exports vk_icdGetInstanceProcAddr and passes everything through. It adds what
// lavapipe lacks, VK_EXT_map_memory_placed with an alignment of 16384, and carries out placed maps
// and the unmap with reserve itself, as KosmicKrisp does: a second mapping of the memory at the
// asked address, and a mapping without access in its place afterwards.
//
// PP_STAND_IN_FAULT breaks one thing, so that the trial can show that the probe names it and that
// a pass cannot be false: plain-map, placed-map, placed-address (the map lands elsewhere), reserve
// (the memory stays mapped after the unmap), import, pixel (a wrong pixel in every image copy),
// device-lost (at every submit) or geometry (the feature is missing).
//
// macOS only, and not part of the CMake build.

#include <dlfcn.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include <mach/mach.h>
#include <mach/mach_vm.h>

#define VK_NO_PROTOTYPES
#include <vulkan/vulkan_core.h>

#define PP_EXPORTED __attribute__((visibility("default")))
#define PP_ALLOCATIONS 4096U

typedef struct allocation_t {
    VkDeviceMemory memory;
    VkDeviceSize size;
    // The placed mapping, 0 for none.
    mach_vm_address_t placed;
} allocation_t;

static allocation_t s_allocations[PP_ALLOCATIONS];
static PFN_vkGetInstanceProcAddr s_get;
static VkInstance s_instance;

static PFN_vkGetDeviceProcAddr s_get_device;
static PFN_vkAllocateMemory s_allocate;
static PFN_vkFreeMemory s_free;
static PFN_vkMapMemory s_map;
static PFN_vkUnmapMemory s_unmap;
static PFN_vkQueueSubmit s_submit;
static PFN_vkQueueSubmit2 s_submit2;
static PFN_vkCmdCopyImageToBuffer s_copy_image;
static PFN_vkCmdPipelineBarrier s_barrier;
static PFN_vkCmdFillBuffer s_fill;

static int fault(const char *name) {
    const char *const value = getenv("PP_STAND_IN_FAULT");
    return value != NULL && strcmp(value, name) == 0;
}

static mach_vm_size_t whole_pages(VkDeviceSize size) {
    const mach_vm_size_t page = (mach_vm_size_t)getpagesize();
    return (size + page - 1U) / page * page;
}

static allocation_t *find(VkDeviceMemory memory) {
    for (uint32_t i = 0U; i < PP_ALLOCATIONS; i++) {
        if (s_allocations[i].memory == memory) {
            return &s_allocations[i];
        }
    }
    return NULL;
}

static VkResult VKAPI_CALL allocate_memory(VkDevice device, const VkMemoryAllocateInfo *info,
                                           const VkAllocationCallbacks *allocator,
                                           VkDeviceMemory *memory) {
    for (const VkBaseInStructure *next = info->pNext; next != NULL; next = next->pNext) {
        if (next->sType == VK_STRUCTURE_TYPE_IMPORT_MEMORY_HOST_POINTER_INFO_EXT &&
            fault("import")) {
            return VK_ERROR_INVALID_EXTERNAL_HANDLE;
        }
    }
    const VkResult result = s_allocate(device, info, allocator, memory);
    if (result == VK_SUCCESS) {
        allocation_t *const slot = find(VK_NULL_HANDLE);
        if (slot != NULL) {
            slot->memory = *memory;
            slot->size = info->allocationSize;
            slot->placed = 0;
        }
    }
    return result;
}

static void VKAPI_CALL free_memory(VkDevice device, VkDeviceMemory memory,
                                   const VkAllocationCallbacks *allocator) {
    allocation_t *const slot = memory != VK_NULL_HANDLE ? find(memory) : NULL;
    if (slot != NULL) {
        if (slot->placed != 0) {
            (void)mach_vm_deallocate(mach_task_self(), slot->placed, whole_pages(slot->size));
        }
        memset(slot, 0, sizeof *slot);
    }
    s_free(device, memory, allocator);
}

static VkResult VKAPI_CALL map_memory(VkDevice device, VkDeviceMemory memory, VkDeviceSize offset,
                                      VkDeviceSize size, VkMemoryMapFlags flags, void **data) {
    if (fault("plain-map")) {
        (void)fprintf(stderr, "stand-in: plain map refused\n");
        return VK_ERROR_MEMORY_MAP_FAILED;
    }
    return s_map(device, memory, offset, size, flags, data);
}

static VkResult VKAPI_CALL map_memory2(VkDevice device, const VkMemoryMapInfoKHR *info,
                                       void **data) {
    if ((info->flags & VK_MEMORY_MAP_PLACED_BIT_EXT) == 0U) {
        return map_memory(device, info->memory, info->offset, info->size, 0U, data);
    }
    const VkMemoryMapPlacedInfoEXT *placed = NULL;
    for (const VkBaseInStructure *next = info->pNext; next != NULL; next = next->pNext) {
        if (next->sType == VK_STRUCTURE_TYPE_MEMORY_MAP_PLACED_INFO_EXT) {
            placed = (const VkMemoryMapPlacedInfoEXT *)next;
        }
    }
    allocation_t *const slot = find(info->memory);
    void *source = NULL;
    if (fault("placed-map") || placed == NULL || slot == NULL || slot->placed != 0 ||
        s_map(device, info->memory, 0U, VK_WHOLE_SIZE, 0U, &source) != VK_SUCCESS) {
        (void)fprintf(stderr, "stand-in: placed map refused\n");
        return VK_ERROR_MEMORY_MAP_FAILED;
    }
    const int elsewhere = fault("placed-address");
    mach_vm_address_t address =
        elsewhere ? 0U : (mach_vm_address_t)(uintptr_t)placed->pPlacedAddress;
    vm_prot_t current = VM_PROT_NONE;
    vm_prot_t maximum = VM_PROT_NONE;
    const kern_return_t result = mach_vm_remap(
        mach_task_self(), &address, whole_pages(slot->size), 0,
        elsewhere ? VM_FLAGS_ANYWHERE : VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE, mach_task_self(),
        (mach_vm_address_t)(uintptr_t)source, 0, &current, &maximum, VM_INHERIT_DEFAULT);
    s_unmap(device, info->memory);
    if (result != KERN_SUCCESS) {
        (void)fprintf(stderr, "stand-in: mach_vm_remap failed: %d\n", result);
        return VK_ERROR_MEMORY_MAP_FAILED;
    }
    slot->placed = address;
    *data = (void *)(uintptr_t)address;
    return VK_SUCCESS;
}

static void VKAPI_CALL unmap_memory(VkDevice device, VkDeviceMemory memory) {
    allocation_t *const slot = find(memory);
    if (slot != NULL && slot->placed != 0) {
        (void)mach_vm_deallocate(mach_task_self(), slot->placed, whole_pages(slot->size));
        slot->placed = 0;
        return;
    }
    s_unmap(device, memory);
}

static VkResult VKAPI_CALL unmap_memory2(VkDevice device, const VkMemoryUnmapInfoKHR *info) {
    allocation_t *const slot = find(info->memory);
    if (slot == NULL || slot->placed == 0) {
        s_unmap(device, info->memory);
        return VK_SUCCESS;
    }
    if ((info->flags & VK_MEMORY_UNMAP_RESERVE_BIT_EXT) == 0U) {
        unmap_memory(device, info->memory);
        return VK_SUCCESS;
    }
    if (!fault("reserve")) {
        mach_vm_address_t address = slot->placed;
        const kern_return_t result =
            mach_vm_map(mach_task_self(), &address, whole_pages(slot->size), 0,
                        VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE, MEMORY_OBJECT_NULL, 0, 0, VM_PROT_NONE,
                        VM_PROT_READ | VM_PROT_WRITE, VM_INHERIT_DEFAULT);
        if (result != KERN_SUCCESS) {
            (void)fprintf(stderr, "stand-in: mach_vm_map failed: %d\n", result);
            return VK_ERROR_MEMORY_MAP_FAILED;
        }
    }
    slot->placed = 0;
    return VK_SUCCESS;
}

static VkResult VKAPI_CALL queue_submit(VkQueue queue, uint32_t count, const VkSubmitInfo *submits,
                                        VkFence fence) {
    return fault("device-lost") ? VK_ERROR_DEVICE_LOST : s_submit(queue, count, submits, fence);
}

static VkResult VKAPI_CALL queue_submit2(VkQueue queue, uint32_t count,
                                         const VkSubmitInfo2 *submits, VkFence fence) {
    return fault("device-lost") ? VK_ERROR_DEVICE_LOST : s_submit2(queue, count, submits, fence);
}

static void VKAPI_CALL copy_image_to_buffer(VkCommandBuffer commands, VkImage image,
                                            VkImageLayout layout, VkBuffer buffer, uint32_t count,
                                            const VkBufferImageCopy *regions) {
    s_copy_image(commands, image, layout, buffer, count, regions);
    if (fault("pixel") && count > 0U) {
        const VkMemoryBarrier barrier = {
            .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
            .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT,
            .dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT,
        };
        s_barrier(commands, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0U, 1U,
                  &barrier, 0U, NULL, 0U, NULL);
        s_fill(commands, buffer, regions[0].bufferOffset, 4U, 0xFFEFCDABU);
    }
}

static VkResult VKAPI_CALL enumerate_extensions(VkPhysicalDevice physical, const char *layer,
                                                uint32_t *count,
                                                VkExtensionProperties *properties) {
    const PFN_vkEnumerateDeviceExtensionProperties real =
        (PFN_vkEnumerateDeviceExtensionProperties)s_get(s_instance,
                                                        "vkEnumerateDeviceExtensionProperties");
    uint32_t own = 0U;
    VkResult result = real(physical, layer, &own, NULL);
    if (result != VK_SUCCESS) {
        return result;
    }
    if (properties == NULL) {
        *count = own + 1U;
        return VK_SUCCESS;
    }
    const uint32_t room = *count;
    uint32_t got = room;
    result = real(physical, layer, &got, properties);
    if (result == VK_SUCCESS && got < room) {
        memset(&properties[got], 0, sizeof properties[got]);
        (void)snprintf(properties[got].extensionName, sizeof properties[got].extensionName, "%s",
                       VK_EXT_MAP_MEMORY_PLACED_EXTENSION_NAME);
        properties[got].specVersion = 1U;
        got++;
    } else if (result == VK_SUCCESS) {
        result = VK_INCOMPLETE;
    }
    *count = got;
    return result;
}

static void VKAPI_CALL get_features2(VkPhysicalDevice physical,
                                     VkPhysicalDeviceFeatures2 *features) {
    const PFN_vkGetPhysicalDeviceFeatures2 real =
        (PFN_vkGetPhysicalDeviceFeatures2)s_get(s_instance, "vkGetPhysicalDeviceFeatures2");
    real(physical, features);
    for (VkBaseOutStructure *next = features->pNext; next != NULL; next = next->pNext) {
        if (next->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_FEATURES_EXT) {
            VkPhysicalDeviceMapMemoryPlacedFeaturesEXT *const placed =
                (VkPhysicalDeviceMapMemoryPlacedFeaturesEXT *)next;
            placed->memoryMapPlaced = VK_TRUE;
            placed->memoryMapRangePlaced = VK_FALSE;
            placed->memoryUnmapReserve = VK_TRUE;
        }
    }
    if (fault("geometry")) {
        features->features.geometryShader = VK_FALSE;
    }
}

static void VKAPI_CALL get_properties2(VkPhysicalDevice physical,
                                       VkPhysicalDeviceProperties2 *properties) {
    const PFN_vkGetPhysicalDeviceProperties2 real =
        (PFN_vkGetPhysicalDeviceProperties2)s_get(s_instance, "vkGetPhysicalDeviceProperties2");
    real(physical, properties);
    for (VkBaseOutStructure *next = properties->pNext; next != NULL; next = next->pNext) {
        if (next->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_PROPERTIES_EXT) {
            ((VkPhysicalDeviceMapMemoryPlacedPropertiesEXT *)next)->minPlacedMemoryMapAlignment =
                16384U;
        }
    }
}

static PFN_vkVoidFunction VKAPI_CALL get_device_proc(VkDevice device, const char *name);

// lavapipe does not know the extension: it is taken out of the request, and its features with it.
static VkResult VKAPI_CALL create_device(VkPhysicalDevice physical, const VkDeviceCreateInfo *info,
                                         const VkAllocationCallbacks *allocator, VkDevice *device) {
    const PFN_vkCreateDevice real = (PFN_vkCreateDevice)s_get(s_instance, "vkCreateDevice");
    const char *names[64];
    uint32_t count = 0U;
    for (uint32_t i = 0U; i < info->enabledExtensionCount && count < 64U; i++) {
        if (strcmp(info->ppEnabledExtensionNames[i], VK_EXT_MAP_MEMORY_PLACED_EXTENSION_NAME) !=
            0) {
            names[count++] = info->ppEnabledExtensionNames[i];
        }
    }
    VkDeviceCreateInfo copy = *info;
    copy.enabledExtensionCount = count;
    copy.ppEnabledExtensionNames = names;

    // The caller's chain is changed for the call and put back.
    VkBaseOutStructure *before = (VkBaseOutStructure *)&copy;
    VkBaseOutStructure *removed = NULL;
    VkBaseOutStructure *removed_after = NULL;
    while (before->pNext != NULL) {
        if (before->pNext->sType ==
            VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_FEATURES_EXT) {
            removed = before->pNext;
            removed_after = before;
            before->pNext = removed->pNext;
            break;
        }
        before = before->pNext;
    }
    const VkResult result = real(physical, &copy, allocator, device);
    if (removed != NULL) {
        removed_after->pNext = removed;
    }
    if (result != VK_SUCCESS) {
        return result;
    }
    s_get_device = (PFN_vkGetDeviceProcAddr)s_get(s_instance, "vkGetDeviceProcAddr");
#define PP_REAL(into, name) into = (PFN_##name)s_get_device(*device, #name)
    PP_REAL(s_allocate, vkAllocateMemory);
    PP_REAL(s_free, vkFreeMemory);
    PP_REAL(s_map, vkMapMemory);
    PP_REAL(s_unmap, vkUnmapMemory);
    PP_REAL(s_submit, vkQueueSubmit);
    PP_REAL(s_submit2, vkQueueSubmit2);
    PP_REAL(s_copy_image, vkCmdCopyImageToBuffer);
    PP_REAL(s_barrier, vkCmdPipelineBarrier);
    PP_REAL(s_fill, vkCmdFillBuffer);
#undef PP_REAL
    return result;
}

// The functions that the stand-in answers for itself, NULL for the rest.
static PFN_vkVoidFunction own(const char *name) {
    static const struct {
        const char *name;
        PFN_vkVoidFunction function;
    } functions[] = {
        {"vkGetDeviceProcAddr", (PFN_vkVoidFunction)get_device_proc},
        {"vkCreateDevice", (PFN_vkVoidFunction)create_device},
        {"vkEnumerateDeviceExtensionProperties", (PFN_vkVoidFunction)enumerate_extensions},
        {"vkGetPhysicalDeviceFeatures2", (PFN_vkVoidFunction)get_features2},
        {"vkGetPhysicalDeviceProperties2", (PFN_vkVoidFunction)get_properties2},
        {"vkAllocateMemory", (PFN_vkVoidFunction)allocate_memory},
        {"vkFreeMemory", (PFN_vkVoidFunction)free_memory},
        {"vkMapMemory", (PFN_vkVoidFunction)map_memory},
        {"vkMapMemory2KHR", (PFN_vkVoidFunction)map_memory2},
        {"vkUnmapMemory", (PFN_vkVoidFunction)unmap_memory},
        {"vkUnmapMemory2KHR", (PFN_vkVoidFunction)unmap_memory2},
        {"vkQueueSubmit", (PFN_vkVoidFunction)queue_submit},
        {"vkQueueSubmit2", (PFN_vkVoidFunction)queue_submit2},
        {"vkCmdCopyImageToBuffer", (PFN_vkVoidFunction)copy_image_to_buffer},
    };
    for (size_t i = 0U; i < sizeof functions / sizeof functions[0]; i++) {
        if (strcmp(functions[i].name, name) == 0) {
            return functions[i].function;
        }
    }
    return NULL;
}

static PFN_vkVoidFunction VKAPI_CALL get_device_proc(VkDevice device, const char *name) {
    const PFN_vkVoidFunction mine = own(name);
    return mine != NULL ? mine : s_get_device(device, name);
}

static VkResult VKAPI_CALL create_instance(const VkInstanceCreateInfo *info,
                                           const VkAllocationCallbacks *allocator,
                                           VkInstance *instance) {
    const PFN_vkCreateInstance real = (PFN_vkCreateInstance)s_get(NULL, "vkCreateInstance");
    const VkResult result = real(info, allocator, instance);
    if (result == VK_SUCCESS) {
        s_instance = *instance;
    }
    return result;
}

PP_EXPORTED PFN_vkVoidFunction VKAPI_CALL vk_icdGetInstanceProcAddr(VkInstance instance,
                                                                    const char *name);

PFN_vkVoidFunction VKAPI_CALL vk_icdGetInstanceProcAddr(VkInstance instance, const char *name) {
    if (s_get == NULL) {
        const char *const library = getenv("PP_STAND_IN_LIBRARY");
        void *const handle = library != NULL ? dlopen(library, RTLD_NOW | RTLD_LOCAL) : NULL;
        if (handle != NULL) {
            s_get = (PFN_vkGetInstanceProcAddr)dlsym(handle, "vk_icdGetInstanceProcAddr");
        }
        if (s_get == NULL) {
            const char *const error = dlerror();
            (void)fprintf(stderr, "stand-in: no library: %s\n",
                          error != NULL ? error : "PP_STAND_IN_LIBRARY is not set");
            return NULL;
        }
    }
    if (strcmp(name, "vkCreateInstance") == 0) {
        return (PFN_vkVoidFunction)create_instance;
    }
    const PFN_vkVoidFunction mine = instance != NULL ? own(name) : NULL;
    return mine != NULL ? mine : s_get(instance, name);
}
