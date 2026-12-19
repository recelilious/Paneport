// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "file_lookup_check.h"

#include <stdint.h>
#include <string.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_LOOKUP_PATH_MAX 520U
#define PP_LOOKUP_NAME_MAX 64U
#define PP_LOOKUP_CONTENT_MAX 64U
#define PP_LOOKUP_LIST_MAX 32U
#define PP_LOOKUP_CASE_GAP (L'a' - L'A')
// The folder that the program makes below the root, and the digits of the process after it.
#define PP_LOOKUP_FOLDER L"Lookup-"
#define PP_LOOKUP_BENCH_FOLDER L"Bench-"
#define PP_LOOKUP_SHARE (FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE)

// The letter case that a name is written in: as it is stored, or all lower, all upper or with
// every letter's case swapped. Only the letters of ASCII change, so that no locale takes part.
enum fold { FOLD_EXACT, FOLD_LOWER, FOLD_UPPER, FOLD_SWAPPED, FOLD_COUNT };

static const char *const k_fold_names[FOLD_COUNT] = {"exact", "lower", "upper", "swapped"};

// The files of the folder, with the text that each holds. No two names are the same name in
// Windows' view, and each has at least one letter whose case another spelling changes.
static const struct stored_file {
    const wchar_t *name;
    const char *text;
} k_files[] = {
    {L"ReadMe.txt", "readme"},          {L"Level01.Dat", "level one"}, {L"SPRITES.png", "sprites"},
    {L"mixed_Case_Name.Cfg", "config"}, {L"data.bin", "data"},         {L"Z9.x", "z nine"},
    {L"Sound Effect 3.WAV", "sound"},   {L"UPPER.TXT", "upper"},       {L"lower.txt", "lower"},
};
#define PP_LOOKUP_FILE_COUNT (sizeof k_files / sizeof k_files[0])

// A folder of the folder, with a folder in it that holds one file.
static const wchar_t k_assets[] = L"Assets";
static const wchar_t k_textures[] = L"Assets\\Textures";
static const wchar_t k_wall[] = L"Assets\\Textures\\Wall.PNG";
static const char k_wall_text[] = "wall";

// Where the program works: the folder that the caller names, and the folder below it.
struct places {
    wchar_t root[PP_LOOKUP_PATH_MAX];
    wchar_t folder[PP_LOOKUP_NAME_MAX];
};

// What one lookup of a path found.
struct found {
    bool found;
    bool opened;
    DWORD error;
    DWORD attributes;
    DWORD size;
    DWORD serial;
    DWORD index_high;
    DWORD index_low;
    char content[PP_LOOKUP_CONTENT_MAX];
};

// The names that a listing of the folder gave.
struct listing {
    wchar_t names[PP_LOOKUP_LIST_MAX][PP_LOOKUP_NAME_MAX];
    unsigned count;
    bool ended;
    bool overflowed;
};

static wchar_t fold_letter(wchar_t letter, enum fold fold) {
    const bool lower = (letter >= L'a' && letter <= L'z') != 0;
    const bool upper = (letter >= L'A' && letter <= L'Z') != 0;
    if (upper && (fold == FOLD_LOWER || fold == FOLD_SWAPPED)) {
        return (wchar_t)(letter + PP_LOOKUP_CASE_GAP);
    }
    if (lower && (fold == FOLD_UPPER || fold == FOLD_SWAPPED)) {
        return (wchar_t)(letter - PP_LOOKUP_CASE_GAP);
    }
    return letter;
}

// Appends text to path in the given case. Returns false when it does not fit.
static bool append(wchar_t *path, const wchar_t *text, enum fold fold) {
    size_t used = wcslen(path);
    const size_t added = wcslen(text);
    if (used + added + 1U > PP_LOOKUP_PATH_MAX) {
        return false;
    }
    for (size_t index = 0; index <= added; index++) {
        path[used + index] = fold_letter(text[index], fold);
    }
    return true;
}

static void decimal(wchar_t *digits, DWORD value) {
    wchar_t reversed[11];
    size_t count = 0;
    do {
        reversed[count] = (wchar_t)(L'0' + (wchar_t)(value % 10U));
        count++;
        value /= 10U;
    } while (value != 0U && count < 10U);
    for (size_t index = 0; index < count; index++) {
        digits[index] = reversed[count - 1U - index];
    }
    digits[count] = L'\0';
}

// Reads the folder that the caller names, which is plain ASCII, into places. The folder below it
// is named after the process, so that a run never meets the leftovers of another.
static bool make_places(struct places *places, const char *root, const wchar_t *prefix) {
    const size_t length = strlen(root);
    if (length == 0U || length + 1U > PP_LOOKUP_PATH_MAX) {
        return false;
    }
    for (size_t index = 0; index <= length; index++) {
        places->root[index] = (wchar_t)(unsigned char)root[index];
    }
    wchar_t process[11];
    decimal(process, GetCurrentProcessId());
    wcscpy(places->folder, prefix);
    wcscat(places->folder, process);
    return true;
}

// The path of the folder below the root when relative is NULL, else of the file or folder
// below it, with the folder's name and the relative path both written in the given case. The
// root stays as the caller gave it.
static bool make_path(wchar_t *path, const struct places *places, const wchar_t *relative,
                      enum fold fold) {
    path[0] = L'\0';
    if (!append(path, places->root, FOLD_EXACT) || !append(path, L"\\", FOLD_EXACT) ||
        !append(path, places->folder, fold)) {
        return false;
    }
    if (relative == NULL) {
        return true;
    }
    return (append(path, L"\\", FOLD_EXACT) && append(path, relative, fold)) != 0;
}

static bool write_text(const wchar_t *path, const char *text) {
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    const DWORD length = (DWORD)strlen(text);
    DWORD written = 0;
    const bool done =
        (WriteFile(file, text, length, &written, NULL) != FALSE && written == length) != 0;
    return (CloseHandle(file) != FALSE && done) != 0;
}

// Makes a file whose relative path is given in the stated case.
static bool make_file(const struct places *places, const wchar_t *relative, enum fold fold,
                      const char *text) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    return (make_path(path, places, relative, fold) && write_text(path, text)) != 0;
}

static bool make_folder(const struct places *places, const wchar_t *relative) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    return (make_path(path, places, relative, FOLD_EXACT) &&
            CreateDirectoryW(path, NULL) != FALSE) != 0;
}

// What an open handle says of the file, and for a file what it holds.
static void read_handle(HANDLE handle, struct found *result) {
    BY_HANDLE_FILE_INFORMATION information;
    if (GetFileInformationByHandle(handle, &information) == FALSE) {
        return;
    }
    result->opened = true;
    result->serial = information.dwVolumeSerialNumber;
    result->index_high = information.nFileIndexHigh;
    result->index_low = information.nFileIndexLow;
    if ((information.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0U) {
        return;
    }
    DWORD read = 0;
    if (ReadFile(handle, result->content, PP_LOOKUP_CONTENT_MAX - 1U, &read, NULL) == FALSE) {
        result->opened = false;
        return;
    }
    result->content[read] = '\0';
}

// Looks a path up the ways a game does: its attributes and size, then an open of the file or
// folder, its identity and its content.
static void look_up(const wchar_t *path, struct found *result) {
    memset(result, 0, sizeof *result);
    WIN32_FILE_ATTRIBUTE_DATA data;
    if (GetFileAttributesExW(path, GetFileExInfoStandard, &data) == FALSE) {
        result->error = GetLastError();
        return;
    }
    result->found = true;
    result->attributes = data.dwFileAttributes;
    result->size = data.nFileSizeLow;
    HANDLE handle = CreateFileW(path, GENERIC_READ, PP_LOOKUP_SHARE, NULL, OPEN_EXISTING,
                                FILE_FLAG_BACKUP_SEMANTICS, NULL);
    if (handle == INVALID_HANDLE_VALUE) {
        result->error = GetLastError();
        return;
    }
    read_handle(handle, result);
    CloseHandle(handle);
}

static bool same_found(const struct found *left, const struct found *right) {
    if (left->found != right->found) {
        return false;
    }
    if (!left->found) {
        return left->error == right->error;
    }
    return (left->opened == right->opened && left->attributes == right->attributes &&
            left->size == right->size && left->serial == right->serial &&
            left->index_high == right->index_high && left->index_low == right->index_low &&
            strcmp(left->content, right->content) == 0) != 0;
}

// Looks relative up in every case and checks that each answer is the exact one's. exact gets the
// exact answer. A difference prints the case that differed, so that a log shows which it was.
static bool agree(struct pp_test_run *run, const struct places *places, const wchar_t *relative,
                  struct found *exact) {
    memset(exact, 0, sizeof *exact);
    wchar_t path[PP_LOOKUP_PATH_MAX];
    if (!make_path(path, places, relative, FOLD_EXACT)) {
        return false;
    }
    look_up(path, exact);
    bool agreed = true;
    for (enum fold fold = FOLD_LOWER; fold < FOLD_COUNT; fold++) {
        struct found other;
        if (!make_path(path, places, relative, fold)) {
            return false;
        }
        look_up(path, &other);
        if (!same_found(exact, &other)) {
            pp_test_line(run, "%s: a lookup in %s case gave another answer: %s", run->program,
                         k_fold_names[fold], other.found ? "found" : "missing");
            agreed = false;
        }
    }
    return agreed;
}

// Whether relative exists, in the exact case and in every other, and holds text.
static bool present_in_all_cases(struct pp_test_run *run, const struct places *places,
                                 const wchar_t *relative, const char *text) {
    struct found exact;
    const bool agreed = agree(run, places, relative, &exact);
    // A folder has no content, and the size that a file system gives it is its own business.
    const bool folder = (exact.attributes & FILE_ATTRIBUTE_DIRECTORY) != 0U;
    return (agreed && exact.found && exact.opened && strcmp(exact.content, text) == 0 &&
            (folder || exact.size == strlen(text))) != 0;
}

// Whether relative is missing in the exact case and in every other, with one error.
static bool missing_in_all_cases(struct pp_test_run *run, const struct places *places,
                                 const wchar_t *relative) {
    struct found exact;
    const bool agreed = agree(run, places, relative, &exact);
    return (agreed && !exact.found) != 0;
}

static bool list_folder(const struct places *places, const wchar_t *relative,
                        struct listing *listing, enum fold fold) {
    memset(listing, 0, sizeof *listing);
    wchar_t path[PP_LOOKUP_PATH_MAX];
    if (!make_path(path, places, relative, fold)) {
        return false;
    }
    WIN32_FIND_DATAW entry;
    HANDLE search = FindFirstFileW(path, &entry);
    if (search == INVALID_HANDLE_VALUE) {
        return false;
    }
    do {
        if (wcscmp(entry.cFileName, L".") == 0 || wcscmp(entry.cFileName, L"..") == 0) {
            continue;
        }
        if (listing->count == PP_LOOKUP_LIST_MAX || wcslen(entry.cFileName) >= PP_LOOKUP_NAME_MAX) {
            listing->overflowed = true;
            continue;
        }
        wcscpy(listing->names[listing->count], entry.cFileName);
        listing->count++;
    } while (FindNextFileW(search, &entry) != FALSE);
    listing->ended = GetLastError() == ERROR_NO_MORE_FILES;
    FindClose(search);
    return (listing->ended && !listing->overflowed) != 0;
}

// How many entries of the listing are spelled exactly as name.
static unsigned listed(const struct listing *listing, const wchar_t *name) {
    unsigned count = 0;
    for (unsigned index = 0; index < listing->count; index++) {
        if (wcscmp(listing->names[index], name) == 0) {
            count++;
        }
    }
    return count;
}

// Lists the folder and checks that it holds exactly the given names, each once, as stored.
static bool listing_is(const struct places *places, const wchar_t *const *names, unsigned count) {
    struct listing listing;
    if (!list_folder(places, L"*", &listing, FOLD_EXACT) || listing.count != count) {
        return false;
    }
    for (unsigned index = 0; index < count; index++) {
        if (listed(&listing, names[index]) != 1U) {
            return false;
        }
    }
    return true;
}

// Asks for one name by a pattern that names no wildcard, in every case: the one entry that comes
// back must be spelled as the file is stored.
static bool search_finds_stored_name(const struct places *places, const wchar_t *stored) {
    for (enum fold fold = FOLD_EXACT; fold < FOLD_COUNT; fold++) {
        struct listing listing;
        if (!list_folder(places, stored, &listing, fold) || listing.count != 1U ||
            listed(&listing, stored) != 1U) {
            return false;
        }
    }
    return true;
}

static bool make_tree(const struct places *places) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    if (!make_path(path, places, NULL, FOLD_EXACT) || CreateDirectoryW(path, NULL) == FALSE) {
        return false;
    }
    bool made = (make_folder(places, k_assets) && make_folder(places, k_textures) &&
                 make_file(places, k_wall, FOLD_EXACT, k_wall_text)) != 0;
    for (size_t index = 0; made && index < PP_LOOKUP_FILE_COUNT; index++) {
        made = make_file(places, k_files[index].name, FOLD_EXACT, k_files[index].text);
    }
    return made;
}

static bool check_open_and_attributes(struct pp_test_run *run, const struct places *places) {
    bool passed = (present_in_all_cases(run, places, k_wall, k_wall_text) &&
                   present_in_all_cases(run, places, k_textures, "") &&
                   present_in_all_cases(run, places, k_assets, "")) != 0;
    for (size_t index = 0; index < PP_LOOKUP_FILE_COUNT; index++) {
        if (!present_in_all_cases(run, places, k_files[index].name, k_files[index].text)) {
            pp_test_line(run, "%s: file %zu differs", run->program, index);
            passed = false;
        }
    }
    return passed;
}

static bool check_listing(const struct places *places) {
    const wchar_t *names[PP_LOOKUP_FILE_COUNT + 1U];
    unsigned count = 0;
    for (size_t index = 0; index < PP_LOOKUP_FILE_COUNT; index++) {
        names[count] = k_files[index].name;
        count++;
    }
    names[count] = k_assets;
    count++;
    bool passed = listing_is(places, names, count);
    for (unsigned index = 0; passed && index < count; index++) {
        passed = search_finds_stored_name(places, names[index]);
    }
    return passed;
}

// Lets the folder go quiet for longer than the 2 s after which a cached listing may answer "no such
// name" (section 3.3 of the design), so that the lookups that follow are served by the negative
// path of such a cache and not by a scan. Without it every miss falls inside the cache's racy
// window.
static void quiet_folder(void) { Sleep(2200U); }

static bool check_missing(struct pp_test_run *run, const struct places *places) {
    quiet_folder();
    return (missing_in_all_cases(run, places, L"NoSuchFile.Txt") &&
            missing_in_all_cases(run, places, L"NoSuchFolder\\Deep.Txt") &&
            missing_in_all_cases(run, places, L"Assets\\Textures\\Missing.PNG") &&
            missing_in_all_cases(run, places, L"Assets\\Missing\\Wall.PNG")) != 0;
}

// A name that was looked up and missing is created in one case and must then be found in all.
// A create of an existing name in another case must fail, as on Windows.
static bool check_create(struct pp_test_run *run, const struct places *places) {
    static const wchar_t fresh[] = L"NewName.Txt";
    quiet_folder();
    bool passed = missing_in_all_cases(run, places, fresh);
    passed = (passed && make_file(places, fresh, FOLD_UPPER, "fresh")) != 0;
    passed = (passed && present_in_all_cases(run, places, fresh, "fresh")) != 0;
    wchar_t path[PP_LOOKUP_PATH_MAX];
    passed = (passed && make_path(path, places, k_files[0].name, FOLD_LOWER)) != 0;
    if (passed) {
        HANDLE again =
            CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
        if (again != INVALID_HANDLE_VALUE) {
            CloseHandle(again);
            passed = false;
        } else {
            passed = GetLastError() == ERROR_FILE_EXISTS;
        }
    }
    const wchar_t *stored = L"NEWNAME.TXT";
    struct listing listing;
    return (passed && list_folder(places, L"*", &listing, FOLD_EXACT) &&
            listed(&listing, stored) == 1U && listed(&listing, fresh) == 0U &&
            listed(&listing, k_files[0].name) == 1U) != 0;
}

// A file that is renamed through a name of another case is missing under every case of its old
// name and present under every case of its new one.
static bool check_rename(struct pp_test_run *run, const struct places *places) {
    static const wchar_t moved[] = L"Moved.Dat";
    const wchar_t *old_name = k_files[1].name;
    bool passed = present_in_all_cases(run, places, old_name, k_files[1].text);
    wchar_t from[PP_LOOKUP_PATH_MAX];
    wchar_t to[PP_LOOKUP_PATH_MAX];
    passed = (passed && make_path(from, places, old_name, FOLD_LOWER) &&
              make_path(to, places, moved, FOLD_EXACT) && MoveFileW(from, to) != FALSE) != 0;
    passed = (passed && missing_in_all_cases(run, places, old_name) &&
              present_in_all_cases(run, places, moved, k_files[1].text)) != 0;
    struct listing listing;
    return (passed && list_folder(places, L"*", &listing, FOLD_EXACT) &&
            listed(&listing, moved) == 1U && listed(&listing, old_name) == 0U) != 0;
}

// A file that is deleted through a name of another case is missing in every case, and a new file
// of the same name in a third spelling is the one that every case finds, under its own spelling.
static bool check_delete(struct pp_test_run *run, const struct places *places) {
    static const wchar_t again[] = L"Mixed_CASE_name.cfg";
    const wchar_t *old_name = k_files[3].name;
    wchar_t path[PP_LOOKUP_PATH_MAX];
    bool passed = present_in_all_cases(run, places, old_name, k_files[3].text);
    passed = (passed && make_path(path, places, old_name, FOLD_UPPER) &&
              DeleteFileW(path) != FALSE) != 0;
    passed = (passed && missing_in_all_cases(run, places, old_name)) != 0;
    passed = (passed && make_file(places, again, FOLD_EXACT, "again") &&
              present_in_all_cases(run, places, again, "again") &&
              present_in_all_cases(run, places, old_name, "again")) != 0;
    struct listing listing;
    return (passed && list_folder(places, L"*", &listing, FOLD_EXACT) &&
            listed(&listing, again) == 1U && listed(&listing, old_name) == 0U) != 0;
}

// Deletes every file of the folder and the folders in it, by the names that a listing gives, and
// then the folder itself. Whatever failed before, nothing is left.
static bool remove_tree(const struct places *places) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    bool removed = true;
    if (make_path(path, places, k_wall, FOLD_EXACT)) {
        DeleteFileW(path);
    }
    if (make_path(path, places, k_textures, FOLD_EXACT)) {
        RemoveDirectoryW(path);
    }
    if (make_path(path, places, k_assets, FOLD_EXACT)) {
        RemoveDirectoryW(path);
    }
    struct listing listing;
    (void)list_folder(places, L"*", &listing, FOLD_EXACT);
    for (unsigned index = 0; index < listing.count; index++) {
        removed = (make_path(path, places, listing.names[index], FOLD_EXACT) &&
                   DeleteFileW(path) != FALSE && removed) != 0;
    }
    removed = (make_path(path, places, NULL, FOLD_EXACT) && RemoveDirectoryW(path) != FALSE &&
               removed) != 0;
    return (removed && GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) != 0;
}

static void line_for(struct pp_test_run *run, const char *area, const char *what, bool passed) {
    pp_test_check(run, passed, what);
    pp_test_line(run, "%s: %s: %s", area, what, pp_test_verdict(passed));
}

bool pp_file_lookup_report(struct pp_test_run *run, const char *area, const char *root) {
    const unsigned failures = run->failures;
    struct places places;
    memset(&places, 0, sizeof places);
    if (!pp_test_check(run, make_places(&places, root, PP_LOOKUP_FOLDER), "the root path fits")) {
        return false;
    }
    if (!pp_test_check(run, make_tree(&places), "the folder and its files can be made")) {
        remove_tree(&places);
        return false;
    }
    pp_test_line(run, "%s: made %zu files and nested folders with names in mixed case", area,
                 PP_LOOKUP_FILE_COUNT);
    line_for(run, area, "open, attributes and content are the same in every case",
             check_open_and_attributes(run, &places));
    line_for(run, area,
             "the listing holds the names as stored, and each finds its entry in every case",
             check_listing(&places));
    line_for(run, area, "names that do not exist are missing in every case",
             check_missing(run, &places));
    line_for(run, area, "a file made in one case is found in every case, and a second make fails",
             check_create(run, &places));
    line_for(run, area, "a rename takes the old name away in every case",
             check_rename(run, &places));
    line_for(run, area, "a delete takes the name away, and a new file takes it in another spelling",
             check_delete(run, &places));
    line_for(run, area, "the files and the folders are removed", remove_tree(&places));
    return run->failures == failures;
}

// --- The benchmark -------------------------------------------------------------------------

// The step between two files that a pass takes, a prime that does not divide the number of files,
// so that every file is looked up once, in an order that is not the order of the names.
static unsigned bench_step(unsigned files, unsigned first, unsigned second) {
    return (files % first) != 0U ? first : second;
}

// The name of file number index, "Tex_00042.Dat", in the given case.
static void bench_name(wchar_t *name, unsigned index, enum fold fold) {
    static const wchar_t head[] = L"Tex_";
    static const wchar_t tail[] = L".Dat";
    wchar_t digits[11];
    decimal(digits, index);
    const size_t length = wcslen(digits);
    name[0] = L'\0';
    wcscat(name, head);
    for (size_t pad = length; pad < 5U; pad++) {
        wcscat(name, L"0");
    }
    wcscat(name, digits);
    wcscat(name, tail);
    for (wchar_t *letter = name; *letter != L'\0'; letter++) {
        *letter = fold_letter(*letter, fold);
    }
}

static unsigned long long now_ticks(void) {
    LARGE_INTEGER counter;
    QueryPerformanceCounter(&counter);
    return (unsigned long long)counter.QuadPart;
}

// The microseconds since a reading of now_ticks.
static unsigned long long microseconds_since(unsigned long long start) {
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return (now_ticks() - start) * 1000000ULL / (unsigned long long)frequency.QuadPart;
}

static bool bench_make(const struct places *places, unsigned files) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    if (!make_path(path, places, NULL, FOLD_EXACT) || CreateDirectoryW(path, NULL) == FALSE) {
        return false;
    }
    for (unsigned index = 0; index < files; index++) {
        wchar_t name[PP_LOOKUP_NAME_MAX];
        bench_name(name, index, FOLD_EXACT);
        if (!make_file(places, name, FOLD_EXACT, "x")) {
            return false;
        }
    }
    return true;
}

static bool bench_remove(const struct places *places, unsigned files) {
    wchar_t path[PP_LOOKUP_PATH_MAX];
    bool removed = true;
    for (unsigned index = 0; index < files; index++) {
        wchar_t name[PP_LOOKUP_NAME_MAX];
        bench_name(name, index, FOLD_EXACT);
        removed = (make_path(path, places, name, FOLD_EXACT) && DeleteFileW(path) != FALSE &&
                   removed) != 0;
    }
    removed = (make_path(path, places, NULL, FOLD_EXACT) && RemoveDirectoryW(path) != FALSE &&
               removed) != 0;
    return removed;
}

// One pass over every file: a lookup of each by GetFileAttributesW, with the name in the given
// case and in the order of the step. Returns the microseconds it took, and counts the lookups
// that did not find a file into misses.
static unsigned long long bench_pass(const struct places *places, unsigned files, enum fold fold,
                                     unsigned step, unsigned *misses) {
    const unsigned long long start = now_ticks();
    unsigned index = 0;
    for (unsigned count = 0; count < files; count++) {
        wchar_t name[PP_LOOKUP_NAME_MAX];
        wchar_t path[PP_LOOKUP_PATH_MAX];
        bench_name(name, index, fold);
        const DWORD attributes = make_path(path, places, name, FOLD_EXACT)
                                     ? GetFileAttributesW(path)
                                     : INVALID_FILE_ATTRIBUTES;
        if (attributes == INVALID_FILE_ATTRIBUTES ||
            (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0U) {
            (*misses)++;
        }
        index = (unsigned)(((unsigned long long)index + step) % files);
    }
    return microseconds_since(start);
}

bool pp_file_lookup_bench(struct pp_test_run *run, const char *area, const char *root,
                          unsigned files) {
    const unsigned failures = run->failures;
    struct places places;
    memset(&places, 0, sizeof places);
    if (!pp_test_check(run, (files >= 1U && files <= PP_FILE_LOOKUP_BENCH_MAX) != 0,
                       "the number of files is from 1 to 100000") ||
        !pp_test_check(run, make_places(&places, root, PP_LOOKUP_BENCH_FOLDER),
                       "the root path fits")) {
        return false;
    }
    const unsigned long long start = now_ticks();
    const bool made = bench_make(&places, files);
    const unsigned long long create = microseconds_since(start);
    pp_test_check(run, made, "the folder and its files can be made");
    if (made) {
        pp_test_line(run, "%s: made %u files in one folder", area, files);
        unsigned misses = 0;
        // The three passes: the lower case in one order, the upper case in another, which a cache
        // that the first pass filled can answer, and the exact names. The folder's own name is
        // in the exact case throughout, so that only the names of the files differ.
        const unsigned long long cold =
            bench_pass(&places, files, FOLD_LOWER, bench_step(files, 7919U, 7907U), &misses);
        const unsigned long long warm =
            bench_pass(&places, files, FOLD_UPPER, bench_step(files, 7907U, 7901U), &misses);
        const unsigned long long exact =
            bench_pass(&places, files, FOLD_EXACT, bench_step(files, 7901U, 7883U), &misses);
        pp_test_line(run,
                     "%s: timing files=%u lookups=%u create_us=%llu cold_us=%llu warm_us=%llu "
                     "exact_us=%llu",
                     area, files, files, create, cold, warm, exact);
        line_for(run, area, "every lookup found its file", misses == 0U);
        pp_test_line(run, "%s: the speed is not judged; the figures are the baseline", area);
    }
    line_for(run, area, "the files and the folder are removed", bench_remove(&places, files));
    return run->failures == failures;
}
