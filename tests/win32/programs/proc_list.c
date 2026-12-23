// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_list.exe, the program of the case list_beside (S8.1.3, docs/design/pseudo-processes.md
// section 6): two processes list folders at the same time, each its own, and each must find
// exactly what is in its own.
//
//   proc_list.exe beside
//
// Where both processes run in one Unix process, they share its one current folder. A listing that
// changed that folder would look for the files of one process in the folder of the other. So the
// two folders have half of their file names in common, with sizes that tell whose file it is, and
// the other half of the names is in one folder only: a mix-up shows as a wrong size, a missing
// name or a name that should not be there. One file of each folder is hidden, because Wine keeps
// that in an extended attribute, which it reads in another way than the size.
//
// The child lists its folder ROUNDS times and reports through its exit code and its page. The
// parent lists its own until the child has ended, so that every round of the child has the
// parent's beside it. The files are made before the child starts and deleted at the end.

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_list"

// How many files a folder has, and how often the child lists its own.
#define FILES 32U
#define ROUNDS 500U

// The parent must have listed its folder at least this often beside the child.
#define PARENT_ROUNDS 20U

#define PATH_CAPACITY 512U

// The two folders. The size of the file with the index i is the folder's base plus i bytes.
enum owner {
    OWNER_PARENT,
    OWNER_CHILD,
};

#define PARENT_SIZE 1U
#define CHILD_SIZE 1001U

// The file that is hidden.
#define HIDDEN_FILE 2U

// What a listing found wrong first, for the lines of a failure. It is a string constant, or NULL
// while all is right.
struct listing {
    enum owner owner;
    wchar_t folder[PATH_CAPACITY];
    unsigned rounds;
    const char *wrong;
};

// What the child writes to its page: its rounds, which the parent prints when one was wrong.
struct report {
    LONG rounds;
    char wrong[80];
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- the folders ----

static unsigned file_size(enum owner owner, unsigned index) {
    return (owner == OWNER_PARENT ? PARENT_SIZE : CHILD_SIZE) + index;
}

// The name of a file: the even ones are in both folders, and the odd ones only in their owner's.
static void file_name(wchar_t *name, size_t capacity, enum owner owner, unsigned index) {
    const wchar_t *kind = owner == OWNER_PARENT ? L"parent" : L"child";
    if (swprintf(name, capacity, L"%ls-%02u.bin", index % 2U == 0U ? L"both" : kind, index) < 0) {
        name[0] = L'\0';
    }
}

// The folder of an owner in the folder of GetTempPathW. The parent's process id is in its name, so
// that no two runs meet.
static bool make_folder_path(struct listing *listing, enum owner owner, DWORD parent) {
    wchar_t temporary[MAX_PATH + 1];
    const DWORD length = GetTempPathW(MAX_PATH + 1, temporary);
    if (length == 0U || length > MAX_PATH) {
        return false;
    }
    listing->owner = owner;
    return swprintf(listing->folder, PATH_CAPACITY, L"%lspaneport-list-%lu-%ls", temporary, parent,
                    owner == OWNER_PARENT ? L"parent" : L"child") > 0;
}

static bool make_file_path(const struct listing *listing, wchar_t *path, const wchar_t *name) {
    return swprintf(path, PATH_CAPACITY, L"%ls\\%ls", listing->folder, name) > 0;
}

static bool make_file(const struct listing *listing, unsigned index) {
    wchar_t name[MAX_PATH];
    wchar_t path[PATH_CAPACITY];
    file_name(name, MAX_PATH, listing->owner, index);
    if (!make_file_path(listing, path, name)) {
        return false;
    }
    const DWORD attributes = index == HIDDEN_FILE ? FILE_ATTRIBUTE_HIDDEN : FILE_ATTRIBUTE_NORMAL;
    HANDLE file = CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_NEW, attributes, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    char bytes[CHILD_SIZE + FILES];
    memset(bytes, 'x', sizeof bytes);
    const DWORD size = file_size(listing->owner, index);
    DWORD written = 0U;
    const bool good =
        (WriteFile(file, bytes, size, &written, NULL) != FALSE && written == size) != 0;
    return (CloseHandle(file) != FALSE && good) != 0;
}

static bool make_folder(struct pp_test_run *run, struct listing *listing, enum owner owner) {
    if (!pp_test_check(run, make_folder_path(listing, owner, GetCurrentProcessId()),
                       "the folder's path is made") ||
        !pp_test_check(run, CreateDirectoryW(listing->folder, NULL) != FALSE,
                       "the folder is made")) {
        return false;
    }
    for (unsigned index = 0U; index < FILES; index++) {
        if (!pp_test_check(run, make_file(listing, index), "the folder's files are made")) {
            return false;
        }
    }
    return true;
}

// Deletes what make_folder made. A file that is not there was never made, which a check said.
static void delete_folder(const struct listing *listing) {
    for (unsigned index = 0U; index < FILES; index++) {
        wchar_t name[MAX_PATH];
        wchar_t path[PATH_CAPACITY];
        file_name(name, MAX_PATH, listing->owner, index);
        if (make_file_path(listing, path, name)) {
            (void)DeleteFileW(path);
        }
    }
    (void)RemoveDirectoryW(listing->folder);
}

// ---- a listing ----

// Compares one entry with the file that it must be, and marks that as found.
static const char *check_entry(const struct listing *listing, const WIN32_FIND_DATAW *entry,
                               bool *found) {
    for (unsigned index = 0U; index < FILES; index++) {
        wchar_t name[MAX_PATH];
        file_name(name, MAX_PATH, listing->owner, index);
        if (wcscmp(entry->cFileName, name) != 0) {
            continue;
        }
        if (found[index]) {
            return "a file is listed twice";
        }
        found[index] = true;
        if (entry->nFileSizeHigh != 0U || entry->nFileSizeLow != file_size(listing->owner, index)) {
            return "a file has the size of another";
        }
        const bool hidden = (entry->dwFileAttributes & FILE_ATTRIBUTE_HIDDEN) != 0U;
        const bool expected = index == HIDDEN_FILE;
        return hidden == expected ? NULL : "a file has the wrong attributes";
    }
    return "a file is listed that is not in the folder";
}

// Lists the whole folder.
static const char *check_folder(const struct listing *listing) {
    wchar_t pattern[PATH_CAPACITY];
    WIN32_FIND_DATAW entry;
    bool found[FILES] = {false};
    unsigned count = 0U;
    const char *wrong = NULL;
    if (!make_file_path(listing, pattern, L"*")) {
        return "the pattern is too long";
    }
    HANDLE search = FindFirstFileW(pattern, &entry);
    if (search == INVALID_HANDLE_VALUE) {
        return "the listing does not start";
    }
    do {
        if (wcscmp(entry.cFileName, L".") == 0 || wcscmp(entry.cFileName, L"..") == 0) {
            continue;
        }
        wrong = check_entry(listing, &entry, found);
        count++;
    } while (wrong == NULL && FindNextFileW(search, &entry) != FALSE);
    if (wrong == NULL && GetLastError() != ERROR_NO_MORE_FILES) {
        wrong = "the listing stops early";
    }
    (void)FindClose(search);
    if (wrong == NULL && count != FILES) {
        wrong = "a file is missing";
    }
    return wrong;
}

// Asks for one file by its name, which Wine looks up in another way than a whole listing: one that
// both folders have, and one that only the other folder has.
static const char *check_names(const struct listing *listing, unsigned index) {
    wchar_t name[MAX_PATH];
    wchar_t path[PATH_CAPACITY];
    WIN32_FIND_DATAW entry;
    file_name(name, MAX_PATH, listing->owner, index & ~1U);
    if (!make_file_path(listing, path, name)) {
        return "the file's path is too long";
    }
    HANDLE search = FindFirstFileW(path, &entry);
    if (search == INVALID_HANDLE_VALUE) {
        return "a file is not found by its name";
    }
    (void)FindClose(search);
    if (entry.nFileSizeLow != file_size(listing->owner, index & ~1U)) {
        return "a file found by its name has the size of another";
    }
    const enum owner other = listing->owner == OWNER_PARENT ? OWNER_CHILD : OWNER_PARENT;
    file_name(name, MAX_PATH, other, index | 1U);
    if (!make_file_path(listing, path, name)) {
        return "the file's path is too long";
    }
    search = FindFirstFileW(path, &entry);
    if (search != INVALID_HANDLE_VALUE) {
        (void)FindClose(search);
        return "a file of the other folder is found";
    }
    return NULL;
}

// One round. Returns whether all was right so far.
static bool list_once(struct listing *listing) {
    listing->wrong = check_folder(listing);
    if (listing->wrong == NULL) {
        listing->wrong = check_names(listing, listing->rounds % FILES);
    }
    listing->rounds++;
    return listing->wrong == NULL;
}

// ---- the child ----

static int child_list(const struct pp_child_self *self, const char *parent) {
    struct listing listing;
    memset(&listing, 0, sizeof listing);
    // pp_child_self_open has checked that this is a number.
    if (!make_folder_path(&listing, OWNER_CHILD, strtoul(parent, NULL, 10)) ||
        !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct report *report = self->page;
    while (listing.rounds < ROUNDS) {
        if (!list_once(&listing)) {
            (void)snprintf(report->wrong, sizeof report->wrong, "%s", listing.wrong);
            report->rounds = (LONG)listing.rounds;
            return PP_TEST_EXIT_FAILURE;
        }
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
    }
    return 0;
}

// ---- the parent ----

// Lists the parent's folder until the child has ended, or a listing is wrong.
static void list_beside(struct pp_test_run *run, struct listing *listing,
                        const struct pp_child *child) {
    while (list_once(listing) && pp_child_runs(child)) {
    }
    if (pp_test_check(run, listing->wrong == NULL, "the parent finds what is in its folder")) {
        // The child's rounds take far longer than this many of the parent's.
        if (pp_test_check(run, listing->rounds >= PARENT_ROUNDS,
                          "the parent lists its folder while the child does")) {
            pp_test_line(run, PROGRAM ": the parent found its own files while the child listed");
        }
    } else {
        pp_test_line(run, PROGRAM ": in round %u, %s", listing->rounds, listing->wrong);
    }
    const struct report *report = child->page;
    if (pp_child_ends_with(run, child, 0U)) {
        pp_test_line(run, PROGRAM ": the child found its own files in %u rounds", ROUNDS);
    } else if (report->wrong[0] != '\0') {
        pp_test_line(run, PROGRAM ": in round %ld of the child, %.*s", report->rounds,
                     (int)sizeof report->wrong, report->wrong);
    }
}

static void run_beside(struct pp_test_run *run) {
    struct listing own;
    struct listing other;
    memset(&own, 0, sizeof own);
    memset(&other, 0, sizeof other);
    if (make_folder(run, &own, OWNER_PARENT) && make_folder(run, &other, OWNER_CHILD)) {
        struct pp_child child;
        if (pp_child_start(run, &child, "list-child", 1U, NULL)) {
            if (pp_child_wait_ready(run, &child)) {
                list_beside(run, &own, &child);
            }
            pp_child_release(&child);
        }
    }
    delete_folder(&own);
    delete_folder(&other);
}

// ---- main ----

int main(int argc, char **argv) {
    if (argc >= 2 && strcmp(argv[1], "list-child") == 0) {
        struct pp_child_self self;
        if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
            return PP_CHILD_EXIT_SETUP;
        }
        return child_list(&self, argv[2]);
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    if (pp_test_check(&run, (argc == 2 && strcmp(argv[1], "beside") == 0) != 0,
                      "the argument is beside")) {
        run_beside(&run);
    }
    return pp_test_finish(&run, 0);
}
