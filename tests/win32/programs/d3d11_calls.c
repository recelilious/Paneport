// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_calls.exe: calls that Direct3D 11 allows, or refuses with an error, and that few games make
// (L8). A translation layer that ends the process at one of them takes the whole app along. The
// program draws nothing and needs no window. It copies patterns between resources and compares
// every byte that comes back:
//
//   mapping     what the device says about mapping default resources, and what Map,
//               WriteToSubresource and ReadFromSubresource do with one that cannot be mapped
//   updates     UpdateSubresource on staging buffers and textures, which Windows ignores
//   copies      between block-compressed and plain formats, where a block is one texel, and between
//               two block-compressed textures, for each pair of default and staging resources
//   lists       a command list that a deferred context executes, and what the lists write to
//               dynamic resources and constant buffers
//   surfaces    IDXGIDevice::CreateSurface, which may refuse but must return
//
// d3d11_calls.exe d3d12-first asks for a Direct3D 12 device, as an engine does that prefers it, and
// goes on with Direct3D 11. It runs only under Wine, where the device is refused.

#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11_3.h>
#include <dxgi.h>

#include "test_output.h"

// Releases a COM object and clears its pointer, when there is one.
#define RELEASE(object)                                                                            \
    do {                                                                                           \
        if ((object) != NULL) {                                                                    \
            (void)IUnknown_Release((IUnknown *)(object));                                          \
            (object) = NULL;                                                                       \
        }                                                                                          \
    } while (0)

// The textures of the copies, in blocks of the compressed side and texels of the plain side.
#define BLOCKS_WIDE 8U
#define BLOCKS_HIGH 6U
#define BLOCK_SIDE 4U
#define UNIT_BYTES_MAX 16U
#define COPY_BYTES_MAX (BLOCKS_WIDE * BLOCKS_HIGH * UNIT_BYTES_MAX)

// The part that is copied, in the same units, and where it goes.
#define PART_LEFT 1U
#define PART_TOP 2U
#define PART_WIDE 3U
#define PART_HIGH 2U
#define PART_TO_LEFT 4U
#define PART_TO_TOP 1U

// The updated resources: a buffer, and a texture whose rows are no multiple of four bytes.
#define BUFFER_BYTES 256U
#define BUFFER_PART_BYTES 32U
#define UPDATE_WIDE 13U
#define UPDATE_HIGH 7U

// How long a Direct3D 12 device may take to be refused. The call itself does next to nothing, and
// the limit leaves room for a slow runner.
#define D3D12_REFUSED_WITHIN_MS 5000U

// The side of the dynamic texture. Windows gives a wrong row pitch for much smaller ones when a
// deferred context maps them.
#define DYNAMIC_SIDE 64U

// How often a dynamic texture is read again while lists that write it wait.
#define TEXTURE_ROUNDS 8U

// How long a query may take to end.
#define QUERY_ENDS_WITHIN_MS 10000U

// Both kinds of access of the CPU: the enumeration's values are signed.
#define CPU_READ_WRITE ((UINT)D3D11_CPU_ACCESS_READ | (UINT)D3D11_CPU_ACCESS_WRITE)

// The seeds of the patterns.
#define SEED_SOURCE 11U
#define SEED_TARGET 77U

struct devices {
    ID3D11Device *device;
    ID3D11DeviceContext *context;
};

// A format of the copies. A unit is a block of a compressed format or a texel of a plain one.
struct format {
    DXGI_FORMAT format;
    bool compressed;
    unsigned unit_bytes;
};

static void report(struct pp_test_run *run, bool passed, const char *what) {
    pp_test_line(run, "calls: %s: %s", what, pp_test_verdict(passed));
    (void)pp_test_check(run, passed, what);
}

static uint8_t pattern(unsigned seed, size_t index) {
    return (uint8_t)((seed + (index * 7U) + (index / 251U)) & 0xffU);
}

static void fill(uint8_t *bytes, size_t count, unsigned seed) {
    for (size_t i = 0; i < count; i++) {
        bytes[i] = pattern(seed, i);
    }
}

static bool runs_under_wine(void) {
    const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// On Windows the program takes Microsoft's software device. Drivers of hardware lose the copies of
// a command list in another one, hang or crash.
static bool create_devices(struct devices *devices) {
    const D3D_DRIVER_TYPE type =
        runs_under_wine() ? D3D_DRIVER_TYPE_HARDWARE : D3D_DRIVER_TYPE_WARP;
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    const HRESULT result = D3D11CreateDevice(NULL, type, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                                             &devices->device, NULL, &devices->context);
    return (SUCCEEDED(result) && devices->device != NULL && devices->context != NULL) != 0;
}

static void release_devices(struct devices *devices) {
    RELEASE(devices->context);
    RELEASE(devices->device);
}

static unsigned cpu_access(D3D11_USAGE usage) {
    return usage == D3D11_USAGE_STAGING ? CPU_READ_WRITE : 0U;
}

static ID3D11Buffer *create_buffer(ID3D11Device *device, D3D11_USAGE usage, unsigned bind,
                                   unsigned access, const uint8_t *bytes) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = BUFFER_BYTES,
        .Usage = usage,
        .BindFlags = bind,
        .CPUAccessFlags = access,
    };
    const D3D11_SUBRESOURCE_DATA data = {bytes, 0U, 0U};
    ID3D11Buffer *buffer = NULL;
    if (FAILED(ID3D11Device_CreateBuffer(device, &description, bytes != NULL ? &data : NULL,
                                         &buffer))) {
        return NULL;
    }
    return buffer;
}

// Reads bytes of a staging resource, row by row.
static bool read_staging(ID3D11DeviceContext *context, ID3D11Resource *staging, size_t row_bytes,
                         unsigned rows, unsigned images, uint8_t *bytes) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (FAILED(ID3D11DeviceContext_Map(context, staging, 0U, D3D11_MAP_READ, 0U, &mapped)) ||
        mapped.pData == NULL) {
        return false;
    }
    for (unsigned image = 0; image < images; image++) {
        for (unsigned row = 0; row < rows; row++) {
            memcpy(bytes + ((((size_t)image * rows) + row) * row_bytes),
                   (const uint8_t *)mapped.pData + ((size_t)image * mapped.DepthPitch) +
                       ((size_t)row * mapped.RowPitch),
                   row_bytes);
        }
    }
    ID3D11DeviceContext_Unmap(context, staging, 0U);
    return true;
}

// Reads a whole buffer of any usage, through a staging buffer when it is not one.
static bool read_buffer(const struct devices *devices, ID3D11Buffer *buffer, uint8_t *bytes) {
    ID3D11Buffer *staging = create_buffer(devices->device, D3D11_USAGE_STAGING, 0U,
                                          cpu_access(D3D11_USAGE_STAGING), NULL);
    if (staging == NULL) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(devices->context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)buffer);
    const bool read =
        read_staging(devices->context, (ID3D11Resource *)staging, BUFFER_BYTES, 1U, 1U, bytes);
    RELEASE(staging);
    return read;
}

static unsigned side(const struct format *format) { return format->compressed ? BLOCK_SIDE : 1U; }

static ID3D11Texture2D *create_texture(ID3D11Device *device, const struct format *format,
                                       D3D11_USAGE usage, const uint8_t *bytes) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = BLOCKS_WIDE * side(format),
        .Height = BLOCKS_HIGH * side(format),
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format->format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = usage,
        .BindFlags = usage == D3D11_USAGE_DEFAULT ? D3D11_BIND_SHADER_RESOURCE : 0U,
        .CPUAccessFlags = cpu_access(usage),
    };
    const D3D11_SUBRESOURCE_DATA data = {bytes, BLOCKS_WIDE * format->unit_bytes, 0U};
    ID3D11Texture2D *texture = NULL;
    if (FAILED(ID3D11Device_CreateTexture2D(device, &description, bytes != NULL ? &data : NULL,
                                            &texture))) {
        return NULL;
    }
    return texture;
}

// ---- Mapping --------------------------------------------------------------------------------

// Whether a default buffer can be mapped, when the device says so.
static bool maps_default_buffer(const struct devices *devices) {
    uint8_t bytes[BUFFER_BYTES];
    fill(bytes, sizeof bytes, SEED_SOURCE);
    ID3D11Buffer *buffer = create_buffer(devices->device, D3D11_USAGE_DEFAULT,
                                         D3D11_BIND_SHADER_RESOURCE, CPU_READ_WRITE, bytes);
    if (buffer == NULL) {
        return false;
    }
    uint8_t read[BUFFER_BYTES] = {0};
    const bool same =
        (read_staging(devices->context, (ID3D11Resource *)buffer, BUFFER_BYTES, 1U, 1U, read) &&
         memcmp(read, bytes, sizeof bytes) == 0) != 0;
    RELEASE(buffer);
    return same;
}

static ID3D11Texture2D *create_default_texture(ID3D11Device *device, unsigned access,
                                               const uint8_t *bytes) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = BLOCKS_WIDE,
        .Height = BLOCKS_HIGH,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = access,
    };
    const D3D11_SUBRESOURCE_DATA data = {bytes, BLOCKS_WIDE * 4U, 0U};
    ID3D11Texture2D *texture = NULL;
    if (FAILED(ID3D11Device_CreateTexture2D(device, &description, &data, &texture))) {
        return NULL;
    }
    return texture;
}

// Whether a default texture can be mapped without a pointer and then written and read in place,
// when the device says so.
static bool maps_default_texture(const struct devices *devices, ID3D11Device3 *device3) {
    uint8_t bytes[(size_t)BLOCKS_WIDE * BLOCKS_HIGH * 4U];
    fill(bytes, sizeof bytes, SEED_SOURCE);
    ID3D11Texture2D *texture = create_default_texture(devices->device, CPU_READ_WRITE, bytes);
    if (texture == NULL) {
        return false;
    }
    uint8_t read[sizeof bytes] = {0};
    bool same = false;
    if (SUCCEEDED(ID3D11DeviceContext_Map(devices->context, (ID3D11Resource *)texture, 0U,
                                          D3D11_MAP_READ_WRITE, 0U, NULL))) {
        fill(bytes, sizeof bytes, SEED_TARGET);
        ID3D11Device3_WriteToSubresource(device3, (ID3D11Resource *)texture, 0U, NULL, bytes,
                                         BLOCKS_WIDE * 4U, 0U);
        ID3D11Device3_ReadFromSubresource(device3, read, BLOCKS_WIDE * 4U, 0U,
                                          (ID3D11Resource *)texture, 0U, NULL);
        ID3D11DeviceContext_Unmap(devices->context, (ID3D11Resource *)texture, 0U);
        same = memcmp(read, bytes, sizeof bytes) == 0;
    }
    RELEASE(texture);
    return same;
}

static void check_mapping(struct pp_test_run *run, const struct devices *devices) {
    D3D11_FEATURE_DATA_D3D11_OPTIONS1 options1 = {0};
    D3D11_FEATURE_DATA_D3D11_OPTIONS2 options2 = {0};
    ID3D11Device3 *device3 = NULL;
    const bool asked =
        (SUCCEEDED(ID3D11Device_CheckFeatureSupport(devices->device, D3D11_FEATURE_D3D11_OPTIONS1,
                                                    &options1, sizeof options1)) &&
         SUCCEEDED(ID3D11Device_CheckFeatureSupport(devices->device, D3D11_FEATURE_D3D11_OPTIONS2,
                                                    &options2, sizeof options2)) &&
         SUCCEEDED(ID3D11Device_QueryInterface(devices->device, &IID_ID3D11Device3,
                                               (void **)&device3))) != 0;
    report(run, asked, "the device answers what it supports");
    if (!asked) {
        return;
    }
    report(run, (!options1.MapOnDefaultBuffers || maps_default_buffer(devices)) != 0,
           "a default buffer can be mapped if the device says so");
    report(run, (!options2.MapOnDefaultTextures || maps_default_texture(devices, device3)) != 0,
           "a default texture can be mapped if the device says so");

    uint8_t bytes[(size_t)BLOCKS_WIDE * BLOCKS_HIGH * 4U];
    fill(bytes, sizeof bytes, SEED_SOURCE);
    ID3D11Texture2D *texture = create_default_texture(devices->device, 0U, bytes);
    ID3D11DeviceContext *deferred = NULL;
    (void)ID3D11Device_CreateDeferredContext(devices->device, 0U, &deferred);
    if (texture == NULL || deferred == NULL) {
        (void)pp_test_check(run, false, "calls: a default texture and a deferred context");
    } else {
        ID3D11Resource *resource = (ID3D11Resource *)texture;
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        report(run,
               (FAILED(ID3D11DeviceContext_Map(devices->context, resource, 0U, D3D11_MAP_WRITE, 0U,
                                               NULL)) &&
                FAILED(ID3D11DeviceContext_Map(devices->context, resource, 0U, D3D11_MAP_WRITE, 0U,
                                               &mapped))) != 0,
               "Map refuses a default texture that has no CPU access");
        report(run,
               (FAILED(ID3D11DeviceContext_Map(deferred, resource, 0U, D3D11_MAP_WRITE_DISCARD, 0U,
                                               NULL)) &&
                FAILED(ID3D11DeviceContext_Map(deferred, resource, 0U, D3D11_MAP_WRITE_DISCARD, 0U,
                                               &mapped))) != 0,
               "so does Map of a deferred context");
        // Neither call returns anything. All that counts is that the program goes on.
        uint8_t other[sizeof bytes];
        fill(other, sizeof other, SEED_TARGET);
        ID3D11Device3_WriteToSubresource(device3, resource, 0U, NULL, other, BLOCKS_WIDE * 4U, 0U);
        ID3D11Device3_ReadFromSubresource(device3, other, BLOCKS_WIDE * 4U, 0U, resource, 0U, NULL);
        report(run, true, "writing and reading it in place without a map returns");
    }
    RELEASE(deferred);
    RELEASE(texture);
    RELEASE(device3);
}

// ---- Updates --------------------------------------------------------------------------------

// Whether a staging buffer has its first bytes still after an update. Windows drops the update
// without a word, on every kind of device, and a game was made with that.
static bool ignores_buffer_update(const struct devices *devices, ID3D11DeviceContext *recorder) {
    uint8_t expected[BUFFER_BYTES];
    uint8_t update[BUFFER_BYTES];
    fill(expected, sizeof expected, SEED_SOURCE);
    fill(update, sizeof update, SEED_TARGET);
    ID3D11Buffer *buffer = create_buffer(devices->device, D3D11_USAGE_STAGING, 0U,
                                         cpu_access(D3D11_USAGE_STAGING), expected);
    if (buffer == NULL) {
        return false;
    }
    ID3D11DeviceContext_UpdateSubresource(recorder, (ID3D11Resource *)buffer, 0U, NULL, update, 0U,
                                          0U);
    bool played = true;
    if (recorder != devices->context) {
        ID3D11CommandList *list = NULL;
        played = SUCCEEDED(ID3D11DeviceContext_FinishCommandList(recorder, FALSE, &list)) != 0;
        if (played) {
            ID3D11DeviceContext_ExecuteCommandList(devices->context, list, FALSE);
        }
        RELEASE(list);
    }
    uint8_t read[BUFFER_BYTES] = {0};
    const bool same =
        (played &&
         read_staging(devices->context, (ID3D11Resource *)buffer, BUFFER_BYTES, 1U, 1U, read) &&
         memcmp(read, expected, sizeof expected) == 0) != 0;
    RELEASE(buffer);
    return same;
}

// The same for a staging texture, updated whole and in part.
static bool ignores_texture_update(const struct devices *devices) {
    uint8_t expected[(size_t)UPDATE_WIDE * UPDATE_HIGH];
    uint8_t update[sizeof expected];
    fill(expected, sizeof expected, SEED_SOURCE);
    fill(update, sizeof update, SEED_TARGET);
    const D3D11_SUBRESOURCE_DATA data = {expected, UPDATE_WIDE, 0U};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = UPDATE_WIDE,
        .Height = UPDATE_HIGH,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = cpu_access(D3D11_USAGE_STAGING),
    };
    ID3D11Texture2D *texture = NULL;
    if (FAILED(ID3D11Device_CreateTexture2D(devices->device, &description, &data, &texture))) {
        return false;
    }
    const D3D11_BOX box = {3U, 2U, 0U, 10U, 6U, 1U};
    ID3D11DeviceContext_UpdateSubresource(devices->context, (ID3D11Resource *)texture, 0U, NULL,
                                          update, UPDATE_WIDE, 0U);
    ID3D11DeviceContext_UpdateSubresource(devices->context, (ID3D11Resource *)texture, 0U, &box,
                                          update, UPDATE_WIDE, 0U);
    uint8_t read[sizeof expected] = {0};
    const bool same = (read_staging(devices->context, (ID3D11Resource *)texture, UPDATE_WIDE,
                                    UPDATE_HIGH, 1U, read) &&
                       memcmp(read, expected, sizeof expected) == 0) != 0;
    RELEASE(texture);
    return same;
}

// Whether Map of the second subresource fails for a staging texture that has one.
static bool refuses_missing_subresource(const struct devices *devices) {
    const struct format format = {DXGI_FORMAT_R32G32_UINT, false, 8U};
    ID3D11Texture2D *texture = create_texture(devices->device, &format, D3D11_USAGE_STAGING, NULL);
    if (texture == NULL) {
        return false;
    }
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const HRESULT result = ID3D11DeviceContext_Map(devices->context, (ID3D11Resource *)texture, 1U,
                                                   D3D11_MAP_READ, 0U, &mapped);
    RELEASE(texture);
    return FAILED(result) != 0;
}

static void check_updates(struct pp_test_run *run, const struct devices *devices) {
    report(run, ignores_buffer_update(devices, devices->context),
           "UpdateSubresource leaves a staging buffer as it is");
    ID3D11DeviceContext *deferred = NULL;
    const HRESULT made = ID3D11Device_CreateDeferredContext(devices->device, 0U, &deferred);
    report(run,
           (SUCCEEDED(made) && deferred != NULL && ignores_buffer_update(devices, deferred)) != 0,
           "so it does from a command list");
    RELEASE(deferred);
    report(run, ignores_texture_update(devices), "and a staging texture too");
    report(run, refuses_missing_subresource(devices),
           "Map refuses a subresource that a staging texture does not have");
}

// ---- Copies ---------------------------------------------------------------------------------

// Reads a whole texture of the copies, through a staging texture of its format when it is not one.
static bool read_texture(const struct devices *devices, const struct format *format,
                         D3D11_USAGE usage, ID3D11Texture2D *texture, uint8_t *bytes) {
    const size_t row_bytes = (size_t)BLOCKS_WIDE * format->unit_bytes;
    if (usage == D3D11_USAGE_STAGING) {
        return read_staging(devices->context, (ID3D11Resource *)texture, row_bytes, BLOCKS_HIGH, 1U,
                            bytes);
    }
    ID3D11Texture2D *staging = create_texture(devices->device, format, D3D11_USAGE_STAGING, NULL);
    if (staging == NULL) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(devices->context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)texture);
    const bool read = read_staging(devices->context, (ID3D11Resource *)staging, row_bytes,
                                   BLOCKS_HIGH, 1U, bytes);
    RELEASE(staging);
    return read;
}

// Copies a texture into another one, whole or in part, and compares every unit of the target.
static bool copies(const struct devices *devices, const struct format *from, D3D11_USAGE from_usage,
                   const struct format *to, D3D11_USAGE to_usage, bool part) {
    const size_t unit = from->unit_bytes;
    const size_t total = (size_t)BLOCKS_WIDE * BLOCKS_HIGH * unit;
    uint8_t source_bytes[COPY_BYTES_MAX];
    uint8_t expected[COPY_BYTES_MAX];
    uint8_t read[COPY_BYTES_MAX] = {0};
    fill(source_bytes, sizeof source_bytes, SEED_SOURCE);
    fill(expected, sizeof expected, SEED_TARGET);
    ID3D11Texture2D *source = create_texture(devices->device, from, from_usage, source_bytes);
    ID3D11Texture2D *target = create_texture(devices->device, to, to_usage, expected);
    bool same = false;
    if (source != NULL && target != NULL) {
        if (part) {
            const unsigned scale = side(from);
            const D3D11_BOX box = {
                PART_LEFT * scale,
                PART_TOP * scale,
                0U,
                (PART_LEFT + PART_WIDE) * scale,
                (PART_TOP + PART_HIGH) * scale,
                1U,
            };
            ID3D11DeviceContext_CopySubresourceRegion(
                devices->context, (ID3D11Resource *)target, 0U, PART_TO_LEFT * side(to),
                PART_TO_TOP * side(to), 0U, (ID3D11Resource *)source, 0U, &box);
            for (size_t row = 0; row < PART_HIGH; row++) {
                memcpy(expected + ((((PART_TO_TOP + row) * BLOCKS_WIDE) + PART_TO_LEFT) * unit),
                       source_bytes + ((((PART_TOP + row) * BLOCKS_WIDE) + PART_LEFT) * unit),
                       PART_WIDE * unit);
            }
        } else {
            ID3D11DeviceContext_CopySubresourceRegion(devices->context, (ID3D11Resource *)target,
                                                      0U, 0U, 0U, 0U, (ID3D11Resource *)source, 0U,
                                                      NULL);
            memcpy(expected, source_bytes, total);
        }
        same = (read_texture(devices, to, to_usage, target, read) &&
                memcmp(read, expected, total) == 0) != 0;
    }
    RELEASE(source);
    RELEASE(target);
    return same;
}

// The three kinds of copies.
enum kind { KIND_BLOCKS_TO_TEXELS, KIND_TEXELS_TO_BLOCKS, KIND_BLOCKS_TO_BLOCKS, KIND_COUNT };

// Copies units of 8 and of 16 bytes, which are the pairs of Microsoft's table of conversions.
static bool copies_both_sizes(const struct devices *devices, enum kind kind, D3D11_USAGE from,
                              D3D11_USAGE to) {
    static const struct format compressed[] = {
        {DXGI_FORMAT_BC1_UNORM, true, 8U},
        {DXGI_FORMAT_BC3_UNORM, true, 16U},
    };
    static const struct format plain[] = {
        {DXGI_FORMAT_R32G32_UINT, false, 8U},
        {DXGI_FORMAT_R32G32B32A32_UINT, false, 16U},
    };
    bool passed = true;
    for (size_t size = 0; size < 2U; size++) {
        const struct format *source =
            kind == KIND_TEXELS_TO_BLOCKS ? &plain[size] : &compressed[size];
        const struct format *target =
            kind == KIND_BLOCKS_TO_TEXELS ? &plain[size] : &compressed[size];
        if (!copies(devices, source, from, target, to, false) ||
            !copies(devices, source, from, target, to, true)) {
            passed = false;
        }
    }
    return passed;
}

static void check_copies(struct pp_test_run *run, const struct devices *devices) {
    static const D3D11_USAGE usages[] = {D3D11_USAGE_DEFAULT, D3D11_USAGE_STAGING};
    static const char *const usage_names[] = {"default", "staging"};
    static const char *const kinds[] = {"blocks to texels", "texels to blocks", "blocks to blocks"};
    for (int kind = 0; kind < KIND_COUNT; kind++) {
        for (size_t from = 0; from < 2U; from++) {
            for (size_t to = 0; to < 2U; to++) {
                const bool passed =
                    copies_both_sizes(devices, (enum kind)kind, usages[from], usages[to]);
                pp_test_line(run, "calls: a copy of %s, %s to %s: %s", kinds[kind],
                             usage_names[from], usage_names[to], pp_test_verdict(passed));
                (void)pp_test_check(run, passed, "calls: a copy");
            }
        }
    }
}

// ---- Command lists --------------------------------------------------------------------------

// The patterns that the lists write, in the order of the commands. The program uses the place of
// each one as its seed.
enum { PATTERN_BEFORE = 1, PATTERN_INNER_EARLY, PATTERN_INNER_LATE, PATTERN_AFTER, PATTERN_COUNT };

// The objects of the check of a list in a list.
struct lists {
    ID3D11DeviceContext *inner;
    ID3D11DeviceContext *outer;
    ID3D11CommandList *inner_list;
    ID3D11CommandList *outer_list;
    // Two dynamic buffers that both lists write, and a default buffer for each of the patterns.
    ID3D11Buffer *early;
    ID3D11Buffer *late;
    ID3D11Buffer *targets[PATTERN_COUNT];
    // A staging buffer that the inner list copies to.
    ID3D11Buffer *staging;
    ID3D11Query *inner_query;
    ID3D11Query *outer_query;
};

static bool create_lists(ID3D11Device *device, struct lists *lists) {
    const D3D11_QUERY_DESC query = {.Query = D3D11_QUERY_OCCLUSION, .MiscFlags = 0U};
    lists->early = create_buffer(device, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
                                 D3D11_CPU_ACCESS_WRITE, NULL);
    lists->late = create_buffer(device, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
                                D3D11_CPU_ACCESS_WRITE, NULL);
    lists->staging =
        create_buffer(device, D3D11_USAGE_STAGING, 0U, cpu_access(D3D11_USAGE_STAGING), NULL);
    bool created = (lists->early != NULL && lists->late != NULL && lists->staging != NULL) != 0;
    for (size_t i = 0; i < PATTERN_COUNT; i++) {
        lists->targets[i] =
            create_buffer(device, D3D11_USAGE_DEFAULT, D3D11_BIND_VERTEX_BUFFER, 0U, NULL);
        created = (created && lists->targets[i] != NULL) != 0;
    }
    return (created && SUCCEEDED(ID3D11Device_CreateQuery(device, &query, &lists->inner_query)) &&
            SUCCEEDED(ID3D11Device_CreateQuery(device, &query, &lists->outer_query)) &&
            SUCCEEDED(ID3D11Device_CreateDeferredContext(device, 0U, &lists->inner)) &&
            SUCCEEDED(ID3D11Device_CreateDeferredContext(device, 0U, &lists->outer)) &&
            lists->inner != NULL && lists->outer != NULL) != 0;
}

static void release_lists(struct lists *lists) {
    RELEASE(lists->inner_list);
    RELEASE(lists->outer_list);
    RELEASE(lists->inner);
    RELEASE(lists->outer);
    RELEASE(lists->early);
    RELEASE(lists->late);
    RELEASE(lists->staging);
    for (size_t i = 0; i < PATTERN_COUNT; i++) {
        RELEASE(lists->targets[i]);
    }
    RELEASE(lists->inner_query);
    RELEASE(lists->outer_query);
}

// Writes a pattern to a dynamic buffer and copies it to the pattern's target, in one context.
static bool record_pattern(ID3D11DeviceContext *context, ID3D11Buffer *dynamic,
                           const struct lists *lists, unsigned number) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (FAILED(ID3D11DeviceContext_Map(context, (ID3D11Resource *)dynamic, 0U,
                                       D3D11_MAP_WRITE_DISCARD, 0U, &mapped)) ||
        mapped.pData == NULL) {
        return false;
    }
    fill(mapped.pData, BUFFER_BYTES, number);
    ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)dynamic, 0U);
    ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)lists->targets[number],
                                     (ID3D11Resource *)dynamic);
    return true;
}

static bool holds_pattern(const struct devices *devices, ID3D11Buffer *buffer, unsigned seed) {
    uint8_t expected[BUFFER_BYTES];
    uint8_t read[BUFFER_BYTES] = {0};
    fill(expected, sizeof expected, seed);
    return (read_buffer(devices, buffer, read) && memcmp(read, expected, sizeof read) == 0) != 0;
}

// Whether a query ends with the count 0: nothing is drawn while it runs.
static bool counts_nothing(ID3D11DeviceContext *context, ID3D11Query *query) {
    const ULONGLONG deadline = GetTickCount64() + QUERY_ENDS_WITHIN_MS;
    UINT64 samples = 1U;
    HRESULT result = S_FALSE;
    while ((result = ID3D11DeviceContext_GetData(context, (ID3D11Asynchronous *)query, &samples,
                                                 sizeof samples, 0U)) == S_FALSE &&
           GetTickCount64() < deadline) {
        Sleep(1U);
    }
    return (result == S_OK && samples == 0U) != 0;
}

// Records the inner list, and the outer one that executes it between two patterns of its own.
static bool record_lists(struct lists *lists) {
    ID3D11DeviceContext_Begin(lists->inner, (ID3D11Asynchronous *)lists->inner_query);
    ID3D11DeviceContext_End(lists->inner, (ID3D11Asynchronous *)lists->inner_query);
    if (!record_pattern(lists->inner, lists->early, lists, PATTERN_INNER_EARLY) ||
        !record_pattern(lists->inner, lists->late, lists, PATTERN_INNER_LATE)) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(lists->inner, (ID3D11Resource *)lists->staging,
                                     (ID3D11Resource *)lists->late);
    if (FAILED(ID3D11DeviceContext_FinishCommandList(lists->inner, FALSE, &lists->inner_list))) {
        return false;
    }
    // The query of the outer list runs while the inner list does.
    ID3D11DeviceContext_Begin(lists->outer, (ID3D11Asynchronous *)lists->outer_query);
    if (!record_pattern(lists->outer, lists->early, lists, PATTERN_BEFORE)) {
        return false;
    }
    ID3D11DeviceContext_ExecuteCommandList(lists->outer, lists->inner_list, FALSE);
    ID3D11DeviceContext_End(lists->outer, (ID3D11Asynchronous *)lists->outer_query);
    // The target of nobody gets what the inner list wrote, by a command that comes after it.
    ID3D11DeviceContext_CopyResource(lists->outer, (ID3D11Resource *)lists->targets[0],
                                     (ID3D11Resource *)lists->targets[PATTERN_INNER_EARLY]);
    return (record_pattern(lists->outer, lists->late, lists, PATTERN_AFTER) &&
            SUCCEEDED(ID3D11DeviceContext_FinishCommandList(lists->outer, FALSE,
                                                            &lists->outer_list))) != 0;
}

// Whether a dynamic buffer holds a pattern when the immediate context copies it.
static bool dynamic_holds(const struct devices *devices, const struct lists *lists,
                          ID3D11Buffer *dynamic, unsigned number) {
    ID3D11DeviceContext_CopyResource(devices->context, (ID3D11Resource *)lists->targets[0],
                                     (ID3D11Resource *)dynamic);
    return holds_pattern(devices, lists->targets[0], number);
}

// Whether the immediate context maps the memory that a list wrote last: it changes a part of a
// dynamic buffer without discarding it, and the rest must be the pattern still.
static bool maps_last_memory(const struct devices *devices, const struct lists *lists,
                             ID3D11Buffer *dynamic, unsigned number) {
    uint8_t expected[BUFFER_BYTES];
    uint8_t read[BUFFER_BYTES] = {0};
    fill(expected, sizeof expected, number);
    fill(expected, BUFFER_PART_BYTES, SEED_TARGET);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (FAILED(ID3D11DeviceContext_Map(devices->context, (ID3D11Resource *)dynamic, 0U,
                                       D3D11_MAP_WRITE_NO_OVERWRITE, 0U, &mapped)) ||
        mapped.pData == NULL) {
        return false;
    }
    fill(mapped.pData, BUFFER_PART_BYTES, SEED_TARGET);
    ID3D11DeviceContext_Unmap(devices->context, (ID3D11Resource *)dynamic, 0U);
    ID3D11DeviceContext_CopyResource(devices->context, (ID3D11Resource *)lists->targets[0],
                                     (ID3D11Resource *)dynamic);
    return (read_buffer(devices, lists->targets[0], read) &&
            memcmp(read, expected, sizeof read) == 0) != 0;
}

// Whether the state of a context is kept by a call that asks for it, and cleared by one that does
// not. The executed list is empty.
static bool keeps_state(const struct lists *lists) {
    D3D11_PRIMITIVE_TOPOLOGY kept = D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED;
    D3D11_PRIMITIVE_TOPOLOGY cleared = D3D11_PRIMITIVE_TOPOLOGY_LINELIST;
    ID3D11CommandList *empty = NULL;
    if (FAILED(ID3D11DeviceContext_FinishCommandList(lists->inner, FALSE, &empty))) {
        return false;
    }
    ID3D11DeviceContext_IASetPrimitiveTopology(lists->outer, D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
    ID3D11DeviceContext_ExecuteCommandList(lists->outer, empty, TRUE);
    ID3D11DeviceContext_IAGetPrimitiveTopology(lists->outer, &kept);
    ID3D11DeviceContext_ExecuteCommandList(lists->outer, empty, FALSE);
    ID3D11DeviceContext_IAGetPrimitiveTopology(lists->outer, &cleared);
    RELEASE(empty);
    return (kept == D3D11_PRIMITIVE_TOPOLOGY_LINELIST &&
            cleared == D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED) != 0;
}

static void check_lists(struct pp_test_run *run, const struct devices *devices) {
    struct lists lists = {0};
    if (!pp_test_check(run, create_lists(devices->device, &lists), "calls: the lists' objects")) {
        release_lists(&lists);
        return;
    }
    const bool recorded = record_lists(&lists);
    report(run, recorded, "a deferred context executes a command list");
    if (recorded) {
        // The program lets go of the inner list before the one that executes it runs.
        RELEASE(lists.inner_list);
        ID3D11DeviceContext_ExecuteCommandList(devices->context, lists.outer_list, FALSE);
        report(run,
               (counts_nothing(devices->context, lists.inner_query) &&
                counts_nothing(devices->context, lists.outer_query)) != 0,
               "the queries of both lists end");
        bool ordered = holds_pattern(devices, lists.targets[0], PATTERN_INNER_EARLY);
        for (unsigned i = PATTERN_BEFORE; i < PATTERN_COUNT; i++) {
            ordered = (holds_pattern(devices, lists.targets[i], i) && ordered) != 0;
        }
        report(run, ordered, "its commands run between those around it");
        report(run,
               (dynamic_holds(devices, &lists, lists.early, PATTERN_INNER_EARLY) &&
                dynamic_holds(devices, &lists, lists.late, PATTERN_AFTER)) != 0,
               "a dynamic buffer that both write keeps what came last");
        uint8_t expected[BUFFER_BYTES];
        uint8_t read[BUFFER_BYTES] = {0};
        fill(expected, sizeof expected, PATTERN_INNER_LATE);
        report(run,
               (read_staging(devices->context, (ID3D11Resource *)lists.staging, BUFFER_BYTES, 1U,
                             1U, read) &&
                memcmp(read, expected, sizeof read) == 0) != 0,
               "a staging buffer has what the inner list copied to it");
        // Both lists are gone now, and what they allocated may be used again.
        RELEASE(lists.outer_list);
        report(run,
               (maps_last_memory(devices, &lists, lists.early, PATTERN_INNER_EARLY) &&
                maps_last_memory(devices, &lists, lists.late, PATTERN_AFTER)) != 0,
               "the program maps the same memory after both lists are gone");
    }
    report(run, keeps_state(&lists), "the state is kept if the call asks for it, or cleared");
    release_lists(&lists);
}

// Executes what a deferred context has recorded.
static bool play(const struct devices *devices, ID3D11DeviceContext *deferred) {
    ID3D11CommandList *list = NULL;
    if (FAILED(ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
        return false;
    }
    ID3D11DeviceContext_ExecuteCommandList(devices->context, list, FALSE);
    RELEASE(list);
    return true;
}

// Whether a list changes a part of a default constant buffer with D3D11_COPY_NO_OVERWRITE. The
// context has not written the buffer before, or another list that it executed wrote it.
static bool updates_constants(const struct devices *devices, ID3D11DeviceContext1 *deferred,
                              ID3D11DeviceContext *inner) {
    uint8_t expected[BUFFER_BYTES];
    uint8_t update[BUFFER_BYTES];
    uint8_t read[BUFFER_BYTES] = {0};
    fill(expected, sizeof expected, SEED_SOURCE);
    fill(update, sizeof update, SEED_TARGET);
    ID3D11Buffer *constants = create_buffer(devices->device, D3D11_USAGE_DEFAULT,
                                            D3D11_BIND_CONSTANT_BUFFER, 0U, expected);
    if (constants == NULL) {
        return false;
    }
    bool recorded = true;
    if (inner != NULL) {
        ID3D11CommandList *list = NULL;
        fill(expected, sizeof expected, PATTERN_INNER_EARLY);
        ID3D11DeviceContext_UpdateSubresource(inner, (ID3D11Resource *)constants, 0U, NULL,
                                              expected, 0U, 0U);
        recorded = SUCCEEDED(ID3D11DeviceContext_FinishCommandList(inner, FALSE, &list)) != 0;
        if (recorded) {
            ID3D11DeviceContext1_ExecuteCommandList(deferred, list, FALSE);
        }
        RELEASE(list);
    }
    const D3D11_BOX box = {BUFFER_PART_BYTES, 0U, 0U, BUFFER_PART_BYTES * 2U, 1U, 1U};
    ID3D11DeviceContext1_UpdateSubresource1(deferred, (ID3D11Resource *)constants, 0U, &box, update,
                                            0U, 0U, D3D11_COPY_NO_OVERWRITE);
    memcpy(expected + BUFFER_PART_BYTES, update, BUFFER_PART_BYTES);
    const bool same =
        (recorded && play(devices, (ID3D11DeviceContext *)deferred) &&
         read_buffer(devices, constants, read) && memcmp(read, expected, sizeof read) == 0) != 0;
    RELEASE(constants);
    return same;
}

static bool write_dynamic_texture(ID3D11DeviceContext *context, ID3D11Texture2D *texture,
                                  unsigned seed) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (FAILED(ID3D11DeviceContext_Map(context, (ID3D11Resource *)texture, 0U,
                                       D3D11_MAP_WRITE_DISCARD, 0U, &mapped)) ||
        mapped.pData == NULL) {
        return false;
    }
    uint8_t bytes[DYNAMIC_SIDE * DYNAMIC_SIDE];
    fill(bytes, sizeof bytes, seed);
    for (size_t row = 0; row < DYNAMIC_SIDE; row++) {
        memcpy((uint8_t *)mapped.pData + (row * mapped.RowPitch), bytes + (row * DYNAMIC_SIDE),
               DYNAMIC_SIDE);
    }
    ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)texture, 0U);
    return true;
}

// Whether a dynamic texture keeps what a list wrote, also while other lists are recorded that
// write it and do not run.
static bool keeps_dynamic_texture(const struct devices *devices, ID3D11DeviceContext *deferred) {
    D3D11_TEXTURE2D_DESC description = {
        .Width = DYNAMIC_SIDE,
        .Height = DYNAMIC_SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    ID3D11Texture2D *texture = NULL;
    ID3D11Texture2D *staging = NULL;
    bool same =
        SUCCEEDED(ID3D11Device_CreateTexture2D(devices->device, &description, NULL, &texture)) != 0;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = cpu_access(D3D11_USAGE_STAGING);
    same =
        (same &&
         SUCCEEDED(ID3D11Device_CreateTexture2D(devices->device, &description, NULL, &staging)) &&
         write_dynamic_texture(deferred, texture, SEED_SOURCE) && play(devices, deferred)) != 0;
    uint8_t expected[DYNAMIC_SIDE * DYNAMIC_SIDE];
    fill(expected, sizeof expected, SEED_SOURCE);
    // Each round waits for the GPU, so that memory which was given back becomes free.
    for (unsigned round = 0; same && round < TEXTURE_ROUNDS; round++) {
        uint8_t read[sizeof expected] = {0};
        ID3D11DeviceContext_CopyResource(devices->context, (ID3D11Resource *)staging,
                                         (ID3D11Resource *)texture);
        same = (read_staging(devices->context, (ID3D11Resource *)staging, DYNAMIC_SIDE,
                             DYNAMIC_SIDE, 1U, read) &&
                memcmp(read, expected, sizeof read) == 0 &&
                write_dynamic_texture(deferred, texture, SEED_TARGET)) != 0;
    }
    RELEASE(staging);
    RELEASE(texture);
    return same;
}

static void check_list_updates(struct pp_test_run *run, const struct devices *devices) {
    ID3D11DeviceContext *deferred = NULL;
    ID3D11DeviceContext *inner = NULL;
    ID3D11DeviceContext1 *deferred1 = NULL;
    (void)ID3D11Device_CreateDeferredContext(devices->device, 0U, &deferred);
    (void)ID3D11Device_CreateDeferredContext(devices->device, 0U, &inner);
    if (deferred != NULL) {
        (void)ID3D11DeviceContext_QueryInterface(deferred, &IID_ID3D11DeviceContext1,
                                                 (void **)&deferred1);
    }
    if (inner == NULL || deferred1 == NULL) {
        (void)pp_test_check(run, false, "calls: two deferred contexts");
    } else {
        report(run, updates_constants(devices, deferred1, NULL),
               "a list changes a part of a constant buffer that it has not written");
        report(run, updates_constants(devices, deferred1, inner),
               "so does one that executed a list which wrote it");
        report(run, keeps_dynamic_texture(devices, inner),
               "a dynamic texture keeps what a list wrote");
    }
    RELEASE(deferred1);
    RELEASE(deferred);
    RELEASE(inner);
}

// ---- Surfaces and Direct3D 12 ---------------------------------------------------------------

static void check_surface(struct pp_test_run *run, const struct devices *devices) {
    IDXGIDevice *dxgi = NULL;
    if (!pp_test_check(run,
                       SUCCEEDED(ID3D11Device_QueryInterface(devices->device, &IID_IDXGIDevice,
                                                             (void **)&dxgi)) != 0,
                       "calls: IDXGIDevice")) {
        return;
    }
    const DXGI_SURFACE_DESC description = {
        BLOCKS_WIDE,
        BLOCKS_HIGH,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        {1U, 0U},
    };
    IDXGISurface *surface = NULL;
    const HRESULT result = IDXGIDevice_CreateSurface(
        dxgi, &description, 1U, DXGI_USAGE_RENDER_TARGET_OUTPUT, NULL, &surface);
    report(run, SUCCEEDED(result) == (surface != NULL),
           "CreateSurface returns a surface or an error");
    RELEASE(surface);
    RELEASE(dxgi);
}

static void check_all(struct pp_test_run *run) {
    struct devices devices = {NULL, NULL};
    const bool created = create_devices(&devices);
    report(run, created, "a device of feature level 11_0");
    if (created) {
        check_mapping(run, &devices);
        check_updates(run, &devices);
        check_copies(run, &devices);
        check_lists(run, &devices);
        check_list_updates(run, &devices);
        check_surface(run, &devices);
        report(run, ID3D11Device_GetDeviceRemovedReason(devices.device) == S_OK,
               "the device is still there");
    }
    release_devices(&devices);
}

typedef HRESULT(WINAPI *create_d3d12_device)(IUnknown *adapter, D3D_FEATURE_LEVEL minimum,
                                             REFIID interface_id, void **device);

static void check_d3d12_first(struct pp_test_run *run) {
    // The interface of ID3D12Device, from d3d12.h, which nothing else here needs.
    static const GUID device_id = {
        0x189819f1,
        0x1db6,
        0x4b57,
        {0xbe, 0x54, 0x18, 0x21, 0x33, 0x9b, 0x85, 0xf7},
    };
    if (!pp_test_check(run, runs_under_wine(),
                       "calls: Windows may have Direct3D 12, so d3d12-first runs only under "
                       "Wine")) {
        return;
    }
    const HMODULE module = LoadLibraryW(L"d3d12.dll");
    create_d3d12_device create =
        module == NULL
            ? NULL
            : (create_d3d12_device)(void (*)(void))GetProcAddress(module, "D3D12CreateDevice");
    report(run, create != NULL, "d3d12.dll loads and has D3D12CreateDevice");
    if (create != NULL) {
        void *device = NULL;
        const ULONGLONG start = GetTickCount64();
        const HRESULT result = create(NULL, D3D_FEATURE_LEVEL_11_0, &device_id, &device);
        const ULONGLONG took = GetTickCount64() - start;
        report(run, (FAILED(result) && device == NULL) != 0, "it refuses a Direct3D 12 device");
        report(run, took < D3D12_REFUSED_WITHIN_MS, "it does so at once");
    }
    const struct format format = {DXGI_FORMAT_R32G32_UINT, false, 8U};
    struct devices devices = {NULL, NULL};
    const bool created = create_devices(&devices);
    report(run,
           (created && copies(&devices, &format, D3D11_USAGE_DEFAULT, &format, D3D11_USAGE_DEFAULT,
                              false)) != 0,
           "Direct3D 11 works after that");
    release_devices(&devices);
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"d3d11_calls", 0U, false};
    pp_test_line(&run, "calls: an %s build", PP_TEST_ARCHITECTURE);
    if (argc == 1) {
        check_all(&run);
    } else if (argc == 2 && strcmp(argv[1], "d3d12-first") == 0) {
        check_d3d12_first(&run);
    } else {
        (void)pp_test_check(&run, false, "the only argument is d3d12-first");
    }
    return pp_test_finish(&run, 0);
}
