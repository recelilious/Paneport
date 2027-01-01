// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3dx_textures.exe: shader resource views that d3dx11_43.dll and d3dx10_43.dll make of pictures,
// as the small games of 2007 to 2013 load their textures. It has no window. It writes a BMP, a PNG
// and a DDS file itself, loads them from the file, from memory and from a resource of its own,
// reads the textures back and compares them with what Microsoft's libraries give. The arguments
// name rows: d3dx11 or d3dx10; without one both run.
//
//   file      a BMP and a DDS file by a wide name and a PNG file by a narrow one
//   memory    the same three pictures, and a call that asks for no result
//   resource  a DDS picture in the program, by its name and by its number
//   options   one level and the description of the source, the levels of the file, and a cube map
//   errors    a missing file and resource, data that is no picture, and missing arguments. The view
//             of the caller stays as it was then
//   texture   the same file as a texture without a view
//
// The levels that the library makes of a picture are not compared but for one that every filter
// makes alike: Wine takes one texel of four for the next level, and Windows their average. The line
// with info: says what the last level holds.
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

// The pictures: 4x4 texels in four squares of one color each, with up to three levels.
#define SIDE 4U
#define LEVELS 3U
#define TEXELS (SIDE * SIDE)
#define DDS_HEADER 128U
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

// A PNG of 8-bit RGBA whose data is one stored block, without compression.
static void make_png(struct picture *picture) {
    static const uint8_t signature[8] = {0x89U, 'P', 'N', 'G', 0x0DU, 0x0AU, 0x1AU, 0x0AU};
    uint8_t header[13] = {0};
    uint8_t data[7U + (SIDE * ((SIDE * 4U) + 1U)) + 4U] = {0x78U, 0x01U, 0x01U};
    const uint32_t count = SIDE * ((SIDE * 4U) + 1U);
    picture->name = "png";
    paint_squares(picture, true);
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

struct step {
    const char *name;
    void (*run)(struct check *check);
};

static const struct step steps[] = {
    {"file", load_files},           {"memory", load_memory},     {"resource", load_resources},
    {"options", load_with_options}, {"errors", fail_as_windows}, {"texture", load_texture},
};

#define STEPS (sizeof steps / sizeof steps[0])

// ---- Libraries ------------------------------------------------------------------------------

typedef void (*any_function)(void);

static any_function function_of(struct check *check, const char *name) {
    char full[80];
    (void)snprintf(full, sizeof full, "%s%s", check->library->prefix, name);
    any_function function = (any_function)GetProcAddress(check->module, full);
    if (function == NULL) {
        report(check, full, "is not in the library");
    }
    return function;
}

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
