// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mode cjk of text.exe: what a program that draws with GDI sees of the Chinese, Japanese and
// Korean letters. Under Wine the app's font, Noto Sans CJK, stands for the fonts of Windows; on
// Windows the same checks look at Microsoft's fonts, and skip the families that it does not have.

#include <string.h>
#include <wchar.h>

#include "cjk.h"
#include "cjk_names.h"
#include "own_font.h"

#define ARRAY_COUNT(array) (sizeof(array) / sizeof((array)[0]))

// A letter of the private use area, which no font has: what it draws is the box of a missing
// letter.
#define NO_LETTER 0xE0FFU
// The letter U+4E2D, which is in every region's fonts, and U+9AA8, whose shape differs between
// the fonts of mainland China and of Japan.
#define MIDDLE 0x4E2DU
#define BONE 0x9AA8U

// The height at which letters are drawn to be told apart.
#define LETTER_HEIGHT (-32)
#define REGION_HEIGHT (-48)
#define OUTLINE_HEIGHT (-200)
#define OUTLINE_BYTES 32768U
// When the outline of a letter is filled, how many pixels may lie more than one pixel away from the
// letter drawn as it is, in percent of that letter's black pixels.
#define OUTLINE_STRAY 1U

// The letters of one face: none may be the box, and no two may have one shape. Among them a
// Chinese, a Japanese, a Korean letter and a sign.
static void check_face_letters(struct pp_group *group, const struct pp_canvas *canvas,
                               const WCHAR *face, bool planted) {
    static const WCHAR letters[] = {MIDDLE, 0x8A9EU, 0xD55CU, 0x2605U, NO_LETTER};
    const size_t count = ARRAY_COUNT(letters) - (planted ? 0U : 1U);
    struct pp_shape shapes[ARRAY_COUNT(letters)];
    for (size_t i = 0U; i < count; i++) {
        shapes[i] = pp_letter_shape(canvas, face, LETTER_HEIGHT, letters[i]);
    }
    const struct pp_shape box = pp_letter_shape(canvas, face, LETTER_HEIGHT, NO_LETTER);
    for (size_t i = 0U; i < count; i++) {
        (void)pp_expect(group, (shapes[i].ink > 0U && !pp_same_shape(shapes[i], box)) != 0,
                        "cjk letters: want U+%04X of %s to have a shape, found %s",
                        (unsigned)letters[i], pp_utf8(face),
                        shapes[i].ink == 0U ? "nothing" : "the box of a missing letter");
        for (size_t other = 0U; other < i; other++) {
            (void)pp_expect(group, (!pp_same_shape(shapes[i], shapes[other])) != 0,
                            "cjk letters: want U+%04X and U+%04X of %s to differ, found one shape",
                            (unsigned)letters[other], (unsigned)letters[i], pp_utf8(face));
        }
    }
}

// The time from the start of the process to now, in milliseconds.
static unsigned long long process_age(void) {
    FILETIME created;
    FILETIME ended;
    FILETIME kernel;
    FILETIME user;
    FILETIME now;
    if (!GetProcessTimes(GetCurrentProcess(), &created, &ended, &kernel, &user)) {
        return 0U;
    }
    GetSystemTimeAsFileTime(&now);
    const ULARGE_INTEGER from = {
        .u = {.LowPart = created.dwLowDateTime, .HighPart = created.dwHighDateTime},
    };
    const ULARGE_INTEGER to = {.u = {.LowPart = now.dwLowDateTime, .HighPart = now.dwHighDateTime}};
    return to.QuadPart > from.QuadPart ? (to.QuadPart - from.QuadPart) / 10000U : 0U;
}

// Tahoma, the fonts that most programs name and get Tahoma for, and every name of the list.
static void check_letters(struct pp_test_run *run, const struct pp_canvas *canvas, bool planted) {
    static const WCHAR *const faces[] = {L"Tahoma", L"Arial", L"Segoe UI"};
    struct pp_group group = pp_group_begin(run, "cjk", "letters");
    (void)pp_letter_shape(canvas, L"Tahoma", LETTER_HEIGHT, MIDDLE);
    pp_test_line(run, "info: the first CJK letter was drawn %llu ms after the process started",
                 process_age());
    for (size_t i = 0U; i < ARRAY_COUNT(faces); i++) {
        check_face_letters(&group, canvas, faces[i], planted);
    }
    // A font of Windows has the letters of its own country, and not those of every other.
    if (pp_runs_under_wine()) {
        for (size_t i = 0U; i < pp_cjk_name_count; i++) {
            check_face_letters(&group, canvas, pp_cjk_names[i], planted);
        }
    } else {
        pp_test_line(run, "info: cjk letters: the families of the list are judged under Wine only");
    }
    pp_group_end(&group);
}

// Which names of the list a walk over all families has given.
struct listed {
    bool found[128];
};

static int CALLBACK see_name(const LOGFONTW *font, const TEXTMETRICW *metrics, DWORD type,
                             LPARAM parameter) {
    (void)metrics;
    (void)type;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the parameter is the address of the struct.
    struct listed *listed = (struct listed *)parameter;
    for (size_t i = 0U; i < pp_cjk_name_count && i < ARRAY_COUNT(listed->found); i++) {
        if (_wcsicmp(font->lfFaceName, pp_cjk_names[i]) == 0) {
            listed->found[i] = true;
        }
    }
    return 1;
}

// A program that lists the fonts finds every name, and one that asks for a name gets a font of
// that name.
static void check_names(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "names");
    const bool wine = pp_runs_under_wine();
    struct listed listed = {.found = {false}};
    LOGFONTW every = {.lfCharSet = DEFAULT_CHARSET};
    (void)EnumFontFamiliesExW(canvas->context, &every, see_name, (LPARAM)&listed, 0U);
    unsigned judged = 0U;
    for (size_t i = 0U; i < pp_cjk_name_count && i < ARRAY_COUNT(listed.found); i++) {
        const WCHAR *name = pp_cjk_names[i];
        if (wine) {
            (void)pp_expect(&group, listed.found[i],
                            "cjk names: want %s in the list of all fonts, found it missing",
                            pp_utf8(name));
        } else if (!pp_has_family(canvas->context, name)) {
            continue;
        }
        judged++;
        WCHAR face[LF_FACESIZE] = L"";
        HFONT font = pp_hard_font(name, LETTER_HEIGHT, 0);
        if (font != NULL) {
            HGDIOBJ old_font = SelectObject(canvas->context, font);
            (void)GetTextFaceW(canvas->context, LF_FACESIZE, face);
            (void)SelectObject(canvas->context, old_font);
            (void)DeleteObject(font);
        }
        // Windows gives the name in the session's language, whichever was asked for.
        (void)pp_expect(&group, (!wine || _wcsicmp(face, name) == 0) != 0,
                        "cjk names: want GetTextFaceW to give %s, found %s", pp_utf8(name),
                        pp_utf8(face));
    }
    if (!wine) {
        pp_test_line(run,
                     "info: cjk names: Windows has %u of the %u names; what GetTextFaceW gives for "
                     "one is judged under Wine only",
                     judged, (unsigned)pp_cjk_name_count);
    }
    pp_group_end(&group);
}

// What a font of a face gives: its metrics, and the widths of U+4E2D and of A.
struct measured {
    TEXTMETRICW metrics;
    int wide;
    int narrow;
};

static struct measured measure(const struct pp_canvas *canvas, const WCHAR *face, int height,
                               int width) {
    struct measured measured;
    memset(&measured, 0, sizeof(measured));
    HFONT font = pp_hard_font(face, height, width);
    if (font == NULL) {
        return measured;
    }
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    const WCHAR wide = MIDDLE;
    SIZE size = {0, 0};
    (void)GetTextMetricsW(canvas->context, &measured.metrics);
    (void)GetTextExtentPoint32W(canvas->context, &wide, 1, &size);
    measured.wide = (int)size.cx;
    (void)GetTextExtentPoint32W(canvas->context, L"A", 1, &size);
    measured.narrow = (int)size.cx;
    (void)SelectObject(canvas->context, old_font);
    (void)DeleteObject(font);
    return measured;
}

// The classic families of fixed pitch, whose Latin letters are half as wide as their Chinese and
// Japanese ones at every size. Windows' SimSun is of variable pitch, so it is the last and only
// Wine's is held to that.
static const WCHAR *const k_columns[] = {L"NSimSun", L"SimHei", L"MS Gothic", L"SimSun"};

static void check_columns(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "columns");
    const bool wine = pp_runs_under_wine();
    // A cell height and an average width that a program asks for, and the width of U+4E2D then.
    static const struct {
        int height;
        int width;
    } asked[] = {{16, 8}, {15, 9}, {13, 8}};
    for (size_t i = 0U; i < ARRAY_COUNT(k_columns); i++) {
        const WCHAR *face = k_columns[i];
        const bool classic_only = i + 1U == ARRAY_COUNT(k_columns);
        if (!wine && !pp_has_family(canvas->context, face)) {
            continue;
        }
        for (int height = 12; (!classic_only || wine) && height <= 24; height++) {
            const struct measured found = measure(canvas, face, height, 0);
            (void)pp_expect(
                &group, (found.wide > 0 && found.wide == 2 * found.narrow) != 0,
                "cjk columns: want U+4E2D of %s at %d as wide as two A, found %d and %d",
                pp_utf8(face), height, found.wide, found.narrow);
        }
        // CreateFont(16, 8) is how a program asks for a grid of cells; SimSun too gives it.
        const struct measured grid = measure(canvas, face, 16, 8);
        (void)pp_expect(&group,
                        (grid.metrics.tmHeight == 16 && grid.metrics.tmAveCharWidth == 8 &&
                         grid.wide == 16 && grid.narrow == 8) != 0,
                        "cjk columns: want %s at (16, 8) to give height 16, average 8, U+4E2D 16 "
                        "and A 8, found %ld, %ld, %d and %d",
                        pp_utf8(face), grid.metrics.tmHeight, grid.metrics.tmAveCharWidth,
                        grid.wide, grid.narrow);
        for (size_t size = 1U; !classic_only && size < ARRAY_COUNT(asked); size++) {
            const struct measured found =
                measure(canvas, face, asked[size].height, asked[size].width);
            (void)pp_expect(
                &group,
                (found.narrow == asked[size].width && found.wide == 2 * asked[size].width) != 0,
                "cjk columns: want %s at (%d, %d) to give U+4E2D %d and A %d, found %d "
                "and %d",
                pp_utf8(face), asked[size].height, asked[size].width, 2 * asked[size].width,
                asked[size].width, found.wide, found.narrow);
        }
    }
    pp_group_end(&group);
}

// The cell of the classic families is one em: 14 pixels above the baseline and 2 below it at 16.
static void check_metrics(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "metrics");
    for (size_t i = 0U; i < ARRAY_COUNT(k_columns); i++) {
        const WCHAR *face = k_columns[i];
        if (!pp_runs_under_wine() && !pp_has_family(canvas->context, face)) {
            continue;
        }
        const TEXTMETRICW found = measure(canvas, face, 16, 0).metrics;
        (void)pp_expect(&group,
                        (found.tmAscent == 14 && found.tmDescent == 2 &&
                         found.tmInternalLeading == 0 && found.tmAveCharWidth == 8) != 0,
                        "cjk metrics: want %s at 16 to have ascent 14, descent 2, internal leading "
                        "0 and average 8, found %ld, %ld, %ld and %ld",
                        pp_utf8(face), found.tmAscent, found.tmDescent, found.tmInternalLeading,
                        found.tmAveCharWidth);
    }
    pp_group_end(&group);
}

// An outline of the letter in the selected font, or 0 bytes when GDI gives none or a longer one.
static DWORD get_outline(HDC context, WCHAR letter, UINT format, BYTE *buffer) {
    static const MAT2 identity = {{0, 1}, {0, 0}, {0, 0}, {0, 1}};
    GLYPHMETRICS metrics;
    const DWORD size = GetGlyphOutlineW(context, letter, format, &metrics, 0U, NULL, &identity);
    if (size == GDI_ERROR || size == 0U || size > OUTLINE_BYTES ||
        GetGlyphOutlineW(context, letter, format, &metrics, size, buffer, &identity) != size) {
        return 0U;
    }
    return size;
}

// A coordinate of an outline in sixteenths of a pixel.
static LONG sixteenths(FIXED value) {
    return ((LONG)value.value * 16) + (LONG)(value.fract >> 12U);
}

// A point of an outline on the canvas, in sixteenths of a pixel.
static POINT on_canvas(POINTFX point) {
    const POINT on = {
        (PP_ORIGIN_X * 16) + sixteenths(point.x),
        (PP_BASELINE * 16) - sixteenths(point.y),
    };
    return on;
}

// What a walk over an outline finds: the kinds of its curves, as bits of 1 << TT_PRIM_*, and its
// lowest point, in sixteenths of a pixel above the baseline.
struct walked {
    unsigned kinds;
    LONG lowest;
};

// Walks the polygons of an outline, and with a device context also adds them to its path.
static struct walked walk_outline(const BYTE *outline, DWORD size, HDC path) {
    struct walked walked = {0U, 0x7FFFFFFF};
    DWORD at = 0U;
    while (at + sizeof(TTPOLYGONHEADER) <= size) {
        const TTPOLYGONHEADER *polygon = (const TTPOLYGONHEADER *)(const void *)(outline + at);
        const DWORD end = at + polygon->cb;
        if (polygon->cb < sizeof(TTPOLYGONHEADER) || end > size) {
            break;
        }
        if (path != NULL) {
            const POINT start = on_canvas(polygon->pfxStart);
            (void)MoveToEx(path, start.x, start.y, NULL);
        }
        walked.lowest = min(walked.lowest, sixteenths(polygon->pfxStart.y));
        DWORD curve_at = at + (DWORD)sizeof(TTPOLYGONHEADER);
        while (curve_at + sizeof(TTPOLYCURVE) <= end) {
            const TTPOLYCURVE *curve = (const TTPOLYCURVE *)(const void *)(outline + curve_at);
            walked.kinds |= 1U << (curve->wType & 15U);
            for (unsigned i = 0U; i < curve->cpfx; i++) {
                walked.lowest = min(walked.lowest, sixteenths(curve->apfx[i].y));
            }
            for (unsigned i = 0U;
                 path != NULL && i + 2U < curve->cpfx && curve->wType == TT_PRIM_CSPLINE; i += 3U) {
                const POINT points[3] = {
                    on_canvas(curve->apfx[i]),
                    on_canvas(curve->apfx[i + 1U]),
                    on_canvas(curve->apfx[i + 2U]),
                };
                (void)PolyBezierTo(path, points, 3U);
            }
            for (unsigned i = 0U; path != NULL && i < curve->cpfx && curve->wType == TT_PRIM_LINE;
                 i++) {
                const POINT point = on_canvas(curve->apfx[i]);
                (void)LineTo(path, point.x, point.y);
            }
            curve_at += (DWORD)(sizeof(TTPOLYCURVE) + ((curve->cpfx - 1U) * sizeof(POINTFX)));
        }
        if (path != NULL) {
            (void)CloseFigure(path);
        }
        at = end;
    }
    return walked;
}

static void fill_path(HDC context) {
    HGDIOBJ old_brush = SelectObject(context, GetStockObject(BLACK_BRUSH));
    (void)SetPolyFillMode(context, WINDING);
    (void)FillPath(context);
    (void)SelectObject(context, old_brush);
}

// Two ways to draw a letter may differ along its edges alone.
static void expect_near(struct pp_group *group, const struct pp_canvas *canvas,
                        const uint8_t *direct, unsigned ink, WCHAR letter, const char *way) {
    static uint8_t other[PP_CANVAS_PIXELS];
    pp_canvas_mask(canvas, other);
    const unsigned stray = pp_mask_stray(other, direct, 0, 0);
    (void)pp_expect(group, (ink > 0U && stray * 100U <= ink * OUTLINE_STRAY) != 0,
                    "cjk outlines: want U+%04X %s within a pixel of its %u pixels drawn directly, "
                    "but for %u%%, found %u outside",
                    (unsigned)letter, way, ink, OUTLINE_STRAY, stray);
}

// A letter drawn as a path, as a program draws an outlined title, and a letter drawn from its
// outline, have the shape of the letter. The fonts of the app have cubic curves.
static void check_outline_of(struct pp_group *group, const struct pp_canvas *canvas, WCHAR letter) {
    static BYTE outline[OUTLINE_BYTES];
    static uint8_t direct[PP_CANVAS_PIXELS];
    (void)TextOutW(canvas->context, PP_ORIGIN_X, PP_BASELINE, &letter, 1);
    const struct pp_shape shape = pp_canvas_shape(canvas);
    pp_canvas_mask(canvas, direct);

    pp_canvas_clear(canvas);
    (void)BeginPath(canvas->context);
    (void)TextOutW(canvas->context, PP_ORIGIN_X, PP_BASELINE, &letter, 1);
    (void)EndPath(canvas->context);
    fill_path(canvas->context);
    expect_near(group, canvas, direct, shape.ink, letter, "drawn through a path");

    DWORD size = get_outline(canvas->context, letter, GGO_NATIVE, outline);
    struct walked walked = walk_outline(outline, size, NULL);
    const unsigned native = (1U << TT_PRIM_LINE) | (1U << TT_PRIM_QSPLINE);
    (void)pp_expect(group, (size > 0U && (walked.kinds & ~native) == 0U) != 0,
                    "cjk outlines: want GGO_NATIVE of U+%04X to hold lines and quadratic curves, "
                    "found %lu bytes with the kinds 0x%x",
                    (unsigned)letter, size, walked.kinds);

    size = get_outline(canvas->context, letter, GGO_BEZIER, outline);
    pp_canvas_clear(canvas);
    XFORM sixteenth = {1.0F / 16.0F, 0.0F, 0.0F, 1.0F / 16.0F, 0.0F, 0.0F};
    (void)SetGraphicsMode(canvas->context, GM_ADVANCED);
    (void)SetWorldTransform(canvas->context, &sixteenth);
    (void)BeginPath(canvas->context);
    walked = walk_outline(outline, size, canvas->context);
    (void)EndPath(canvas->context);
    fill_path(canvas->context);
    (void)ModifyWorldTransform(canvas->context, NULL, MWT_IDENTITY);
    (void)SetGraphicsMode(canvas->context, GM_COMPATIBLE);
    const unsigned bezier = (1U << TT_PRIM_LINE) | (1U << TT_PRIM_CSPLINE);
    (void)pp_expect(group, (size > 0U && (walked.kinds & ~bezier) == 0U) != 0,
                    "cjk outlines: want GGO_BEZIER of U+%04X to hold lines and cubic curves, found "
                    "%lu bytes with the kinds 0x%x",
                    (unsigned)letter, size, walked.kinds);
    expect_near(group, canvas, direct, shape.ink, letter, "filled from GGO_BEZIER");
}

static void check_outlines(struct pp_test_run *run, const struct pp_canvas *canvas) {
    static const WCHAR letters[] = {L'%', L'e', L'9', 0x56FDU};
    struct pp_group group = pp_group_begin(run, "cjk", "outlines");
    HFONT font = pp_hard_font(L"SimSun", OUTLINE_HEIGHT, 0);
    if (pp_expect(&group, font != NULL, "cjk outlines: want a font of SimSun, found none")) {
        HGDIOBJ old_font = SelectObject(canvas->context, font);
        for (size_t i = 0U; i < ARRAY_COUNT(letters); i++) {
            pp_canvas_clear(canvas);
            check_outline_of(&group, canvas, letters[i]);
        }
        (void)SelectObject(canvas->context, old_font);
        (void)DeleteObject(font);
    }
    pp_group_end(&group);
}

// The tail of g is drawn to its end. The classic faces of the app have a cell of one em, below
// which their tails reach, and GDI cuts a letter at its cell unless it knows such a face.
static void check_tails(struct pp_test_run *run, const struct pp_canvas *canvas) {
    static BYTE outline[OUTLINE_BYTES];
    struct pp_group group = pp_group_begin(run, "cjk", "tails");
    HFONT font = pp_hard_font(L"SimSun", 64, 0);
    if (pp_expect(&group, font != NULL, "cjk tails: want a font of SimSun, found none")) {
        const struct pp_shape shape = pp_canvas_text(canvas, font, L"g", 1);
        HGDIOBJ old_font = SelectObject(canvas->context, font);
        TEXTMETRICW metrics;
        memset(&metrics, 0, sizeof(metrics));
        (void)GetTextMetricsW(canvas->context, &metrics);
        const DWORD size = get_outline(canvas->context, L'g', GGO_NATIVE, outline);
        const struct walked walked = walk_outline(outline, size, NULL);
        // Both in pixels below the baseline.
        const int drawn = shape.top + shape.height;
        const int tail = size > 0U ? (int)((-walked.lowest + 15) / 16) : 0;
        (void)pp_expect(&group, (size > 0U && shape.ink > 0U && drawn + 2 >= tail) != 0,
                        "cjk tails: want g of SimSun drawn %d pixels below the baseline, as its "
                        "outline reaches, found %d",
                        tail, drawn);
        (void)pp_expect(&group, (!pp_runs_under_wine() || drawn > (int)metrics.tmDescent) != 0,
                        "cjk tails: want g of the app's font to reach below its cell of %ld pixels "
                        "under the baseline, found %d",
                        metrics.tmDescent, drawn);
        (void)SelectObject(canvas->context, old_font);
        (void)DeleteObject(font);
    }
    pp_group_end(&group);
}

// A Chinese letter in Tahoma comes from a font that Tahoma links to. At a positive height it is
// as wide as Tahoma's ascent, smaller than a letter of that font alone, and no row of it is cut.
static void check_linked(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "linked");
    const WCHAR middle = MIDDLE;
    static const int heights[] = {24, 14, 16};
    for (size_t i = 0U; i < ARRAY_COUNT(heights); i++) {
        HFONT font = pp_hard_font(L"Tahoma", heights[i], 0);
        if (!pp_expect(&group, font != NULL, "cjk linked: want a font of Tahoma, found none")) {
            continue;
        }
        const struct pp_shape shape = pp_canvas_text(canvas, font, &middle, 1);
        HGDIOBJ old_font = SelectObject(canvas->context, font);
        TEXTMETRICW metrics;
        SIZE size = {0, 0};
        memset(&metrics, 0, sizeof(metrics));
        (void)GetTextMetricsW(canvas->context, &metrics);
        (void)GetTextExtentPoint32W(canvas->context, &middle, 1, &size);
        (void)SelectObject(canvas->context, old_font);
        (void)DeleteObject(font);
        if (heights[i] != 16) {
            (void)pp_expect(&group, size.cx == metrics.tmAscent,
                            "cjk linked: want U+4E2D in Tahoma at %d as wide as its ascent, %ld, "
                            "found %ld",
                            heights[i], metrics.tmAscent, size.cx);
        }
        (void)pp_expect(&group,
                        (shape.ink > 0U && shape.top >= -(int)metrics.tmAscent &&
                         shape.top + shape.height <= (int)metrics.tmDescent) != 0,
                        "cjk linked: want U+4E2D in Tahoma at %d inside its cell of %ld above and "
                        "%ld below, found %d rows from %d",
                        heights[i], metrics.tmAscent, metrics.tmDescent, shape.height, shape.top);
    }
    // A look inside the cell cannot see a row that was cut off, so the letter is compared with that
    // of the linked font alone at the same size: 20 pixels of the em, Tahoma's ascent at 24.
    if (pp_runs_under_wine()) {
        const struct pp_shape linked = pp_letter_shape(canvas, L"Tahoma", 24, MIDDLE);
        const struct pp_shape alone =
            pp_letter_shape(canvas, pp_session_dialog_font(GetACP()), -20, MIDDLE);
        (void)pp_expect(
            &group,
            (alone.ink > 0U && linked.top == alone.top && linked.height == alone.height) != 0,
            "cjk linked: want U+4E2D in Tahoma at 24 to have the %d rows from %d of %s "
            "at -20, found %d from %d",
            alone.height, alone.top, pp_utf8(pp_session_dialog_font(GetACP())), linked.height,
            linked.top);
    } else {
        pp_test_line(run, "info: cjk linked: the rows of the linked letter are judged under Wine "
                          "only");
    }
    pp_group_end(&group);
}

// The shapes of a letter that Tahoma lacks are those of the session's country.
static void check_region(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "region");
    const unsigned page = GetACP();
    // A session of another code page takes the shapes of Japan under Wine; Windows has its own
    // rule there.
    if (page == 936U || page == 932U || (pp_runs_under_wine() && page == 1252U)) {
        const WCHAR *own = page == 936U ? L"SimSun" : L"MS Gothic";
        const WCHAR *other = page == 936U ? L"MS Gothic" : L"SimSun";
        const struct pp_shape linked = pp_letter_shape(canvas, L"Tahoma", REGION_HEIGHT, BONE);
        const struct pp_shape same = pp_letter_shape(canvas, own, REGION_HEIGHT, BONE);
        const struct pp_shape different = pp_letter_shape(canvas, other, REGION_HEIGHT, BONE);
        (void)pp_expect(
            &group, (same.ink > 0U && pp_same_shape(linked, same)) != 0,
            "cjk region: want U+9AA8 in Tahoma to have the shape of %s in code page %u, "
            "found another",
            pp_utf8(own), page);
        (void)pp_expect(
            &group, (different.ink > 0U && !pp_same_shape(linked, different)) != 0,
            "cjk region: want U+9AA8 in Tahoma not to have the shape of %s in code page "
            "%u, found it",
            pp_utf8(other), page);
    } else {
        pp_test_line(run, "info: cjk region: code page %u is judged under Wine only", page);
    }
    pp_group_end(&group);
}

// The bytes of one letter in the code page: U+4E2D, or a letter with an accent, or a Cyrillic one,
// in a code page of other letters.
static const char *letter_bytes(unsigned page) {
    switch (page) {
    case 932U:
        return "\x92\x86";
    case 936U:
        return "\xd6\xd0";
    case 949U:
        return "\xf1\xe9";
    case 950U:
        return "\xa4\xa4";
    default:
        return "\xe9";
    }
}

// An old program draws with TextOutA, which reads its bytes with the code page of the session: in
// East Asia two bytes are one letter, also in a font that has no such letter and that code page not
// at all. In a Japanese session Windows makes an exception of the last kind (the registry's
// FontAssoc), and so does Wine.
static void check_bytes(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "bytes");
    const struct pp_own_font own = {
        .family = L"Paneport Square",
        .native = NULL,
        .code_pages = PP_OWN_LATIN,
    };
    BYTE data[PP_OWN_FILE_SIZE] = {0};
    const DWORD size = pp_write_own_font(data, &own);
    DWORD added = 0U;
    HANDLE resource = AddFontMemResourceEx(data, size, NULL, &added);
    const unsigned page = GetACP();
    const char *bytes = letter_bytes(page);
    const int length = (int)strlen(bytes);
    WCHAR letter = L'\0';
    (void)pp_expect(
        &group, MultiByteToWideChar(CP_ACP, MB_ERR_INVALID_CHARS, bytes, length, &letter, 1) == 1,
        "cjk bytes: want one letter for %d bytes in code page %u, found error %lu", length, page,
        GetLastError());
    const WCHAR *const faces[] = {L"Tahoma", L"Arial", pp_session_dialog_font(page), own.family};
    const size_t count = ARRAY_COUNT(faces) - (page == 932U ? 1U : 0U);
    for (size_t i = 0U; i < count; i++) {
        HFONT font = pp_hard_font(faces[i], LETTER_HEIGHT, 0);
        const struct pp_shape wanted = pp_canvas_text(canvas, font, &letter, 1);
        const struct pp_shape found = pp_canvas_bytes(canvas, font, bytes, length);
        (void)pp_expect(&group, (wanted.ink > 0U && pp_same_shape(found, wanted)) != 0,
                        "cjk bytes: want %d bytes in %s to draw U+%04X, %d wide, found %d wide",
                        length, pp_utf8(faces[i]), (unsigned)letter, wanted.width, found.width);
        (void)DeleteObject(font);
    }
    if (resource != NULL) {
        (void)RemoveFontMemResourceEx(resource);
    }
    pp_group_end(&group);
}

void pp_check_cjk(struct pp_test_run *run, bool planted) {
    struct pp_canvas canvas;
    if (!pp_test_check(run, pp_canvas_open(&canvas), "GDI makes a bitmap")) {
        return;
    }
    check_letters(run, &canvas, planted);
    check_names(run, &canvas);
    check_columns(run, &canvas);
    check_metrics(run, &canvas);
    check_outlines(run, &canvas);
    check_tails(run, &canvas);
    check_linked(run, &canvas);
    check_region(run, &canvas);
    check_bytes(run, &canvas);
    // Last, because they change which fonts have the names.
    pp_check_cjk_added(run, &canvas);
    pp_canvas_close(&canvas);
}
