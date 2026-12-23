// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// text.exe, the test program of fonts and text (docs/design/fonts.md): it measures and draws a
// line of text in Tahoma, the font of Windows' dialogs, into a bitmap in memory, and counts the
// pixels that changed. It needs no display. Its argument says what draws:
//
//   directwrite  DirectWrite: the family in the system's font collection, a text layout, a
//                layout in a family that no system has, for which another font must stand
//                in, the outlines of the glyphs, and a glyph run on a bitmap render target
//   gdi          GDI: a font, the extent of a text, and TextOutW into a DIB section
//
// Without an argument it runs both, for a run by hand. Wine without a font library draws nothing
// and still reports success from most of these calls, so every check looks at what came out: the
// widths, the outlines and the pixels. The widths and counts depend on the font's version, so the
// program prints them only when a check on them fails.

#include <stdbool.h>
#include <stdint.h>
#include <string.h>
#include <wchar.h>

#define COBJMACROS
#include <windows.h>

// The GUIDs of the headers that follow are defined in this file.
#include <initguid.h>

#include <d2d1.h>
#include <dwrite.h>

#include "test_output.h"

#define FAMILY L"Tahoma"
#define MISSING_FAMILY L"Paneport Missing"
#define SAMPLE L"Paneport"
#define SAMPLE_LENGTH 8U
#define NARROW L"iiii"
#define WIDE L"WWWW"
#define PROBE_LENGTH 4U
#define EM_SIZE 32

#define IMAGE_WIDTH 256
#define IMAGE_HEIGHT 64
#define ORIGIN_X 8
#define BASELINE_Y 44

// The text covers more of the image than a stray line or a missing glyph's box would, and leaves
// most of the image white.
#define CHANGED_MIN 300U
#define CHANGED_MAX ((unsigned)(IMAGE_WIDTH * IMAGE_HEIGHT / 2))

// DWRITE_GLYPH_RUN and the calls that take indices work on this many glyphs at most.
#define GLYPHS_MAX SAMPLE_LENGTH

typedef HRESULT(WINAPI *create_factory_function)(DWRITE_FACTORY_TYPE type, REFIID interface_id,
                                                 IUnknown **factory);

// Records a call's result, with its number when it failed.
static bool succeeded(struct pp_test_run *run, HRESULT result, const char *what) {
    if (FAILED(result)) {
        pp_test_line(run, "text: %s returned 0x%08lx", what, (unsigned long)result);
    }
    return pp_test_check(run, SUCCEEDED(result), what);
}

// Fills the image with white.
static void clear_image(HDC context) {
    const RECT area = {0, 0, IMAGE_WIDTH, IMAGE_HEIGHT};
    HBRUSH white = CreateSolidBrush(RGB(255, 255, 255));
    (void)FillRect(context, &area, white);
    (void)DeleteObject(white);
    (void)GdiFlush();
}

// How many pixels of the image are not white.
static unsigned changed_pixels(HDC context) {
    unsigned changed = 0U;
    (void)GdiFlush();
    for (int row = 0; row < IMAGE_HEIGHT; row++) {
        for (int column = 0; column < IMAGE_WIDTH; column++) {
            if (GetPixel(context, column, row) != RGB(255, 255, 255)) {
                changed++;
            }
        }
    }
    return changed;
}

// Whether the counted pixels can be the text.
static bool check_changed(struct pp_test_run *run, const char *area, unsigned changed) {
    const bool passed = (changed >= CHANGED_MIN && changed <= CHANGED_MAX) != 0;
    if (!passed) {
        pp_test_line(run, "text: %s changed %u pixels, not %u to %u", area, changed, CHANGED_MIN,
                     CHANGED_MAX);
    }
    return pp_test_check(run, passed, "the text is in the image");
}

// A sink of outlines that counts what it gets. It lives on the stack of its user, who is the only
// holder of a reference, so AddRef and Release count nothing.
struct outline_counter {
    ID2D1SimplifiedGeometrySink sink;
    unsigned figures;
    unsigned segments;
};

static struct outline_counter *counter_of(ID2D1SimplifiedGeometrySink *sink) {
    return CONTAINING_RECORD(sink, struct outline_counter, sink);
}

static HRESULT STDMETHODCALLTYPE sink_query(IUnknown *sink, REFIID interface_id, void **object) {
    if (IsEqualIID(interface_id, &IID_IUnknown) ||
        IsEqualIID(interface_id, &IID_ID2D1SimplifiedGeometrySink)) {
        *object = sink;
        return S_OK;
    }
    *object = NULL;
    return E_NOINTERFACE;
}

static ULONG STDMETHODCALLTYPE sink_reference(IUnknown *sink) {
    (void)sink;
    return 1U;
}

static void STDMETHODCALLTYPE sink_fill_mode(ID2D1SimplifiedGeometrySink *sink,
                                             D2D1_FILL_MODE mode) {
    (void)sink;
    (void)mode;
}

static void STDMETHODCALLTYPE sink_segment_flags(ID2D1SimplifiedGeometrySink *sink,
                                                 D2D1_PATH_SEGMENT flags) {
    (void)sink;
    (void)flags;
}

static void STDMETHODCALLTYPE sink_begin_figure(ID2D1SimplifiedGeometrySink *sink,
                                                D2D1_POINT_2F start, D2D1_FIGURE_BEGIN begin) {
    (void)start;
    (void)begin;
    counter_of(sink)->figures++;
}

static void STDMETHODCALLTYPE sink_lines(ID2D1SimplifiedGeometrySink *sink,
                                         const D2D1_POINT_2F *points, UINT32 count) {
    (void)points;
    counter_of(sink)->segments += count;
}

static void STDMETHODCALLTYPE sink_beziers(ID2D1SimplifiedGeometrySink *sink,
                                           const D2D1_BEZIER_SEGMENT *beziers, UINT32 count) {
    (void)beziers;
    counter_of(sink)->segments += count;
}

static void STDMETHODCALLTYPE sink_end_figure(ID2D1SimplifiedGeometrySink *sink,
                                              D2D1_FIGURE_END end) {
    (void)sink;
    (void)end;
}

static HRESULT STDMETHODCALLTYPE sink_close(ID2D1SimplifiedGeometrySink *sink) {
    (void)sink;
    return S_OK;
}

static const ID2D1SimplifiedGeometrySinkVtbl k_sink_functions = {
    .Base.QueryInterface = sink_query,
    .Base.AddRef = sink_reference,
    .Base.Release = sink_reference,
    .SetFillMode = sink_fill_mode,
    .SetSegmentFlags = sink_segment_flags,
    .BeginFigure = sink_begin_figure,
    .AddLines = sink_lines,
    .AddBeziers = sink_beziers,
    .EndFigure = sink_end_figure,
    .Close = sink_close,
};

// The font of the family in the system's collection, or NULL with a failed check.
static IDWriteFontFace *find_face(struct pp_test_run *run, IDWriteFactory *factory) {
    IDWriteFontCollection *collection = NULL;
    if (!succeeded(run, IDWriteFactory_GetSystemFontCollection(factory, &collection, FALSE),
                   "GetSystemFontCollection")) {
        return NULL;
    }
    UINT32 index = 0U;
    BOOL exists = FALSE;
    const HRESULT found = IDWriteFontCollection_FindFamilyName(collection, FAMILY, &index, &exists);
    if (FAILED(found) || !exists) {
        pp_test_line(run, "text: the collection has %u families, and Tahoma is not one of them",
                     (unsigned)IDWriteFontCollection_GetFontFamilyCount(collection));
    }
    IDWriteFontFamily *family = NULL;
    IDWriteFont *font = NULL;
    IDWriteFontFace *face = NULL;
    if (pp_test_check(run, SUCCEEDED(found) && exists, "the system's collection has Tahoma") &&
        succeeded(run, IDWriteFontCollection_GetFontFamily(collection, index, &family),
                  "GetFontFamily") &&
        succeeded(run,
                  IDWriteFontFamily_GetFirstMatchingFont(family, DWRITE_FONT_WEIGHT_NORMAL,
                                                         DWRITE_FONT_STRETCH_NORMAL,
                                                         DWRITE_FONT_STYLE_NORMAL, &font),
                  "GetFirstMatchingFont")) {
        (void)succeeded(run, IDWriteFont_CreateFontFace(font, &face), "CreateFontFace");
    }
    if (font != NULL) {
        (void)IDWriteFont_Release(font);
    }
    if (family != NULL) {
        (void)IDWriteFontFamily_Release(family);
    }
    (void)IDWriteFontCollection_Release(collection);
    return face;
}

// The width that a layout gives the text, or 0 with a failed check.
static float layout_width(struct pp_test_run *run, IDWriteFactory *factory,
                          IDWriteTextFormat *format, const WCHAR *text, UINT32 length) {
    IDWriteTextLayout *layout = NULL;
    if (!succeeded(run,
                   IDWriteFactory_CreateTextLayout(factory, text, length, format, 1000.0F, 1000.0F,
                                                   &layout),
                   "CreateTextLayout")) {
        return 0.0F;
    }
    DWRITE_TEXT_METRICS metrics;
    memset(&metrics, 0, sizeof(metrics));
    (void)succeeded(run, IDWriteTextLayout_GetMetrics(layout, &metrics), "GetMetrics");
    (void)IDWriteTextLayout_Release(layout);
    return metrics.width;
}

// Whether a layout in the family gives wide letters more room than narrow ones.
static bool measure_directwrite(struct pp_test_run *run, IDWriteFactory *factory,
                                const WCHAR *family) {
    IDWriteTextFormat *format = NULL;
    if (!succeeded(run,
                   IDWriteFactory_CreateTextFormat(
                       factory, family, NULL, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL,
                       DWRITE_FONT_STRETCH_NORMAL, (float)EM_SIZE, L"en-us", &format),
                   "CreateTextFormat")) {
        return false;
    }
    const float narrow = layout_width(run, factory, format, NARROW, PROBE_LENGTH);
    const float wide = layout_width(run, factory, format, WIDE, PROBE_LENGTH);
    const bool passed = (narrow > 1.0F && wide > narrow * 2.0F) != 0;
    if (!passed) {
        pp_test_line(run, "text: iiii is %d and WWWW %d units wide", (int)narrow, (int)wide);
    }
    (void)IDWriteTextFormat_Release(format);
    return pp_test_check(run, passed, "the layout measures the text");
}

// The glyphs of the text, on the baseline from the origin on.
static bool make_run(struct pp_test_run *run, IDWriteFontFace *face, UINT16 *glyphs,
                     DWRITE_GLYPH_RUN *glyph_run) {
    UINT32 characters[GLYPHS_MAX];
    for (unsigned i = 0U; i < SAMPLE_LENGTH; i++) {
        characters[i] = SAMPLE[i];
    }
    if (!succeeded(run, IDWriteFontFace_GetGlyphIndices(face, characters, SAMPLE_LENGTH, glyphs),
                   "GetGlyphIndices")) {
        return false;
    }
    bool present = true;
    for (unsigned i = 0U; i < SAMPLE_LENGTH; i++) {
        present = (present && glyphs[i] != 0U) != 0;
    }
    memset(glyph_run, 0, sizeof(*glyph_run));
    glyph_run->fontFace = face;
    glyph_run->fontEmSize = (float)EM_SIZE;
    glyph_run->glyphCount = SAMPLE_LENGTH;
    glyph_run->glyphIndices = glyphs;
    return pp_test_check(run, present, "the font has a glyph for each letter");
}

static bool outline_directwrite(struct pp_test_run *run, const DWRITE_GLYPH_RUN *glyph_run) {
    struct outline_counter counter = {.sink = {.lpVtbl = &k_sink_functions}};
    if (!succeeded(run,
                   IDWriteFontFace_GetGlyphRunOutline(
                       glyph_run->fontFace, glyph_run->fontEmSize, glyph_run->glyphIndices, NULL,
                       NULL, glyph_run->glyphCount, FALSE, FALSE, &counter.sink),
                   "GetGlyphRunOutline")) {
        return false;
    }
    // Eight letters, five of them with an inner contour: P, a, e, p and o.
    const bool passed =
        (counter.figures == SAMPLE_LENGTH + 5U && counter.segments > counter.figures) != 0;
    if (!passed) {
        pp_test_line(run, "text: the outlines have %u figures and %u segments", counter.figures,
                     counter.segments);
    }
    return pp_test_check(run, passed, "the glyphs have their outlines");
}

static bool draw_directwrite(struct pp_test_run *run, IDWriteFactory *factory,
                             const DWRITE_GLYPH_RUN *glyph_run) {
    IDWriteGdiInterop *interop = NULL;
    IDWriteBitmapRenderTarget *target = NULL;
    IDWriteRenderingParams *parameters = NULL;
    bool passed = false;
    if (succeeded(run, IDWriteFactory_GetGdiInterop(factory, &interop), "GetGdiInterop") &&
        succeeded(run,
                  IDWriteGdiInterop_CreateBitmapRenderTarget(interop, NULL, IMAGE_WIDTH,
                                                             IMAGE_HEIGHT, &target),
                  "CreateBitmapRenderTarget") &&
        succeeded(run,
                  IDWriteFactory_CreateCustomRenderingParams(
                      factory, 1.8F, 0.5F, 0.0F, DWRITE_PIXEL_GEOMETRY_FLAT,
                      DWRITE_RENDERING_MODE_NATURAL, &parameters),
                  "CreateCustomRenderingParams")) {
        HDC context = IDWriteBitmapRenderTarget_GetMemoryDC(target);
        (void)IDWriteBitmapRenderTarget_SetPixelsPerDip(target, 1.0F);
        clear_image(context);
        (void)pp_test_check(run, changed_pixels(context) == 0U, "the image starts white");
        if (succeeded(run,
                      IDWriteBitmapRenderTarget_DrawGlyphRun(
                          target, (float)ORIGIN_X, (float)BASELINE_Y, DWRITE_MEASURING_MODE_NATURAL,
                          glyph_run, parameters, RGB(0, 0, 0), NULL),
                      "DrawGlyphRun")) {
            passed = check_changed(run, "DirectWrite", changed_pixels(context));
        }
    }
    if (parameters != NULL) {
        (void)IDWriteRenderingParams_Release(parameters);
    }
    if (target != NULL) {
        (void)IDWriteBitmapRenderTarget_Release(target);
    }
    if (interop != NULL) {
        (void)IDWriteGdiInterop_Release(interop);
    }
    return passed;
}

static void check_directwrite(struct pp_test_run *run) {
    HMODULE library = LoadLibraryW(L"dwrite.dll");
    if (!pp_test_check(run, library != NULL, "dwrite.dll loads")) {
        return;
    }
    create_factory_function create =
        (create_factory_function)(void (*)(void))GetProcAddress(library, "DWriteCreateFactory");
    IDWriteFactory *factory = NULL;
    if (pp_test_check(run, create != NULL, "dwrite.dll exports DWriteCreateFactory") &&
        create != NULL &&
        succeeded(run,
                  create(DWRITE_FACTORY_TYPE_ISOLATED, &IID_IDWriteFactory,
                         (IUnknown **)(void *)&factory),
                  "DWriteCreateFactory")) {
        IDWriteFontFace *face = find_face(run, factory);
        pp_test_line(run, "directwrite: font %s", pp_test_verdict(face != NULL));
        pp_test_line(run, "directwrite: measure %s",
                     pp_test_verdict(measure_directwrite(run, factory, FAMILY)));
        pp_test_line(run, "directwrite: fallback %s",
                     pp_test_verdict(measure_directwrite(run, factory, MISSING_FAMILY)));
        if (face != NULL) {
            UINT16 glyphs[GLYPHS_MAX];
            DWRITE_GLYPH_RUN glyph_run;
            if (make_run(run, face, glyphs, &glyph_run)) {
                pp_test_line(run, "directwrite: outline %s",
                             pp_test_verdict(outline_directwrite(run, &glyph_run)));
                pp_test_line(run, "directwrite: draw %s",
                             pp_test_verdict(draw_directwrite(run, factory, &glyph_run)));
            }
            (void)IDWriteFontFace_Release(face);
        }
        (void)IDWriteFactory_Release(factory);
    }
    (void)FreeLibrary(library);
}

static bool measure_gdi(struct pp_test_run *run, HDC context) {
    SIZE narrow = {0, 0};
    SIZE wide = {0, 0};
    (void)GetTextExtentPoint32W(context, NARROW, (int)PROBE_LENGTH, &narrow);
    (void)GetTextExtentPoint32W(context, WIDE, (int)PROBE_LENGTH, &wide);
    const bool passed = (narrow.cx > 1 && wide.cx > narrow.cx * 2 && wide.cy >= EM_SIZE) != 0;
    if (!passed) {
        pp_test_line(run, "text: iiii is %ld and WWWW %ld pixels wide, %ld high", narrow.cx,
                     wide.cx, wide.cy);
    }
    return pp_test_check(run, passed, "GDI measures the text");
}

static void check_gdi(struct pp_test_run *run) {
    BITMAPINFO info;
    memset(&info, 0, sizeof(info));
    info.bmiHeader.biSize = sizeof(info.bmiHeader);
    info.bmiHeader.biWidth = IMAGE_WIDTH;
    info.bmiHeader.biHeight = -IMAGE_HEIGHT;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    info.bmiHeader.biCompression = BI_RGB;
    void *bits = NULL;
    HDC context = CreateCompatibleDC(NULL);
    HBITMAP bitmap = CreateDIBSection(context, &info, DIB_RGB_COLORS, &bits, NULL, 0U);
    HFONT font = CreateFontW(-EM_SIZE, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY,
                             DEFAULT_PITCH, FAMILY);
    if (pp_test_check(run, (context != NULL && bitmap != NULL && font != NULL) != 0,
                      "GDI makes a bitmap and a font")) {
        HGDIOBJ old_bitmap = SelectObject(context, bitmap);
        HGDIOBJ old_font = SelectObject(context, font);
        WCHAR name[LF_FACESIZE] = L"";
        (void)GetTextFaceW(context, LF_FACESIZE, name);
        pp_test_line(
            run, "gdi: font %s",
            pp_test_verdict(pp_test_check(run, wcscmp(name, FAMILY) == 0, "GDI selects Tahoma")));
        pp_test_line(run, "gdi: measure %s", pp_test_verdict(measure_gdi(run, context)));
        clear_image(context);
        (void)pp_test_check(run, changed_pixels(context) == 0U, "the image starts white");
        (void)SetTextColor(context, RGB(0, 0, 0));
        (void)SetBkMode(context, TRANSPARENT);
        (void)SetTextAlign(context, TA_BASELINE | TA_LEFT);
        (void)pp_test_check(
            run, TextOutW(context, ORIGIN_X, BASELINE_Y, SAMPLE, (int)SAMPLE_LENGTH) != 0,
            "TextOutW succeeds");
        pp_test_line(run, "gdi: draw %s",
                     pp_test_verdict(check_changed(run, "GDI", changed_pixels(context))));
        (void)SelectObject(context, old_font);
        (void)SelectObject(context, old_bitmap);
    }
    if (font != NULL) {
        (void)DeleteObject(font);
    }
    if (bitmap != NULL) {
        (void)DeleteObject(bitmap);
    }
    if (context != NULL) {
        (void)DeleteDC(context);
    }
}

int main(int argc, char **argv) {
    struct pp_test_run run = {.program = "text", .failures = 0U, .output_failed = false};
    const bool both = argc == 1;
    const bool directwrite = (both || (argc == 2 && strcmp(argv[1], "directwrite") == 0)) != 0;
    const bool gdi = (both || (argc == 2 && strcmp(argv[1], "gdi") == 0)) != 0;
    pp_test_line(&run, "text: an %s build", PP_TEST_ARCHITECTURE);
    if (pp_test_check(&run, (directwrite || gdi) != 0, "the argument is directwrite or gdi")) {
        if (directwrite) {
            check_directwrite(&run);
        }
        if (gdi) {
            check_gdi(&run);
        }
    }
    return pp_test_finish(&run, 0);
}
