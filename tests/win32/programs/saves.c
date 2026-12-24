// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// saves.exe: that what a game writes is there at its next start. Without an argument it runs
// every row below; names of rows run those alone, always in this order:
//
//   folders      the known folders that games keep saves in, and the variables that name them
//   replace      a new save takes the place of the old one, by ReplaceFileW and MoveFileExW
//   sharing      what an open handle keeps others from doing
//   locks        a lock on a part of a file, and whether another handle can still read that part,
//                which Windows refuses and Wine does not
//   "long path"  a file whose path is longer than MAX_PATH
//   "free space" what the disk of the save folder says of its room
//   mapping      a save changed through a mapping of the file
//   counter      a number in a file and in the registry that grows by one with each run
//
// The other first arguments are "region", which prints what a game sees of the language and the
// place; "open-address", which opens a web address and runs under Wine alone; and "clean-up",
// which removes what the row counter keeps.
//
// "--sandbox <folder>" is for a run on a PC: the known folders are still asked for, but every file
// goes below that folder, in a subfolder for each known folder. The key of the registry is the same
// with it. "--skip-registry" keeps the row counter from writing the registry, so that the run after
// it has to fail, which shows that the check can fail.
//
// No line holds a path or a user's name.

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <wchar.h>

#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <knownfolders.h>
#include <objbase.h>
#include <shellapi.h>
#include <shlobj.h>

#include "test_output.h"

// Room for any path of this program, the long one and its prefix among them.
#define PATH_CHARS 1024U
// The length that the path of the row "long path" reaches, well past MAX_PATH (260).
#define LONG_PATH_CHARS 300U
#define LONG_PATH_LEVELS_MAX 16U
// The most that a file of the rows replace, sharing and folders holds.
#define SMALL_FILE_BYTES 64U
#define LOCK_FILE_BYTES 8192U
#define LOCK_BYTES 1024U
#define LOCK_OTHER_OFFSET 4096U
#define MAPPED_FIRST_BYTES 100U
#define MAPPED_BYTES 131072U
// The disk of a game has at least this much room.
#define DISK_BYTES_MIN (1ULL << 30U)
#define COUNTER_BYTES 300U
#define COUNTER_DIGITS_MAX 9U
#define COUNTER_KEY L"Software\\Paneport Tests"
#define COUNTER_DWORD L"counter"
#define COUNTER_BINARY L"counter bytes"
#define COUNTER_STRING L"counter text"
// How long the process that the web address starts may take.
#define BROWSER_LIMIT_MS 30000U
// The exit code of "open-address" where it must not open anything.
#define EXIT_NOT_WINE 3

enum known {
    KNOWN_ROAMING,
    KNOWN_LOCAL,
    KNOWN_LOCAL_LOW,
    KNOWN_DOCUMENTS,
    KNOWN_SAVED_GAMES,
    KNOWN_PROGRAM_DATA,
    KNOWN_COUNT,
};

// The folders of one run.
struct places {
    // What SHGetKnownFolderPath gives, empty where it gives nothing.
    WCHAR known[KNOWN_COUNT][PATH_CHARS];
    // Where the files for each known folder go: the folder itself, or one of the sandbox.
    WCHAR target[KNOWN_COUNT][PATH_CHARS];
};

// What the command line asks for.
struct options {
    // One bit for each row of s_rows that is named, none when no row is.
    unsigned rows;
    bool region;
    bool open_address;
    bool clean_up;
    bool skip_registry;
    const WCHAR *sandbox;
};

static const char *const s_known_names[KNOWN_COUNT] = {
    "Roaming", "Local", "LocalLow", "Documents", "Saved Games", "ProgramData",
};

static const WCHAR *const s_known_subfolders[KNOWN_COUNT] = {
    L"Roaming", L"Local", L"LocalLow", L"Documents", L"Saved Games", L"ProgramData",
};

// Too large for the stack of a function that calls others with paths of their own.
static struct places s_places;

// A check of a Windows call: a failure says which error the call left. A check that compares
// contents or states uses pp_test_check, since the last error then says nothing.
static bool check_code(struct pp_test_run *run, bool passed, DWORD error, const char *what) {
    if (!passed) {
        run->failures++;
        pp_test_line(run, "%s: check failed: %s (error %lu)", run->program, what, error);
    }
    return passed;
}

static bool check_call(struct pp_test_run *run, bool passed, const char *what) {
    return check_code(run, passed, GetLastError(), what);
}

// A call that has to be refused: it failed, and with this error.
static bool check_refused(struct pp_test_run *run, bool succeeded, DWORD expected,
                          const char *what) {
    DWORD error = GetLastError();
    return check_code(run, (!succeeded && error == expected) != 0, succeeded ? 0U : error, what);
}

// folder\name, or false when it does not fit.
static bool join(WCHAR out[PATH_CHARS], const WCHAR *folder, const WCHAR *name) {
    size_t used = wcslen(folder);
    size_t added = wcslen(name);
    out[0] = L'\0';
    if (used + added + 2U > PATH_CHARS) {
        return false;
    }
    memcpy(out, folder, used * sizeof(WCHAR));
    out[used] = L'\\';
    memcpy(out + used + 1U, name, (added + 1U) * sizeof(WCHAR));
    return true;
}

static bool is_folder(const WCHAR *path) {
    DWORD attributes = GetFileAttributesW(path);
    return (attributes != INVALID_FILE_ATTRIBUTES &&
            (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0U) != 0;
}

static bool is_missing(const WCHAR *path) {
    if (GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES) {
        return false;
    }
    DWORD error = GetLastError();
    return (error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND) != 0;
}

// Writes the whole file and flushes it, as a game that does not want to lose a save does.
static bool write_file(const WCHAR *path, DWORD disposition, const void *data, DWORD size) {
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0, NULL, disposition, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0;
    bool done = (WriteFile(file, data, size, &written, NULL) != FALSE && written == size &&
                 FlushFileBuffers(file) != FALSE) != 0;
    DWORD error = GetLastError();
    bool closed = CloseHandle(file) != FALSE;
    if (!done) {
        SetLastError(error);
    }
    return (done && closed) != 0;
}

static bool write_text(const WCHAR *path, const char *text) {
    return write_file(path, CREATE_ALWAYS, text, (DWORD)strlen(text));
}

// Whether the file holds exactly this text.
static bool file_holds(const WCHAR *path, const char *text) {
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    char found[SMALL_FILE_BYTES];
    DWORD read = 0;
    bool done = ReadFile(file, found, sizeof found, &read, NULL) != FALSE;
    CloseHandle(file);
    return (done && read == strlen(text) && memcmp(found, text, read) == 0) != 0;
}

// Asks for one known folder without making it, as a game does.
static bool ask_known(enum known which, WCHAR out[PATH_CHARS]) {
    const KNOWNFOLDERID *ids[KNOWN_COUNT] = {
        &FOLDERID_RoamingAppData, &FOLDERID_LocalAppData, &FOLDERID_LocalAppDataLow,
        &FOLDERID_Documents,      &FOLDERID_SavedGames,   &FOLDERID_ProgramData,
    };
    PWSTR path = NULL;
    HRESULT result = SHGetKnownFolderPath(ids[which], KF_FLAG_DEFAULT, NULL, &path);
    out[0] = L'\0';
    if (SUCCEEDED(result) && path != NULL && wcslen(path) < PATH_CHARS) {
        memcpy(out, path, (wcslen(path) + 1U) * sizeof(WCHAR));
    }
    CoTaskMemFree(path);
    if (out[0] == L'\0') {
        SetLastError((DWORD)result);
        return false;
    }
    return true;
}

// The full path of the sandbox, which must be a folder on a drive, so that \\?\ can precede it.
static bool full_sandbox(const WCHAR *given, WCHAR out[PATH_CHARS]) {
    DWORD length = GetFullPathNameW(given, PATH_CHARS, out, NULL);
    return (length > 2U && length < PATH_CHARS && out[1] == L':' && is_folder(out)) != 0;
}

// Fills s_places. A sandbox that cannot be used ends the run before anything is written, so that
// no file meant for it reaches a real folder.
static bool find_places(struct pp_test_run *run, const WCHAR *sandbox) {
    WCHAR root[PATH_CHARS] = L"";
    if (sandbox != NULL &&
        !pp_test_check(run, full_sandbox(sandbox, root), "the sandbox is a folder on a drive")) {
        return false;
    }
    bool found = true;
    for (int which = 0; which < KNOWN_COUNT; which++) {
        if (!check_call(run, ask_known((enum known)which, s_places.known[which]),
                        s_known_names[which])) {
            found = false;
        }
        WCHAR *target = s_places.target[which];
        if (sandbox == NULL) {
            memcpy(target, s_places.known[which], sizeof s_places.known[which]);
        } else if (!join(target, root, s_known_subfolders[which]) ||
                   (CreateDirectoryW(target, NULL) == FALSE &&
                    GetLastError() != ERROR_ALREADY_EXISTS)) {
            check_call(run, false, "a folder of the sandbox");
            found = false;
        }
    }
    return found;
}

// The row "folders": one known folder takes a subfolder and a file, and both go again.
static void check_one_folder(struct pp_test_run *run, int which) {
    pp_test_check(run, is_folder(s_places.known[which]), "the known folder exists");
    WCHAR folder[PATH_CHARS];
    WCHAR name[64];
    WCHAR file[PATH_CHARS];
    if (swprintf(name, 64, L"probe-%lu.dat", GetCurrentProcessId()) < 0 ||
        !join(folder, s_places.target[which], L"Paneport Tests") || !join(file, folder, name)) {
        pp_test_check(run, false, "the path of a probe fits");
        return;
    }
    bool made = CreateDirectoryW(folder, NULL) != FALSE;
    DWORD error = GetLastError();
    // The counter keeps its file in the folder of LocalLow from one run to the next, and a run that
    // was ended in the middle can have left any of them.
    bool kept = error == ERROR_ALREADY_EXISTS;
    if (!check_code(run, (made || kept) != 0, error, "a new folder Paneport Tests")) {
        return;
    }
    if (check_call(run, write_file(file, CREATE_ALWAYS, "probe", 5), "a new file in the folder")) {
        pp_test_check(run, file_holds(file, "probe"), "the file reads back");
        check_call(run, DeleteFileW(file) != FALSE, "the file goes");
    }
    if (made) {
        check_call(run, RemoveDirectoryW(folder) != FALSE, "the folder goes");
    }
}

// Whether the variable names this folder.
static bool variable_names(const WCHAR *variable, const WCHAR *folder) {
    WCHAR value[PATH_CHARS];
    DWORD length = GetEnvironmentVariableW(variable, value, PATH_CHARS);
    return (length > 0U && length < PATH_CHARS && _wcsicmp(value, folder) == 0) != 0;
}

static bool profile_holds_roaming(void) {
    WCHAR profile[PATH_CHARS];
    DWORD length = GetEnvironmentVariableW(L"USERPROFILE", profile, PATH_CHARS);
    const WCHAR *roaming = s_places.known[KNOWN_ROAMING];
    return (length > 0U && length < PATH_CHARS && wcslen(roaming) > length &&
            _wcsnicmp(roaming, profile, length) == 0 && roaming[length] == L'\\') != 0;
}

static void row_folders(struct pp_test_run *run, const WCHAR *unused, bool skip_registry) {
    (void)unused;
    (void)skip_registry;
    for (int which = 0; which < KNOWN_COUNT; which++) {
        unsigned failures = run->failures;
        check_one_folder(run, which);
        if (run->failures != failures) {
            pp_test_line(run, "saves: the failed checks above are of %s", s_known_names[which]);
        }
    }
    pp_test_check(run, variable_names(L"APPDATA", s_places.known[KNOWN_ROAMING]),
                  "APPDATA names the Roaming folder");
    pp_test_check(run, variable_names(L"LOCALAPPDATA", s_places.known[KNOWN_LOCAL]),
                  "LOCALAPPDATA names the Local folder");
    pp_test_check(run, variable_names(L"ProgramData", s_places.known[KNOWN_PROGRAM_DATA]),
                  "ProgramData names the ProgramData folder");
    pp_test_check(run, profile_holds_roaming(), "USERPROFILE is a parent of the Roaming folder");
}

// The paths of the row "replace".
struct save_paths {
    WCHAR save[PATH_CHARS];
    WCHAR temporary[PATH_CHARS];
    WCHAR backup[PATH_CHARS];
};

static void replace_with_backup(struct pp_test_run *run, const struct save_paths *paths) {
    if (check_call(
            run,
            (write_text(paths->save, "save one") && write_text(paths->temporary, "save two")) != 0,
            "the old and the new save are written") &&
        check_call(
            run, ReplaceFileW(paths->save, paths->temporary, paths->backup, 0, NULL, NULL) != FALSE,
            "ReplaceFileW with a backup")) {
        pp_test_check(run, file_holds(paths->save, "save two"), "the save is the new one");
        pp_test_check(run, file_holds(paths->backup, "save one"), "the backup is the old save");
        pp_test_check(run, is_missing(paths->temporary), "the temporary file is gone");
    }
}

static void replace_without_backup(struct pp_test_run *run, const struct save_paths *paths) {
    if (check_call(run, write_text(paths->temporary, "save three"), "a new save is written") &&
        check_call(run, ReplaceFileW(paths->save, paths->temporary, NULL, 0, NULL, NULL) != FALSE,
                   "ReplaceFileW without a backup")) {
        pp_test_check(run, file_holds(paths->save, "save three"), "the save is the third one");
        pp_test_check(run, is_missing(paths->temporary), "the temporary file is gone again");
    }
}

static void replace_by_move(struct pp_test_run *run, const struct save_paths *paths) {
    if (check_call(run, write_text(paths->temporary, "save four"), "a new save is written") &&
        check_call(run,
                   MoveFileExW(paths->temporary, paths->save,
                               MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH) != FALSE,
                   "MoveFileExW replaces the save")) {
        pp_test_check(run, file_holds(paths->save, "save four"), "the save is the moved one");
        pp_test_check(run, is_missing(paths->temporary), "the moved file left its name");
    }
    if (check_call(run, write_text(paths->temporary, "save five"), "a new save is written")) {
        check_refused(run, MoveFileExW(paths->temporary, paths->save, 0) != FALSE,
                      ERROR_ALREADY_EXISTS, "MoveFileExW without the flag refuses");
        pp_test_check(run, file_holds(paths->save, "save four"), "the save stays");
    }
}

static void row_replace(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    struct save_paths paths;
    if (!join(paths.save, folder, L"save.dat") || !join(paths.temporary, folder, L"save.tmp") ||
        !join(paths.backup, folder, L"save.bak")) {
        pp_test_check(run, false, "the paths of the saves fit");
        return;
    }
    replace_with_backup(run, &paths);
    replace_without_backup(run, &paths);
    replace_by_move(run, &paths);
    DeleteFileW(paths.save);
    DeleteFileW(paths.temporary);
    DeleteFileW(paths.backup);
}

static HANDLE open_existing(const WCHAR *path, DWORD access, DWORD share) {
    return CreateFileW(path, access, share, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
}

static void close_if_open(HANDLE file) {
    if (file != INVALID_HANDLE_VALUE) {
        CloseHandle(file);
    }
}

static void share_nothing(struct pp_test_run *run, const WCHAR *path) {
    HANDLE first = open_existing(path, GENERIC_READ | GENERIC_WRITE, 0);
    if (!check_call(run, first != INVALID_HANDLE_VALUE, "an open without sharing")) {
        return;
    }
    HANDLE second = open_existing(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE);
    check_refused(run, second != INVALID_HANDLE_VALUE, ERROR_SHARING_VIOLATION,
                  "a second open is a sharing violation");
    close_if_open(second);
    check_refused(run, DeleteFileW(path) != FALSE, ERROR_SHARING_VIOLATION,
                  "a delete is a sharing violation");
    CloseHandle(first);
    second = open_existing(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE);
    check_call(run, second != INVALID_HANDLE_VALUE, "an open works after the close");
    close_if_open(second);
    check_call(run, DeleteFileW(path) != FALSE, "a delete works after the close");
}

static void share_reading(struct pp_test_run *run, const WCHAR *path) {
    HANDLE first = open_existing(path, GENERIC_READ, FILE_SHARE_READ);
    if (!check_call(run, first != INVALID_HANDLE_VALUE, "an open that shares reading")) {
        return;
    }
    HANDLE reader = open_existing(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE);
    if (check_call(run, reader != INVALID_HANDLE_VALUE, "a second one may open to read")) {
        char found[SMALL_FILE_BYTES];
        DWORD read = 0;
        check_call(run,
                   (ReadFile(reader, found, sizeof found, &read, NULL) != FALSE && read == 6U) != 0,
                   "the second one reads");
    }
    close_if_open(reader);
    HANDLE writer = open_existing(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE);
    check_refused(run, writer != INVALID_HANDLE_VALUE, ERROR_SHARING_VIOLATION,
                  "an open to write is a sharing violation");
    close_if_open(writer);
    CloseHandle(first);
}

static void row_sharing(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    WCHAR path[PATH_CHARS];
    if (!join(path, folder, L"shared.dat")) {
        pp_test_check(run, false, "the path of the shared file fits");
        return;
    }
    if (check_call(run, write_text(path, "shared"), "the file is written")) {
        share_nothing(run, path);
    }
    if (check_call(run, write_text(path, "shared"), "the file is written again")) {
        share_reading(run, path);
    }
    DeleteFileW(path);
}

// Reads 16 bytes at the offset.
static bool read_at(HANDLE file, DWORD offset) {
    LARGE_INTEGER position = {.QuadPart = offset};
    char bytes[16];
    DWORD read = 0;
    return (SetFilePointerEx(file, position, NULL, FILE_BEGIN) != FALSE &&
            ReadFile(file, bytes, sizeof bytes, &read, NULL) != FALSE && read == sizeof bytes) != 0;
}

// An exclusive lock on the first part of the file.
static bool lock_part(HANDLE file, DWORD flags) {
    OVERLAPPED place = {0};
    return LockFileEx(file, LOCKFILE_EXCLUSIVE_LOCK | flags, 0, LOCK_BYTES, 0, &place) != FALSE;
}

static bool unlock_part(HANDLE file) {
    OVERLAPPED place = {0};
    return UnlockFileEx(file, 0, LOCK_BYTES, 0, &place) != FALSE;
}

// Whether another handle reads a locked part. Wine keeps locks for those who ask for one and lets
// every read through, so this is a line of its own and no check: the case expects what Wine does.
static void report_locked_read(struct pp_test_run *run, HANDLE other) {
    if (read_at(other, 0)) {
        pp_test_line(run, "saves: another handle reads a locked part");
        return;
    }
    DWORD error = GetLastError();
    if (check_code(run, error == ERROR_LOCK_VIOLATION, error,
                   "the read of a locked part fails as a lock violation")) {
        pp_test_line(run, "saves: another handle cannot read a locked part");
    }
}

static void check_locks(struct pp_test_run *run, HANDLE owner, HANDLE other) {
    if (!check_call(run, lock_part(owner, 0), "LockFileEx locks a part")) {
        return;
    }
    report_locked_read(run, other);
    check_call(run, read_at(other, LOCK_OTHER_OFFSET), "a read of another part works");
    bool locked = lock_part(other, LOCKFILE_FAIL_IMMEDIATELY);
    check_refused(run, locked, ERROR_LOCK_VIOLATION, "a second lock is a lock violation");
    if (locked) {
        unlock_part(other);
    }
    check_call(run, unlock_part(owner), "UnlockFileEx unlocks the part");
    check_call(run, read_at(other, 0), "a read works after the unlock");
    if (check_call(run, lock_part(other, LOCKFILE_FAIL_IMMEDIATELY),
                   "a lock works after the unlock")) {
        unlock_part(other);
    }
}

static void row_locks(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    static const unsigned char contents[LOCK_FILE_BYTES];
    WCHAR path[PATH_CHARS];
    if (!join(path, folder, L"locked.dat")) {
        pp_test_check(run, false, "the path of the locked file fits");
        return;
    }
    if (!check_call(run, write_file(path, CREATE_NEW, contents, LOCK_FILE_BYTES),
                    "the file is written")) {
        return;
    }
    DWORD share = FILE_SHARE_READ | FILE_SHARE_WRITE;
    HANDLE owner = open_existing(path, GENERIC_READ | GENERIC_WRITE, share);
    HANDLE other = open_existing(path, GENERIC_READ | GENERIC_WRITE, share);
    if (check_call(run, (owner != INVALID_HANDLE_VALUE && other != INVALID_HANDLE_VALUE) != 0,
                   "two handles open the file")) {
        check_locks(run, owner, other);
    }
    close_if_open(owner);
    close_if_open(other);
    check_call(run, DeleteFileW(path) != FALSE, "the file goes");
}

// The folders of the row "long path".
struct deep {
    WCHAR path[PATH_CHARS];
    // The length of the path before each folder that was made.
    size_t lengths[LONG_PATH_LEVELS_MAX];
    size_t levels;
};

// Makes folders below each other until a file name of this length brings the path to
// LONG_PATH_CHARS.
static bool make_deep(struct deep *deep, size_t name_length) {
    while (wcslen(deep->path) + name_length < LONG_PATH_CHARS) {
        size_t used = wcslen(deep->path);
        WCHAR segment[64];
        if (deep->levels >= LONG_PATH_LEVELS_MAX || used + 64U >= PATH_CHARS ||
            swprintf(segment, 64, L"\\a folder of a long path, %02u", (unsigned)deep->levels) < 0) {
            return false;
        }
        memcpy(deep->path + used, segment, (wcslen(segment) + 1U) * sizeof(WCHAR));
        if (CreateDirectoryW(deep->path, NULL) == FALSE) {
            deep->path[used] = L'\0';
            return false;
        }
        deep->lengths[deep->levels] = used;
        deep->levels++;
    }
    return true;
}

// Whether a search for the path finds the file of that name.
static bool finds(const WCHAR *path, const WCHAR *name) {
    WIN32_FIND_DATAW entry;
    HANDLE search = FindFirstFileW(path, &entry);
    if (search == INVALID_HANDLE_VALUE) {
        return false;
    }
    FindClose(search);
    return wcscmp(entry.cFileName, name) == 0;
}

static void use_long_file(struct pp_test_run *run, const struct deep *deep, const WCHAR *name) {
    WCHAR file[PATH_CHARS];
    if (!join(file, deep->path, name)) {
        pp_test_check(run, false, "the long path fits");
        return;
    }
    pp_test_check(run, wcslen(file) >= LONG_PATH_CHARS, "the path has 300 characters");
    if (!check_call(run, write_file(file, CREATE_NEW, "deep", 4), "a file at the end is written")) {
        return;
    }
    check_call(run, finds(file, name), "FindFirstFileW finds the file");
    pp_test_check(run, file_holds(file, "deep"), "the file reads back");
    check_call(run, DeleteFileW(file) != FALSE, "the file goes");
}

static void row_long_path(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    static const WCHAR name[] = L"a save at the end.dat";
    static struct deep deep;
    deep.levels = 0;
    if (swprintf(deep.path, PATH_CHARS, L"\\\\?\\%ls", folder) < 0) {
        pp_test_check(run, false, "the path with its prefix fits");
        return;
    }
    if (check_call(run, make_deep(&deep, wcslen(name)), "the folders are made")) {
        use_long_file(run, &deep, name);
    }
    while (deep.levels > 0U) {
        if (!check_call(run, RemoveDirectoryW(deep.path) != FALSE, "a folder goes")) {
            break;
        }
        deep.levels--;
        deep.path[deep.lengths[deep.levels]] = L'\0';
    }
}

static void row_free_space(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    ULARGE_INTEGER available = {.QuadPart = 0};
    ULARGE_INTEGER total = {.QuadPart = 0};
    ULARGE_INTEGER unused = {.QuadPart = 0};
    if (!check_call(run, GetDiskFreeSpaceExW(folder, &available, &total, &unused) != FALSE,
                    "GetDiskFreeSpaceExW")) {
        return;
    }
    pp_test_check(run, available.QuadPart > 0U, "some space is free");
    pp_test_check(run,
                  (available.QuadPart <= total.QuadPart && unused.QuadPart <= total.QuadPart) != 0,
                  "no more is free than the disk has");
    pp_test_check(run, total.QuadPart >= DISK_BYTES_MIN, "the disk has at least 1 GiB");
}

// What the file of the row "mapping" holds at the offset after the change.
static unsigned char mapped_byte(size_t offset) {
    // The first and the last bytes, and a run across the end of the first 64 KiB.
    if (offset < 16U || offset >= MAPPED_BYTES - 16U || (offset >= 65528U && offset < 65544U)) {
        return (unsigned char)(0x80U | (offset & 0x3FU));
    }
    if (offset < MAPPED_FIRST_BYTES) {
        return 'a';
    }
    return 0;
}

static bool change_mapped(struct pp_test_run *run, HANDLE file) {
    LARGE_INTEGER size = {.QuadPart = MAPPED_BYTES};
    if (!check_call(run,
                    (SetFilePointerEx(file, size, NULL, FILE_BEGIN) != FALSE &&
                     SetEndOfFile(file) != FALSE) != 0,
                    "the file is made larger")) {
        return false;
    }
    HANDLE mapping = CreateFileMappingW(file, NULL, PAGE_READWRITE, 0, 0, NULL);
    if (!check_call(run, mapping != NULL, "a mapping of the file")) {
        return false;
    }
    unsigned char *view = MapViewOfFile(mapping, FILE_MAP_WRITE, 0, 0, 0);
    bool mapped = check_call(run, view != NULL, "a view for writing");
    if (mapped) {
        for (size_t offset = 0; offset < MAPPED_BYTES; offset++) {
            if (mapped_byte(offset) >= 0x80U) {
                view[offset] = mapped_byte(offset);
            }
        }
        check_call(run, FlushViewOfFile(view, 0) != FALSE, "FlushViewOfFile");
        check_call(run, FlushFileBuffers(file) != FALSE, "FlushFileBuffers");
        check_call(run, UnmapViewOfFile(view) != FALSE, "the view is unmapped");
    }
    CloseHandle(mapping);
    return mapped;
}

// Whether ReadFile gives the file as the mapping left it.
static bool reads_changes(HANDLE file) {
    static unsigned char found[MAPPED_BYTES];
    LARGE_INTEGER start = {.QuadPart = 0};
    LARGE_INTEGER size = {.QuadPart = 0};
    DWORD read = 0;
    if (GetFileSizeEx(file, &size) == FALSE || size.QuadPart != MAPPED_BYTES ||
        SetFilePointerEx(file, start, NULL, FILE_BEGIN) == FALSE ||
        ReadFile(file, found, MAPPED_BYTES, &read, NULL) == FALSE || read != MAPPED_BYTES) {
        return false;
    }
    for (size_t offset = 0; offset < MAPPED_BYTES; offset++) {
        if (found[offset] != mapped_byte(offset)) {
            return false;
        }
    }
    return true;
}

static void row_mapping(struct pp_test_run *run, const WCHAR *folder, bool skip_registry) {
    (void)skip_registry;
    WCHAR path[PATH_CHARS];
    char first[MAPPED_FIRST_BYTES];
    memset(first, 'a', sizeof first);
    if (!join(path, folder, L"mapped.dat") ||
        !check_call(run, write_file(path, CREATE_NEW, first, MAPPED_FIRST_BYTES),
                    "the file is written")) {
        pp_test_check(run, false, "there is a file to map");
        return;
    }
    HANDLE file = open_existing(path, GENERIC_READ | GENERIC_WRITE, 0);
    if (check_call(run, file != INVALID_HANDLE_VALUE, "the file opens")) {
        if (change_mapped(run, file)) {
            pp_test_check(run, reads_changes(file), "ReadFile gives the changed bytes");
        }
        CloseHandle(file);
    }
    check_call(run, DeleteFileW(path) != FALSE, "the file goes");
}

// What one of the four places of the counter holds.
struct held {
    enum {
        HELD_NOTHING,
        HELD_NUMBER,
        HELD_OTHER,
    } state;
    DWORD number;
};

enum { PLACE_FILE, PLACE_DWORD, PLACE_BINARY, PLACE_STRING, PLACE_COUNT };

static const char *const s_place_names[PLACE_COUNT] = {
    "the file",
    "the REG_DWORD",
    "the REG_BINARY",
    "the REG_SZ",
};

// The paths of the counter's folder, file and temporary file.
struct counter_paths {
    WCHAR folder[PATH_CHARS];
    WCHAR file[PATH_CHARS];
    WCHAR temporary[PATH_CHARS];
};

static bool counter_paths(struct counter_paths *paths) {
    return (join(paths->folder, s_places.target[KNOWN_LOCAL_LOW], L"Paneport Tests") &&
            join(paths->file, paths->folder, L"counter.txt") &&
            join(paths->temporary, paths->folder, L"counter.tmp")) != 0;
}

// The number that the text spells in decimal digits, and nothing else.
static struct held number_of(const char *text, size_t length) {
    struct held held = {HELD_OTHER, 0U};
    if (length == 0U || length > COUNTER_DIGITS_MAX) {
        return held;
    }
    for (size_t index = 0; index < length; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return held;
        }
        held.number = (held.number * 10U) + (DWORD)(text[index] - '0');
    }
    held.state = HELD_NUMBER;
    return held;
}

static struct held read_counter_file(const WCHAR *path) {
    struct held held = {HELD_NOTHING, 0U};
    HANDLE file = open_existing(path, GENERIC_READ, FILE_SHARE_READ);
    if (file == INVALID_HANDLE_VALUE) {
        if (!is_missing(path)) {
            held.state = HELD_OTHER;
        }
        return held;
    }
    char text[SMALL_FILE_BYTES];
    DWORD read = 0;
    if (ReadFile(file, text, sizeof text, &read, NULL) == FALSE) {
        read = 0;
    }
    CloseHandle(file);
    return number_of(text, read);
}

// The bytes of the REG_BINARY: the number in the first four, and after them what it determines.
static void counter_bytes(DWORD number, unsigned char bytes[COUNTER_BYTES]) {
    for (size_t index = 0; index < COUNTER_BYTES; index++) {
        bytes[index] =
            (unsigned char)(((number * 31U) + ((DWORD)index * 7U) + ((DWORD)index >> 8U)) & 0xFFU);
    }
    memcpy(bytes, &number, sizeof number);
}

// What the value holds, read into data: its size in bytes, or 0 and the state of held when there
// is no value of this type.
static DWORD read_value(HKEY key, const WCHAR *name, DWORD wanted, void *data, DWORD room,
                        struct held *held) {
    DWORD type = 0;
    DWORD size = room;
    LSTATUS status = RegQueryValueExW(key, name, NULL, &type, data, &size);
    held->state = status == ERROR_FILE_NOT_FOUND ? HELD_NOTHING : HELD_OTHER;
    held->number = 0U;
    if (status != ERROR_SUCCESS || type != wanted) {
        return 0U;
    }
    return size;
}

static struct held read_dword(HKEY key) {
    struct held held;
    DWORD number = 0;
    if (read_value(key, COUNTER_DWORD, REG_DWORD, &number, sizeof number, &held) == sizeof number) {
        held.state = HELD_NUMBER;
        held.number = number;
    }
    return held;
}

static struct held read_binary(HKEY key) {
    struct held held;
    unsigned char found[COUNTER_BYTES];
    unsigned char expected[COUNTER_BYTES];
    if (read_value(key, COUNTER_BINARY, REG_BINARY, found, sizeof found, &held) == sizeof found) {
        DWORD number = 0;
        memcpy(&number, found, sizeof number);
        counter_bytes(number, expected);
        if (memcmp(found, expected, sizeof found) == 0) {
            held.state = HELD_NUMBER;
            held.number = number;
        }
    }
    return held;
}

static struct held read_string(HKEY key) {
    struct held held;
    WCHAR text[SMALL_FILE_BYTES];
    DWORD size = read_value(key, COUNTER_STRING, REG_SZ, text, sizeof text, &held);
    size_t chars = size / sizeof(WCHAR);
    // A REG_SZ keeps its terminating zero.
    if (chars < 2U || chars > COUNTER_DIGITS_MAX + 1U || text[chars - 1U] != L'\0') {
        return held;
    }
    char narrow[SMALL_FILE_BYTES];
    for (size_t index = 0; index + 1U < chars; index++) {
        narrow[index] = text[index] < 128 ? (char)text[index] : '?';
    }
    return number_of(narrow, chars - 1U);
}

static void read_counter_key(struct pp_test_run *run, struct held held[PLACE_COUNT]) {
    HKEY key = NULL;
    LSTATUS status = RegOpenKeyExW(HKEY_CURRENT_USER, COUNTER_KEY, 0, KEY_QUERY_VALUE, &key);
    if (status == ERROR_FILE_NOT_FOUND) {
        return;
    }
    if (!check_code(run, status == ERROR_SUCCESS, (DWORD)status, "the key opens")) {
        return;
    }
    held[PLACE_DWORD] = read_dword(key);
    held[PLACE_BINARY] = read_binary(key);
    held[PLACE_STRING] = read_string(key);
    RegCloseKey(key);
}

// Whether all places hold the same number, or all hold nothing, which is the first run.
static bool agree(const struct held held[PLACE_COUNT]) {
    for (int place = 0; place < PLACE_COUNT; place++) {
        if (held[place].state == HELD_OTHER || held[place].state != held[0].state ||
            held[place].number != held[0].number) {
            return false;
        }
    }
    return true;
}

static void report_places(struct pp_test_run *run, const struct held held[PLACE_COUNT]) {
    for (int place = 0; place < PLACE_COUNT; place++) {
        if (held[place].state == HELD_NUMBER) {
            pp_test_line(run, "saves: counter: %s holds %lu", s_place_names[place],
                         held[place].number);
        } else {
            pp_test_line(run, "saves: counter: %s holds %s", s_place_names[place],
                         held[place].state == HELD_NOTHING ? "nothing" : "no number");
        }
    }
}

// Writes a temporary file and puts it in the place of the old one.
static void write_counter_file(struct pp_test_run *run, const struct counter_paths *paths,
                               DWORD number) {
    char text[16];
    if (snprintf(text, sizeof text, "%lu", number) < 0 ||
        !check_call(run,
                    (CreateDirectoryW(paths->folder, NULL) != FALSE ||
                     GetLastError() == ERROR_ALREADY_EXISTS) != 0,
                    "the counter's folder is there") ||
        !check_call(run, write_text(paths->temporary, text), "the temporary file is written")) {
        return;
    }
    if (is_missing(paths->file)) {
        check_call(run, MoveFileExW(paths->temporary, paths->file, MOVEFILE_WRITE_THROUGH) != FALSE,
                   "the first counter file takes its name");
    } else {
        check_call(run, ReplaceFileW(paths->file, paths->temporary, NULL, 0, NULL, NULL) != FALSE,
                   "the new counter file replaces the old one");
    }
}

static void set_value(struct pp_test_run *run, HKEY key, const WCHAR *name, DWORD type,
                      const void *data, DWORD size) {
    LSTATUS status = RegSetValueExW(key, name, 0, type, data, size);
    check_code(run, status == ERROR_SUCCESS, (DWORD)status, "a value of the key is set");
}

static void write_counter_key(struct pp_test_run *run, DWORD number) {
    HKEY key = NULL;
    LSTATUS status = RegCreateKeyExW(HKEY_CURRENT_USER, COUNTER_KEY, 0, NULL, 0, KEY_SET_VALUE,
                                     NULL, &key, NULL);
    if (!check_code(run, status == ERROR_SUCCESS, (DWORD)status, "the key is made")) {
        return;
    }
    unsigned char bytes[COUNTER_BYTES];
    counter_bytes(number, bytes);
    set_value(run, key, COUNTER_DWORD, REG_DWORD, &number, sizeof number);
    set_value(run, key, COUNTER_BINARY, REG_BINARY, bytes, sizeof bytes);
    WCHAR text[16];
    if (swprintf(text, 16, L"%lu", number) >= 0) {
        size_t size = (wcslen(text) * sizeof(WCHAR)) + sizeof(WCHAR);
        set_value(run, key, COUNTER_STRING, REG_SZ, text, (DWORD)size);
    }
    RegCloseKey(key);
}

// Places that differ stay as they are, so that they can be looked at; "clean-up" starts anew.
static void row_counter(struct pp_test_run *run, const WCHAR *unused, bool skip_registry) {
    (void)unused;
    static struct counter_paths paths;
    if (!counter_paths(&paths)) {
        pp_test_check(run, false, "the counter's paths fit");
        return;
    }
    struct held held[PLACE_COUNT] = {{HELD_NOTHING, 0U}};
    unsigned failures = run->failures;
    held[PLACE_FILE] = read_counter_file(paths.file);
    read_counter_key(run, held);
    if (!pp_test_check(run, agree(held), "the file and the key hold the same number")) {
        report_places(run, held);
        return;
    }
    DWORD next = held[PLACE_FILE].number + 1U;
    write_counter_file(run, &paths, next);
    if (!skip_registry) {
        write_counter_key(run, next);
    }
    if (run->failures == failures) {
        pp_test_line(run, "saves: the counter is %lu", next);
    }
}

// One row. A row with a folder of its own gets an empty one, which has to be empty again after it.
struct row {
    const char *name;
    void (*check)(struct pp_test_run *run, const WCHAR *folder, bool skip_registry);
    bool own_folder;
};

static const struct row s_rows[] = {
    {"folders", row_folders, false},    {"replace", row_replace, true},
    {"sharing", row_sharing, true},     {"locks", row_locks, true},
    {"long path", row_long_path, true}, {"free space", row_free_space, true},
    {"mapping", row_mapping, true},     {"counter", row_counter, false},
};

#define ROW_COUNT (sizeof s_rows / sizeof s_rows[0])

// A folder of a row's own has the time in its name too. A run that was ended in the middle leaves
// it, and a program of a later session can have the same process id.
static void run_row(struct pp_test_run *run, const struct row *row, bool skip_registry) {
    unsigned failures = run->failures;
    WCHAR name[64];
    WCHAR folder[PATH_CHARS] = L"";
    if (!row->own_folder) {
        row->check(run, folder, skip_registry);
    } else if (swprintf(name, 64, L"Paneport Tests saves-%lu-%lu", GetCurrentProcessId(),
                        GetTickCount()) >= 0 &&
               join(folder, s_places.target[KNOWN_ROAMING], name) &&
               check_call(run, CreateDirectoryW(folder, NULL) != FALSE, "the row's folder")) {
        row->check(run, folder, skip_registry);
        check_call(run, RemoveDirectoryW(folder) != FALSE, "the row's folder goes");
    } else {
        pp_test_check(run, false, "the row has a folder");
    }
    pp_test_line(run, "saves: %s: %s", row->name, pp_test_verdict(run->failures == failures));
}

static void clean_up(struct pp_test_run *run) {
    unsigned failures = run->failures;
    static struct counter_paths paths;
    if (counter_paths(&paths)) {
        check_call(run, (DeleteFileW(paths.file) != FALSE || is_missing(paths.file)) != 0,
                   "the counter's file goes");
        check_call(run, (DeleteFileW(paths.temporary) != FALSE || is_missing(paths.temporary)) != 0,
                   "the counter's temporary file goes");
        check_call(run, (RemoveDirectoryW(paths.folder) != FALSE || is_missing(paths.folder)) != 0,
                   "the counter's folder goes");
    } else {
        pp_test_check(run, false, "the counter's paths fit");
    }
    LSTATUS status = RegDeleteKeyW(HKEY_CURRENT_USER, COUNTER_KEY);
    check_code(run, (status == ERROR_SUCCESS || status == ERROR_FILE_NOT_FOUND) != 0, (DWORD)status,
               "the counter's key goes");
    pp_test_line(run, "saves: clean-up: %s", pp_test_verdict(run->failures == failures));
}

// The text with a question mark for each character outside ASCII.
static void narrow_ascii(char *out, size_t room, const WCHAR *text) {
    size_t index = 0;
    while (index + 1U < room && text[index] != L'\0') {
        out[index] = text[index] < 128 ? (char)text[index] : '?';
        index++;
    }
    out[index] = '\0';
}

static void report_locale(struct pp_test_run *run) {
    pp_test_line(run, "region: code page %u, OEM code page %u", GetACP(), GetOEMCP());
    WCHAR locale[LOCALE_NAME_MAX_LENGTH] = L"";
    char narrow[LOCALE_NAME_MAX_LENGTH];
    check_call(run, GetUserDefaultLocaleName(locale, LOCALE_NAME_MAX_LENGTH) > 0,
               "GetUserDefaultLocaleName");
    narrow_ascii(narrow, sizeof narrow, locale);
    pp_test_line(run, "region: locale %s, language 0x%04x", narrow,
                 (unsigned)GetUserDefaultUILanguage());
}

// The zone of Windows and the one of the C library, which reads the variable TZ too. Its form
// there is a name of three letters and a number of hours, so that a name such as Asia/Tokyo gives
// 0 minutes, as with the library of Windows: a session that hands TZ over changes the local time
// of the programs that ask the C library.
static void report_time_zone(struct pp_test_run *run) {
    DYNAMIC_TIME_ZONE_INFORMATION zone = {0};
    check_call(run, GetDynamicTimeZoneInformation(&zone) != TIME_ZONE_ID_INVALID,
               "GetDynamicTimeZoneInformation");
    char key[128];
    narrow_ascii(key, sizeof key, zone.TimeZoneKeyName);
    pp_test_line(run, "region: time zone \"%s\", bias %ld minutes", key, zone.Bias);
    _tzset();
    long seconds = 0;
    pp_test_check(run, _get_timezone(&seconds) == 0, "_get_timezone");
    pp_test_line(run, "region: bias of the C library: %ld minutes", seconds / 60);
}

// A word of the language of a code page, for the name of a file.
struct code_page_word {
    UINT code_page;
    WCHAR word[4];
};

static const struct code_page_word s_code_page_words[] = {
    // "save" in katakana.
    {932U, {0x30BB, 0x30FC, 0x30D6}},
    // "save file" in simplified Chinese.
    {936U, {0x5B58, 0x6863}},
    // Three umlauts.
    {1252U, {0x00E4, 0x00F6, 0x00FC}},
};

// The text in the ANSI code page, or false when a character is not in it.
static bool to_ansi(const WCHAR *text, char *out, int room) {
    BOOL defaulted = FALSE;
    int length =
        WideCharToMultiByte(CP_ACP, WC_NO_BEST_FIT_CHARS, text, -1, out, room, NULL, &defaulted);
    return (length > 0 && defaulted == FALSE) != 0;
}

// Whether the ANSI search finds the file under its ANSI name.
static bool finds_ansi(const char *path, const char *name) {
    WIN32_FIND_DATAA entry;
    HANDLE search = FindFirstFileA(path, &entry);
    if (search == INVALID_HANDLE_VALUE) {
        return false;
    }
    FindClose(search);
    return strcmp(entry.cFileName, name) == 0;
}

static void use_named_file(struct pp_test_run *run, const WCHAR *folder, const WCHAR *name) {
    WCHAR path[PATH_CHARS];
    static char narrow_path[PATH_CHARS * 2U];
    char narrow_name[64];
    if (!join(path, folder, name) || !to_ansi(path, narrow_path, (int)sizeof narrow_path) ||
        !to_ansi(name, narrow_name, (int)sizeof narrow_name)) {
        pp_test_check(run, false, "the path has a form in the code page");
        return;
    }
    HANDLE file = CreateFileA(narrow_path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (!check_call(run, file != INVALID_HANDLE_VALUE, "CreateFileA makes the file")) {
        return;
    }
    CloseHandle(file);
    check_call(run, finds(path, name), "FindFirstFileW finds the Unicode name");
    check_call(run, finds_ansi(narrow_path, narrow_name), "FindFirstFileA finds the ANSI name");
    check_call(run, (DeleteFileW(path) != FALSE || DeleteFileA(narrow_path) != FALSE) != 0,
               "the file goes");
}

static void report_named_file(struct pp_test_run *run, const WCHAR *folder) {
    UINT code_page = GetACP();
    for (size_t index = 0; index < sizeof s_code_page_words / sizeof s_code_page_words[0];
         index++) {
        if (s_code_page_words[index].code_page == code_page) {
            unsigned failures = run->failures;
            WCHAR name[32];
            if (swprintf(name, 32, L"Paneport %ls.dat", s_code_page_words[index].word) >= 0) {
                use_named_file(run, folder, name);
            } else {
                pp_test_check(run, false, "the name of the file fits");
            }
            pp_test_line(run, "region: a file named in the code page: %s",
                         pp_test_verdict(run->failures == failures));
            return;
        }
    }
    pp_test_line(run, "region: a file named in the code page: no name for code page %u", code_page);
}

// The folder for temporary files, or in a sandbox the sandbox itself. The program's own folder
// would not do: that of the app's test programs cannot be written to.
static bool region_folder(const WCHAR *sandbox, WCHAR folder[PATH_CHARS]) {
    if (sandbox != NULL) {
        return full_sandbox(sandbox, folder);
    }
    DWORD length = GetTempPathW(PATH_CHARS, folder);
    if (length == 0U || length >= PATH_CHARS) {
        return false;
    }
    // The path ends in a backslash, which join adds itself.
    if (folder[length - 1U] == L'\\') {
        folder[length - 1U] = L'\0';
    }
    return true;
}

static void report_region(struct pp_test_run *run, const WCHAR *sandbox) {
    report_locale(run);
    report_time_zone(run);
    WCHAR folder[PATH_CHARS];
    if (check_call(run, region_folder(sandbox, folder), "there is a folder for the file")) {
        report_named_file(run, folder);
    }
}

static bool under_wine(void) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// Opens a web address as a game's button for its website does. The caller has made sure that this
// is Wine: on Windows it would open the browser of the PC's owner.
static void open_address(struct pp_test_run *run) {
    HRESULT apartment = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    SHELLEXECUTEINFOW info = {0};
    info.cbSize = sizeof info;
    info.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_FLAG_NO_UI;
    info.lpFile = L"https://example.com/";
    info.nShow = SW_SHOWNORMAL;
    if (ShellExecuteExW(&info) != FALSE) {
        pp_test_line(run, "saves: the web address: the call worked");
    } else {
        pp_test_line(run, "saves: the web address: the call failed, error %lu", GetLastError());
    }
    if (info.hProcess == NULL) {
        pp_test_line(run, "saves: the web address: there is no process");
    } else {
        DWORD code = 0;
        if (check_call(run,
                       (WaitForSingleObject(info.hProcess, BROWSER_LIMIT_MS) == WAIT_OBJECT_0 &&
                        GetExitCodeProcess(info.hProcess, &code) != FALSE) != 0,
                       "the process of the address ends")) {
            pp_test_line(run, "saves: the web address: its process ended with %lu", code);
        }
        CloseHandle(info.hProcess);
    }
    if (SUCCEEDED(apartment)) {
        CoUninitialize();
    }
}

// Takes one argument that is not the value of another, or returns false for an unknown one.
static bool take_argument(struct options *options, const WCHAR *argument) {
    if (wcscmp(argument, L"--skip-registry") == 0) {
        options->skip_registry = true;
    } else if (wcscmp(argument, L"region") == 0) {
        options->region = true;
    } else if (wcscmp(argument, L"open-address") == 0) {
        options->open_address = true;
    } else if (wcscmp(argument, L"clean-up") == 0) {
        options->clean_up = true;
    } else {
        for (size_t row = 0; row < ROW_COUNT; row++) {
            char narrow[32];
            narrow_ascii(narrow, sizeof narrow, argument);
            if (strcmp(narrow, s_rows[row].name) == 0) {
                options->rows |= 1U << row;
                return true;
            }
        }
        return false;
    }
    return true;
}

// Reads the command line. Anything unknown ends the run before it does anything, so that a
// mistyped "--sandbox" never leads to the real folders.
static bool read_options(struct options *options, int argc, WCHAR *const *argv) {
    for (int index = 1; index < argc; index++) {
        if (wcscmp(argv[index], L"--sandbox") == 0) {
            if (index + 1 >= argc) {
                return false;
            }
            index++;
            options->sandbox = argv[index];
        } else if (!take_argument(options, argv[index])) {
            return false;
        }
    }
    int modes = (int)options->region + (int)options->open_address + (int)options->clean_up +
                (int)(options->rows != 0U);
    return modes <= 1;
}

static void run_rows(struct pp_test_run *run, const struct options *options) {
    for (size_t row = 0; row < ROW_COUNT; row++) {
        if (options->rows == 0U || (options->rows & (1U << row)) != 0U) {
            run_row(run, &s_rows[row], options->skip_registry);
        }
    }
}

int main(void) {
    struct pp_test_run run = {"saves", 0U, false};
    int argc = 0;
    WCHAR **argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    struct options options = {0};
    if (!pp_test_check(&run, (argv != NULL && read_options(&options, argc, argv)) != 0,
                       "the arguments are known ones")) {
        return pp_test_finish(&run, 0);
    }
    if (options.open_address) {
        if (!under_wine()) {
            pp_test_line(&run, "saves: not under Wine, so nothing is opened");
            return EXIT_NOT_WINE;
        }
        open_address(&run);
    } else if (options.region) {
        report_region(&run, options.sandbox);
    } else if (find_places(&run, options.sandbox)) {
        if (options.clean_up) {
            clean_up(&run);
        } else {
            run_rows(&run, &options);
        }
    }
    LocalFree((void *)argv);
    return pp_test_finish(&run, 0);
}
