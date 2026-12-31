// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mode cjk-directwrite of text.exe: what a program that lays text out with DirectWrite gets
// for Chinese, Japanese and Korean letters. A text renderer of its own takes the glyphs that a
// layout draws, without drawing them, and their outlines tell the shapes apart.

#include <string.h>
#include <wchar.h>

#define COBJMACROS
#include <windows.h>

// The GUIDs of the headers that follow are defined in text.c.
#include <dwrite.h>

#include "cjk.h"
#include "cjk_names.h"
#include "outline_sink.h"

#define ARRAY_COUNT(array) (sizeof(array) / sizeof((array)[0]))

// The longest text of a layout here, in units of UTF-16.
#define TEXT_MAX 16U
#define EM_SIZE 32.0F

// The letters U+4E2D U+6587, and U+9AA8, whose shape differs between the fonts of mainland China,
// of Taiwan and of Japan.
#define BONE L"\u9aa8"

typedef HRESULT(WINAPI *create_factory_function)(DWRITE_FACTORY_TYPE type, REFIID interface_id,
                                                 IUnknown **factory);

// What a layout drew at each position of its text. It lives on the stack of its user, who is the
// only holder of a reference, so AddRef and Release count nothing.
struct glyphs {
    IDWriteTextRenderer renderer;
    bool drawn[TEXT_MAX];
    UINT16 glyph[TEXT_MAX];
    float advance[TEXT_MAX];
    IDWriteFontFace *face[TEXT_MAX];
};

static struct glyphs *glyphs_of(IDWriteTextRenderer *renderer) {
    return CONTAINING_RECORD(renderer, struct glyphs, renderer);
}

// No later interface: DirectWrite would call the methods that those add.
static HRESULT STDMETHODCALLTYPE renderer_query(IDWriteTextRenderer *renderer, REFIID interface_id,
                                                void **object) {
    if (IsEqualIID(interface_id, &IID_IUnknown) ||
        IsEqualIID(interface_id, &IID_IDWritePixelSnapping) ||
        IsEqualIID(interface_id, &IID_IDWriteTextRenderer)) {
        *object = renderer;
        return S_OK;
    }
    *object = NULL;
    return E_NOINTERFACE;
}

static ULONG STDMETHODCALLTYPE renderer_reference(IDWriteTextRenderer *renderer) {
    (void)renderer;
    return 1U;
}

static HRESULT STDMETHODCALLTYPE snapping_disabled(IDWriteTextRenderer *renderer, void *context,
                                                   WINBOOL *disabled) {
    (void)renderer;
    (void)context;
    *disabled = FALSE;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE current_transform(IDWriteTextRenderer *renderer, void *context,
                                                   DWRITE_MATRIX *transform) {
    (void)renderer;
    (void)context;
    const DWRITE_MATRIX identity = {1.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F};
    *transform = identity;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE pixels_per_dip(IDWriteTextRenderer *renderer, void *context,
                                                FLOAT *pixels) {
    (void)renderer;
    (void)context;
    *pixels = 1.0F;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE draw_glyph_run(IDWriteTextRenderer *renderer, void *context,
                                                FLOAT x, FLOAT y, DWRITE_MEASURING_MODE mode,
                                                const DWRITE_GLYPH_RUN *run,
                                                const DWRITE_GLYPH_RUN_DESCRIPTION *description,
                                                IUnknown *effect) {
    (void)context;
    (void)x;
    (void)y;
    (void)mode;
    (void)effect;
    struct glyphs *glyphs = glyphs_of(renderer);
    for (UINT32 i = 0U; i < description->stringLength; i++) {
        const UINT32 position = description->textPosition + i;
        const UINT32 cluster = description->clusterMap[i];
        if (position >= TEXT_MAX || cluster >= run->glyphCount || glyphs->drawn[position]) {
            continue;
        }
        glyphs->drawn[position] = true;
        glyphs->glyph[position] = run->glyphIndices[cluster];
        glyphs->advance[position] = run->glyphAdvances[cluster];
        glyphs->face[position] = run->fontFace;
        (void)IDWriteFontFace_AddRef(run->fontFace);
    }
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE draw_underline(IDWriteTextRenderer *renderer, void *context,
                                                FLOAT x, FLOAT y, const DWRITE_UNDERLINE *line,
                                                IUnknown *effect) {
    (void)renderer;
    (void)context;
    (void)x;
    (void)y;
    (void)line;
    (void)effect;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE draw_strikethrough(IDWriteTextRenderer *renderer, void *context,
                                                    FLOAT x, FLOAT y,
                                                    const DWRITE_STRIKETHROUGH *line,
                                                    IUnknown *effect) {
    (void)renderer;
    (void)context;
    (void)x;
    (void)y;
    (void)line;
    (void)effect;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE draw_inline_object(IDWriteTextRenderer *renderer, void *context,
                                                    FLOAT x, FLOAT y, IDWriteInlineObject *object,
                                                    BOOL sideways, BOOL right_to_left,
                                                    IUnknown *effect) {
    (void)renderer;
    (void)context;
    (void)x;
    (void)y;
    (void)object;
    (void)sideways;
    (void)right_to_left;
    (void)effect;
    return S_OK;
}

static const IDWriteTextRendererVtbl k_renderer_functions = {
    .QueryInterface = renderer_query,
    .AddRef = renderer_reference,
    .Release = renderer_reference,
    .IsPixelSnappingDisabled = snapping_disabled,
    .GetCurrentTransform = current_transform,
    .GetPixelsPerDip = pixels_per_dip,
    .DrawGlyphRun = draw_glyph_run,
    .DrawUnderline = draw_underline,
    .DrawStrikethrough = draw_strikethrough,
    .DrawInlineObject = draw_inline_object,
};

static void release_glyphs(struct glyphs *glyphs) {
    for (size_t i = 0U; i < TEXT_MAX; i++) {
        if (glyphs->face[i] != NULL) {
            (void)IDWriteFontFace_Release(glyphs->face[i]);
            glyphs->face[i] = NULL;
        }
    }
}

// Lays the text out in Segoe UI with the locale and takes what it draws. The caller releases it
// with release_glyphs.
static bool lay_out(struct pp_group *group, IDWriteFactory *factory, const WCHAR *text,
                    const WCHAR *locale, struct glyphs *glyphs) {
    memset(glyphs, 0, sizeof(*glyphs));
    glyphs->renderer.lpVtbl = (IDWriteTextRendererVtbl *)(void *)&k_renderer_functions;
    IDWriteTextFormat *format = NULL;
    IDWriteTextLayout *layout = NULL;
    HRESULT result = IDWriteFactory_CreateTextFormat(
        factory, L"Segoe UI", NULL, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL, EM_SIZE, locale, &format);
    if (SUCCEEDED(result)) {
        result = IDWriteFactory_CreateTextLayout(factory, text, (UINT32)wcslen(text), format,
                                                 1000.0F, 1000.0F, &layout);
    }
    if (SUCCEEDED(result)) {
        result = IDWriteTextLayout_Draw(layout, NULL, &glyphs->renderer, 0.0F, 0.0F);
    }
    if (layout != NULL) {
        (void)IDWriteTextLayout_Release(layout);
    }
    if (format != NULL) {
        (void)IDWriteTextFormat_Release(format);
    }
    return pp_expect(group, SUCCEEDED(result),
                     "cjk-directwrite %s: want a layout of the locale %s, found 0x%08lx",
                     group->name, pp_utf8(locale), (unsigned long)result);
}

// Every position of the text from first on has a glyph of a letter.
static void expect_letters(struct pp_group *group, IDWriteFactory *factory, const WCHAR *text,
                           size_t first, const WCHAR *locale) {
    struct glyphs glyphs;
    if (lay_out(group, factory, text, locale, &glyphs)) {
        for (size_t i = first; i < wcslen(text) && i < TEXT_MAX; i++) {
            (void)pp_expect(group, (glyphs.drawn[i] && glyphs.glyph[i] != 0U) != 0,
                            "cjk-directwrite %s: want a glyph for U+%04X in %s with the locale %s, "
                            "found %s",
                            group->name, (unsigned)text[i], pp_utf8(text), pp_utf8(locale),
                            glyphs.drawn[i] ? "glyph 0" : "nothing drawn");
        }
    }
    release_glyphs(&glyphs);
}

// A hash of the outline of the glyph that a layout with the locale draws for the letter, or 0.
static uint64_t shape_of(struct pp_group *group, IDWriteFactory *factory, const WCHAR *letter,
                         const WCHAR *locale) {
    struct glyphs glyphs;
    uint64_t shape = 0U;
    if (lay_out(group, factory, letter, locale, &glyphs) && glyphs.face[0] != NULL &&
        glyphs.glyph[0] != 0U) {
        struct pp_outline_sink sink;
        pp_outline_sink_init(&sink);
        if (SUCCEEDED(IDWriteFontFace_GetGlyphRunOutline(
                glyphs.face[0], EM_SIZE, glyphs.glyph, NULL, NULL, 1U, FALSE, FALSE, &sink.sink)) &&
            sink.segments > 0U) {
            shape = sink.hash;
        }
    }
    release_glyphs(&glyphs);
    (void)pp_expect(group, shape != 0U,
                    "cjk-directwrite %s: want an outline for U+%04X with the locale %s, found none",
                    group->name, (unsigned)letter[0], pp_utf8(locale));
    return shape;
}

// The system's collection finds every name of the list.
static void check_names(struct pp_test_run *run, IDWriteFactory *factory) {
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "names");
    IDWriteFontCollection *collection = NULL;
    const HRESULT result = IDWriteFactory_GetSystemFontCollection(factory, &collection, FALSE);
    if (pp_expect(&group, SUCCEEDED(result),
                  "cjk-directwrite names: want the system's collection, found 0x%08lx",
                  (unsigned long)result)) {
        unsigned judged = 0U;
        for (size_t i = 0U; i < pp_cjk_name_count; i++) {
            UINT32 index = 0U;
            BOOL exists = FALSE;
            const HRESULT found =
                IDWriteFontCollection_FindFamilyName(collection, pp_cjk_names[i], &index, &exists);
            if (!pp_runs_under_wine() && !exists) {
                continue;
            }
            judged++;
            (void)pp_expect(&group, SUCCEEDED(found) && exists,
                            "cjk-directwrite names: want the collection to have %s, found it "
                            "missing",
                            pp_utf8(pp_cjk_names[i]));
        }
        if (!pp_runs_under_wine()) {
            pp_test_line(run,
                         "info: cjk-directwrite names: Windows has %u of the %u names, and those "
                         "are judged",
                         judged, (unsigned)pp_cjk_name_count);
        }
        (void)IDWriteFontCollection_Release(collection);
    }
    pp_group_end(&group);
}

// Chinese letters and a star have glyphs, in the four languages.
static void check_boxes(struct pp_test_run *run, IDWriteFactory *factory) {
    static const WCHAR *const locales[] = {L"zh-cn", L"ja-jp", L"ko-kr", L"en-us"};
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "boxes");
    for (size_t i = 0U; i < ARRAY_COUNT(locales); i++) {
        expect_letters(&group, factory, L"\u4e2d\u6587\u2605", 0U, locales[i]);
    }
    pp_group_end(&group);
}

// A sign that no font of the app has, an emoji, and a letter with a variation selector do not turn
// the Chinese letters after them into boxes.
static void check_signs(struct pp_test_run *run, IDWriteFactory *factory) {
    static const struct {
        const WCHAR *text;
        // Where the two Chinese letters begin.
        size_t letters;
    } texts[] = {
        {L"\u2716\u4e2d\u6587", 1U},
        {L"\U0001f3ae\u4e2d\u6587", 2U},
        {L"\u2764\ufe0f\u4e2d\u6587", 2U},
        // U+845B with the variation selector U+E0100.
        {L"\u845b\U000e0100\u4e2d\u6587", 3U},
    };
    static const WCHAR *const locales[] = {L"zh-cn", L"ja-jp"};
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "signs");
    for (size_t locale = 0U; locale < ARRAY_COUNT(locales); locale++) {
        for (size_t i = 0U; i < ARRAY_COUNT(texts); i++) {
            expect_letters(&group, factory, texts[i].text, texts[i].letters, locales[locale]);
        }
    }
    pp_group_end(&group);
}

// The first name of the family whose face a layout with the locale draws the letter with. It stays
// empty when there is none.
static void family_of(struct pp_group *group, IDWriteFactory *factory, const WCHAR *letter,
                      const WCHAR *locale, WCHAR name[LF_FACESIZE]) {
    struct glyphs glyphs;
    IDWriteFontCollection *collection = NULL;
    IDWriteFont *font = NULL;
    IDWriteFontFamily *family = NULL;
    IDWriteLocalizedStrings *names = NULL;
    name[0] = L'\0';
    if (lay_out(group, factory, letter, locale, &glyphs) && glyphs.face[0] != NULL &&
        SUCCEEDED(IDWriteFactory_GetSystemFontCollection(factory, &collection, FALSE)) &&
        SUCCEEDED(IDWriteFontCollection_GetFontFromFontFace(collection, glyphs.face[0], &font)) &&
        SUCCEEDED(IDWriteFont_GetFontFamily(font, &family)) &&
        SUCCEEDED(IDWriteFontFamily_GetFamilyNames(family, &names)) &&
        FAILED(IDWriteLocalizedStrings_GetString(names, 0U, name, LF_FACESIZE))) {
        name[0] = L'\0';
    }
    if (names != NULL) {
        (void)IDWriteLocalizedStrings_Release(names);
    }
    if (family != NULL) {
        (void)IDWriteFontFamily_Release(family);
    }
    if (font != NULL) {
        (void)IDWriteFont_Release(font);
    }
    if (collection != NULL) {
        (void)IDWriteFontCollection_Release(collection);
    }
    release_glyphs(&glyphs);
}

// Under Wine the family is that of the country too: the font's own table of languages would give
// the shape of the country from any of its families.
static void check_region_families(struct pp_test_run *run, struct pp_group *group,
                                  IDWriteFactory *factory) {
    static const struct {
        const WCHAR *locale;
        const WCHAR *family;
    } countries[] = {
        {L"ja-jp", L"Noto Sans CJK JP"},
        {L"zh-cn", L"Noto Sans CJK SC"},
        {L"zh-tw", L"Noto Sans CJK TC"},
        {L"ko-kr", L"Noto Sans CJK KR"},
    };
    if (!pp_runs_under_wine()) {
        pp_test_line(run, "info: cjk-directwrite region: the families are judged under Wine only");
        return;
    }
    for (size_t i = 0U; i < ARRAY_COUNT(countries); i++) {
        WCHAR name[LF_FACESIZE];
        family_of(group, factory, BONE, countries[i].locale, name);
        (void)pp_expect(group, wcscmp(name, countries[i].family) == 0,
                        "cjk-directwrite region: want U+9AA8 of %s drawn with %s, found %s",
                        pp_utf8(countries[i].locale), pp_utf8(countries[i].family),
                        name[0] == L'\0' ? "no family" : pp_utf8(name));
    }
}

// The same letter has the shape of the country that the locale names.
static void check_region(struct pp_test_run *run, IDWriteFactory *factory) {
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "region");
    const uint64_t japan = shape_of(&group, factory, BONE, L"ja-jp");
    const uint64_t china = shape_of(&group, factory, BONE, L"zh-cn");
    const uint64_t taiwan = shape_of(&group, factory, BONE, L"zh-tw");
    (void)pp_expect(&group, china != japan,
                    "cjk-directwrite region: want U+9AA8 to differ between zh-cn and ja-jp, found "
                    "one shape");
    (void)pp_expect(&group, (taiwan != japan && taiwan != china) != 0,
                    "cjk-directwrite region: want U+9AA8 of zh-tw to differ from zh-cn and ja-jp, "
                    "found one of their shapes");
    check_region_families(run, &group, factory);
    pp_group_end(&group);
}

// Under Wine, text in another language has the East Asian shapes of the session. Windows 11 gives
// the Japanese font to en-us in every session.
static void check_language(struct pp_test_run *run, IDWriteFactory *factory) {
    if (!pp_runs_under_wine()) {
        pp_test_line(run, "info: cjk-directwrite language: judged under Wine only");
        return;
    }
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "language");
    const unsigned page = GetACP();
    const WCHAR *session = L"ja-jp";
    if (page == 936U) {
        session = L"zh-cn";
    } else if (page == 949U) {
        session = L"ko-kr";
    } else if (page == 950U) {
        session = L"zh-tw";
    }
    const uint64_t english = shape_of(&group, factory, BONE, L"en-us");
    const uint64_t own = shape_of(&group, factory, BONE, session);
    (void)pp_expect(
        &group, english == own,
        "cjk-directwrite language: want U+9AA8 of en-us to have the shape of %s in code "
        "page %u, found another",
        pp_utf8(session), page);
    pp_group_end(&group);
}

// The last resort does not make an English apostrophe a full-width one.
static void check_apostrophe(struct pp_test_run *run, IDWriteFactory *factory) {
    static const WCHAR *const locales[] = {L"en-us", L"zh-cn"};
    struct pp_group group = pp_group_begin(run, "cjk-directwrite", "apostrophe");
    for (size_t i = 0U; i < ARRAY_COUNT(locales); i++) {
        struct glyphs glyphs;
        if (lay_out(&group, factory, L"I\u2019m", locales[i], &glyphs)) {
            (void)pp_expect(&group,
                            (glyphs.drawn[1] && glyphs.glyph[1] != 0U &&
                             glyphs.advance[1] < EM_SIZE / 2.0F) != 0,
                            "cjk-directwrite apostrophe: want U+2019 narrower than %d with the "
                            "locale %s, found glyph %u of width %d",
                            (int)(EM_SIZE / 2.0F), pp_utf8(locales[i]), glyphs.glyph[1],
                            (int)glyphs.advance[1]);
        }
        release_glyphs(&glyphs);
    }
    pp_group_end(&group);
}

void pp_check_cjk_directwrite(struct pp_test_run *run) {
    HMODULE library = LoadLibraryW(L"dwrite.dll");
    if (!pp_test_check(run, library != NULL, "dwrite.dll loads")) {
        return;
    }
    create_factory_function create =
        (create_factory_function)(void (*)(void))GetProcAddress(library, "DWriteCreateFactory");
    IDWriteFactory *factory = NULL;
    if (pp_test_check(run, create != NULL, "dwrite.dll exports DWriteCreateFactory") &&
        create != NULL &&
        pp_test_check(run,
                      SUCCEEDED(create(DWRITE_FACTORY_TYPE_ISOLATED, &IID_IDWriteFactory,
                                       (IUnknown **)(void *)&factory)),
                      "DWriteCreateFactory succeeds")) {
        check_names(run, factory);
        check_boxes(run, factory);
        check_signs(run, factory);
        check_region(run, factory);
        check_language(run, factory);
        check_apostrophe(run, factory);
        (void)IDWriteFactory_Release(factory);
    }
    (void)FreeLibrary(library);
}
