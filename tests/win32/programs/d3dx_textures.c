// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3dx_textures.exe: what the small games of 2007 to 2014 ask of d3dx11_43.dll and d3dx10_43.dll
// at their first picture, above all shader resource views of pictures. It has no window. It writes
// its pictures and shaders itself, loads them from files, from memory and from a resource of its
// own, reads the textures back and compares them with what Microsoft's libraries give. The
// arguments name rows: d3dx11 or d3dx10; without one both run.
//
//   file      a BMP and a DDS file by a wide name and a PNG file by a narrow one
//   memory    the same three pictures, and a call that asks for no result
//   resource  a DDS picture in the program, by its name and by its number
//   options   one level and the description of the source, the levels of the file, and a cube map
//   errors    a missing file and resource, data that is no picture, and missing arguments. The view
//             of the caller stays as it was then
//   texture   the same file as a texture without a view
//   levels    the levels that the library makes: by default, and with a box and a point filter
//   srgb      pictures from and into sRGB formats, and the sRGB flags of the filters
//   slices    a DDS file with three slices, whose view shows the first one
//   blocks    DDS files in the formats of BC6H and BC7, which D3DX 10 refuses
//   filter    FilterTexture, and with D3DX 10 a copy of a part of a texture into another one
//   compile   shaders from files, and a resource that is missing
//   pump      a load through a thread pump
//   sprite    with D3DX 10, four sprites in batches of two, whose list ends where readable memory
//             ends
//
// The steps above levels print the last level of the squares with info: and do not compare it. The
// step levels compares all levels, of a picture made for it.
//
//   --warp         uses Microsoft's software device
//   --wrong-value  the first comparison of the run expects another value, so that the run must fail

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d10.h>
#include <d3d11.h>

#include "test_output.h"

// D3DX's "take it from the file" and "choose it", and its result for a resource that is missing.
#define FROM_FILE 0xFFFFFFFDU
#define CHOOSE 0xFFFFFFFFU
#define NO_SUCH_RESOURCE ((HRESULT)0x88760B59L)
#define INVALID_CALL ((HRESULT)0x8876086CL)

// D3DX's filters and their flags for sRGB. Those of D3DX 10 have the same values.
#define FILTER_NONE 1U
#define FILTER_POINT 2U
#define FILTER_LINEAR 3U
#define FILTER_BOX 5U
#define FILTER_SRGB_IN 0x200000U
#define FILTER_SRGB 0x600000U

// The pictures: 4x4 texels in four squares of one color each, with up to three levels.
#define SIDE 4U
#define LEVELS 3U
#define TEXELS (SIDE * SIDE)
#define DDS_HEADER 128U
#define DDS10_HEADER (DDS_HEADER + 20U)
#define DDS_BYTES_MAX 1024U
#define BMP_HEADER 54U
#define BMP_BYTES (BMP_HEADER + (TEXELS * 3U))
#define PNG_BYTES_MAX 256U
#define CUBE_FACES 6U

// What a view and a result hold before a call, so that a call which leaves them alone shows.
static IUnknown old_view;
#define OLD_VIEW (&old_view)
#define OLD_RESULT ((HRESULT)0x5555L)

// D3DX11_IMAGE_INFO and D3DX11_IMAGE_LOAD_INFO, which llvm-mingw has no header for. Those of
// D3DX 10 have the same members.
struct image_info {
    UINT width;
    UINT height;
    UINT depth;
    UINT array_size;
    UINT levels;
    UINT misc_flags;
    DXGI_FORMAT format;
    UINT dimension;
    UINT file_format;
};

struct load_info {
    UINT width;
    UINT height;
    UINT depth;
    UINT first_level;
    UINT levels;
    UINT usage;
    UINT bind_flags;
    UINT cpu_flags;
    UINT misc_flags;
    UINT format;
    UINT filter;
    UINT mip_filter;
    struct image_info *source;
};

typedef HRESULT(WINAPI *from_file_a)(void *device, const char *file, struct load_info *load,
                                     void *pump, IUnknown **object, HRESULT *result);
typedef HRESULT(WINAPI *from_file_w)(void *device, const wchar_t *file, struct load_info *load,
                                     void *pump, IUnknown **object, HRESULT *result);
typedef HRESULT(WINAPI *from_memory)(void *device, const void *data, SIZE_T bytes,
                                     struct load_info *load, void *pump, IUnknown **object,
                                     HRESULT *result);
typedef HRESULT(WINAPI *from_resource_a)(void *device, HMODULE module, const char *name,
                                         struct load_info *load, void *pump, IUnknown **object,
                                         HRESULT *result);
typedef HRESULT(WINAPI *from_resource_w)(void *device, HMODULE module, const wchar_t *name,
                                         struct load_info *load, void *pump, IUnknown **object,
                                         HRESULT *result);

typedef HRESULT(WINAPI *filter11)(ID3D11DeviceContext *context, ID3D11Resource *texture, UINT level,
                                  UINT filter);
typedef HRESULT(WINAPI *filter10)(ID3D10Resource *texture, UINT level, UINT filter);
// The macros are those of d3dcommon.h, and the blobs are taken as IUnknown.
typedef HRESULT(WINAPI *compile_file_a)(const char *file, const void *macros, void *include,
                                        const char *entry, const char *target, UINT flags,
                                        UINT effect_flags, void *pump, IUnknown **code,
                                        IUnknown **errors, HRESULT *result);
typedef HRESULT(WINAPI *compile_file_w)(const wchar_t *file, const void *macros, void *include,
                                        const char *entry, const char *target, UINT flags,
                                        UINT effect_flags, void *pump, IUnknown **code,
                                        IUnknown **errors, HRESULT *result);
typedef HRESULT(WINAPI *compile_resource_a)(HMODULE module, const char *name, const char *file,
                                            const void *macros, void *include, const char *entry,
                                            const char *target, UINT flags, UINT effect_flags,
                                            void *pump, IUnknown **code, IUnknown **errors,
                                            HRESULT *result);

// ID3DX11ThreadPump and ID3DX10ThreadPump, which have the same methods.
struct pump;
struct pump_methods {
    HRESULT(WINAPI *query_interface)(struct pump *pump, REFIID id, void **object);
    ULONG(WINAPI *add_ref)(struct pump *pump);
    ULONG(WINAPI *release)(struct pump *pump);
    HRESULT(WINAPI *add_work_item)(struct pump *pump, void *loader, void *processor,
                                   HRESULT *result, void **object);
    UINT(WINAPI *get_work_item_count)(struct pump *pump);
    HRESULT(WINAPI *wait_for_all_items)(struct pump *pump);
    HRESULT(WINAPI *process_device_work_items)(struct pump *pump, UINT count);
    HRESULT(WINAPI *purge_all_items)(struct pump *pump);
    HRESULT(WINAPI *get_queue_status)(struct pump *pump, UINT *load, UINT *process, UINT *device);
};
struct pump {
    const struct pump_methods *vtbl;
};
typedef HRESULT(WINAPI *create_pump)(UINT load_threads, UINT process_threads, struct pump **pump);

struct picture {
    const char *name;
    uint8_t bytes[DDS_BYTES_MAX];
    size_t size;
    // The texels of each level in the order of R8G8B8A8, and how many levels are compared.
    uint32_t texels[LEVELS][TEXELS];
    unsigned compared;
    char path_a[MAX_PATH];
    wchar_t path_w[MAX_PATH];
};

enum { PICTURE_BMP, PICTURE_PNG, PICTURE_DDS, PICTURES };

// What a texture and its view are. view_dimension is 0 for a texture without a view.
struct seen {
    UINT format;
    UINT view_dimension;
    UINT first_level;
    UINT view_levels;
    UINT width;
    UINT height;
    UINT levels;
    UINT array_size;
    uint32_t texels[LEVELS][TEXELS];
};

struct library {
    const char *row;
    const char *file;
    const char *prefix;
    HRESULT no_such_file;
    bool eleven;
};

struct check {
    struct pp_test_run *run;
    const struct library *library;
    const char *step;
    bool warp;
    bool wrong_value;
    HMODULE module;
    ID3D11Device *device11;
    ID3D11DeviceContext *context;
    ID3D10Device *device10;
    // One of the two devices, as the library takes it.
    void *device;
    from_file_a view_file_a;
    from_file_w view_file_w;
    from_memory view_memory;
    from_resource_a view_resource_a;
    from_resource_w view_resource_w;
    from_file_w texture_file_w;
    struct picture pictures[PICTURES];
};

static const struct library libraries[] = {
    {"d3dx11", "d3dx11_43.dll", "D3DX11", (HRESULT)0x887C0002L, true},
    {"d3dx10", "d3dx10_43.dll", "D3DX10", (HRESULT)0x88790002L, false},
};

// ---- Outcomes -------------------------------------------------------------------------------

static void report(struct check *check, const char *part, const char *what) {
    check->run->failures++;
    pp_test_line(check->run, "textures: %s: %s: %s: %s", check->library->row, check->step, part,
                 what);
}

static void expect(struct check *check, const char *part, const char *name, uint32_t is,
                   uint32_t wanted) {
    if (check->wrong_value) {
        check->wrong_value = false;
        wanted ^= 1U;
    }
    if (is != wanted) {
        char text[120];
        (void)snprintf(text, sizeof text, "%s is 0x%08X, not 0x%08X", name, (unsigned)is,
                       (unsigned)wanted);
        report(check, part, text);
    }
}

static bool made(struct check *check, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char text[120];
    (void)snprintf(text, sizeof text, "failed, HRESULT 0x%08lX", (unsigned long)result);
    report(check, call, text);
    return false;
}

static void release(void *object) {
    if (object != NULL) {
        (void)IUnknown_Release((IUnknown *)object);
    }
}

// ---- Outcomes of the libraries --------------------------------------------------------------

typedef void (*any_function)(void);

// A step asks for the functions that only it needs, so that the steps before it run on a library
// that lacks one.
static any_function function_of(struct check *check, const char *name) {
    char full[80];
    (void)snprintf(full, sizeof full, "%s%s", check->library->prefix, name);
    any_function function = (any_function)GetProcAddress(check->module, full);
    if (function == NULL) {
        report(check, full, "is not in the library");
    }
    return function;
}

// ---- Pictures -------------------------------------------------------------------------------

static void put_word(uint8_t *at, uint32_t value) { memcpy(at, &value, sizeof value); }

static void put_big(uint8_t *at, uint32_t value) {
    for (unsigned index = 0U; index < 4U; index++) {
        at[index] = (uint8_t)(value >> (24U - (index * 8U)));
    }
}

// Four squares of one color each, with the alpha that the format can hold.
static void paint_squares(struct picture *picture, bool alpha) {
    static const uint32_t colors[4] = {0xFF1E140AU, 0x803C28C8U, 0x405AD246U, 0x00DC6E64U};
    for (unsigned index = 0U; index < TEXELS; index++) {
        const unsigned square = ((index % SIDE) / 2U) + (((index / SIDE) / 2U) * 2U);
        picture->texels[0][index] = colors[square] | (alpha ? 0U : 0xFF000000U);
    }
    // Every filter makes the same second level of it: one texel for each square.
    for (unsigned square = 0U; square < 4U; square++) {
        picture->texels[1][square] = colors[square] | (alpha ? 0U : 0xFF000000U);
    }
    picture->compared = 2U;
}

static void make_bmp(struct picture *picture) {
    uint8_t *bytes = picture->bytes;
    picture->name = "bmp";
    picture->size = BMP_BYTES;
    paint_squares(picture, false);
    bytes[0] = 'B';
    bytes[1] = 'M';
    put_word(bytes + 2, BMP_BYTES);
    put_word(bytes + 10, BMP_HEADER);
    put_word(bytes + 14, 40U);
    put_word(bytes + 18, SIDE);
    put_word(bytes + 22, SIDE);
    // One plane of 24 bits.
    put_word(bytes + 26, 1U | (24U << 16U));
    put_word(bytes + 34, TEXELS * 3U);
    for (unsigned index = 0U; index < TEXELS; index++) {
        // The rows of a BMP go up, and its bytes are blue, green and red.
        const unsigned row = SIDE - 1U - (index / SIDE);
        const uint32_t texel = picture->texels[0][(row * SIDE) + (index % SIDE)];
        uint8_t *at = bytes + BMP_HEADER + ((size_t)index * 3U);
        at[0] = (uint8_t)(texel >> 16U);
        at[1] = (uint8_t)(texel >> 8U);
        at[2] = (uint8_t)texel;
    }
}

static uint32_t png_checksum(const uint8_t *bytes, size_t count) {
    uint32_t sum = 0xFFFFFFFFU;
    for (size_t index = 0U; index < count; index++) {
        sum ^= bytes[index];
        for (unsigned bit = 0U; bit < 8U; bit++) {
            sum = (sum >> 1U) ^ ((sum & 1U) != 0U ? 0xEDB88320U : 0U);
        }
    }
    return ~sum;
}

static void add_chunk(struct picture *picture, const char *kind, const uint8_t *data,
                      size_t count) {
    uint8_t *at = picture->bytes + picture->size;
    put_big(at, (uint32_t)count);
    memcpy(at + 4, kind, 4U);
    memcpy(at + 8, data, count);
    put_big(at + 8 + count, png_checksum(at + 4, count + 4U));
    picture->size += count + 12U;
}

// A PNG of 8-bit RGBA of the first level, whose data is one stored block, without compression.
static void write_png(struct picture *picture) {
    static const uint8_t signature[8] = {0x89U, 'P', 'N', 'G', 0x0DU, 0x0AU, 0x1AU, 0x0AU};
    uint8_t header[13] = {0};
    uint8_t data[7U + (SIDE * ((SIDE * 4U) + 1U)) + 4U] = {0x78U, 0x01U, 0x01U};
    const uint32_t count = SIDE * ((SIDE * 4U) + 1U);
    memcpy(picture->bytes, signature, sizeof signature);
    picture->size = sizeof signature;
    put_big(header, SIDE);
    put_big(header + 4, SIDE);
    header[8] = 8U;
    header[9] = 6U;
    add_chunk(picture, "IHDR", header, sizeof header);
    data[3] = (uint8_t)count;
    data[5] = (uint8_t)~count;
    data[6] = 0xFFU;
    for (unsigned row = 0U; row < SIDE; row++) {
        // The first byte of a row names its filter: none.
        memcpy(data + 8 + ((size_t)row * ((SIDE * 4U) + 1U)),
               &picture->texels[0][(size_t)row * SIDE], (size_t)SIDE * 4U);
    }
    uint32_t low = 1U;
    uint32_t high = 0U;
    for (uint32_t index = 0U; index < count; index++) {
        low = (low + data[7U + index]) % 65521U;
        high = (high + low) % 65521U;
    }
    put_big(data + 7 + count, (high << 16U) | low);
    add_chunk(picture, "IDAT", data, sizeof data);
    add_chunk(picture, "IEND", data, 0U);
}

static void make_png(struct picture *picture) {
    picture->name = "png";
    paint_squares(picture, true);
    write_png(picture);
}

static uint32_t swap_red_and_blue(uint32_t texel) {
    return (texel & 0xFF00FF00U) | ((texel >> 16U) & 0xFFU) | ((texel & 0xFFU) << 16U);
}

// A DDS of 32 bits with all its levels, each of colors of its own, for one picture or for the faces
// of a cube map, which are alike but for their number in the blue.
static void make_dds(struct picture *picture, unsigned faces) {
    uint8_t *bytes = picture->bytes;
    picture->name = faces > 1U ? "cube" : "dds";
    put_word(bytes, 0x20534444U);
    put_word(bytes + 4, 124U);
    put_word(bytes + 8, 0x00021007U);
    put_word(bytes + 12, SIDE);
    put_word(bytes + 16, SIDE);
    put_word(bytes + 20, SIDE * 4U);
    put_word(bytes + 28, LEVELS);
    put_word(bytes + 76, 32U);
    put_word(bytes + 80, 0x41U);
    put_word(bytes + 88, 32U);
    put_word(bytes + 92, 0x00FF0000U);
    put_word(bytes + 96, 0x0000FF00U);
    put_word(bytes + 100, 0x000000FFU);
    put_word(bytes + 104, 0xFF000000U);
    put_word(bytes + 108, 0x00401008U);
    put_word(bytes + 112, faces > 1U ? 0xFE00U : 0U);
    picture->size = DDS_HEADER;
    picture->compared = LEVELS;
    for (unsigned face = 0U; face < faces; face++) {
        for (unsigned level = 0U; level < LEVELS; level++) {
            const unsigned side = SIDE >> level;
            for (unsigned index = 0U; index < side * side; index++) {
                const uint32_t texel =
                    0xC0000000U | (face << 20U) | ((index + 1U) << 8U) | (10U + (level * 50U));
                if (face == 0U) {
                    picture->texels[level][index] = texel;
                }
                put_word(bytes + picture->size, swap_red_and_blue(texel));
                picture->size += 4U;
            }
        }
    }
}

// Writes the picture into the folder for temporary files.
static bool write_picture(struct check *check, struct picture *picture) {
    wchar_t folder[MAX_PATH];
    const DWORD length = GetTempPathW(MAX_PATH, folder);
    if (length == 0U || length >= MAX_PATH ||
        GetTempFileNameW(folder, L"ppd", 0U, picture->path_w) == 0U ||
        WideCharToMultiByte(CP_ACP, 0U, picture->path_w, -1, picture->path_a, MAX_PATH, NULL,
                            NULL) == 0) {
        report(check, picture->name, "has no place for its file");
        return false;
    }
    HANDLE file = CreateFileW(picture->path_w, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    DWORD written = 0U;
    bool good = false;
    if (file != INVALID_HANDLE_VALUE) {
        good = (WriteFile(file, picture->bytes, (DWORD)picture->size, &written, NULL) != 0 &&
                written == picture->size) != 0;
        (void)CloseHandle(file);
    }
    if (!good) {
        report(check, picture->name, "could not be written into its file");
    }
    return good;
}

// ---- What a view holds ----------------------------------------------------------------------

static void copy_rows(uint32_t *texels, const void *data, UINT pitch, unsigned side) {
    for (unsigned row = 0U; row < side; row++) {
        memcpy(texels + ((size_t)row * side), (const uint8_t *)data + ((size_t)row * pitch),
               (size_t)side * 4U);
    }
}

static bool read_texture11(struct check *check, ID3D11Resource *resource, struct seen *seen) {
    ID3D11Texture2D *texture = NULL;
    if (!made(check, "QueryInterface (texture)",
              ID3D11Resource_QueryInterface(resource, &IID_ID3D11Texture2D, (void **)&texture))) {
        return false;
    }
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    seen->format = (UINT)description.Format;
    seen->width = description.Width;
    seen->height = description.Height;
    seen->levels = description.MipLevels;
    seen->array_size = description.ArraySize;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    bool good = made(check, "CreateTexture2D (staging)",
                     ID3D11Device_CreateTexture2D(check->device11, &description, NULL, &staging));
    if (good) {
        ID3D11DeviceContext_CopyResource(check->context, (ID3D11Resource *)staging, resource);
    }
    for (unsigned level = 0U; good && level < seen->levels && level < LEVELS; level++) {
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        good = made(check, "Map",
                    ID3D11DeviceContext_Map(check->context, (ID3D11Resource *)staging, level,
                                            D3D11_MAP_READ, 0U, &mapped));
        if (good) {
            if ((seen->width >> level) <= SIDE && seen->width > 0U) {
                copy_rows(seen->texels[level], mapped.pData, mapped.RowPitch,
                          (seen->width >> level) > 0U ? seen->width >> level : 1U);
            }
            ID3D11DeviceContext_Unmap(check->context, (ID3D11Resource *)staging, level);
        }
    }
    release(staging);
    release(texture);
    return good;
}

static bool read_texture10(struct check *check, ID3D10Resource *resource, struct seen *seen) {
    ID3D10Texture2D *texture = NULL;
    if (!made(check, "QueryInterface (texture)",
              ID3D10Resource_QueryInterface(resource, &IID_ID3D10Texture2D, (void **)&texture))) {
        return false;
    }
    D3D10_TEXTURE2D_DESC description;
    ID3D10Texture2D_GetDesc(texture, &description);
    seen->format = (UINT)description.Format;
    seen->width = description.Width;
    seen->height = description.Height;
    seen->levels = description.MipLevels;
    seen->array_size = description.ArraySize;
    description.Usage = D3D10_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D10_CPU_ACCESS_READ;
    ID3D10Texture2D *staging = NULL;
    bool good = made(check, "CreateTexture2D (staging)",
                     ID3D10Device_CreateTexture2D(check->device10, &description, NULL, &staging));
    if (good) {
        ID3D10Device_CopyResource(check->device10, (ID3D10Resource *)staging, resource);
    }
    for (unsigned level = 0U; good && level < seen->levels && level < LEVELS; level++) {
        D3D10_MAPPED_TEXTURE2D mapped = {NULL, 0U};
        good = made(check, "Map", ID3D10Texture2D_Map(staging, level, D3D10_MAP_READ, 0U, &mapped));
        if (good) {
            if ((seen->width >> level) <= SIDE && seen->width > 0U) {
                copy_rows(seen->texels[level], mapped.pData, mapped.RowPitch,
                          (seen->width >> level) > 0U ? seen->width >> level : 1U);
            }
            ID3D10Texture2D_Unmap(staging, level);
        }
    }
    release(staging);
    release(texture);
    return good;
}

// Reads what a view shows. The view has to hold its texture alone: the caller never got another
// reference to it.
static bool look_at_view(struct check *check, IUnknown *view, struct seen *seen) {
    memset(seen, 0, sizeof *seen);
    IUnknown *resource = NULL;
    bool good = false;
    if (check->library->eleven) {
        D3D11_SHADER_RESOURCE_VIEW_DESC description;
        ID3D11ShaderResourceView_GetDesc((ID3D11ShaderResourceView *)view, &description);
        ID3D11ShaderResourceView_GetResource((ID3D11ShaderResourceView *)view,
                                             (ID3D11Resource **)&resource);
        good = read_texture11(check, (ID3D11Resource *)resource, seen);
        expect(check, "view", "the view's format", (uint32_t)description.Format, seen->format);
        seen->view_dimension = (UINT)description.ViewDimension;
        // A view of a cube map has the two at the same place.
        seen->first_level = description.Texture2D.MostDetailedMip;
        seen->view_levels = description.Texture2D.MipLevels;
    } else {
        D3D10_SHADER_RESOURCE_VIEW_DESC description;
        ID3D10ShaderResourceView_GetDesc((ID3D10ShaderResourceView *)view, &description);
        ID3D10ShaderResourceView_GetResource((ID3D10ShaderResourceView *)view,
                                             (ID3D10Resource **)&resource);
        good = read_texture10(check, (ID3D10Resource *)resource, seen);
        expect(check, "view", "the view's format", (uint32_t)description.Format, seen->format);
        seen->view_dimension = (UINT)description.ViewDimension;
        seen->first_level = description.Texture2D.MostDetailedMip;
        seen->view_levels = description.Texture2D.MipLevels;
    }
    release(resource);
    return good;
}

// Judges a call that has to give a view of the picture with this many levels, and releases it.
static void judge_view(struct check *check, const char *part, const struct picture *picture,
                       HRESULT returned, HRESULT result, IUnknown *view, UINT levels) {
    if (!made(check, part, returned)) {
        return;
    }
    expect(check, part, "the result", (uint32_t)result, (uint32_t)S_OK);
    if (view == NULL || view == OLD_VIEW) {
        report(check, part, "gave no view");
        return;
    }
    struct seen seen;
    if (look_at_view(check, view, &seen)) {
        expect(check, part, "the format", seen.format, (uint32_t)DXGI_FORMAT_R8G8B8A8_UNORM);
        expect(check, part, "the width", seen.width, SIDE);
        expect(check, part, "the height", seen.height, SIDE);
        expect(check, part, "the number of levels", seen.levels, levels);
        expect(check, part, "the view's first level", seen.first_level, 0U);
        expect(check, part, "the view's levels", seen.view_levels, levels);
        for (unsigned level = 0U; level < picture->compared && level < levels; level++) {
            const unsigned side = SIDE >> level;
            for (unsigned index = 0U; index < side * side; index++) {
                char name[48];
                (void)snprintf(name, sizeof name, "level %u, texel %u", level, index);
                expect(check, part, name, seen.texels[level][index], picture->texels[level][index]);
            }
        }
        if (picture->compared < levels) {
            pp_test_line(check->run, "info: textures: %s: %s: %s: the last level is 0x%08X",
                         check->library->row, check->step, part, (unsigned)seen.texels[2][0]);
        }
    }
    release(view);
}

// Judges a call that has to fail and to leave the view of the caller alone.
static void judge_failure(struct check *check, const char *part, HRESULT returned, HRESULT wanted,
                          HRESULT result, HRESULT wanted_result, const IUnknown *view) {
    expect(check, part, "what it returned", (uint32_t)returned, (uint32_t)wanted);
    expect(check, part, "the result", (uint32_t)result, (uint32_t)wanted_result);
    if (view != OLD_VIEW) {
        report(check, part, "changed the view");
    }
}

// ---- Steps ----------------------------------------------------------------------------------

static void load_files(struct check *check) {
    for (unsigned index = 0U; index < PICTURES; index++) {
        struct picture *picture = &check->pictures[index];
        IUnknown *view = OLD_VIEW;
        HRESULT result = OLD_RESULT;
        HRESULT returned = E_FAIL;
        if (index == PICTURE_PNG) {
            returned =
                check->view_file_a(check->device, picture->path_a, NULL, NULL, &view, &result);
        } else {
            returned =
                check->view_file_w(check->device, picture->path_w, NULL, NULL, &view, &result);
        }
        judge_view(check, picture->name, picture, returned, result, view, LEVELS);
    }
}

static void load_memory(struct check *check) {
    for (unsigned index = 0U; index < PICTURES; index++) {
        const struct picture *picture = &check->pictures[index];
        IUnknown *view = OLD_VIEW;
        HRESULT result = OLD_RESULT;
        const HRESULT returned = check->view_memory(check->device, picture->bytes, picture->size,
                                                    NULL, NULL, &view, &result);
        judge_view(check, picture->name, picture, returned, result, view, LEVELS);
    }
    const struct picture *picture = &check->pictures[PICTURE_DDS];
    IUnknown *view = OLD_VIEW;
    const HRESULT returned =
        check->view_memory(check->device, picture->bytes, picture->size, NULL, NULL, &view, NULL);
    judge_view(check, "without a result", picture, returned, S_OK, view, LEVELS);
}

static void judge_resource(struct check *check, const char *part, HRESULT returned, HRESULT result,
                           IUnknown *view) {
    static const uint32_t wanted[4] = {0xFF302010U, 0xFF605040U, 0xFF908070U, 0x80C0B0A0U};
    if (!made(check, part, returned)) {
        return;
    }
    expect(check, part, "the result", (uint32_t)result, (uint32_t)S_OK);
    if (view == NULL || view == OLD_VIEW) {
        report(check, part, "gave no view");
        return;
    }
    struct seen seen;
    if (look_at_view(check, view, &seen)) {
        expect(check, part, "the width", seen.width, 2U);
        expect(check, part, "the height", seen.height, 2U);
        expect(check, part, "the number of levels", seen.levels, 2U);
        for (unsigned index = 0U; index < 4U; index++) {
            expect(check, part, "a texel", seen.texels[0][index], wanted[index]);
        }
    }
    release(view);
}

static void load_resources(struct check *check) {
    IUnknown *view = OLD_VIEW;
    HRESULT result = OLD_RESULT;
    HRESULT returned =
        check->view_resource_a(check->device, NULL, "PICTURE_DDS", NULL, NULL, &view, &result);
    judge_resource(check, "by name", returned, result, view);
    view = OLD_VIEW;
    result = OLD_RESULT;
    returned = check->view_resource_w(check->device, GetModuleHandleW(NULL), MAKEINTRESOURCEW(101),
                                      NULL, NULL, &view, &result);
    judge_resource(check, "by number", returned, result, view);
}

static struct load_info chosen_by_d3dx(void) {
    struct load_info load;
    memset(&load, 0xFF, sizeof load);
    load.format = FROM_FILE;
    load.source = NULL;
    return load;
}

static void load_with_options(struct check *check) {
    const struct picture *bmp = &check->pictures[PICTURE_BMP];
    struct image_info source;
    memset(&source, 0xEE, sizeof source);
    struct load_info load = chosen_by_d3dx();
    load.levels = 1U;
    load.source = &source;
    IUnknown *view = OLD_VIEW;
    HRESULT result = OLD_RESULT;
    HRESULT returned =
        check->view_memory(check->device, bmp->bytes, bmp->size, &load, NULL, &view, &result);
    judge_view(check, "one level", bmp, returned, result, view, 1U);
    expect(check, "source", "the width", source.width, SIDE);
    expect(check, "source", "the height", source.height, SIDE);
    expect(check, "source", "the depth", source.depth, 1U);
    expect(check, "source", "the array size", source.array_size, 1U);
    expect(check, "source", "the number of levels", source.levels, 1U);
    expect(check, "source", "the format", (uint32_t)source.format,
           (uint32_t)DXGI_FORMAT_R8G8B8A8_UNORM);
    expect(check, "source", "the dimension", source.dimension,
           (uint32_t)D3D11_RESOURCE_DIMENSION_TEXTURE2D);
    expect(check, "source", "the kind of file", source.file_format, 0U);

    load = chosen_by_d3dx();
    load.levels = FROM_FILE;
    view = OLD_VIEW;
    result = OLD_RESULT;
    returned =
        check->view_memory(check->device, bmp->bytes, bmp->size, &load, NULL, &view, &result);
    judge_view(check, "the file's levels", bmp, returned, result, view, 1U);

    static struct picture cube;
    memset(&cube, 0, sizeof cube);
    make_dds(&cube, CUBE_FACES);
    view = OLD_VIEW;
    result = OLD_RESULT;
    returned = check->view_memory(check->device, cube.bytes, cube.size, NULL, NULL, &view, &result);
    if (SUCCEEDED(returned) && view != NULL && view != OLD_VIEW) {
        struct seen seen;
        if (look_at_view(check, view, &seen)) {
            expect(check, "cube", "the view's dimension", seen.view_dimension,
                   (uint32_t)D3D11_SRV_DIMENSION_TEXTURECUBE);
            expect(check, "cube", "the number of faces", seen.array_size, CUBE_FACES);
        }
    }
    judge_view(check, "cube", &cube, returned, result, view, LEVELS);
}

static void fail_as_windows(struct check *check) {
    static const char no_picture[] = "These bytes are not a picture.";
    const struct picture *bmp = &check->pictures[PICTURE_BMP];
    const HRESULT no_file = check->library->no_such_file;
    IUnknown *view = OLD_VIEW;
    HRESULT result = OLD_RESULT;
    HRESULT returned =
        check->view_file_w(check->device, L"pp_absent.png", NULL, NULL, &view, &result);
    judge_failure(check, "missing file, wide", returned, no_file, result, no_file, view);
    result = OLD_RESULT;
    returned = check->view_file_a(check->device, "pp_absent.png", NULL, NULL, &view, &result);
    judge_failure(check, "missing file, narrow", returned, no_file, result, no_file, view);
    result = OLD_RESULT;
    returned = check->view_memory(check->device, no_picture, sizeof no_picture, NULL, NULL, &view,
                                  &result);
    judge_failure(check, "no picture", returned, E_FAIL, result, E_FAIL, view);
    // The calls that end before they read anything leave the result alone.
    result = OLD_RESULT;
    returned = check->view_resource_a(check->device, NULL, "ABSENT", NULL, NULL, &view, &result);
    judge_failure(check, "missing resource, narrow", returned, NO_SUCH_RESOURCE, result, OLD_RESULT,
                  view);
    returned = check->view_resource_w(check->device, NULL, L"ABSENT", NULL, NULL, &view, &result);
    judge_failure(check, "missing resource, wide", returned, NO_SUCH_RESOURCE, result, OLD_RESULT,
                  view);
    returned = check->view_file_w(check->device, NULL, NULL, NULL, &view, &result);
    judge_failure(check, "no file name, wide", returned, E_FAIL, result, OLD_RESULT, view);
    returned = check->view_file_a(check->device, NULL, NULL, NULL, &view, &result);
    judge_failure(check, "no file name, narrow", returned, E_FAIL, result, OLD_RESULT, view);
    returned = check->view_memory(check->device, NULL, 16U, NULL, NULL, &view, &result);
    judge_failure(check, "no data", returned, E_FAIL, result, OLD_RESULT, view);
    returned = check->view_memory(NULL, bmp->bytes, bmp->size, NULL, NULL, &view, &result);
    judge_failure(check, "no device, memory", returned, E_INVALIDARG, result, OLD_RESULT, view);
    returned = check->view_file_w(NULL, bmp->path_w, NULL, NULL, &view, &result);
    judge_failure(check, "no device, file", returned, E_INVALIDARG, result, OLD_RESULT, view);
    returned = check->view_resource_a(NULL, NULL, "PICTURE_DDS", NULL, NULL, &view, &result);
    judge_failure(check, "no device, resource", returned, E_INVALIDARG, result, OLD_RESULT, view);
}

static void load_texture(struct check *check) {
    const struct picture *picture = &check->pictures[PICTURE_DDS];
    IUnknown *texture = NULL;
    HRESULT result = OLD_RESULT;
    if (!made(
            check, "dds",
            check->texture_file_w(check->device, picture->path_w, NULL, NULL, &texture, &result))) {
        return;
    }
    expect(check, "dds", "the result", (uint32_t)result, (uint32_t)S_OK);
    struct seen seen;
    memset(&seen, 0, sizeof seen);
    bool good = false;
    if (check->library->eleven) {
        good = read_texture11(check, (ID3D11Resource *)texture, &seen);
    } else {
        good = read_texture10(check, (ID3D10Resource *)texture, &seen);
    }
    if (good) {
        expect(check, "dds", "the number of levels", seen.levels, LEVELS);
        expect(check, "dds", "the first texel", seen.texels[0][0], picture->texels[0][0]);
        expect(check, "dds", "the last level", seen.texels[2][0], picture->texels[2][0]);
    }
    release(texture);
}

// ---- Pictures of the later steps ------------------------------------------------------------

// A PNG of 4x4 whose red counts up in tens from texel to texel, so that every way of making a level
// gives its own numbers.
static void make_ramp(struct picture *picture) {
    memset(picture, 0, sizeof *picture);
    picture->name = "ramp";
    for (unsigned index = 0U; index < TEXELS; index++) {
        picture->texels[0][index] = 0x8000C800U | (index * 10U);
    }
    write_png(picture);
}

// A DDS file with a DX10 header: a 2D picture in any format of DXGI, whose data holds all levels of
// each slice in turn.
static void make_dds10(struct picture *picture, UINT format, UINT side, UINT levels, UINT slices,
                       const void *data, size_t count) {
    uint8_t *bytes = picture->bytes;
    memset(picture, 0, sizeof *picture);
    picture->name = "dds10";
    put_word(bytes, 0x20534444U);
    put_word(bytes + 4, 124U);
    put_word(bytes + 8, 0x00021007U);
    put_word(bytes + 12, side);
    put_word(bytes + 16, side);
    put_word(bytes + 28, levels);
    put_word(bytes + 76, 32U);
    // The four letters DX10 send the reader to the second header.
    put_word(bytes + 80, 4U);
    put_word(bytes + 84, 0x30315844U);
    put_word(bytes + 108, 0x00401008U);
    put_word(bytes + DDS_HEADER, format);
    // A texture of two dimensions.
    put_word(bytes + DDS_HEADER + 4U, 3U);
    put_word(bytes + DDS_HEADER + 12U, slices);
    memcpy(bytes + DDS10_HEADER, data, count);
    picture->size = DDS10_HEADER + count;
}

// The reds of the three levels of the ramp, 16, 4 and 1 of them, as Windows makes them.
#define RAMP 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140, 150
static const uint8_t average_reds[21] = {RAMP, 25, 45, 105, 125, 75};
static const uint8_t point_reds[21] = {RAMP, 0, 20, 80, 100, 0};
// The average of squares, which both sRGB flags of the mip filter ask for.
static const uint8_t square_reds[21] = {RAMP, 32, 49, 107, 127, 88};
// Into sRGB after the levels were made, and out of it.
static const uint8_t encoded_reds[21] = {
    0,   59,  80,  96,  110, 122, 132, 142, 151, 159, 167,
    174, 181, 188, 194, 200, 89,  116, 170, 184, 146,
};
static const uint8_t decoded_reds[21] = {
    0, 0, 1, 2, 4, 7, 11, 15, 20, 26, 33, 40, 49, 58, 68, 79, 3, 7, 38, 55, 25,
};

// Compares a texel whose colors may differ by this much. The alpha has to be the same.
static void expect_near(struct check *check, const char *part, const char *name, uint32_t is,
                        uint32_t wanted, int tolerance) {
    bool alike = (is >> 24U) == (wanted >> 24U);
    for (unsigned shift = 0U; shift < 24U; shift += 8U) {
        const int difference = (int)((is >> shift) & 0xFFU) - (int)((wanted >> shift) & 0xFFU);
        alike = (alike && difference <= tolerance && difference >= -tolerance) != 0;
    }
    if (!alike) {
        expect(check, part, name, is, wanted);
    }
}

// Compares the levels of a texture of the ramp with the reds that it has to hold.
static void judge_reds(struct check *check, const char *part, const struct seen *seen,
                       const uint8_t *reds, uint8_t green, int tolerance) {
    // Where each level starts in the reds.
    static const unsigned first[LEVELS] = {0U, 16U, 20U};
    for (unsigned level = 0U; level < LEVELS && level < seen->levels; level++) {
        const unsigned side = SIDE >> level;
        for (unsigned index = 0U; index < side * side; index++) {
            const uint32_t red = reds[first[level] + index];
            uint32_t wanted = 0x80000000U | ((uint32_t)green << 8U) | red;
            if (seen->format == (UINT)DXGI_FORMAT_B8G8R8A8_UNORM) {
                wanted = swap_red_and_blue(wanted);
            }
            char name[48];
            (void)snprintf(name, sizeof name, "level %u, texel %u", level, index);
            expect_near(check, part, name, seen->texels[level][index], wanted, tolerance);
        }
    }
}

// Judges a call that has to give a view of the ramp, and releases it.
static void judge_ramp(struct check *check, const char *part, HRESULT returned, IUnknown *view,
                       UINT format, UINT levels, const uint8_t *reds, uint8_t green,
                       int tolerance) {
    if (!made(check, part, returned)) {
        return;
    }
    if (view == NULL || view == OLD_VIEW) {
        report(check, part, "gave no view");
        return;
    }
    struct seen seen;
    if (look_at_view(check, view, &seen)) {
        expect(check, part, "the format", seen.format, format);
        expect(check, part, "the number of levels", seen.levels, levels);
        expect(check, part, "the view's levels", seen.view_levels, levels);
        judge_reds(check, part, &seen, reds, green, tolerance);
    }
    release(view);
}

// The levels that the library makes of a picture.
static void make_levels(struct check *check) {
    static const struct {
        const char *part;
        UINT mip_filter;
        const uint8_t *reds;
    } cases[] = {
        {"by default", CHOOSE, average_reds},
        {"box", FILTER_BOX, average_reds},
        {"point", FILTER_POINT, point_reds},
    };
    static struct picture ramp;
    make_ramp(&ramp);
    for (size_t index = 0U; index < sizeof cases / sizeof cases[0]; index++) {
        struct load_info load = chosen_by_d3dx();
        load.mip_filter = cases[index].mip_filter;
        IUnknown *view = OLD_VIEW;
        const HRESULT returned =
            check->view_memory(check->device, ramp.bytes, ramp.size, &load, NULL, &view, NULL);
        judge_ramp(check, cases[index].part, returned, view, (UINT)DXGI_FORMAT_R8G8B8A8_UNORM,
                   LEVELS, cases[index].reds, 200U, 0);
    }
}

// Pictures from and into sRGB formats. A color may differ by one, as the roundings do.
static void convert_srgb(struct check *check) {
    static const struct {
        const char *part;
        bool dds;
        UINT format;
        UINT levels;
        UINT filter;
        UINT mip_filter;
        UINT wanted_format;
        const uint8_t *reds;
        uint8_t green;
    } cases[] = {
        {
            "into sRGB",
            false,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            CHOOSE,
            CHOOSE,
            CHOOSE,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            encoded_reds,
            228U,
        },
        {
            "a file that a flag calls sRGB",
            false,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            CHOOSE,
            FILTER_NONE | FILTER_SRGB_IN,
            CHOOSE,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            average_reds,
            200U,
        },
        {
            "an average of squares",
            false,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            CHOOSE,
            FILTER_NONE | FILTER_SRGB_IN,
            FILTER_LINEAR | FILTER_SRGB,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            square_reds,
            200U,
        },
        {
            "an sRGB file as it is",
            true,
            FROM_FILE,
            CHOOSE,
            CHOOSE,
            CHOOSE,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            square_reds,
            200U,
        },
        {
            "out of sRGB",
            true,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            CHOOSE,
            CHOOSE,
            CHOOSE,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            decoded_reds,
            149U,
        },
        // The texture is what the file is said to be, so there is nothing that the flag could do.
        {
            "a flag with nothing to filter",
            false,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            1U,
            FILTER_NONE | FILTER_SRGB_IN,
            CHOOSE,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            average_reds,
            200U,
        },
        // D3DX 10 makes no texture of this format on a device of Direct3D 10.0.
        {
            "a flag and another order of bytes",
            false,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            1U,
            FILTER_NONE | FILTER_SRGB_IN,
            CHOOSE,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            decoded_reds,
            149U,
        },
    };
    static struct picture ramp;
    static struct picture dds;
    make_ramp(&ramp);
    make_dds10(&dds, (UINT)DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, SIDE, 1U, 1U, ramp.texels[0],
               sizeof ramp.texels[0]);
    for (size_t index = 0U; index < sizeof cases / sizeof cases[0]; index++) {
        if (cases[index].format == (UINT)DXGI_FORMAT_B8G8R8A8_UNORM && !check->library->eleven) {
            continue;
        }
        const struct picture *picture = cases[index].dds ? &dds : &ramp;
        struct image_info source;
        memset(&source, 0, sizeof source);
        struct load_info load = chosen_by_d3dx();
        load.format = cases[index].format;
        load.levels = cases[index].levels;
        load.filter = cases[index].filter;
        load.mip_filter = cases[index].mip_filter;
        load.source = &source;
        IUnknown *view = OLD_VIEW;
        const HRESULT returned = check->view_memory(check->device, picture->bytes, picture->size,
                                                    &load, NULL, &view, NULL);
        judge_ramp(check, cases[index].part, returned, view, cases[index].wanted_format,
                   cases[index].levels == 1U ? 1U : LEVELS, cases[index].reds, cases[index].green,
                   1);
        expect(check, cases[index].part, "the format of the file", (uint32_t)source.format,
               cases[index].dds ? (uint32_t)DXGI_FORMAT_R8G8B8A8_UNORM_SRGB
                                : (uint32_t)DXGI_FORMAT_R8G8B8A8_UNORM);
    }
}

// A picture with three slices that is no cube map: the view shows the first of them.
static void view_slices(struct check *check) {
    static uint32_t data[3][TEXELS + 4U + 1U];
    static struct picture picture;
    uint32_t texels[LEVELS][TEXELS] = {{0}};
    for (unsigned slice = 0U; slice < 3U; slice++) {
        unsigned at = 0U;
        for (unsigned level = 0U; level < LEVELS; level++) {
            const unsigned side = SIDE >> level;
            for (unsigned index = 0U; index < side * side; index++) {
                data[slice][at] = 0xFF000000U | (slice << 16U) | (level << 8U) | index;
                if (slice == 0U) {
                    texels[level][index] = data[slice][at];
                }
                at++;
            }
        }
    }
    make_dds10(&picture, (UINT)DXGI_FORMAT_R8G8B8A8_UNORM, SIDE, LEVELS, 3U, data, sizeof data);
    IUnknown *view = OLD_VIEW;
    const HRESULT returned =
        check->view_memory(check->device, picture.bytes, picture.size, NULL, NULL, &view, NULL);
    if (!made(check, "slices", returned)) {
        return;
    }
    if (view == NULL || view == OLD_VIEW) {
        report(check, "slices", "gave no view");
        return;
    }
    struct seen seen;
    if (look_at_view(check, view, &seen)) {
        // Both versions of Direct3D give a 2D view the same number.
        expect(check, "slices", "the view's dimension", seen.view_dimension,
               (uint32_t)D3D11_SRV_DIMENSION_TEXTURE2D);
        expect(check, "slices", "the view's first level", seen.first_level, 0U);
        expect(check, "slices", "the view's levels", seen.view_levels, LEVELS);
        expect(check, "slices", "the number of slices", seen.array_size, 3U);
        for (unsigned level = 0U; level < LEVELS; level++) {
            const unsigned side = SIDE >> level;
            for (unsigned index = 0U; index < side * side; index++) {
                expect(check, "slices", "a texel", seen.texels[level][index], texels[level][index]);
            }
        }
    }
    release(view);
}

// Reads the blocks of a texture of 8x8 in a format of 16 bytes for a block, with its two levels:
// 2x2 blocks and then one.
static bool read_blocks11(struct check *check, const char *part, ID3D11Resource *resource,
                          UINT format, uint8_t blocks[80]) {
    ID3D11Texture2D *texture = NULL;
    if (!made(check, "QueryInterface (texture)",
              ID3D11Resource_QueryInterface(resource, &IID_ID3D11Texture2D, (void **)&texture))) {
        return false;
    }
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    expect(check, part, "the format", (uint32_t)description.Format, format);
    expect(check, part, "the width", description.Width, 8U);
    expect(check, part, "the height", description.Height, 8U);
    expect(check, part, "the number of levels", description.MipLevels, 2U);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    bool good =
        (description.Width == 8U && description.Height == 8U && description.MipLevels == 2U &&
         (UINT)description.Format == format &&
         made(check, "CreateTexture2D (staging)",
              ID3D11Device_CreateTexture2D(check->device11, &description, NULL, &staging))) != 0;
    if (good) {
        ID3D11DeviceContext_CopyResource(check->context, (ID3D11Resource *)staging, resource);
    }
    size_t at = 0U;
    for (unsigned level = 0U; good && level < 2U; level++) {
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        good = made(check, "Map",
                    ID3D11DeviceContext_Map(check->context, (ID3D11Resource *)staging, level,
                                            D3D11_MAP_READ, 0U, &mapped));
        if (good) {
            const unsigned rows = 2U >> level;
            const size_t bytes = (size_t)rows * 16U;
            for (unsigned row = 0U; row < rows; row++) {
                memcpy(blocks + at, (const uint8_t *)mapped.pData + ((size_t)row * mapped.RowPitch),
                       bytes);
                at += bytes;
            }
            ID3D11DeviceContext_Unmap(check->context, (ID3D11Resource *)staging, level);
        }
    }
    release(staging);
    release(texture);
    return good;
}

// DDS files in the formats of BC6H and BC7, whose blocks go into the texture as they are. Direct3D
// 10 has neither, and D3DX 10 refuses them.
static void load_blocks(struct check *check) {
    static const struct {
        const char *part;
        UINT format;
        bool ten;
    } cases[] = {
        {"BC6H, unsigned", DXGI_FORMAT_BC6H_UF16, true},
        {"BC6H, signed", DXGI_FORMAT_BC6H_SF16, false},
        {"BC7", DXGI_FORMAT_BC7_UNORM, true},
        {"BC7, sRGB", DXGI_FORMAT_BC7_UNORM_SRGB, false},
    };
    static struct picture picture;
    uint8_t data[80];
    for (unsigned index = 0U; index < sizeof data; index++) {
        // The first byte of a block names its mode.
        data[index] = (index % 16U) == 0U ? 0x40U : (uint8_t)((index * 7U) + 1U);
    }
    for (size_t index = 0U; index < sizeof cases / sizeof cases[0]; index++) {
        const char *part = cases[index].part;
        if (!check->library->eleven && !cases[index].ten) {
            continue;
        }
        make_dds10(&picture, cases[index].format, 8U, 2U, 1U, data, sizeof data);
        struct load_info load = chosen_by_d3dx();
        load.levels = 2U;
        IUnknown *view = OLD_VIEW;
        HRESULT result = OLD_RESULT;
        const HRESULT returned = check->view_memory(check->device, picture.bytes, picture.size,
                                                    &load, NULL, &view, &result);
        if (!check->library->eleven) {
            judge_failure(check, part, returned, E_FAIL, result, E_FAIL, view);
            continue;
        }
        if (!made(check, part, returned)) {
            continue;
        }
        if (view == NULL || view == OLD_VIEW) {
            report(check, part, "gave no view");
            continue;
        }
        ID3D11Resource *resource = NULL;
        ID3D11ShaderResourceView_GetResource((ID3D11ShaderResourceView *)view, &resource);
        uint8_t blocks[80] = {0};
        if (read_blocks11(check, part, resource, cases[index].format, blocks) &&
            memcmp(blocks, data, sizeof data) != 0) {
            report(check, part, "does not hold the blocks of the file");
        }
        release(resource);
        release(view);
    }
}

// A texture of 4x4 with three levels and the ramp in the first one.
static ID3D11Resource *ramp_texture11(struct check *check, const struct picture *ramp,
                                      DXGI_FORMAT format) {
    static const uint32_t zeros[4] = {0};
    const D3D11_TEXTURE2D_DESC description = {
        SIDE, SIDE, 0U, 1U, format, {1U, 0U}, D3D11_USAGE_DEFAULT, D3D11_BIND_SHADER_RESOURCE,
        0U,   0U,
    };
    ID3D11Texture2D *texture = NULL;
    if (!made(check, "CreateTexture2D",
              ID3D11Device_CreateTexture2D(check->device11, &description, NULL, &texture))) {
        return NULL;
    }
    for (unsigned level = 0U; level < LEVELS; level++) {
        ID3D11DeviceContext_UpdateSubresource(check->context, (ID3D11Resource *)texture, level,
                                              NULL, level == 0U ? ramp->texels[0] : zeros,
                                              (SIDE >> level) * 4U, 0U);
    }
    return (ID3D11Resource *)texture;
}

static ID3D10Resource *ramp_texture10(struct check *check, const struct picture *ramp,
                                      DXGI_FORMAT format) {
    static const uint32_t zeros[4] = {0};
    const D3D10_TEXTURE2D_DESC description = {
        SIDE, SIDE, 0U, 1U, format, {1U, 0U}, D3D10_USAGE_DEFAULT, D3D10_BIND_SHADER_RESOURCE,
        0U,   0U,
    };
    ID3D10Texture2D *texture = NULL;
    if (!made(check, "CreateTexture2D",
              ID3D10Device_CreateTexture2D(check->device10, &description, NULL, &texture))) {
        return NULL;
    }
    for (unsigned level = 0U; level < LEVELS; level++) {
        ID3D10Device_UpdateSubresource(check->device10, (ID3D10Resource *)texture, level, NULL,
                                       level == 0U ? ramp->texels[0] : zeros, (SIDE >> level) * 4U,
                                       0U);
    }
    return (ID3D10Resource *)texture;
}

// Reads the first block of one level of a BC1 texture.
static bool read_block(struct check *check, void *texture, unsigned level, uint32_t block[2]) {
    bool good = false;
    if (check->library->eleven) {
        D3D11_TEXTURE2D_DESC description;
        ID3D11Texture2D_GetDesc((ID3D11Texture2D *)texture, &description);
        description.Usage = D3D11_USAGE_STAGING;
        description.BindFlags = 0U;
        description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        ID3D11Texture2D *staging = NULL;
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (made(check, "CreateTexture2D (staging)",
                 ID3D11Device_CreateTexture2D(check->device11, &description, NULL, &staging))) {
            ID3D11DeviceContext_CopyResource(check->context, (ID3D11Resource *)staging,
                                             (ID3D11Resource *)texture);
            good = made(check, "Map",
                        ID3D11DeviceContext_Map(check->context, (ID3D11Resource *)staging, level,
                                                D3D11_MAP_READ, 0U, &mapped));
        }
        if (good) {
            memcpy(block, mapped.pData, 8U);
            ID3D11DeviceContext_Unmap(check->context, (ID3D11Resource *)staging, level);
        }
        release(staging);
    } else {
        D3D10_TEXTURE2D_DESC description;
        ID3D10Texture2D_GetDesc((ID3D10Texture2D *)texture, &description);
        description.Usage = D3D10_USAGE_STAGING;
        description.BindFlags = 0U;
        description.CPUAccessFlags = D3D10_CPU_ACCESS_READ;
        ID3D10Texture2D *staging = NULL;
        D3D10_MAPPED_TEXTURE2D mapped = {NULL, 0U};
        if (made(check, "CreateTexture2D (staging)",
                 ID3D10Device_CreateTexture2D(check->device10, &description, NULL, &staging))) {
            ID3D10Device_CopyResource(check->device10, (ID3D10Resource *)staging,
                                      (ID3D10Resource *)texture);
            good = made(check, "Map",
                        ID3D10Texture2D_Map(staging, level, D3D10_MAP_READ, 0U, &mapped));
        }
        if (good) {
            memcpy(block, mapped.pData, 8U);
            ID3D10Texture2D_Unmap(staging, level);
        }
        release(staging);
    }
    return good;
}

// FilterTexture on a BC1 texture of 8x8 that is red all over, with four levels. The two smallest
// ones are smaller than a block of 4x4.
static void filter_compressed(struct check *check, any_function function) {
    // Blocks of one color: red as both colors of a block, and no other texel than the first color.
    static const uint32_t red[8] = {
        0xF800F800U, 0U, 0xF800F800U, 0U, 0xF800F800U, 0U, 0xF800F800U, 0U,
    };
    static const uint32_t zeros[8] = {0};
    const bool eleven = check->library->eleven;
    void *texture = NULL;
    if (eleven) {
        const D3D11_TEXTURE2D_DESC description = {
            8U,
            8U,
            4U,
            1U,
            DXGI_FORMAT_BC1_UNORM,
            {1U, 0U},
            D3D11_USAGE_DEFAULT,
            D3D11_BIND_SHADER_RESOURCE,
            0U,
            0U,
        };
        (void)made(check, "CreateTexture2D",
                   ID3D11Device_CreateTexture2D(check->device11, &description, NULL,
                                                (ID3D11Texture2D **)&texture));
    } else {
        const D3D10_TEXTURE2D_DESC description = {
            8U,
            8U,
            4U,
            1U,
            DXGI_FORMAT_BC1_UNORM,
            {1U, 0U},
            D3D10_USAGE_DEFAULT,
            D3D10_BIND_SHADER_RESOURCE,
            0U,
            0U,
        };
        (void)made(check, "CreateTexture2D",
                   ID3D10Device_CreateTexture2D(check->device10, &description, NULL,
                                                (ID3D10Texture2D **)&texture));
    }
    if (texture == NULL) {
        return;
    }
    for (unsigned level = 0U; level < 4U; level++) {
        // Level 0 has two rows of two blocks, and each other level one block.
        const UINT pitch = level == 0U ? 16U : 8U;
        const uint32_t *data = level == 0U ? red : zeros;
        if (eleven) {
            ID3D11DeviceContext_UpdateSubresource(check->context, (ID3D11Resource *)texture, level,
                                                  NULL, data, pitch, 0U);
        } else {
            ID3D10Device_UpdateSubresource(check->device10, (ID3D10Resource *)texture, level, NULL,
                                           data, pitch, 0U);
        }
    }
    const HRESULT returned =
        eleven ? ((filter11)function)(check->context, (ID3D11Resource *)texture, 0U, CHOOSE)
               : ((filter10)function)((ID3D10Resource *)texture, 0U, CHOOSE);
    expect(check, "BC1", "what it returned", (uint32_t)returned, (uint32_t)S_OK);
    for (unsigned level = 1U; level < 4U; level++) {
        uint32_t block[2];
        if (read_block(check, texture, level, block)) {
            // The index of the first texel chooses between the two colors. Which blocks an
            // encoder writes for one color is its own matter.
            const uint32_t color = (block[1] & 3U) == 1U ? block[0] >> 16U : block[0] & 0xFFFFU;
            char name[48];
            (void)snprintf(name, sizeof name, "the color of level %u", level);
            expect(check, "BC1", name, color, 0xF800U);
        }
    }
    release(texture);
}

// D3DX10_TEXTURE_LOAD_INFO, which the headers of llvm-mingw do not have.
struct copy_info {
    D3D10_BOX *source;
    D3D10_BOX *destination;
    UINT source_level, first_level, levels;
    UINT source_slice, first_slice, slices;
    UINT filter, mip_filter;
};
typedef HRESULT(WINAPI *copy_texture10)(ID3D10Resource *source, struct copy_info *info,
                                        ID3D10Resource *destination);

// The first square of the ramp goes into the last square of another texture, as a program does that
// puts small pictures together in a large one. The rest stays as it was.
static void copy_part(struct check *check, const struct picture *ramp) {
    copy_texture10 function = (copy_texture10)function_of(check, "LoadTextureFromTexture");
    static struct picture empty;
    memset(&empty, 0, sizeof empty);
    ID3D10Resource *source = ramp_texture10(check, ramp, DXGI_FORMAT_R8G8B8A8_UNORM);
    ID3D10Resource *destination = ramp_texture10(check, &empty, DXGI_FORMAT_R8G8B8A8_UNORM);
    if (function != NULL && source != NULL && destination != NULL) {
        D3D10_BOX from = {0U, 0U, 0U, 2U, 2U, 1U};
        D3D10_BOX into = {2U, 2U, 0U, 4U, 4U, 1U};
        struct copy_info info = {
            &from, &into, 0U, 0U, 1U, 0U, 0U, 1U, FILTER_NONE, FILTER_NONE,
        };
        expect(check, "a part", "what it returned", (uint32_t)function(source, &info, destination),
               (uint32_t)S_OK);
        struct seen seen;
        memset(&seen, 0, sizeof seen);
        if (read_texture10(check, destination, &seen)) {
            for (unsigned index = 0U; index < TEXELS; index++) {
                const unsigned x = index % SIDE;
                const unsigned y = index / SIDE;
                const bool inside = (x >= 2U && y >= 2U) != 0;
                expect(check, "a part", "a texel", seen.texels[0][index],
                       inside ? ramp->texels[0][index - (2U * SIDE) - 2U] : 0U);
            }
        }
    }
    release(source);
    release(destination);
}

// FilterTexture, which fills the levels of a texture from one of them.
static void filter_textures(struct check *check) {
    static const struct {
        const char *part;
        DXGI_FORMAT format;
        const uint8_t *reds;
        int tolerance;
    } cases[] = {
        {"a texture", DXGI_FORMAT_R8G8B8A8_UNORM, average_reds, 0},
        {"an sRGB texture", DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, square_reds, 1},
    };
    static struct picture ramp;
    make_ramp(&ramp);
    const any_function function = function_of(check, "FilterTexture");
    for (size_t index = 0U; function != NULL && index < sizeof cases / sizeof cases[0]; index++) {
        const char *part = cases[index].part;
        const bool eleven = check->library->eleven;
        void *texture = eleven ? (void *)ramp_texture11(check, &ramp, cases[index].format)
                               : (void *)ramp_texture10(check, &ramp, cases[index].format);
        if (texture == NULL) {
            continue;
        }
        // The level to start from, the filter, and what the call returns.
        const UINT calls[4][3] = {
            {0U, CHOOSE, (UINT)S_OK},
            {2U, FILTER_LINEAR, (UINT)S_OK},
            {9U, FILTER_LINEAR, (UINT)S_OK},
            {0U, 9U, (UINT)INVALID_CALL},
        };
        for (unsigned call = 0U; call < 4U; call++) {
            const HRESULT returned =
                eleven ? ((filter11)function)(check->context, (ID3D11Resource *)texture,
                                              calls[call][0], calls[call][1])
                       : ((filter10)function)((ID3D10Resource *)texture, calls[call][0],
                                              calls[call][1]);
            expect(check, part, "what it returned", (uint32_t)returned, calls[call][2]);
        }
        struct seen seen;
        memset(&seen, 0, sizeof seen);
        const bool good =
            (eleven ? (int)read_texture11(check, (ID3D11Resource *)texture, &seen)
                    : (int)read_texture10(check, (ID3D10Resource *)texture, &seen)) != 0;
        if (good) {
            judge_reds(check, part, &seen, cases[index].reds, 200U, cases[index].tolerance);
        }
        release(texture);
    }
    if (function != NULL) {
        filter_compressed(check, function);
    }
    if (!check->library->eleven) {
        copy_part(check, &ramp);
    }
}

// ---- Compiling ------------------------------------------------------------------------------

// What a call has to leave in the place of a blob.
enum blob { BLOB_NONE, BLOB_MADE, BLOB_KEPT };

static void judge_blob(struct check *check, const char *part, const char *name, IUnknown *blob,
                       enum blob wanted) {
    enum blob is = BLOB_MADE;
    if (blob == NULL) {
        is = BLOB_NONE;
    } else if (blob == OLD_VIEW) {
        is = BLOB_KEPT;
    }
    expect(check, part, name, (uint32_t)is, (uint32_t)wanted);
    if (is == BLOB_MADE) {
        release(blob);
    }
}

static void judge_compile(struct check *check, const char *part, HRESULT returned, HRESULT wanted,
                          HRESULT result, HRESULT wanted_result, IUnknown *code,
                          enum blob wanted_code, IUnknown *errors, enum blob wanted_errors) {
    expect(check, part, "what it returned", (uint32_t)returned, (uint32_t)wanted);
    expect(check, part, "the result", (uint32_t)result, (uint32_t)wanted_result);
    judge_blob(check, part, "the code", code, wanted_code);
    judge_blob(check, part, "the messages", errors, wanted_errors);
}

static bool write_source(struct check *check, const wchar_t *path, const char *text) {
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    DWORD written = 0U;
    bool good = false;
    if (file != INVALID_HANDLE_VALUE) {
        good = (WriteFile(file, text, (DWORD)strlen(text), &written, NULL) != 0 &&
                written == strlen(text)) != 0;
        (void)CloseHandle(file);
    }
    if (!good) {
        report(check, "a shader's file", "could not be written");
    }
    return good;
}

// The shaders of the step compile, in a folder of their own: one that includes a file beside it,
// one that does not compile, and the included file.
enum { SOURCE_GOOD, SOURCE_BAD, SOURCE_PART, SOURCE_MISSING, SOURCES };

static void compile_shaders(struct check *check) {
    static const wchar_t *const names[SOURCES] = {
        L"good.hlsl",
        L"bad.hlsl",
        L"part.hlsli",
        L"absent.hlsl",
    };
    static const char *const texts[SOURCE_MISSING] = {
        "#include \"part.hlsli\"\nfloat4 main() : SV_Target { return VALUE; }\n",
        "float4 main() : SV_Target { return nothing; }\n",
        "#define VALUE 0.5\n",
    };
    compile_file_a file_a = (compile_file_a)function_of(check, "CompileFromFileA");
    compile_file_w file_w = (compile_file_w)function_of(check, "CompileFromFileW");
    compile_resource_a resource_a = (compile_resource_a)function_of(check, "CompileFromResourceA");
    if (file_a == NULL || file_w == NULL || resource_a == NULL) {
        return;
    }
    wchar_t folder[MAX_PATH];
    wchar_t temporary[MAX_PATH];
    const DWORD length = GetTempPathW(MAX_PATH, temporary);
    if (length == 0U || length >= MAX_PATH ||
        GetTempFileNameW(temporary, L"ppd", 0U, folder) == 0U || DeleteFileW(folder) == 0 ||
        CreateDirectoryW(folder, NULL) == 0) {
        report(check, "a shader's folder", "could not be made");
        return;
    }
    wchar_t paths[SOURCES][MAX_PATH];
    char paths_a[SOURCES][MAX_PATH];
    bool ready = true;
    for (unsigned index = 0U; index < SOURCES; index++) {
        const int count = _snwprintf(paths[index], MAX_PATH, L"%ls\\%ls", folder, names[index]);
        if (count < 0 || count >= MAX_PATH ||
            WideCharToMultiByte(CP_ACP, 0U, paths[index], -1, paths_a[index], MAX_PATH, NULL,
                                NULL) == 0) {
            report(check, "a shader's file", "has no name");
            ready = false;
        } else if (index < SOURCE_MISSING && !write_source(check, paths[index], texts[index])) {
            ready = false;
        }
    }
    const HRESULT no_file = check->library->no_such_file;
    IUnknown *code = OLD_VIEW;
    IUnknown *errors = OLD_VIEW;
    HRESULT result = OLD_RESULT;
    if (ready) {
        HRESULT returned = file_a(paths_a[SOURCE_GOOD], NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL,
                                  &code, &errors, &result);
        judge_compile(check, "a shader, narrow", returned, S_OK, result, S_OK, code, BLOB_MADE,
                      errors, BLOB_NONE);
        code = errors = OLD_VIEW;
        result = OLD_RESULT;
        returned = file_w(paths[SOURCE_GOOD], NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL, &code,
                          &errors, &result);
        judge_compile(check, "a shader, wide", returned, S_OK, result, S_OK, code, BLOB_MADE,
                      errors, BLOB_NONE);
        code = errors = OLD_VIEW;
        result = OLD_RESULT;
        returned = file_w(paths[SOURCE_BAD], NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL, &code,
                          &errors, &result);
        judge_compile(check, "a fault in the shader", returned, E_FAIL, result, E_FAIL, code,
                      BLOB_NONE, errors, BLOB_MADE);
        code = errors = OLD_VIEW;
        result = OLD_RESULT;
        returned = file_a(paths_a[SOURCE_MISSING], NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL,
                          &code, &errors, &result);
        judge_compile(check, "a missing file, narrow", returned, no_file, result, no_file, code,
                      BLOB_NONE, errors, BLOB_NONE);
        code = errors = OLD_VIEW;
        result = OLD_RESULT;
        returned = file_w(paths[SOURCE_MISSING], NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL, &code,
                          &errors, &result);
        judge_compile(check, "a missing file, wide", returned, no_file, result, no_file, code,
                      BLOB_NONE, errors, BLOB_NONE);
        // The calls that end before they read anything leave all three alone.
        code = errors = OLD_VIEW;
        result = OLD_RESULT;
        returned =
            file_w(NULL, NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL, &code, &errors, &result);
        judge_compile(check, "no file name", returned, E_FAIL, result, OLD_RESULT, code, BLOB_KEPT,
                      errors, BLOB_KEPT);
        returned =
            file_a(NULL, NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL, &code, &errors, &result);
        judge_compile(check, "no narrow file name", returned, E_FAIL, result, OLD_RESULT, code,
                      BLOB_KEPT, errors, BLOB_KEPT);
        returned = resource_a(NULL, "ABSENT", NULL, NULL, NULL, "main", "ps_4_0", 0U, 0U, NULL,
                              &code, &errors, &result);
        judge_compile(check, "a missing resource", returned, NO_SUCH_RESOURCE, result, OLD_RESULT,
                      code, BLOB_KEPT, errors, BLOB_KEPT);
    }
    for (unsigned index = 0U; index < SOURCE_MISSING; index++) {
        (void)DeleteFileW(paths[index]);
    }
    (void)RemoveDirectoryW(folder);
}

// ---- The thread pump ------------------------------------------------------------------------

// A loading screen gives its pictures to a thread pump and then waits for it.
static void load_with_pump(struct check *check) {
    create_pump create = (create_pump)function_of(check, "CreateThreadPump");
    struct pump *pump = NULL;
    if (create == NULL || !made(check, "CreateThreadPump", create(0U, 0U, &pump))) {
        return;
    }
    if (pump == NULL) {
        report(check, "CreateThreadPump", "gave no pump");
        return;
    }
    // The pump writes the view and the result when it has done the load, at the latest in the wait.
    const struct picture *picture = &check->pictures[PICTURE_PNG];
    IUnknown *view = OLD_VIEW;
    HRESULT result = OLD_RESULT;
    const HRESULT returned =
        check->view_file_w(check->device, picture->path_w, NULL, pump, &view, &result);
    expect(check, "the load", "what it returned", (uint32_t)returned, (uint32_t)S_OK);
    expect(check, "WaitForAllItems", "what it returned",
           (uint32_t)pump->vtbl->wait_for_all_items(pump), (uint32_t)S_OK);
    judge_view(check, "the load", picture, returned, result, view, LEVELS);
    expect(check, "GetWorkItemCount", "the number", pump->vtbl->get_work_item_count(pump), 0U);
    UINT queues[3] = {1U, 1U, 1U};
    expect(check, "GetQueueStatus", "what it returned",
           (uint32_t)pump->vtbl->get_queue_status(pump, &queues[0], &queues[1], &queues[2]),
           (uint32_t)S_OK);
    expect(check, "GetQueueStatus", "the queues", queues[0] + queues[1] + queues[2], 0U);
    expect(check, "ProcessDeviceWorkItems", "what it returned",
           (uint32_t)pump->vtbl->process_device_work_items(pump, 4U), (uint32_t)S_OK);
    expect(check, "PurgeAllItems", "what it returned", (uint32_t)pump->vtbl->purge_all_items(pump),
           (uint32_t)S_OK);
    expect(check, "Release", "the number of references", pump->vtbl->release(pump), 0U);
}

// ---- Sprites --------------------------------------------------------------------------------

// D3DX10_SPRITE and ID3DX10Sprite, which llvm-mingw has no header for. The methods that the
// program does not call have no types.
struct sprite_data {
    float world[4][4];
    float texture_at[2];
    float texture_size[2];
    float color[4];
    ID3D10ShaderResourceView *texture;
    UINT texture_index;
};

struct sprites;
struct sprites_methods {
    HRESULT(WINAPI *query_interface)(struct sprites *sprites, REFIID id, void **object);
    ULONG(WINAPI *add_ref)(struct sprites *sprites);
    ULONG(WINAPI *release)(struct sprites *sprites);
    HRESULT(WINAPI *begin)(struct sprites *sprites, UINT flags);
    void *draw_buffered;
    void *flush;
    HRESULT(WINAPI *draw_immediate)(struct sprites *sprites, struct sprite_data *list, UINT count,
                                    UINT bytes, UINT flags);
    HRESULT(WINAPI *end)(struct sprites *sprites);
    void *get_view;
    HRESULT(WINAPI *set_view)(struct sprites *sprites, const float *matrix);
    void *get_projection;
    HRESULT(WINAPI *set_projection)(struct sprites *sprites, const float *matrix);
    void *get_device;
};
struct sprites {
    const struct sprites_methods *vtbl;
};
typedef HRESULT(WINAPI *create_sprites)(ID3D10Device *device, UINT batch, struct sprites **sprites);

#define SPRITES 4U

// Four sprites, each over one quarter of a target of SIDE by SIDE and each of its own color.
static const uint32_t sprite_colors[SPRITES] = {0xFF0000FFU, 0xFF00FF00U, 0xFFFF0000U, 0xFFFFFFFFU};

static void fill_sprites(struct sprite_data *list, ID3D10ShaderResourceView *white) {
    for (unsigned index = 0U; index < SPRITES; index++) {
        struct sprite_data *sprite = &list[index];
        memset(sprite, 0, sizeof *sprite);
        for (unsigned at = 0U; at < 4U; at++) {
            sprite->world[at][at] = 1.0F;
        }
        // The quad of a sprite is one unit wide and high, about the origin.
        sprite->world[3][0] = (index % 2U) == 0U ? -0.5F : 0.5F;
        sprite->world[3][1] = index < 2U ? 0.5F : -0.5F;
        sprite->texture_size[0] = 1.0F;
        sprite->texture_size[1] = 1.0F;
        for (unsigned at = 0U; at < 4U; at++) {
            sprite->color[at] = (float)((sprite_colors[index] >> (at * 8U)) & 0xFFU) / 255.0F;
        }
        sprite->texture = white;
    }
}

// Draws the list into the target, between Begin and End, and compares the quarters.
static void draw_list(struct check *check, struct sprites *sprites, struct sprite_data *list,
                      ID3D10Texture2D *target, ID3D10RenderTargetView *view) {
    static const float identity[16] = {
        1.0F, 0.0F, 0.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F,
        0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 0.0F, 0.0F, 1.0F,
    };
    static const float nothing[4] = {0.0F, 0.0F, 0.0F, 0.0F};
    const D3D10_VIEWPORT viewport = {0, 0, SIDE, SIDE, 0.0F, 1.0F};
    ID3D10Device_ClearRenderTargetView(check->device10, view, nothing);
    ID3D10Device_OMSetRenderTargets(check->device10, 1U, &view, NULL);
    ID3D10Device_RSSetViewports(check->device10, 1U, &viewport);
    (void)made(check, "SetViewTransform", sprites->vtbl->set_view(sprites, identity));
    (void)made(check, "SetProjectionTransform", sprites->vtbl->set_projection(sprites, identity));
    if (!made(check, "Begin", sprites->vtbl->begin(sprites, 0U))) {
        return;
    }
    // The line comes first, so that a crash names the call.
    pp_test_line(check->run, "textures: %s: %s: running", check->library->row, check->step);
    expect(check, "DrawSpritesImmediate", "what it returned",
           (uint32_t)sprites->vtbl->draw_immediate(sprites, list, SPRITES, sizeof *list, 0U),
           (uint32_t)S_OK);
    (void)made(check, "End", sprites->vtbl->end(sprites));
    struct seen seen;
    memset(&seen, 0, sizeof seen);
    if (read_texture10(check, (ID3D10Resource *)target, &seen)) {
        for (unsigned index = 0U; index < TEXELS; index++) {
            const unsigned quarter = ((index % SIDE) / 2U) + (((index / SIDE) / 2U) * 2U);
            expect(check, "the target", "a texel", seen.texels[0][index], sprite_colors[quarter]);
        }
    }
}

// The memory that the list of sprites ends with, and what stays unmapped behind it: each a page of
// any host. Wine gives a host's page the access of all its pages of 4 KiB together, so a guard of
// one such page would stay readable where the host's are larger.
#define LIST_BYTES 0x10000U
#define GUARD_BYTES 0x10000U

// A sprite object that draws in batches of two gets a list of four sprites, which ends where
// readable memory ends: a read behind the list faults.
static void draw_sprites(struct check *check) {
    create_sprites create = (create_sprites)function_of(check, "CreateSprite");
    if (create == NULL) {
        return;
    }
    uint8_t *memory = VirtualAlloc(NULL, LIST_BYTES + GUARD_BYTES, MEM_RESERVE, PAGE_NOACCESS);
    const bool mapped = (memory != NULL &&
                         VirtualAlloc(memory, LIST_BYTES, MEM_COMMIT, PAGE_READWRITE) != NULL) != 0;
    if (!mapped) {
        report(check, "the list", "has no memory");
    }
    static const uint32_t white_texel = 0xFFFFFFFFU;
    const D3D10_SUBRESOURCE_DATA data = {&white_texel, 4U, 0U};
    D3D10_TEXTURE2D_DESC description = {
        1U,
        1U,
        1U,
        1U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        {1U, 0U},
        D3D10_USAGE_DEFAULT,
        D3D10_BIND_SHADER_RESOURCE,
        0U,
        0U,
    };
    ID3D10Texture2D *texture = NULL;
    ID3D10ShaderResourceView *white = NULL;
    ID3D10Texture2D *target = NULL;
    ID3D10RenderTargetView *view = NULL;
    ID3D10RasterizerState *rasterizer = NULL;
    const D3D10_RASTERIZER_DESC both_faces = {
        .FillMode = D3D10_FILL_SOLID,
        .CullMode = D3D10_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    struct sprites *sprites = NULL;
    bool good =
        (made(check, "CreateTexture2D",
              ID3D10Device_CreateTexture2D(check->device10, &description, &data, &texture)) &&
         made(check, "CreateShaderResourceView",
              ID3D10Device_CreateShaderResourceView(check->device10, (ID3D10Resource *)texture,
                                                    NULL, &white))) != 0;
    description.Width = SIDE;
    description.Height = SIDE;
    description.BindFlags = D3D10_BIND_RENDER_TARGET;
    good = (good &&
            made(check, "CreateTexture2D (target)",
                 ID3D10Device_CreateTexture2D(check->device10, &description, NULL, &target)) &&
            made(check, "CreateRenderTargetView",
                 ID3D10Device_CreateRenderTargetView(check->device10, (ID3D10Resource *)target,
                                                     NULL, &view)) &&
            made(check, "CreateRasterizerState",
                 ID3D10Device_CreateRasterizerState(check->device10, &both_faces, &rasterizer)) &&
            made(check, "D3DX10CreateSprite", create(check->device10, 2U, &sprites))) != 0;
    if (good && mapped) {
        struct sprite_data *list =
            (struct sprite_data *)(void *)(memory + LIST_BYTES - (SPRITES * sizeof *list));
        fill_sprites(list, white);
        ID3D10Device_RSSetState(check->device10, rasterizer);
        draw_list(check, sprites, list, target, view);
        ID3D10Device_ClearState(check->device10);
    }
    if (sprites != NULL) {
        (void)sprites->vtbl->release(sprites);
    }
    release(rasterizer);
    release(view);
    release(target);
    release(white);
    release(texture);
    if (memory != NULL) {
        (void)VirtualFree(memory, 0U, MEM_RELEASE);
    }
}

// ---- The list of steps ----------------------------------------------------------------------

struct step {
    const char *name;
    void (*run)(struct check *check);
};

static const struct step steps[] = {
    {"file", load_files},           {"memory", load_memory},     {"resource", load_resources},
    {"options", load_with_options}, {"errors", fail_as_windows}, {"texture", load_texture},
    {"levels", make_levels},        {"srgb", convert_srgb},      {"slices", view_slices},
    {"blocks", load_blocks},        {"filter", filter_textures}, {"compile", compile_shaders},
    {"pump", load_with_pump},       {"sprite", draw_sprites},
};

#define STEPS (sizeof steps / sizeof steps[0])

// ---- Libraries ------------------------------------------------------------------------------

static bool open_library(struct check *check) {
    check->module = LoadLibraryA(check->library->file);
    if (check->module == NULL) {
        report(check, check->library->file, "did not load");
        return false;
    }
    check->view_file_a = (from_file_a)function_of(check, "CreateShaderResourceViewFromFileA");
    check->view_file_w = (from_file_w)function_of(check, "CreateShaderResourceViewFromFileW");
    check->view_memory = (from_memory)function_of(check, "CreateShaderResourceViewFromMemory");
    check->view_resource_a =
        (from_resource_a)function_of(check, "CreateShaderResourceViewFromResourceA");
    check->view_resource_w =
        (from_resource_w)function_of(check, "CreateShaderResourceViewFromResourceW");
    check->texture_file_w = (from_file_w)function_of(check, "CreateTextureFromFileW");
    return (check->view_file_a != NULL && check->view_file_w != NULL &&
            check->view_memory != NULL && check->view_resource_a != NULL &&
            check->view_resource_w != NULL && check->texture_file_w != NULL) != 0;
}

static bool open_device(struct check *check) {
    if (check->library->eleven) {
        const D3D_DRIVER_TYPE type = check->warp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_HARDWARE;
        (void)made(check, "D3D11CreateDevice",
                   D3D11CreateDevice(NULL, type, NULL, 0U, NULL, 0U, D3D11_SDK_VERSION,
                                     &check->device11, NULL, &check->context));
        check->device = check->device11;
    } else {
        const D3D10_DRIVER_TYPE type =
            check->warp ? D3D10_DRIVER_TYPE_WARP : D3D10_DRIVER_TYPE_HARDWARE;
        (void)made(check, "D3D10CreateDevice",
                   D3D10CreateDevice(NULL, type, NULL, 0U, D3D10_SDK_VERSION, &check->device10));
        check->device = check->device10;
    }
    return check->device != NULL;
}

static void run_library(struct pp_test_run *run, const struct library *library, bool warp,
                        bool wrong_value) {
    // Static, because the pictures would make a large stack frame.
    static struct check check;
    const unsigned before = run->failures;
    memset(&check, 0, sizeof check);
    check.run = run;
    check.library = library;
    check.step = "start";
    check.warp = warp;
    check.wrong_value = wrong_value;
    pp_test_line(run, "textures: %s: start", library->row);
    make_bmp(&check.pictures[PICTURE_BMP]);
    make_png(&check.pictures[PICTURE_PNG]);
    make_dds(&check.pictures[PICTURE_DDS], 1U);
    bool ready = (open_library(&check) && open_device(&check)) != 0;
    for (unsigned index = 0U; index < PICTURES; index++) {
        if (!write_picture(&check, &check.pictures[index])) {
            ready = false;
        }
    }
    for (size_t index = 0U; ready && index < STEPS; index++) {
        // D3DX 11 has no sprites.
        if (steps[index].run == draw_sprites && library->eleven) {
            continue;
        }
        const unsigned failures = run->failures;
        check.step = steps[index].name;
        // The line comes first, so that a crash names its step.
        pp_test_line(run, "textures: %s: %s: loading", library->row, check.step);
        steps[index].run(&check);
        pp_test_line(run, "textures: %s: %s: %s", library->row, check.step,
                     pp_test_verdict(run->failures == failures));
    }
    for (unsigned index = 0U; index < PICTURES; index++) {
        if (check.pictures[index].path_w[0] != L'\0') {
            (void)DeleteFileW(check.pictures[index].path_w);
        }
    }
    release(check.context);
    release(check.device11);
    release(check.device10);
    pp_test_line(run, "textures: %s: %s", library->row, pp_test_verdict(run->failures == before));
}

int main(int argc, char **argv) {
    bool warp = false;
    bool wrong_value = false;
    bool named[2] = {false, false};
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--warp") == 0) {
            warp = true;
        } else if (strcmp(argv[index], "--wrong-value") == 0) {
            wrong_value = true;
        } else if (strcmp(argv[index], libraries[0].row) == 0) {
            named[0] = true;
        } else if (strcmp(argv[index], libraries[1].row) == 0) {
            named[1] = true;
        } else {
            (void)fprintf(stderr, "d3dx_textures: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"textures", 0U, false};
    pp_test_line(&run, "textures: an %s build", PP_TEST_ARCHITECTURE);
    for (unsigned index = 0U; index < 2U; index++) {
        if (named[index] || (!named[0] && !named[1])) {
            run_library(&run, &libraries[index], warp, wrong_value);
            wrong_value = false;
        }
    }
    return pp_test_finish(&run, 0);
}
