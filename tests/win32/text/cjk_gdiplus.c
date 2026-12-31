// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mode cjk-gdiplus of text.exe: what a program that draws with GDI+, as the launchers of .NET
// do, gets for Chinese, Japanese and Korean letters. GDI+ looks for a font of its own for a letter
// that the program's font lacks, and draws outlines from paths.

#include <string.h>
#include <wchar.h>

#include "cjk.h"
#include "cjk_names.h"
#include "own_font.h"

#define ARRAY_COUNT(array) (sizeof(array) / sizeof((array)[0]))

#define NO_LETTER 0xE0FFU
#define MIDDLE 0x4E2DU
#define BONE 0x9AA8U
#define CYRILLIC 0x0416U

#define LETTER_HEIGHT (-48)
#define PATH_EM 200
// When the path of a letter is filled, how many pixels may lie more than one pixel away from the
// drawn letter, in percent of its black pixels.
#define PATH_STRAY 2U

// The part of GDI+'s flat interface that the checks use; its headers are for C++. The values are
// those of gdiplusenums.h.
#define HINT_SINGLE_BIT_GRID_FIT 1
#define HINT_SINGLE_BIT 2
#define FILL_WINDING 1
#define FONT_STYLE_REGULAR 0
#define UNIT_PIXEL 2

struct startup_input {
    UINT32 version;
    void *debug_event;
    BOOL suppress_thread;
    BOOL suppress_codecs;
};

struct startup_output {
    void *hook;
    void *unhook;
};

struct rect {
    float x;
    float y;
    float width;
    float height;
};

typedef int(WINAPI *startup_function)(ULONG_PTR *token, const struct startup_input *input,
                                      struct startup_output *output);
typedef void(WINAPI *shutdown_function)(ULONG_PTR token);
typedef int(WINAPI *graphics_from_dc_function)(HDC context, void **graphics);
typedef int(WINAPI *font_from_dc_function)(HDC context, void **font);
typedef int(WINAPI *brush_function)(UINT32 color, void **brush);
typedef int(WINAPI *delete_function)(void *object);
typedef int(WINAPI *hint_function)(void *graphics, int hint);
typedef int(WINAPI *draw_string_function)(void *graphics, const WCHAR *text, int length,
                                          const void *font, const struct rect *layout,
                                          const void *format, const void *brush);
typedef int(WINAPI *path_function)(int fill_mode, void **path);
typedef int(WINAPI *family_function)(void *font, void **family);
typedef int(WINAPI *path_string_function)(void *path, const WCHAR *text, int length,
                                          const void *family, int style, float em_size,
                                          const struct rect *layout, const void *format);
typedef int(WINAPI *fill_path_function)(void *graphics, void *brush, void *path);
typedef int(WINAPI *collection_function)(void **collection);
typedef int(WINAPI *add_memory_font_function)(void *collection, const void *memory, int length);
typedef int(WINAPI *family_from_name_function)(const WCHAR *name, void *collection, void **family);
typedef int(WINAPI *create_font_function)(const void *family, float em_size, int style, int unit,
                                          void **font);

struct gdiplus {
    startup_function startup;
    shutdown_function shutdown;
    graphics_from_dc_function graphics_from_dc;
    delete_function delete_graphics;
    font_from_dc_function font_from_dc;
    delete_function delete_font;
    brush_function solid_brush;
    delete_function delete_brush;
    hint_function text_hint;
    draw_string_function draw_string;
    path_function create_path;
    delete_function delete_path;
    family_function family_of;
    delete_function delete_family;
    path_string_function add_path_string;
    fill_path_function fill_path;
    collection_function new_collection;
    collection_function delete_collection;
    add_memory_font_function add_memory_font;
    family_from_name_function family_from_name;
    create_font_function create_font;
};

static bool load(struct pp_test_run *run, struct gdiplus *gp) {
    HMODULE library = LoadLibraryW(L"gdiplus.dll");
    if (!pp_test_check(run, library != NULL, "gdiplus.dll loads")) {
        return false;
    }
    bool found = true;
#define LOAD(member, type, name)                                                                   \
    gp->member = (type)(void (*)(void))GetProcAddress(library, name);                              \
    found = (found && gp->member != NULL) != 0
    LOAD(startup, startup_function, "GdiplusStartup");
    LOAD(shutdown, shutdown_function, "GdiplusShutdown");
    LOAD(graphics_from_dc, graphics_from_dc_function, "GdipCreateFromHDC");
    LOAD(delete_graphics, delete_function, "GdipDeleteGraphics");
    LOAD(font_from_dc, font_from_dc_function, "GdipCreateFontFromDC");
    LOAD(delete_font, delete_function, "GdipDeleteFont");
    LOAD(solid_brush, brush_function, "GdipCreateSolidFill");
    LOAD(delete_brush, delete_function, "GdipDeleteBrush");
    LOAD(text_hint, hint_function, "GdipSetTextRenderingHint");
    LOAD(draw_string, draw_string_function, "GdipDrawString");
    LOAD(create_path, path_function, "GdipCreatePath");
    LOAD(delete_path, delete_function, "GdipDeletePath");
    LOAD(family_of, family_function, "GdipGetFamily");
    LOAD(delete_family, delete_function, "GdipDeleteFontFamily");
    LOAD(add_path_string, path_string_function, "GdipAddPathString");
    LOAD(fill_path, fill_path_function, "GdipFillPath");
    LOAD(new_collection, collection_function, "GdipNewPrivateFontCollection");
    LOAD(delete_collection, collection_function, "GdipDeletePrivateFontCollection");
    LOAD(add_memory_font, add_memory_font_function, "GdipPrivateAddMemoryFont");
    LOAD(family_from_name, family_from_name_function, "GdipCreateFontFamilyFromName");
    LOAD(create_font, create_font_function, "GdipCreateFont");
#undef LOAD
    return pp_test_check(run, found, "gdiplus.dll exports what the checks use");
}

// What GDI+ draws with: the face of a font that it takes from GDI at a height, or with own a font
// that it made itself, and then the face only names it.
struct drawn_with {
    const WCHAR *face;
    int height;
    void *own;
};

// Draws the text with GDI+ and gives what is black. With as_path it fills the outlines of the
// letters as a path.
static struct pp_shape draw(struct pp_group *group, const struct gdiplus *gp,
                            const struct pp_canvas *canvas, struct drawn_with with,
                            const WCHAR *text, int length, bool as_path) {
    struct pp_shape shape = {0, 0, 0, 0, 0U, 0U};
    HFONT font = pp_hard_font(with.face, with.height, 0);
    if (font == NULL) {
        return shape;
    }
    pp_canvas_clear(canvas);
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    // GDI+ lays text out from the top left corner and takes its own alignment.
    const UINT alignment = SetTextAlign(canvas->context, TA_TOP | TA_LEFT);
    void *plus_font = with.own;
    void *graphics = NULL;
    void *brush = NULL;
    void *family = NULL;
    void *path = NULL;
    const struct rect layout = {(float)PP_ORIGIN_X, 20.0F, 560.0F, 600.0F};
    int status = with.own != NULL ? 0 : gp->font_from_dc(canvas->context, &plus_font);
    status = status != 0 ? status : gp->graphics_from_dc(canvas->context, &graphics);
    status = status != 0 ? status : gp->solid_brush(0xFF000000U, &brush);
    // A path is filled as the outlines are, so the drawn letters it is held to are not fitted to
    // the pixels either.
    status = status != 0
                 ? status
                 : gp->text_hint(graphics, with.height <= -PATH_EM ? HINT_SINGLE_BIT
                                                                   : HINT_SINGLE_BIT_GRID_FIT);
    if (status == 0 && !as_path) {
        status = gp->draw_string(graphics, text, length, plus_font, &layout, NULL, brush);
    } else if (status == 0) {
        status = gp->family_of(plus_font, &family);
        status = status != 0 ? status : gp->create_path(FILL_WINDING, &path);
        status = status != 0 ? status
                             : gp->add_path_string(path, text, length, family, FONT_STYLE_REGULAR,
                                                   (float)-with.height, &layout, NULL);
        status = status != 0 ? status : gp->fill_path(graphics, brush, path);
    }
    (void)pp_expect(group, status == 0,
                    "cjk-gdiplus %s: want GDI+ to draw with %s, found status %d", group->name,
                    pp_utf8(with.face), status);
    if (path != NULL) {
        (void)gp->delete_path(path);
    }
    if (family != NULL) {
        (void)gp->delete_family(family);
    }
    if (brush != NULL) {
        (void)gp->delete_brush(brush);
    }
    if (graphics != NULL) {
        (void)gp->delete_graphics(graphics);
    }
    if (with.own == NULL && plus_font != NULL) {
        (void)gp->delete_font(plus_font);
    }
    (void)SetTextAlign(canvas->context, alignment);
    (void)SelectObject(canvas->context, old_font);
    (void)DeleteObject(font);
    return pp_canvas_shape(canvas);
}

static struct pp_shape draw_letter(struct pp_group *group, const struct gdiplus *gp,
                                   const struct pp_canvas *canvas, const WCHAR *face,
                                   WCHAR letter) {
    const struct drawn_with with = {.face = face, .height = LETTER_HEIGHT, .own = NULL};
    return draw(group, gp, canvas, with, &letter, 1, false);
}

// Tahoma, which lacks Chinese letters, draws them.
static void check_boxes(struct pp_test_run *run, const struct gdiplus *gp,
                        const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk-gdiplus", "boxes");
    const struct pp_shape box = draw_letter(&group, gp, canvas, L"Tahoma", NO_LETTER);
    const struct pp_shape middle = draw_letter(&group, gp, canvas, L"Tahoma", MIDDLE);
    const struct pp_shape text = draw_letter(&group, gp, canvas, L"Tahoma", 0x6587U);
    (void)pp_expect(&group,
                    (middle.ink > 0U && text.ink > 0U && !pp_same_shape(middle, box) &&
                     !pp_same_shape(text, box) && !pp_same_shape(middle, text)) != 0,
                    "cjk-gdiplus boxes: want U+4E2D and U+6587 in Tahoma to have shapes of their "
                    "own, found %u and %u black pixels, and %u for a missing letter",
                    middle.ink, text.ink, box.ink);
    pp_group_end(&group);
}

// The shapes of a letter that Tahoma lacks are those of the session's country, not Korea's. Only
// Wine's GDI+ draws such a letter as it draws the same font alone: that of Windows draws it at
// another size.
static void check_region(struct pp_test_run *run, const struct gdiplus *gp,
                         const struct pp_canvas *canvas) {
    const unsigned page = GetACP();
    if (!pp_runs_under_wine() || (page != 936U && page != 932U && page != 1252U)) {
        pp_test_line(run, "info: cjk-gdiplus region: judged under Wine only");
        return;
    }
    struct pp_group group = pp_group_begin(run, "cjk-gdiplus", "region");
    const WCHAR *own = page == 936U ? L"SimSun" : L"MS Gothic";
    // In a Japanese shape U+9AA8 is Korea's too, so it is told apart from China's.
    const WCHAR *other = page == 936U ? L"Batang" : L"SimSun";
    const struct pp_shape found = draw_letter(&group, gp, canvas, L"Tahoma", BONE);
    const struct pp_shape same = draw_letter(&group, gp, canvas, own, BONE);
    const struct pp_shape different = draw_letter(&group, gp, canvas, other, BONE);
    (void)pp_expect(
        &group, (same.ink > 0U && pp_same_shape(found, same)) != 0,
        "cjk-gdiplus region: want U+9AA8 in Tahoma to have the shape of %s in code page "
        "%u, found another",
        pp_utf8(own), page);
    (void)pp_expect(&group, (different.ink > 0U && !pp_same_shape(found, different)) != 0,
                    "cjk-gdiplus region: want U+9AA8 in Tahoma not to have the shape of %s in code "
                    "page %u, found it",
                    pp_utf8(other), page);
    pp_group_end(&group);
}

// The program's own font has the letter A alone. A Cyrillic letter, which East Asian code pages
// have too, is not drawn with an East Asian font, and a Chinese one is.
static void check_other_font(struct pp_test_run *run, const struct gdiplus *gp,
                             const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk-gdiplus", "other");
    const struct pp_own_font own = {
        .family = L"Paneport Square",
        .native = NULL,
        .code_pages = PP_OWN_LATIN,
    };
    BYTE data[PP_OWN_FILE_SIZE] = {0};
    const DWORD size = pp_write_own_font(data, &own);
    void *collection = NULL;
    void *family = NULL;
    void *font = NULL;
    int status = gp->new_collection(&collection);
    status = status != 0 ? status : gp->add_memory_font(collection, data, (int)size);
    status = status != 0 ? status : gp->family_from_name(own.family, collection, &family);
    status = status != 0 ? status
                         : gp->create_font(family, (float)-LETTER_HEIGHT, FONT_STYLE_REGULAR,
                                           UNIT_PIXEL, &font);
    if (pp_expect(&group, status == 0,
                  "cjk-gdiplus other: want a font of the program's own, found status %d", status)) {
        const struct drawn_with with = {.face = own.family, .height = LETTER_HEIGHT, .own = font};
        const WCHAR *session = pp_session_dialog_font(GetACP());
        const struct pp_shape letter_a = draw(&group, gp, canvas, with, L"A", 1, false);
        // The square is 0.8 em wide and high.
        (void)pp_expect(&group, (letter_a.width >= 37 && letter_a.width <= 40) != 0,
                        "cjk-gdiplus other: want A drawn as the program's square of 38 pixels, "
                        "found %d wide",
                        letter_a.width);
        static const WCHAR zhe = CYRILLIC;
        static const WCHAR middle_letter = MIDDLE;
        const struct pp_shape cyrillic = draw(&group, gp, canvas, with, &zhe, 1, false);
        const struct pp_shape east_asian = draw_letter(&group, gp, canvas, session, CYRILLIC);
        (void)pp_expect(&group, (cyrillic.ink > 0U && !pp_same_shape(cyrillic, east_asian)) != 0,
                        "cjk-gdiplus other: want U+0416 drawn with a font that is not %s, found %s",
                        pp_utf8(session), cyrillic.ink == 0U ? "nothing" : "its shape");
        const struct pp_shape middle = draw(&group, gp, canvas, with, &middle_letter, 1, false);
        const struct pp_shape asked = draw_letter(&group, gp, canvas, session, MIDDLE);
        (void)pp_expect(&group, (middle.ink > 0U && asked.ink > 0U) != 0,
                        "cjk-gdiplus other: want U+4E2D drawn, found %u black pixels", middle.ink);
        if (pp_runs_under_wine()) {
            const struct pp_shape latin = draw_letter(&group, gp, canvas, L"Tahoma", CYRILLIC);
            (void)pp_expect(&group, pp_same_shape(cyrillic, latin),
                            "cjk-gdiplus other: want U+0416 to have the shape of Tahoma's, found "
                            "another");
            (void)pp_expect(&group, pp_same_shape(middle, asked),
                            "cjk-gdiplus other: want U+4E2D to have the shape of %s's, found "
                            "another",
                            pp_utf8(session));
        } else {
            pp_test_line(run, "info: cjk-gdiplus other: which fonts draw the letters is judged "
                              "under Wine only");
        }
    }
    if (font != NULL) {
        (void)gp->delete_font(font);
    }
    if (family != NULL) {
        (void)gp->delete_family(family);
    }
    if (collection != NULL) {
        (void)gp->delete_collection(&collection);
    }
    pp_group_end(&group);
}

// The outline of a letter as a path, which a program draws for an outlined title, has the shape of
// the drawn letter.
static void check_path(struct pp_test_run *run, const struct gdiplus *gp,
                       const struct pp_canvas *canvas) {
    static const WCHAR letters[] = {L'%', L'e', L'9', 0x56FDU};
    static uint8_t drawn[PP_CANVAS_PIXELS];
    static uint8_t painted[PP_CANVAS_PIXELS];
    struct pp_group group = pp_group_begin(run, "cjk-gdiplus", "path");
    for (size_t i = 0U; i < ARRAY_COUNT(letters); i++) {
        const struct drawn_with with = {.face = L"SimSun", .height = -PATH_EM, .own = NULL};
        const struct pp_shape one = draw(&group, gp, canvas, with, &letters[i], 1, false);
        pp_canvas_mask(canvas, drawn);
        const struct pp_shape other = draw(&group, gp, canvas, with, &letters[i], 1, true);
        pp_canvas_mask(canvas, painted);
        // The two lay the line out a little apart, so their boxes are laid on one another.
        const unsigned stray =
            pp_mask_stray(painted, drawn, one.left - other.left, one.top - other.top);
        (void)pp_expect(
            &group, (one.ink > 0U && other.ink > 0U && stray * 100U <= one.ink * PATH_STRAY) != 0,
            "cjk-gdiplus path: want the path of U+%04X within a pixel of its %u drawn "
            "pixels, but for %u%%, found %u outside",
            (unsigned)letters[i], one.ink, PATH_STRAY, stray);
    }
    pp_group_end(&group);
}

void pp_check_cjk_gdiplus(struct pp_test_run *run) {
    struct gdiplus gp;
    struct pp_canvas canvas;
    if (!load(run, &gp) || !pp_test_check(run, pp_canvas_open(&canvas), "GDI makes a bitmap")) {
        return;
    }
    // No thread of its own, so that GDI+ makes no window.
    const struct startup_input input = {
        .version = 1U,
        .debug_event = NULL,
        .suppress_thread = TRUE,
        .suppress_codecs = TRUE,
    };
    struct startup_output output = {NULL, NULL};
    ULONG_PTR token = 0U;
    if (pp_test_check(run, gp.startup(&token, &input, &output) == 0, "GDI+ starts")) {
        check_boxes(run, &gp, &canvas);
        check_region(run, &gp, &canvas);
        check_other_font(run, &gp, &canvas);
        check_path(run, &gp, &canvas);
        gp.shutdown(token);
    }
    pp_canvas_close(&canvas);
}
