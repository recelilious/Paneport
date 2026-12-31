// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A game or a translation patch brings its own font of a name that stands for the app's font, such
// as SimHei. Its font wins while it is there, and the name goes back to the app's font when the
// program removes it, also while another thread lists the fonts.

#include <stdio.h>
#include <wchar.h>

#include "cjk.h"
#include "own_font.h"

#define ARRAY_COUNT(array) (sizeof(array) / sizeof((array)[0]))

// SimHei and its native name, U+9ED1 U+4F53.
#define HEI L"SimHei"
#define HEI_NATIVE L"\u9ed1\u4f53"

// How often the second thread adds and removes the font while the first one lists the fonts.
#define ROUNDS 1000U

// Whether the face draws the letter A as the square of the program's font, an em wide. GDI keeps a
// realized font for a face and size, so each look takes a height of its own.
static bool draws_square(const struct pp_canvas *canvas, const WCHAR *face) {
    static int height = 40;
    height++;
    HFONT font = pp_hard_font(face, -height, 0);
    if (font == NULL) {
        return false;
    }
    const struct pp_shape shape = pp_canvas_text(canvas, font, L"A", 1);
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    SIZE size = {0, 0};
    (void)GetTextExtentPoint32W(canvas->context, L"A", 1, &size);
    const bool filled = GetPixel(canvas->context, PP_ORIGIN_X + (height / 2),
                                 PP_BASELINE - (height * 2 / 5)) == RGB(0, 0, 0);
    (void)SelectObject(canvas->context, old_font);
    (void)DeleteObject(font);
    return (filled && size.cx == height && shape.ink > 0U) != 0;
}

// Writes the font to a file of its own in the folder for temporary files.
static bool write_font_file(const struct pp_own_font *font, unsigned number, WCHAR *path) {
    BYTE data[PP_OWN_FILE_SIZE] = {0};
    const DWORD size = pp_write_own_font(data, font);
    WCHAR folder[MAX_PATH];
    const DWORD length = GetTempPathW(MAX_PATH, folder);
    if (length == 0U || length >= MAX_PATH ||
        _snwprintf(path, MAX_PATH - 1, L"%lspaneport-text-%lu-%u.ttf", folder,
                   GetCurrentProcessId(), number) < 0) {
        return false;
    }
    path[MAX_PATH - 1] = L'\0';
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0U;
    const bool done = (WriteFile(file, data, size, &written, NULL) != 0 && written == size) != 0;
    (void)CloseHandle(file);
    return done;
}

// Whether each face draws the square, or none does.
static void expect_faces(struct pp_group *group, const struct pp_canvas *canvas,
                         const WCHAR *const *faces, size_t count, bool square, const char *when) {
    for (size_t i = 0U; i < count; i++) {
        (void)pp_expect(group, draws_square(canvas, faces[i]) == square,
                        "cjk %s: want %s %s %s, found %s", group->name, pp_utf8(faces[i]),
                        square ? "to draw with the program's font" : "to draw with the system's",
                        when, square ? "the system's" : "the program's");
    }
}

// The program adds its font from a file, and removes it again.
static void add_and_remove(struct pp_group *group, const struct pp_canvas *canvas,
                           const struct pp_own_font *font, const WCHAR *const *faces, size_t count,
                           unsigned number) {
    WCHAR path[MAX_PATH];
    if (!pp_expect(group, write_font_file(font, number, path),
                   "cjk own: want to write the program's font to a file, found error %lu",
                   GetLastError())) {
        return;
    }
    expect_faces(group, canvas, faces, count, false, "before it is added");
    // The count includes the vertical face.
    const int added = AddFontResourceExW(path, FR_PRIVATE, NULL);
    (void)pp_expect(group, added >= 1, "cjk own: want the font added, found %d, error %lu", added,
                    GetLastError());
    expect_faces(group, canvas, faces, count, true, "once it is added");
    (void)pp_expect(group, RemoveFontResourceExW(path, FR_PRIVATE, NULL) != 0,
                    "cjk own: want the font removed, found error %lu", GetLastError());
    expect_faces(group, canvas, faces, count, false, "after it is removed");
    (void)DeleteFileW(path);
}

static void check_own(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "own");
    // A font with a Chinese code page has a vertical face too, whose name starts with @.
    static const WCHAR *const english[] = {HEI, L"@" HEI};
    static const WCHAR *const both[] = {HEI, HEI_NATIVE, L"@" HEI, L"@" HEI_NATIVE};
    const struct pp_own_font one = {.family = HEI, .native = NULL, .code_pages = PP_OWN_CHINESE};
    const struct pp_own_font two = {
        .family = HEI,
        .native = HEI_NATIVE,
        .code_pages = PP_OWN_CHINESE,
    };
    add_and_remove(&group, canvas, &one, english, ARRAY_COUNT(english), 1U);
    add_and_remove(&group, canvas, &two, both, ARRAY_COUNT(both), 2U);
    pp_group_end(&group);
}

// What the second thread adds and removes, and how often that worked.
struct churn {
    const WCHAR *path;
    unsigned added;
    unsigned removed;
};

static DWORD WINAPI add_and_remove_often(void *parameter) {
    struct churn *churn = parameter;
    for (unsigned i = 0U; i < ROUNDS; i++) {
        churn->added += AddFontResourceExW(churn->path, FR_PRIVATE, NULL) >= 1 ? 1U : 0U;
        churn->removed += RemoveFontResourceExW(churn->path, FR_PRIVATE, NULL) != 0 ? 1U : 0U;
    }
    return 0U;
}

static int CALLBACK count_entry(const LOGFONTW *font, const TEXTMETRICW *metrics, DWORD type,
                                LPARAM parameter) {
    (void)font;
    (void)metrics;
    (void)type;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the parameter is the address of the count.
    (*(unsigned *)parameter)++;
    return 1;
}

// A walk over the fonts of the name, and one over all fonts, while another thread adds and removes
// a font of the name. A walk that loses its place would end the process. For more than a few fonts
// Wine's GDI asks for their number first and for the fonts after that, and gives none, and 0, when
// their number has grown in between, so only a walk that did not end so is judged.
static void check_walk(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "walk");
    const struct pp_own_font font = {.family = HEI, .native = NULL, .code_pages = PP_OWN_CHINESE};
    WCHAR path[MAX_PATH];
    if (pp_expect(&group, write_font_file(&font, 3U, path),
                  "cjk walk: want to write the program's font to a file, found error %lu",
                  GetLastError())) {
        struct churn churn = {.path = path, .added = 0U, .removed = 0U};
        HANDLE thread = CreateThread(NULL, 0U, add_and_remove_often, &churn, 0U, NULL);
        unsigned walks = 0U;
        unsigned empty = 0U;
        while (thread != NULL && (walks == 0U || WaitForSingleObject(thread, 0U) == WAIT_TIMEOUT)) {
            LOGFONTW named = {.lfCharSet = DEFAULT_CHARSET, .lfFaceName = HEI};
            LOGFONTW every = {.lfCharSet = DEFAULT_CHARSET};
            unsigned entries = 0U;
            unsigned all = 0U;
            (void)EnumFontFamiliesExW(canvas->context, &named, count_entry, (LPARAM)&entries, 0U);
            const int ended =
                EnumFontFamiliesExW(canvas->context, &every, count_entry, (LPARAM)&all, 0U);
            empty += entries == 0U || (ended != 0 && all <= entries) ? 1U : 0U;
            walks++;
        }
        if (thread != NULL) {
            (void)CloseHandle(thread);
        }
        (void)pp_expect(&group, (churn.added == ROUNDS && churn.removed == ROUNDS) != 0,
                        "cjk walk: want %u fonts added and removed, found %u and %u", ROUNDS,
                        churn.added, churn.removed);
        (void)pp_expect(&group, (walks > 0U && empty == 0U) != 0,
                        "cjk walk: want every walk to give %s among all fonts, found %u of %u "
                        "without",
                        pp_utf8(HEI), empty, walks);
        static const WCHAR *const faces[] = {HEI, L"@" HEI};
        expect_faces(&group, canvas, faces, ARRAY_COUNT(faces), false, "after the last removal");
        (void)DeleteFileW(path);
    }
    pp_group_end(&group);
}

// The other way in, from memory. Wine keeps such a font until the process ends, so this is last.
static void check_from_memory(struct pp_test_run *run, const struct pp_canvas *canvas) {
    struct pp_group group = pp_group_begin(run, "cjk", "memory");
    static const WCHAR *const faces[] = {HEI, HEI_NATIVE};
    const struct pp_own_font font = {
        .family = HEI,
        .native = HEI_NATIVE,
        .code_pages = PP_OWN_CHINESE,
    };
    BYTE data[PP_OWN_FILE_SIZE] = {0};
    const DWORD size = pp_write_own_font(data, &font);
    DWORD added = 0U;
    HANDLE resource = AddFontMemResourceEx(data, size, NULL, &added);
    (void)pp_expect(&group, (resource != NULL && added >= 1U) != 0,
                    "cjk memory: want the font added, found %lu, error %lu", added, GetLastError());
    expect_faces(&group, canvas, faces, ARRAY_COUNT(faces), true, "once it is added");
    if (resource != NULL) {
        (void)RemoveFontMemResourceEx(resource);
    }
    pp_group_end(&group);
}

void pp_check_cjk_added(struct pp_test_run *run, const struct pp_canvas *canvas) {
    check_own(run, canvas);
    check_walk(run, canvas);
    check_from_memory(run, canvas);
}
