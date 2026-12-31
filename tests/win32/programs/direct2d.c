// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// direct2d.exe: Direct2D on the render targets that games use, with the pixels read back and
// compared with what Direct2D's documentation gives. The arguments name rows; without one the
// rows up to mixed run, and with --survive the row gaps as well.
//
//   surface  a render target on a DXGI surface: shapes, a bitmap, a gradient, clips, transforms
//   text     DrawText with DirectWrite
//   mixed    Direct3D 10.1 and Direct2D take turns on one texture
//   gaps     what Wine's Direct2D, by its source, leaves out: layers
//
//   --warp         asks for Microsoft's software device
//   --wrong-value  the first comparison of the run that counts expects another value
//   --survive      the gap steps never fail the run
//
// The render targets are on surfaces of a device of Direct3D 10.1, the pair of interfaces that
// Direct2D was made for.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d2d1.h>
#include <d3d10_1.h>

// The ID of the DirectWrite factory, which no import library holds.
#include <initguid.h>

#include <dwrite.h>

#include "test_output.h"

// The side of the scene, and the bytes of its pixels, four each in the order B, G, R, A.
#define SIDE 96U
#define BYTES (SIDE * SIDE * 4U)
// The objects that a step can hold until its end.
#define HELD 48U

// Names a call that failed with its own text.
#define TRY(t, call) succeeded((t), #call, (call))

typedef HRESULT(WINAPI *create_device1_function)(IDXGIAdapter *, D3D10_DRIVER_TYPE, HMODULE, UINT,
                                                 D3D10_FEATURE_LEVEL1, UINT, ID3D10Device1 **);
typedef HRESULT(WINAPI *create_dwrite_function)(DWRITE_FACTORY_TYPE, REFIID, IUnknown **);

struct test {
    struct pp_test_run *run;
    bool warp;
    bool wrong_value;
    bool survive;
    const char *step;
    bool gap;
    unsigned wrong;
    ID2D1Factory *factory;
    // Released at the end of the step, the last first.
    IUnknown *held[HELD];
    unsigned holding;
};

// A texture of a device of Direct3D 10.1 with a render target on its surface.
struct surface {
    ID3D10Device *device;
    ID3D10Texture2D *texture;
    ID3D10Texture2D *staging;
    ID2D1RenderTarget *target;
};

struct color {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
};

static const struct color background = {20U, 40U, 90U};
static const struct color fill = {200U, 100U, 50U};
static uint8_t pixels[BYTES];

// ---- Outcomes -------------------------------------------------------------------------------

static bool counted(const struct test *t) { return (t->gap && t->survive) == 0; }

static void report(struct test *t, const char *text) {
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s", t->step, text);
    t->wrong++;
    if (counted(t)) {
        (void)pp_test_check(t->run, false, what);
    } else {
        (void)fprintf(stderr, "direct2d: %s\n", what);
    }
}

static bool succeeded(struct test *t, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char what[192];
    (void)snprintf(what, sizeof what, "0x%08lX from %s", (unsigned long)result, call);
    report(t, what);
    return false;
}

// Keeps a reference until the end of the step.
static void *keep(struct test *t, void *object) {
    if (object != NULL && t->holding < HELD) {
        t->held[t->holding++] = (IUnknown *)object;
    }
    return object;
}

static void release_held(struct test *t) {
    while (t->holding > 0U) {
        t->holding--;
        (void)IUnknown_Release(t->held[t->holding]);
    }
}

// The three colors of a pixel of the pixels that were read, each within the tolerance. The first
// comparison of a run with --wrong-value expects another red.
static bool expect_pixel(struct test *t, unsigned x, unsigned y, struct color wanted,
                         int tolerance) {
    if (t->wrong_value && counted(t)) {
        t->wrong_value = false;
        wanted.red = (uint8_t)(wanted.red ^ 128U);
    }
    const uint8_t *is = pixels + ((((size_t)y * SIDE) + x) * 4U);
    const int differences[3] = {is[2] - wanted.red, is[1] - wanted.green, is[0] - wanted.blue};
    for (unsigned index = 0U; index < 3U; index++) {
        if (differences[index] > tolerance || differences[index] < -tolerance) {
            char text[192];
            (void)snprintf(text, sizeof text, "pixel (%u, %u) is %u %u %u, not %u %u %u", x, y,
                           is[2], is[1], is[0], wanted.red, wanted.green, wanted.blue);
            report(t, text);
            return false;
        }
    }
    return true;
}

struct box {
    const char *group;
    unsigned left;
    unsigned top;
    unsigned right;
    unsigned bottom;
    struct color color;
    int tolerance;
};

// All pixels of a box. One line names the first that is wrong.
static void expect_box(struct test *t, const struct box *box) {
    for (unsigned y = box->top; y < box->bottom; y++) {
        for (unsigned x = box->left; x < box->right; x++) {
            if (!expect_pixel(t, x, y, box->color, box->tolerance)) {
                return;
            }
        }
    }
}

// ---- The scene ------------------------------------------------------------------------------

// Where the scene has which color, well inside its shapes or at least 3 pixels outside them.
static const struct box scene_boxes[] = {
    {"shapes", 6U, 6U, 18U, 18U, {200U, 100U, 50U}, 1},
    {"shapes", 30U, 6U, 42U, 18U, {110U, 70U, 70U}, 2},
    {"shapes", 59U, 11U, 62U, 14U, {200U, 100U, 50U}, 1},
    {"shapes", 81U, 8U, 84U, 11U, {200U, 100U, 50U}, 1},
    {"shapes", 23U, 10U, 25U, 14U, {20U, 40U, 90U}, 1},
    {"shapes", 47U, 10U, 49U, 14U, {20U, 40U, 90U}, 1},
    {"shapes", 4U, 25U, 92U, 29U, {20U, 40U, 90U}, 1},
    {"bitmap", 6U, 34U, 10U, 38U, {30U, 180U, 60U}, 1},
    {"bitmap", 14U, 34U, 18U, 38U, {20U, 40U, 90U}, 1},
    {"bitmap", 6U, 42U, 10U, 46U, {10U, 148U, 45U}, 2},
    {"bitmap", 14U, 42U, 18U, 46U, {240U, 240U, 240U}, 1},
    {"bitmap", 23U, 36U, 25U, 44U, {20U, 40U, 90U}, 1},
    {"clip-transform", 30U, 34U, 38U, 46U, {200U, 100U, 50U}, 1},
    {"clip-transform", 43U, 34U, 50U, 46U, {20U, 40U, 90U}, 1},
    {"clip-transform", 62U, 34U, 74U, 46U, {200U, 100U, 50U}, 1},
    {"clip-transform", 79U, 34U, 92U, 46U, {20U, 40U, 90U}, 1},
    {"clip-transform", 10U, 58U, 18U, 66U, {200U, 100U, 50U}, 1},
    {"clip-transform", 23U, 58U, 28U, 66U, {20U, 40U, 90U}, 1},
    {"clip-transform", 0U, 58U, 4U, 66U, {20U, 40U, 90U}, 1},
    {"clip-transform", 4U, 51U, 92U, 53U, {20U, 40U, 90U}, 1},
    {"gradient", 4U, 80U, 21U, 88U, {20U, 40U, 90U}, 1},
    {"gradient", 91U, 80U, 96U, 88U, {20U, 40U, 90U}, 1},
    {"gradient", 24U, 71U, 88U, 73U, {20U, 40U, 90U}, 1},
};

// The gradient from black at x 24 to white at x 88: along a row it never falls, its ends and
// middle are near their values, and a column has one value. x 25.5 is 1.5 of 64 along it.
static void judge_gradient(struct test *t) {
    const uint8_t *row = pixels + ((size_t)84U * SIDE * 4U);
    unsigned before = 0U;
    for (unsigned x = 25U; x < 87U; x++) {
        const uint8_t value = row[(size_t)x * 4U];
        const struct color column = {value, value, value};
        if (value < before) {
            report(t, "the gradient falls along row 84");
            return;
        }
        before = value;
        for (unsigned y = 78U; y < 90U; y++) {
            if (!expect_pixel(t, x, y, column, 1)) {
                return;
            }
        }
    }
    (void)expect_pixel(t, 25U, 84U, (struct color){6U, 6U, 6U}, 3);
    (void)expect_pixel(t, 86U, 84U, (struct color){249U, 249U, 249U}, 3);
    (void)expect_pixel(t, 56U, 84U, (struct color){130U, 130U, 130U}, 8);
}

// Judges one group of the scene.
static void judge_scene(struct test *t, const char *group) {
    for (size_t index = 0U; index < sizeof scene_boxes / sizeof scene_boxes[0]; index++) {
        if (strcmp(group, scene_boxes[index].group) == 0) {
            expect_box(t, &scene_boxes[index]);
        }
    }
    if (strcmp(group, "gradient") == 0) {
        judge_gradient(t);
    }
}

static D2D1_COLOR_F color_of(struct color color) {
    return (D2D1_COLOR_F){
        (float)color.red / 255.0F,
        (float)color.green / 255.0F,
        (float)color.blue / 255.0F,
        1.0F,
    };
}

static ID2D1Brush *brush_of(struct test *t, ID2D1RenderTarget *target, struct color color,
                            float opacity) {
    const D2D1_COLOR_F floats = color_of(color);
    const D2D1_BRUSH_PROPERTIES properties = {opacity, {{{1.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F}}}};
    ID2D1SolidColorBrush *brush = NULL;
    (void)TRY(t, ID2D1RenderTarget_CreateSolidColorBrush(target, &floats, &properties, &brush));
    return keep(t, brush);
}

static void fill_rect(ID2D1RenderTarget *target, float left, float top, float right, float bottom,
                      ID2D1Brush *brush) {
    const D2D1_RECT_F rect = {left, top, right, bottom};
    ID2D1RenderTarget_FillRectangle(target, &rect, brush);
}

static void begin(ID2D1RenderTarget *target) {
    const D2D1_COLOR_F color = color_of(background);
    ID2D1RenderTarget_BeginDraw(target);
    ID2D1RenderTarget_Clear(target, &color);
}

static void end(struct test *t, ID2D1RenderTarget *target) {
    (void)TRY(t, ID2D1RenderTarget_EndDraw(target, NULL, NULL));
}

// A triangle as a path geometry.
static ID2D1Geometry *triangle_of(struct test *t) {
    const D2D1_POINT_2F start = {72.0F, 4.0F};
    const D2D1_POINT_2F others[2] = {{92.0F, 4.0F}, {82.0F, 22.0F}};
    ID2D1PathGeometry *path = NULL;
    ID2D1GeometrySink *sink = NULL;
    if (TRY(t, ID2D1Factory_CreatePathGeometry(t->factory, &path)) &&
        TRY(t, ID2D1PathGeometry_Open(path, &sink))) {
        ID2D1GeometrySink_BeginFigure(sink, start, D2D1_FIGURE_BEGIN_FILLED);
        ID2D1GeometrySink_AddLines(sink, others, 2U);
        ID2D1GeometrySink_EndFigure(sink, D2D1_FIGURE_END_CLOSED);
        (void)TRY(t, ID2D1GeometrySink_Close(sink));
        (void)keep(t, sink);
    }
    return keep(t, path);
}

static void draw_bitmap(struct test *t, ID2D1RenderTarget *target) {
    // Premultiplied B, G, R, A: opaque, transparent, half green and near white.
    const uint8_t texels[16] = {
        60U, 180U, 30U, 255U, 0U, 0U, 0U, 0U, 0U, 128U, 0U, 128U, 240U, 240U, 240U, 255U,
    };
    const D2D1_SIZE_U size = {2U, 2U};
    const D2D1_BITMAP_PROPERTIES properties = {
        {DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED},
        96.0F,
        96.0F,
    };
    const D2D1_RECT_F place = {4.0F, 32.0F, 20.0F, 48.0F};
    ID2D1Bitmap *bitmap = NULL;
    if (TRY(t, ID2D1RenderTarget_CreateBitmap(target, size, texels, 8U, &properties, &bitmap))) {
        (void)keep(t, bitmap);
        ID2D1RenderTarget_DrawBitmap(target, bitmap, &place, 1.0F,
                                     D2D1_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR, NULL);
    }
}

static void draw_gradient(struct test *t, ID2D1RenderTarget *target) {
    const D2D1_GRADIENT_STOP stops[2] = {
        {0.0F, {0.0F, 0.0F, 0.0F, 1.0F}},
        {1.0F, {1.0F, 1.0F, 1.0F, 1.0F}},
    };
    const D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES line = {{24.0F, 0.0F}, {88.0F, 0.0F}};
    ID2D1GradientStopCollection *collection = NULL;
    ID2D1LinearGradientBrush *brush = NULL;
    if (TRY(t, target->lpVtbl->CreateGradientStopCollection(target, stops, 2U, D2D1_GAMMA_2_2,
                                                            D2D1_EXTEND_MODE_CLAMP, &collection)) &&
        TRY(t, ID2D1RenderTarget_CreateLinearGradientBrush(target, &line, NULL, keep(t, collection),
                                                           &brush))) {
        fill_rect(target, 24.0F, 76.0F, 88.0F, 92.0F, keep(t, brush));
    }
}

// All of the scene in one BeginDraw and EndDraw.
static void draw_scene(struct test *t, ID2D1RenderTarget *target) {
    ID2D1Brush *solid = brush_of(t, target, fill, 1.0F);
    ID2D1Brush *half = brush_of(t, target, fill, 0.5F);
    ID2D1Geometry *triangle = triangle_of(t);
    const D2D1_ELLIPSE ellipse = {{60.0F, 12.0F}, 8.0F, 8.0F};
    const D2D1_RECT_F clip = {28.0F, 32.0F, 40.0F, 48.0F};
    const D2D1_MATRIX_3X2_F moved = {{{2.0F, 0.0F, 0.0F, 2.0F, 4.0F, 56.0F}}};
    const D2D1_MATRIX_3X2_F identity = {{{1.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F}}};
    if (solid == NULL || half == NULL || triangle == NULL) {
        return;
    }
    begin(target);
    fill_rect(target, 4.0F, 4.0F, 20.0F, 20.0F, solid);
    fill_rect(target, 28.0F, 4.0F, 44.0F, 20.0F, half);
    ID2D1RenderTarget_FillEllipse(target, &ellipse, solid);
    ID2D1RenderTarget_FillGeometry(target, triangle, solid, NULL);
    draw_bitmap(t, target);
    ID2D1RenderTarget_PushAxisAlignedClip(target, &clip, D2D1_ANTIALIAS_MODE_ALIASED);
    fill_rect(target, 28.0F, 32.0F, 52.0F, 48.0F, solid);
    ID2D1RenderTarget_PopAxisAlignedClip(target);
    fill_rect(target, 60.0F, 32.0F, 76.0F, 48.0F, solid);
    ID2D1RenderTarget_SetTransform(target, &moved);
    fill_rect(target, 2.0F, 0.0F, 8.0F, 6.0F, solid);
    ID2D1RenderTarget_SetTransform(target, &identity);
    draw_gradient(t, target);
    end(t, target);
}

// ---- Render targets -------------------------------------------------------------------------

static const D2D1_RENDER_TARGET_PROPERTIES target_properties = {
    D2D1_RENDER_TARGET_TYPE_DEFAULT,
    {DXGI_FORMAT_UNKNOWN, D2D1_ALPHA_MODE_PREMULTIPLIED},
    96.0F,
    96.0F,
    D2D1_RENDER_TARGET_USAGE_NONE,
    D2D1_FEATURE_LEVEL_DEFAULT,
};

// A device of Direct3D 10.1 for BGRA from d3d10_1.dll, which has no import library, a texture of
// the scene's size and a Direct2D render target on its surface.
static bool make_surface(struct test *t, struct surface *made) {
    HMODULE module = LoadLibraryW(L"d3d10_1.dll");
    create_device1_function create =
        module == NULL
            ? NULL
            : (create_device1_function)(void (*)(void))GetProcAddress(module, "D3D10CreateDevice1");
    ID3D10Device1 *device = NULL;
    if (create == NULL ||
        !TRY(t, create(NULL, t->warp ? D3D10_DRIVER_TYPE_WARP : D3D10_DRIVER_TYPE_HARDWARE, NULL,
                       D3D10_CREATE_DEVICE_BGRA_SUPPORT, D3D10_FEATURE_LEVEL_10_0,
                       D3D10_1_SDK_VERSION, &device))) {
        report(t, "no device of Direct3D 10.1");
        return false;
    }
    made->device = keep(t, device);
    D3D10_TEXTURE2D_DESC description = {
        SIDE,
        SIDE,
        1U,
        1U,
        DXGI_FORMAT_B8G8R8A8_UNORM,
        {1U, 0U},
        D3D10_USAGE_DEFAULT,
        (UINT)D3D10_BIND_RENDER_TARGET | (UINT)D3D10_BIND_SHADER_RESOURCE,
        0U,
        0U,
    };
    IDXGISurface *surface = NULL;
    if (!TRY(t, ID3D10Device_CreateTexture2D(made->device, &description, NULL, &made->texture))) {
        return false;
    }
    (void)keep(t, made->texture);
    description.Usage = D3D10_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D10_CPU_ACCESS_READ;
    if (!TRY(t, ID3D10Device_CreateTexture2D(made->device, &description, NULL, &made->staging))) {
        return false;
    }
    (void)keep(t, made->staging);
    if (!TRY(t,
             ID3D10Texture2D_QueryInterface(made->texture, &IID_IDXGISurface, (void **)&surface))) {
        return false;
    }
    (void)keep(t, surface);
    (void)TRY(t, ID2D1Factory_CreateDxgiSurfaceRenderTarget(t->factory, surface, &target_properties,
                                                            &made->target));
    return keep(t, made->target) != NULL;
}

static void copy_rows(const void *from, size_t pitch) {
    for (size_t row = 0U; row < SIDE; row++) {
        memcpy(pixels + (row * SIDE * 4U), (const uint8_t *)from + (row * pitch),
               (size_t)SIDE * 4U);
    }
}

static bool read_surface(struct test *t, const struct surface *surface) {
    D3D10_MAPPED_TEXTURE2D mapped = {NULL, 0U};
    ID3D10Device_CopyResource(surface->device, (ID3D10Resource *)surface->staging,
                              (ID3D10Resource *)surface->texture);
    if (!TRY(t, ID3D10Texture2D_Map(surface->staging, 0U, D3D10_MAP_READ, 0U, &mapped))) {
        return false;
    }
    copy_rows(mapped.pData, mapped.RowPitch);
    ID3D10Texture2D_Unmap(surface->staging, 0U);
    return true;
}

// ---- The rows surface and text --------------------------------------------------------------

// The scene on a surface, judged by the step's group.
static void surface_step(struct test *t) {
    struct surface surface = {NULL, NULL, NULL, NULL};
    if (!make_surface(t, &surface)) {
        return;
    }
    draw_scene(t, surface.target);
    if (read_surface(t, &surface)) {
        judge_scene(t, t->step + strlen("surface: "));
    }
}

// Grayscale text stays in its box, each pixel there lies between background and brush with 2 to
// spare, and the ink is that of thin letters: some of it near the brush's color, and stems apart.
static void judge_text(struct test *t) {
    unsigned ink = 0U;
    unsigned full = 0U;
    unsigned strokes = 0U;
    unsigned most = 0U;
    for (unsigned at = 0U; at < SIDE * SIDE; at++) {
        const unsigned x = at % SIDE;
        const unsigned y = at / SIDE;
        const uint8_t *is = pixels + ((size_t)at * 4U);
        if (x < 8U || x >= 90U || y < 64U || y >= 94U) {
            if (!expect_pixel(t, x, y, background, 1)) {
                return;
            }
        } else if (is[2] < 18U || is[2] > 202U || is[1] < 38U || is[1] > 102U || is[0] < 48U ||
                   is[0] > 92U) {
            (void)expect_pixel(t, x, y, fill, 2);
            return;
        } else {
            // Ink has more than 2 of red over the background. A stroke starts where the pixel to
            // the left, checked above when it is outside the box, has none.
            const bool inked = is[2] > background.red + 2;
            strokes = x == 8U ? 0U : strokes;
            strokes += (unsigned)(inked && is[-2] <= background.red + 2);
            most = strokes > most ? strokes : most;
            ink += (unsigned)inked;
            full += (unsigned)(is[2] >= 168U);
        }
    }
    pp_test_line(t->run, "info: text: %u pixels of ink, %u near the brush, %u strokes in a row",
                 ink, full, most);
    // HHHH has eight stems.
    if (ink <= 60U || ink > 1000U || full == 0U || most < 6U) {
        report(t, "the ink in the box is not that of thin letters in the brush's color");
    }
}

// DrawText of four letters into a box, with DirectWrite's font.
static void text_step(struct test *t) {
    struct surface surface = {NULL, NULL, NULL, NULL};
    HMODULE module = LoadLibraryW(L"dwrite.dll");
    create_dwrite_function create =
        module == NULL
            ? NULL
            : (create_dwrite_function)(void (*)(void))GetProcAddress(module, "DWriteCreateFactory");
    IDWriteFactory *writing = NULL;
    IDWriteTextFormat *format = NULL;
    if (create == NULL ||
        !TRY(t, create(DWRITE_FACTORY_TYPE_SHARED, &IID_IDWriteFactory, (IUnknown **)&writing))) {
        report(t, "no DirectWrite factory");
        return;
    }
    (void)keep(t, writing);
    if (!TRY(t, IDWriteFactory_CreateTextFormat(
                    writing, L"Tahoma", NULL, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL,
                    DWRITE_FONT_STRETCH_NORMAL, 20.0F, L"en-us", &format)) ||
        !make_surface(t, &surface)) {
        return;
    }
    (void)keep(t, format);
    ID2D1Brush *solid = brush_of(t, surface.target, fill, 1.0F);
    const D2D1_RECT_F place = {8.0F, 64.0F, 90.0F, 94.0F};
    if (solid == NULL) {
        return;
    }
    begin(surface.target);
    ID2D1RenderTarget_SetTextAntialiasMode(surface.target, D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
    ID2D1RenderTarget_DrawText(surface.target, L"HHHH", 4U, format, &place, solid,
                               D2D1_DRAW_TEXT_OPTIONS_CLIP, DWRITE_MEASURING_MODE_NATURAL);
    end(t, surface.target);
    if (read_surface(t, &surface)) {
        judge_text(t);
    }
}

// ---- The row mixed --------------------------------------------------------------------------

static const char mixed_hlsl[] =
    "cbuffer values : register(b0) { float4 place; float4 color; };\n"
    "float4 vs_main(float2 corner : POSITION) : SV_POSITION {\n"
    "    return float4(corner * place.xy + place.zw, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET { return color; }\n";

struct mixed {
    struct surface surface;
    ID3D10RenderTargetView *view;
    ID3D10VertexShader *vertex;
    ID3D10PixelShader *pixel;
    ID3D10InputLayout *layout;
    ID3D10Buffer *vertices;
    ID3D10Buffer *constants;
};

static ID3D10Blob *compile(struct test *t, const char *entry, const char *profile) {
    ID3D10Blob *code = NULL;
    (void)TRY(t, D3D10CompileShader(mixed_hlsl, strlen(mixed_hlsl), NULL, NULL, NULL, entry,
                                    profile, 0U, &code, NULL));
    return keep(t, code);
}

static ID3D10Buffer *buffer_of(struct test *t, ID3D10Device *device, UINT bind, UINT bytes,
                               const void *data) {
    const D3D10_BUFFER_DESC description = {bytes, D3D10_USAGE_DEFAULT, bind, 0U, 0U};
    const D3D10_SUBRESOURCE_DATA initial = {data, 0U, 0U};
    ID3D10Buffer *buffer = NULL;
    (void)TRY(t, ID3D10Device_CreateBuffer(device, &description, data != NULL ? &initial : NULL,
                                           &buffer));
    return keep(t, buffer);
}

// What draws a rectangle with the device of the surface.
static bool make_mixed(struct test *t, struct mixed *m) {
    const unsigned before = t->wrong;
    if (!make_surface(t, &m->surface)) {
        return false;
    }
    ID3D10Device *device = m->surface.device;
    (void)TRY(t, ID3D10Device_CreateRenderTargetView(device, (ID3D10Resource *)m->surface.texture,
                                                     NULL, &m->view));
    (void)keep(t, m->view);
    ID3D10Blob *vertex = compile(t, "vs_main", "vs_4_0");
    ID3D10Blob *pixel = compile(t, "ps_main", "ps_4_0");
    if (vertex == NULL || pixel == NULL) {
        return false;
    }
    const D3D10_INPUT_ELEMENT_DESC element = {
        "POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D10_INPUT_PER_VERTEX_DATA, 0U,
    };
    const float corners[8] = {0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 1.0F, 1.0F, 1.0F};
    (void)TRY(t, ID3D10Device_CreateVertexShader(device, ID3D10Blob_GetBufferPointer(vertex),
                                                 ID3D10Blob_GetBufferSize(vertex), &m->vertex));
    (void)keep(t, m->vertex);
    (void)TRY(t, ID3D10Device_CreatePixelShader(device, ID3D10Blob_GetBufferPointer(pixel),
                                                ID3D10Blob_GetBufferSize(pixel), &m->pixel));
    (void)keep(t, m->pixel);
    (void)TRY(t, ID3D10Device_CreateInputLayout(device, &element, 1U,
                                                ID3D10Blob_GetBufferPointer(vertex),
                                                ID3D10Blob_GetBufferSize(vertex), &m->layout));
    (void)keep(t, m->layout);
    m->vertices = buffer_of(t, device, D3D10_BIND_VERTEX_BUFFER, sizeof corners, corners);
    m->constants = buffer_of(t, device, D3D10_BIND_CONSTANT_BUFFER, 32U, NULL);
    return t->wrong == before;
}

// Writes the constants for a cell of 16 by 16 pixels from (left, 8) on, and draws it. It makes no
// call that sets state.
static void draw_cell(const struct mixed *m, float left, struct color color) {
    ID3D10Device *device = m->surface.device;
    const float side = (float)SIDE;
    const float values[8] = {
        32.0F / side,
        -32.0F / side,
        (2.0F * left / side) - 1.0F,
        1.0F - (16.0F / side),
        (float)color.red / 255.0F,
        (float)color.green / 255.0F,
        (float)color.blue / 255.0F,
        1.0F,
    };
    ID3D10Device_UpdateSubresource(device, (ID3D10Resource *)m->constants, 0U, NULL, values, 0U,
                                   0U);
    ID3D10Device_Draw(device, 4U, 0U);
}

// Direct2D saves the state of the device while it draws into a surface and restores it, so a
// draw of Direct3D after it needs no call that sets state.
static void mixed_step(struct test *t) {
    struct mixed m = {0};
    if (!make_mixed(t, &m)) {
        return;
    }
    ID3D10Device *device = m.surface.device;
    ID2D1RenderTarget *target = m.surface.target;
    const float clear[4] = {20.0F / 255.0F, 40.0F / 255.0F, 90.0F / 255.0F, 1.0F};
    const D3D10_VIEWPORT viewport = {0, 0, SIDE, SIDE, 0.0F, 1.0F};
    const UINT stride = 2U * sizeof(float);
    const UINT offset = 0U;
    ID3D10Device_IASetInputLayout(device, m.layout);
    ID3D10Device_IASetVertexBuffers(device, 0U, 1U, &m.vertices, &stride, &offset);
    ID3D10Device_IASetPrimitiveTopology(device, D3D10_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D10Device_VSSetShader(device, m.vertex);
    ID3D10Device_VSSetConstantBuffers(device, 0U, 1U, &m.constants);
    ID3D10Device_PSSetShader(device, m.pixel);
    ID3D10Device_PSSetConstantBuffers(device, 0U, 1U, &m.constants);
    ID3D10Device_OMSetRenderTargets(device, 1U, &m.view, NULL);
    ID3D10Device_RSSetViewports(device, 1U, &viewport);
    ID3D10Device_ClearRenderTargetView(device, m.view, clear);
    draw_cell(&m, 8.0F, (struct color){0U, 255U, 0U});
    ID2D1Brush *solid = brush_of(t, target, fill, 1.0F);
    if (solid == NULL) {
        return;
    }
    ID2D1RenderTarget_BeginDraw(target);
    fill_rect(target, 40.0F, 8.0F, 56.0F, 24.0F, solid);
    end(t, target);
    draw_cell(&m, 72.0F, (struct color){0U, 0U, 255U});
    if (!read_surface(t, &m.surface)) {
        return;
    }
    expect_box(t, &(struct box){"a", 8U, 8U, 24U, 24U, {0U, 255U, 0U}, 1});
    expect_box(t, &(struct box){"b", 40U, 8U, 56U, 24U, fill, 1});
    expect_box(t, &(struct box){"c", 72U, 8U, 88U, 24U, {0U, 0U, 255U}, 1});
}

// ---- The row gaps ---------------------------------------------------------------------------

// A layer of half opacity whose content bounds cut a rectangle.
static void gap_layer(struct test *t) {
    struct surface surface = {NULL, NULL, NULL, NULL};
    ID2D1Layer *layer = NULL;
    if (!make_surface(t, &surface) ||
        !TRY(t, ID2D1RenderTarget_CreateLayer(surface.target, NULL, &layer))) {
        return;
    }
    (void)keep(t, layer);
    ID2D1Brush *solid = brush_of(t, surface.target, fill, 1.0F);
    const D2D1_LAYER_PARAMETERS parameters = {
        {24.0F, 24.0F, 32.0F, 32.0F},
        NULL,
        D2D1_ANTIALIAS_MODE_ALIASED,
        {{{1.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F}}},
        0.5F,
        NULL,
        D2D1_LAYER_OPTIONS_NONE,
    };
    if (solid == NULL) {
        return;
    }
    begin(surface.target);
    ID2D1RenderTarget_PushLayer(surface.target, &parameters, layer);
    fill_rect(surface.target, 24.0F, 24.0F, 40.0F, 40.0F, solid);
    ID2D1RenderTarget_PopLayer(surface.target);
    end(t, surface.target);
    if (read_surface(t, &surface)) {
        const uint8_t *is = pixels + ((((size_t)28U * SIDE) + 28U) * 4U);
        pp_test_line(t->run, "info: gap-layer: pixel (28, 28) is %u %u %u", is[2], is[1], is[0]);
        expect_box(t, &(struct box){"in", 26U, 26U, 30U, 30U, {110U, 70U, 70U}, 2});
        expect_box(t, &(struct box){"out", 35U, 35U, 38U, 38U, background, 1});
    }
}

// ---- Rows and arguments ---------------------------------------------------------------------

static const char *const rows[] = {"surface", "text", "mixed", "gaps"};

#define ROWS (sizeof rows / sizeof rows[0])
#define GAPS_ROW 3U

static const struct {
    unsigned row;
    const char *name;
    void (*run)(struct test *t);
} steps[] = {
    {0U, "surface: shapes", surface_step},
    {0U, "surface: bitmap", surface_step},
    {0U, "surface: gradient", surface_step},
    {0U, "surface: clip-transform", surface_step},
    {1U, "text: text", text_step},
    {2U, "mixed: before-after", mixed_step},
    {GAPS_ROW, "gaps: gap-layer", gap_layer},
};

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct test *t, unsigned *chosen) {
    bool *const flags[3] = {&t->warp, &t->wrong_value, &t->survive};
    const char *const names[3] = {"--warp", "--wrong-value", "--survive"};
    for (unsigned index = 0U; index < 3U; index++) {
        if (strcmp(argument, names[index]) == 0) {
            *flags[index] = true;
            return true;
        }
    }
    for (unsigned index = 0U; index < ROWS; index++) {
        if (strcmp(argument, rows[index]) == 0) {
            *chosen |= 1U << index;
            return true;
        }
    }
    return false;
}

int main(int argc, char **argv) {
    static struct test t;
    unsigned chosen = 0U;
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &t, &chosen)) {
            (void)fprintf(stderr, "direct2d: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    if (chosen == 0U) {
        chosen = (1U << GAPS_ROW) - 1U;
        chosen |= t.survive ? 1U << GAPS_ROW : 0U;
    }
    struct pp_test_run run = {"direct2d", 0U, false};
    pp_test_line(&run, "direct2d: an %s build", PP_TEST_ARCHITECTURE);
    t.run = &run;
    for (size_t index = 0U; index < sizeof steps / sizeof steps[0]; index++) {
        if ((chosen & (1U << steps[index].row)) == 0U) {
            continue;
        }
        t.step = steps[index].name;
        t.gap = steps[index].row == GAPS_ROW;
        t.wrong = 0U;
        pp_test_line(&run, "direct2d: %s: drawing", t.step);
        if (TRY(&t, D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, &IID_ID2D1Factory, NULL,
                                      (void **)&t.factory))) {
            (void)keep(&t, t.factory);
            steps[index].run(&t);
        }
        release_held(&t);
        const char *word = "pass";
        if (t.wrong > 0U) {
            word = t.gap ? "wrong" : "fail";
        }
        pp_test_line(&run, "direct2d: %s: %s", t.step, word);
    }
    return pp_test_finish(&run, 0);
}
