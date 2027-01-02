// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// registry_import.exe: that reg.exe imports a file of registry entries as the export of saves
// writes it, and that every value then has its type and its bytes (docs/design/save-export.md
// section 9.6). The file is registry_import.reg beside this source, which a Core test holds against
// the bytes that the export writes, and it travels inside the program.
//
// DO NOT run it on a computer that somebody uses: it writes to the registry, and it deletes the key
// Software\Orchard of the current user and Software\Wow6432Node\Orchard of the machine.

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "test_output.h"

#define PATH_CHARS 1024U
// The longest data of a value of the file, with room to see one that is longer than it should be.
#define DATA_BYTES 128U
#define IMPORT_LIMIT_MS 60000U
#define COMMAND_CHARS 2048U

#define KEY L"Software\\Orchard"
#define EMPTY_KEY L"Software\\Orchard\\Empty"
#define MACHINE_KEY L"Software\\Wow6432Node\\Orchard"

static const unsigned char binary[] = {
    0,  1,  2,  3,  4,  5,  6,  7,  8,  9,  10, 11, 12, 13, 14,
    15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29,
};
static const DWORD level = 42U;
static const unsigned char two_bytes[] = {1, 2};
static const unsigned char eight_bytes[] = {42, 0, 0, 0, 0, 0, 0, 0};
static const WCHAR word[] = {0x4E2DU, 0x6587U, 0U};

// A value that the import must leave, with its type, its bytes and their number. The name of the
// default value is NULL. A string's size counts its zero.
struct value {
    HKEY root;
    const WCHAR *key;
    const WCHAR *name;
    DWORD type;
    const void *data;
    DWORD size;
};

#define TEXT_VALUE(root, key, name, type, text) {root, key, name, type, text, sizeof(text)}

static bool has_value(const struct value *expected) {
    HKEY key = NULL;
    if (RegOpenKeyExW(expected->root, expected->key, 0U, KEY_READ, &key) != ERROR_SUCCESS) {
        return false;
    }
    unsigned char data[DATA_BYTES];
    DWORD size = sizeof data;
    DWORD type = 0U;
    LSTATUS status = RegQueryValueExW(key, expected->name, NULL, &type, data, &size);
    RegCloseKey(key);
    return (status == ERROR_SUCCESS && type == expected->type && size == expected->size &&
            memcmp(data, expected->data, size) == 0) != 0;
}

static void check_values(struct pp_test_run *run) {
    const struct value values[] = {
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, NULL, REG_SZ, L"the default value"),
        {HKEY_CURRENT_USER, KEY, L"Binary", REG_BINARY, binary, sizeof binary},
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, L"Empty", REG_SZ, L""),
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, L"Expand", REG_EXPAND_SZ, L"%APPDATA%\\Orchard"),
        {HKEY_CURRENT_USER, KEY, L"Level", REG_DWORD, &level, sizeof level},
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, L"Lines", REG_SZ, L"one\r\ntwo"),
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, L"List", REG_MULTI_SZ, L"red\0green\0"),
        TEXT_VALUE(HKEY_CURRENT_USER, KEY, L"Name \"A\\B\"", REG_SZ, L"C:\\Saves \"one\""),
        {HKEY_CURRENT_USER, KEY, L"None", REG_NONE, "", 0U},
        {HKEY_CURRENT_USER, KEY, L"Old", REG_DWORD, two_bytes, sizeof two_bytes},
        {HKEY_CURRENT_USER, KEY, L"Time", REG_QWORD, eight_bytes, sizeof eight_bytes},
        {HKEY_CURRENT_USER, KEY, L"Word", REG_SZ, word, sizeof word},
        TEXT_VALUE(HKEY_LOCAL_MACHINE, MACHINE_KEY, L"Path", REG_SZ, L"C:\\Orchard"),
    };
    const unsigned count = sizeof values / sizeof values[0];
    unsigned found = 0U;
    for (unsigned index = 0U; index < count; index++) {
        if (has_value(&values[index])) {
            found++;
        } else {
            pp_test_line(run, "registry_import: value %u differs", index + 1U);
        }
    }
    pp_test_line(run, "registry_import: %u of %u values: %s", found, count,
                 pp_test_verdict(pp_test_check(run, found == count, "every value is as written")));
}

static bool is_empty_key(void) {
    HKEY key = NULL;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, EMPTY_KEY, 0U, KEY_READ, &key) != ERROR_SUCCESS) {
        return false;
    }
    DWORD values = 1U;
    LSTATUS status =
        RegQueryInfoKeyW(key, NULL, NULL, NULL, NULL, NULL, NULL, &values, NULL, NULL, NULL, NULL);
    RegCloseKey(key);
    return (status == ERROR_SUCCESS && values == 0U) != 0;
}

// Deletes the keys of the file. A key that is not there is no failure.
static void delete_keys(void) {
    RegDeleteTreeW(HKEY_CURRENT_USER, KEY);
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, MACHINE_KEY);
}

// The file, from the resource of this program, which is RCDATA: the type of number 10.
static bool write_sample(const WCHAR *path) {
    HRSRC found = FindResourceW(NULL, MAKEINTRESOURCEW(1), MAKEINTRESOURCEW(10));
    HGLOBAL loaded = found == NULL ? NULL : LoadResource(NULL, found);
    const void *bytes = loaded == NULL ? NULL : LockResource(loaded);
    if (bytes == NULL) {
        return false;
    }
    DWORD size = SizeofResource(NULL, found);
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0U;
    bool whole = (WriteFile(file, bytes, size, &written, NULL) != FALSE && written == size) != 0;
    return (CloseHandle(file) != FALSE && whole) != 0;
}

// Whether "reg.exe import" of the file ends with 0. Its program is that of this one's architecture.
static bool import_file(const WCHAR *path) {
    WCHAR system[MAX_PATH];
    UINT length = GetSystemDirectoryW(system, MAX_PATH);
    WCHAR command[COMMAND_CHARS];
    if (length == 0U || length >= MAX_PATH ||
        swprintf(command, COMMAND_CHARS, L"\"%ls\\reg.exe\" import \"%ls\"", system, path) < 0) {
        return false;
    }
    STARTUPINFOW start = {0};
    start.cb = sizeof start;
    start.dwFlags = STARTF_USESTDHANDLES;
    start.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
    start.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE);
    start.hStdError = GetStdHandle(STD_ERROR_HANDLE);
    PROCESS_INFORMATION process = {0};
    if (CreateProcessW(NULL, command, NULL, NULL, TRUE, 0U, NULL, NULL, &start, &process) ==
        FALSE) {
        return false;
    }
    DWORD code = 1U;
    bool ended = WaitForSingleObject(process.hProcess, IMPORT_LIMIT_MS) == WAIT_OBJECT_0;
    if (!ended) {
        TerminateProcess(process.hProcess, 1U);
    }
    bool good = (ended && GetExitCodeProcess(process.hProcess, &code) != FALSE && code == 0U) != 0;
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return good;
}

int main(void) {
    struct pp_test_run run = {"registry_import", 0U, false};
    WCHAR folder[MAX_PATH + 1U];
    DWORD length = GetTempPathW(MAX_PATH + 1U, folder);
    WCHAR path[PATH_CHARS];
    if (!pp_test_check(
            &run,
            (length != 0U && length <= MAX_PATH &&
             swprintf(path, PATH_CHARS, L"%lspaneport_registry_import.reg", folder) > 0) != 0,
            "the temporary folder has a path")) {
        return pp_test_finish(&run, 0);
    }
    // Nothing of an earlier run may pass for this one.
    delete_keys();
    bool imported = (write_sample(path) && import_file(path)) != 0;
    pp_test_line(&run, "registry_import: reg.exe import: %s",
                 pp_test_verdict(pp_test_check(&run, imported, "reg.exe imports the file")));
    check_values(&run);
    pp_test_line(
        &run, "registry_import: empty key: %s",
        pp_test_verdict(pp_test_check(&run, is_empty_key(), "the key without a value is there")));
    delete_keys();
    DeleteFileW(path);
    return pp_test_finish(&run, 0);
}
