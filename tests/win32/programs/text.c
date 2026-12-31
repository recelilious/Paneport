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
//                there, and a font that the program brings
//   cjk          Chinese, Japanese and Korean letters with GDI: no box, the names of Windows'
//                fonts, two columns, the metrics, the outlines and a font of the program's own
//                under one of the names (../text/cjk_gdi.c)
//   cjk-directwrite, cjk-gdiplus
//                the same letters laid out with DirectWrite and drawn with GDI+
//
// A number after gdi or a cjk mode is the ANSI code page that the session must have, for a case
// that sets the session's locale. "cjk planted" expects U+E0FF, which no font has, not to be a box,
// so that the planted case of the harness fails and shows that the check sees one.
//
// Without an argument it runs directwrite and gdi, for a run by hand. Wine without a font library
// draws nothing and still reports success from most of these calls, so every check looks at what
// came out: the widths, the outlines and the pixels. The widths and counts depend on the font's
// version, so the program prints them only when a check on them fails.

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

#include "../text/cjk.h"
#include "../text/cjk_names.h"
#include "../text/outline_sink.h"
#include "../text/own_font.h"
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
    struct pp_outline_sink counter;
    pp_outline_sink_init(&counter);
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
        (pp_runs_under_wine() ||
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
    // A family that is none of Wine's and none of the font for East Asian letters, or empty.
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
    if (!pp_is_cjk_family(name)) {
        (void)wcsncpy(families->other, name, LF_FACESIZE - 1);
    }
    return 1;
}

// GDI lists Tahoma, and under Wine no font of the system that Wine runs on: only Wine's own, those
// of Noto Sans CJK and the names that stand for them.
static void check_font_list(struct pp_test_run *run, HDC context) {
    LOGFONTW every = {.lfCharSet = DEFAULT_CHARSET};
    struct families families = {.tahoma = false, .other = L""};
    (void)EnumFontFamiliesExW(context, &every, see_family, (LPARAM)&families, 0U);
    const bool passed =
        (families.tahoma && (!pp_runs_under_wine() || families.other[0] == L'\0')) != 0;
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
// default charset that is the session's. Under Wine the font is Tahoma, which links to the font for
// East Asian letters; "MS Shell Dlg" alone stands for the dialog font of the session's country in a
// session of East Asia.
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
    const bool wine = pp_runs_under_wine();
    const unsigned page = GetACP();
    const bool east_asian = (page == 932U || page == 936U || page == 949U || page == 950U) != 0;
    bool passed = true;
    for (size_t i = 0U; i < sizeof(wanted) / sizeof(wanted[0]); i++) {
        const struct chosen chosen =
            choose_font(context, wanted[i].face, wanted[i].charset, wanted[i].precision);
        const WCHAR *family = east_asian && wcscmp(wanted[i].face, L"MS Shell Dlg") == 0
                                  ? pp_session_dialog_font(page)
                                  : FAMILY;
        const bool right = (chosen.has_letter && !is_symbol_family(chosen.family) &&
                            (wanted[i].expected < 0 || chosen.charset == wanted[i].expected) &&
                            (!wine || _wcsicmp(chosen.family, family) == 0)) != 0;
        if (!right) {
            pp_test_line(
                run, "text: %ls with charset %lu gives \"%ls\", charset %d, %s an H, not %ls",
                wanted[i].face, wanted[i].charset, chosen.family, chosen.charset,
                chosen.has_letter ? "with" : "without", wine ? family : L"a font for text");
        }
        passed = (passed && right) != 0;
    }
    pp_test_line(
        run, "gdi: fallback %s",
        pp_test_verdict(pp_test_check(run, passed, "GDI replaces a missing font by one for text")));
}

// The family of the program's own font, which no system has, so a pass shows that the file is what
// drew.
#define OWN_FAMILY L"Paneport Square"

// The program adds its font from memory, selects it and draws with it: four squares.
static void check_own_font(struct pp_test_run *run, HDC context) {
    const struct pp_own_font own = {
        .family = OWN_FAMILY,
        .native = NULL,
        .code_pages = PP_OWN_LATIN,
    };
    BYTE file[PP_OWN_FILE_SIZE] = {0};
    const DWORD size = pp_write_own_font(file, &own);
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

// What the arguments ask for: the mode, and after it nothing, a code page, or "planted".
struct request {
    const char *mode;
    unsigned long code_page;
    bool planted;
};

static bool parse(int argc, char **argv, struct request *request) {
    static const char *const modes[] = {
        "directwrite", "gdi", "cjk", "cjk-directwrite", "cjk-gdiplus",
    };
    *request = (struct request){.mode = NULL, .code_page = 0U, .planted = false};
    if (argc == 1) {
        return true;
    }
    if (argc > 3) {
        return false;
    }
    for (size_t i = 0U; i < sizeof(modes) / sizeof(modes[0]); i++) {
        if (strcmp(argv[1], modes[i]) == 0) {
            request->mode = modes[i];
        }
    }
    if (request->mode == NULL || (argc == 3 && strcmp(request->mode, "directwrite") == 0)) {
        return false;
    }
    if (argc == 3 && strcmp(request->mode, "cjk") == 0 && strcmp(argv[2], "planted") == 0) {
        request->planted = true;
    } else if (argc == 3) {
        request->code_page = strtoul(argv[2], NULL, 10);
        return request->code_page != 0U;
    }
    return true;
}

// The line that a case with a locale of its own holds the session's code page to.
static void check_code_page(struct pp_test_run *run, const struct request *request) {
    const char *area =
        request->mode != NULL && strncmp(request->mode, "cjk", 3U) == 0 ? request->mode : "gdi";
    const bool passed =
        pp_test_check(run, GetACP() == request->code_page, "the session has the code page");
    pp_test_line(run, "%s: code page %u %s", area, GetACP(), pp_test_verdict(passed));
}

int main(int argc, char **argv) {
    struct pp_test_run run = {.program = "text", .failures = 0U, .output_failed = false};
    struct request request;
    const bool known = parse(argc, argv, &request);
    pp_test_line(&run, "text: an %s build", PP_TEST_ARCHITECTURE);
    if (!pp_test_check(&run, known, "the arguments name a mode of text.exe")) {
        return pp_test_finish(&run, 0);
    }
    const char *mode = request.mode;
    if (mode == NULL || strcmp(mode, "directwrite") == 0) {
        check_directwrite(&run);
    }
    if (request.code_page != 0U) {
        check_code_page(&run, &request);
    }
    if (mode == NULL || strcmp(mode, "gdi") == 0) {
        check_gdi(&run);
    } else if (strcmp(mode, "cjk") == 0) {
        pp_check_cjk(&run, request.planted);
    } else if (strcmp(mode, "cjk-directwrite") == 0) {
        pp_check_cjk_directwrite(&run);
    } else if (strcmp(mode, "cjk-gdiplus") == 0) {
        pp_check_cjk_gdiplus(&run);
    }
    return pp_test_finish(&run, 0);
}
