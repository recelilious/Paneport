// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// text.exe, the test program of fonts and text (docs/design/fonts.md): it measures and draws a
// line of text in Tahoma, the font of Windows' dialogs, into a bitmap in memory, and counts the
// pixels that changed. It needs no display. Its argument says what draws:
//
//   directwrite  DirectWrite: the family in the system's font collection, a text layout, a
//                layout in a family that no system has, for which another font must stand
//                in, the outlines of the glyphs, and a glyph run on a bitmap render target
//   gdi          GDI: a font, the extent of a text, and TextOutW into a DIB section; the smooth
//                edges of small text, the list of fonts, what stands in for a font that is not
//                there, and a font that the program brings. A number after it is the ANSI code
//                page that the session must have, for a case that sets the session's locale
//
// Without an argument it runs both, for a run by hand. Wine without a font library draws nothing
// and still reports success from most of these calls, so every check looks at what came out: the
// widths, the outlines and the pixels. The widths and counts depend on the font's version, so the
// program prints them only when a check on them fails.

#include <limits.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdlib.h>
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

// Buttons and most dialog text are this size, at which the gasp table of Wine's Tahoma asks for no
// smoothing.
#define BUTTON_HEIGHT 11

// The families of Wine's own fonts, those of fonts/ in Wine's sources. A vertical face has an @
// before its family.
static const WCHAR *const k_wine_families[] = {
    L"Tahoma",  L"Marlett",       L"Symbol",      L"Webdings", L"Wingdings",
    L"Courier", L"MS Sans Serif", L"Small Fonts", L"System",   L"Fixedsys",
};

static bool runs_under_wine(void) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// How many pixels of the image are neither black nor white, after the sample was drawn in Tahoma
// at the size of buttons with the quality. UINT_MAX when no font could be made.
static unsigned mixed_pixels(HDC context, DWORD quality) {
    HFONT font =
        CreateFontW(-BUTTON_HEIGHT, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                    OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, quality, DEFAULT_PITCH, FAMILY);
    if (font == NULL) {
        return UINT_MAX;
    }
    HGDIOBJ old_font = SelectObject(context, font);
    clear_image(context);
    (void)TextOutW(context, ORIGIN_X, BASELINE_Y, SAMPLE, (int)SAMPLE_LENGTH);
    (void)GdiFlush();
    unsigned mixed = 0U;
    for (int row = 0; row < IMAGE_HEIGHT; row++) {
        for (int column = 0; column < IMAGE_WIDTH; column++) {
            const COLORREF pixel = GetPixel(context, column, row);
            if (pixel != RGB(0, 0, 0) && pixel != RGB(255, 255, 255)) {
                mixed++;
            }
        }
    }
    (void)SelectObject(context, old_font);
    (void)DeleteObject(font);
    return mixed;
}

// Small text has smooth edges unless the program asks for none. Windows smooths it only with
// ClearType, whose edges are colored: with its other kind of smoothing it follows the font's gasp
// table, and then this half says nothing there.
static void check_smoothing(struct pp_test_run *run, HDC context) {
    BOOL enabled = FALSE;
    UINT type = 0U;
    const bool judged =
        (runs_under_wine() ||
         (SystemParametersInfoW(SPI_GETFONTSMOOTHING, 0U, &enabled, 0U) != 0 && enabled &&
          SystemParametersInfoW(SPI_GETFONTSMOOTHINGTYPE, 0U, &type, 0U) != 0 &&
          type == FE_FONTSMOOTHINGCLEARTYPE)) != 0;
    const unsigned smooth = mixed_pixels(context, DEFAULT_QUALITY);
    const unsigned hard = mixed_pixels(context, NONANTIALIASED_QUALITY);
    const bool passed = ((!judged || (smooth > 0U && smooth != UINT_MAX)) && hard == 0U) != 0;
    if (!passed) {
        pp_test_line(run, "text: %u mixed pixels by default and %u without smoothing", smooth,
                     hard);
    }
    (void)pp_test_check(run, passed, "GDI smooths small text");
    if (judged) {
        pp_test_line(run, "gdi: smooth %s", pp_test_verdict(passed));
    } else {
        pp_test_line(run, "gdi: smooth %s, but not judged: Windows has no ClearType",
                     pp_test_verdict(passed));
    }
}

struct families {
    bool tahoma;
    // A family that is none of Wine's, or empty.
    WCHAR other[LF_FACESIZE];
};

static int CALLBACK see_family(const LOGFONTW *font, const TEXTMETRICW *metrics, DWORD type,
                               LPARAM parameter) {
    (void)metrics;
    (void)type;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the parameter is the address of the struct.
    struct families *families = (struct families *)parameter;
    const WCHAR *name = font->lfFaceName;
    if (name[0] == L'@') {
        name++;
    }
    if (_wcsicmp(name, FAMILY) == 0) {
        families->tahoma = true;
    }
    for (size_t i = 0U; i < sizeof(k_wine_families) / sizeof(k_wine_families[0]); i++) {
        if (_wcsicmp(name, k_wine_families[i]) == 0) {
            return 1;
        }
    }
    (void)wcsncpy(families->other, name, LF_FACESIZE - 1);
    return 1;
}

// GDI lists Tahoma, and under Wine no font of the system that Wine runs on.
static void check_font_list(struct pp_test_run *run, HDC context) {
    LOGFONTW every = {.lfCharSet = DEFAULT_CHARSET};
    struct families families = {.tahoma = false, .other = L""};
    (void)EnumFontFamiliesExW(context, &every, see_family, (LPARAM)&families, 0U);
    const bool passed =
        (families.tahoma && (!runs_under_wine() || families.other[0] == L'\0')) != 0;
    if (!passed) {
        pp_test_line(run, "text: Tahoma is %s, and the list has %ls",
                     families.tahoma ? "listed" : "not listed", families.other);
    }
    pp_test_line(run, "gdi: files %s",
                 pp_test_verdict(pp_test_check(run, passed, "GDI lists the fonts of the files")));
}

// What GDI takes for a font: its family, and what it says of its charset.
struct chosen {
    WCHAR family[LF_FACESIZE];
    int charset;
    bool has_letter;
};

// Asks for a face and a charset. The family is that of the font itself, since GetTextFaceW gives
// the name that was asked for when the registry names a substitute. It stays empty for a bitmap
// font.
static struct chosen choose_font(HDC context, const WCHAR *face, DWORD charset, DWORD precision) {
    struct chosen chosen = {.family = L"", .charset = -1, .has_letter = false};
    HFONT font = CreateFontW(-EM_SIZE, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, charset, precision,
                             CLIP_DEFAULT_PRECIS, DEFAULT_QUALITY, DEFAULT_PITCH, face);
    if (font == NULL) {
        return chosen;
    }
    HGDIOBJ old_font = SelectObject(context, font);
    union {
        OUTLINETEXTMETRICW metrics;
        BYTE bytes[2048];
    } outline;
    memset(&outline, 0, sizeof(outline));
    if (GetOutlineTextMetricsW(context, sizeof(outline), &outline.metrics) != 0U) {
        // The member is an offset from the start of the structure.
        const size_t offset = (size_t)outline.metrics.otmpFamilyName;
        (void)wcsncpy(chosen.family, (const WCHAR *)(const void *)(outline.bytes + offset),
                      LF_FACESIZE - 1);
    }
    chosen.charset = GetTextCharset(context);
    WORD glyph = 0xFFFFU;
    chosen.has_letter =
        (GetGlyphIndicesW(context, L"H", 1, &glyph, GGI_MARK_NONEXISTING_GLYPHS) == 1U &&
         glyph != 0xFFFFU) != 0;
    (void)SelectObject(context, old_font);
    (void)DeleteObject(font);
    return chosen;
}

static bool is_symbol_family(const WCHAR *family) {
    static const WCHAR *const symbols[] = {L"Marlett", L"Symbol", L"Webdings", L"Wingdings"};
    for (size_t i = 0U; i < sizeof(symbols) / sizeof(symbols[0]); i++) {
        if (_wcsicmp(family, symbols[i]) == 0) {
            return true;
        }
    }
    return false;
}

// A face that is not there is replaced by one with letters, whatever the charset, and the font has
// the charset that was asked for, by which the A functions read the text of the program. For the
// default charset that is the session's. Under Wine the font is Tahoma, the only one for text that
// the app carries with outlines.
static void check_fallback(struct pp_test_run *run, HDC context) {
    CHARSETINFO session = {.ciCharset = ANSI_CHARSET};
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the function takes the code page as a pointer.
    (void)TranslateCharsetInfo((DWORD *)(UINT_PTR)GetACP(), &session, TCI_SRCCODEPAGE);
    const struct {
        const WCHAR *face;
        DWORD charset;
        DWORD precision;
        // The charset of the font, or -1 where Windows may have the face, with a charset of its
        // own.
        int expected;
    } wanted[] = {
        {MISSING_FAMILY, SHIFTJIS_CHARSET, OUT_DEFAULT_PRECIS, SHIFTJIS_CHARSET},
        {MISSING_FAMILY, GB2312_CHARSET, OUT_DEFAULT_PRECIS, GB2312_CHARSET},
        {MISSING_FAMILY, HANGEUL_CHARSET, OUT_DEFAULT_PRECIS, HANGEUL_CHARSET},
        {MISSING_FAMILY, CHINESEBIG5_CHARSET, OUT_DEFAULT_PRECIS, CHINESEBIG5_CHARSET},
        {MISSING_FAMILY, GREEK_CHARSET, OUT_DEFAULT_PRECIS, GREEK_CHARSET},
        {MISSING_FAMILY, HEBREW_CHARSET, OUT_DEFAULT_PRECIS, HEBREW_CHARSET},
        {MISSING_FAMILY, BALTIC_CHARSET, OUT_DEFAULT_PRECIS, BALTIC_CHARSET},
        {MISSING_FAMILY, THAI_CHARSET, OUT_DEFAULT_PRECIS, THAI_CHARSET},
        {MISSING_FAMILY, VIETNAMESE_CHARSET, OUT_DEFAULT_PRECIS, VIETNAMESE_CHARSET},
        {MISSING_FAMILY, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, (int)session.ciCharset},
        {MISSING_FAMILY, DEFAULT_CHARSET, OUT_TT_ONLY_PRECIS, (int)session.ciCharset},
        {FAMILY, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, (int)session.ciCharset},
        {L"Segoe UI", DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, -1},
        {L"MS Shell Dlg", DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, -1},
    };
    const bool wine = runs_under_wine();
    bool passed = true;
    for (size_t i = 0U; i < sizeof(wanted) / sizeof(wanted[0]); i++) {
        const struct chosen chosen =
            choose_font(context, wanted[i].face, wanted[i].charset, wanted[i].precision);
        const bool right = (chosen.has_letter && !is_symbol_family(chosen.family) &&
                            (wanted[i].expected < 0 || chosen.charset == wanted[i].expected) &&
                            (!wine || _wcsicmp(chosen.family, FAMILY) == 0)) != 0;
        if (!right) {
            pp_test_line(run, "text: %ls with charset %lu gives \"%ls\", charset %d, %s an H",
                         wanted[i].face, wanted[i].charset, chosen.family, chosen.charset,
                         chosen.has_letter ? "with" : "without");
        }
        passed = (passed && right) != 0;
    }
    pp_test_line(
        run, "gdi: fallback %s",
        pp_test_verdict(pp_test_check(run, passed, "GDI replaces a missing font by one for text")));
}

// A font of the program's own, as a game brings letters that the system lacks: a TrueType file
// that this program writes, with one glyph, a square, for the letter A. No system has its family,
// so a pass shows that the file is what drew. The tables are in the units of the format, in big
// endian words.
#define OWN_FAMILY L"Paneport Square"
#define OWN_FILE_SIZE 1024U
#define OWN_TABLES 10U

// OS/2, version 1: a regular font with the Latin 1 code page, 800 units above the baseline and
// 200 below it.
static const uint16_t k_os2[] = {
    1,      1000,   400,    5,      0,   650,    600, 0,   75,  650, 600, 0, 350, 50, 260,
    0,      0,      0,      0,      0,   0,      0,   1,   0,   0,   0,   0, 0,   0,  0x504E,
    0x5054, 0x0040, 0x0041, 0x0041, 800, 0xFF38, 0,   800, 200, 0,   1,   0, 0,
};
// cmap: Unicode for Windows, format 4, which maps A to glyph 1.
static const uint16_t k_cmap[] = {
    0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 4, 1, 0, 0x0041, 0xFFFF, 0, 0x0041, 0xFFFF, 0xFFC0, 1, 0, 0,
};
// glyf: glyph 1, one contour of four points from (100, 0) to (900, 800). Glyph 0 is empty.
static const uint16_t k_glyf[] = {
    1, 100, 0, 900, 800, 3, 0, 0x0101, 0x0101, 100, 0, 800, 0, 0, 800, 0, 0xFCE0, 0,
};
// head: 1000 units to the em, short offsets in loca. The third and fourth words are the checksum
// of the file, which is written last.
static const uint16_t k_head[] = {
    1, 0, 1, 0, 0,   0, 0x5F0F, 0x3CF5, 0x000B, 1000, 0, 0, 0, 0,
    0, 0, 0, 0, 100, 0, 900,    800,    0,      8,    2, 0, 0,
};
static const uint16_t k_hhea[] = {
    1, 0, 800, 0xFF38, 0, 1000, 100, 100, 900, 1, 0, 0, 0, 0, 0, 0, 0, 2,
};
static const uint16_t k_hmtx[] = {1000, 0, 1000, 100};
static const uint16_t k_loca[] = {0, 0, 18};
static const uint16_t k_maxp[] = {1, 0, 2, 4, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0};
static const uint16_t k_post[] = {3, 0, 0, 0, 0xFF9C, 50, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0};

static void put_word(BYTE *at, unsigned value) {
    at[0] = (BYTE)(value >> 8U);
    at[1] = (BYTE)value;
}

static void put_long(BYTE *at, uint32_t value) {
    put_word(at, value >> 16U);
    put_word(at + 2, value);
}

static uint32_t checksum(const BYTE *data, size_t size) {
    uint32_t sum = 0U;
    for (size_t i = 0U; i < size; i++) {
        sum += (uint32_t)data[i] << (24U - (8U * (i % 4U)));
    }
    return sum;
}

// The name table: family, style, unique name, full name, version and PostScript name.
static size_t write_names(BYTE *table) {
    static const WCHAR *const names[] = {
        OWN_FAMILY, L"Regular", L"Paneport Square 1", OWN_FAMILY, L"Version 1.0", L"PaneportSquare",
    };
    const unsigned count = sizeof(names) / sizeof(names[0]);
    const unsigned strings = 6U + (12U * count);
    unsigned used = 0U;
    put_word(table, 0U);
    put_word(table + 2, count);
    put_word(table + 4, strings);
    for (unsigned i = 0U; i < count; i++) {
        BYTE *record = table + 6U + ((size_t)i * 12U);
        const unsigned length = (unsigned)wcslen(names[i]);
        put_word(record, 3U);          // Windows
        put_word(record + 2, 1U);      // Unicode
        put_word(record + 4, 0x0409U); // English
        put_word(record + 6, i + 1U);
        put_word(record + 8, length * 2U);
        put_word(record + 10, used);
        for (unsigned c = 0U; c < length; c++) {
            put_word(table + strings + used + ((size_t)c * 2U), names[i][c]);
        }
        used += length * 2U;
    }
    return (size_t)strings + used;
}

// Writes the font into a zeroed buffer of OWN_FILE_SIZE bytes and returns its size.
static DWORD write_own_font(BYTE *file) {
    // In the order of their tags, as the format wants them.
    const struct {
        const char *tag;
        const uint16_t *words;
        size_t count;
    } tables[OWN_TABLES] = {
#define TABLE(tag, words) {tag, words, sizeof(words) / sizeof((words)[0])}
        TABLE("OS/2", k_os2),  TABLE("cmap", k_cmap), TABLE("glyf", k_glyf), TABLE("head", k_head),
        TABLE("hhea", k_hhea), TABLE("hmtx", k_hmtx), TABLE("loca", k_loca), TABLE("maxp", k_maxp),
        {"name", NULL, 0U},    TABLE("post", k_post),
#undef TABLE
    };
    size_t offset = 12U + (16U * OWN_TABLES);
    size_t head = 0U;
    put_long(file, 0x00010000U);
    put_word(file + 4, OWN_TABLES);
    put_word(file + 6, 128U); // the three numbers of a binary search of ten entries
    put_word(file + 8, 3U);
    put_word(file + 10, 32U);
    for (unsigned i = 0U; i < OWN_TABLES; i++) {
        size_t length = tables[i].count * 2U;
        for (size_t word = 0U; word < tables[i].count; word++) {
            put_word(file + offset + (word * 2U), tables[i].words[word]);
        }
        if (tables[i].words == NULL) {
            length = write_names(file + offset);
        } else if (tables[i].words == k_head) {
            head = offset;
        }
        BYTE *record = file + 12U + ((size_t)i * 16U);
        memcpy(record, tables[i].tag, 4U);
        put_long(record + 4, checksum(file + offset, length));
        put_long(record + 8, (uint32_t)offset);
        put_long(record + 12, (uint32_t)length);
        offset += (length + 3U) & ~(size_t)3U;
    }
    put_long(file + head + 8U, 0xB1B0AFBAU - checksum(file, offset));
    return (DWORD)offset;
}

// The program adds its font from memory, selects it and draws with it: four squares.
static void check_own_font(struct pp_test_run *run, HDC context) {
    BYTE file[OWN_FILE_SIZE] = {0};
    const DWORD size = write_own_font(file);
    DWORD added = 0U;
    HANDLE resource = AddFontMemResourceEx(file, size, NULL, &added);
    HFONT font = CreateFontW(-EM_SIZE, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, NONANTIALIASED_QUALITY,
                             DEFAULT_PITCH, OWN_FAMILY);
    bool passed = false;
    if (resource != NULL && added == 1U && font != NULL) {
        HGDIOBJ old_font = SelectObject(context, font);
        WCHAR name[LF_FACESIZE] = L"";
        (void)GetTextFaceW(context, LF_FACESIZE, name);
        clear_image(context);
        (void)TextOutW(context, ORIGIN_X, BASELINE_Y, L"AAAA", 4);
        // Four squares of 0.8 em, and black in the middle of the first one.
        const unsigned changed = changed_pixels(context);
        const bool filled = GetPixel(context, ORIGIN_X + (EM_SIZE / 2),
                                     BASELINE_Y - (EM_SIZE * 2 / 5)) == RGB(0, 0, 0);
        passed =
            (wcscmp(name, OWN_FAMILY) == 0 && filled && changed >= 2000U && changed <= 3200U) != 0;
        if (!passed) {
            pp_test_line(run, "text: the face is %ls, and %u pixels changed", name, changed);
        }
        (void)SelectObject(context, old_font);
    } else {
        pp_test_line(run, "text: the font was added %lu times, error %lu", added, GetLastError());
    }
    pp_test_line(run, "gdi: own %s",
                 pp_test_verdict(pp_test_check(run, passed, "GDI draws with the program's font")));
    if (font != NULL) {
        (void)DeleteObject(font);
    }
    if (resource != NULL) {
        (void)RemoveFontMemResourceEx(resource);
    }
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
        check_smoothing(run, context);
        check_font_list(run, context);
        check_fallback(run, context);
        // Last, because it adds a family to the list.
        check_own_font(run, context);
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
    const bool gdi = (both || ((argc == 2 || argc == 3) && strcmp(argv[1], "gdi") == 0)) != 0;
    pp_test_line(&run, "text: an %s build", PP_TEST_ARCHITECTURE);
    if (pp_test_check(&run, (directwrite || gdi) != 0, "the argument is directwrite or gdi")) {
        if (directwrite) {
            check_directwrite(&run);
        }
        if (argc == 3) {
            const unsigned long page = strtoul(argv[2], NULL, 10);
            const bool passed =
                pp_test_check(&run, GetACP() == page, "the session has the code page");
            pp_test_line(&run, "gdi: code page %u %s", GetACP(), pp_test_verdict(passed));
        }
        if (gdi) {
            check_gdi(&run);
        }
    }
    return pp_test_finish(&run, 0);
}
