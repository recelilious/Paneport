// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// computer_name.exe: the computer's name as GetComputerNameW and GetComputerNameExW give it, and
// the environment variables COMPUTERNAME, USERDOMAIN and LOGONSERVER, which hold it for a user
// with an account of the computer's own (L6). With an argument the name must be that one. The
// lines never show a name that differs from it, since a computer's name can be its owner's.

#include <stdbool.h>
#include <stddef.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "test_output.h"

// Room for a DNS label or a variable of these three, with the terminating zero.
#define NAME_CHARS 256U

static void report(struct pp_test_run *run, bool passed, const char *what) {
    pp_test_check(run, passed, what);
    pp_test_line(run, "computer_name: %s: %s", what, pp_test_verdict(passed));
}

static bool ex_gives(COMPUTER_NAME_FORMAT format, const WCHAR *name) {
    WCHAR other[NAME_CHARS] = L"";
    DWORD size = NAME_CHARS;
    if (GetComputerNameExW(format, other, &size) == FALSE || size != wcslen(other)) {
        return false;
    }
    return _wcsicmp(other, name) == 0;
}

static bool variable_is(const WCHAR *variable, const WCHAR *prefix, const WCHAR *name) {
    WCHAR value[NAME_CHARS] = L"";
    DWORD length = GetEnvironmentVariableW(variable, value, NAME_CHARS);
    size_t skip = wcslen(prefix);
    if (length <= skip || length >= NAME_CHARS || wcsncmp(value, prefix, skip) != 0) {
        return false;
    }
    return _wcsicmp(value + skip, name) == 0;
}

// Whether the name is the one of the argument, which is plain ASCII.
static bool is_expected(const WCHAR *name, const char *expected) {
    size_t index = 0;
    while (expected[index] != '\0' && name[index] == (WCHAR)(unsigned char)expected[index]) {
        index++;
    }
    return name[index] == (WCHAR)(unsigned char)expected[index];
}

// The name of GetComputerNameW, or an empty one when it gives none or a wrong length.
static void get_name(WCHAR name[MAX_COMPUTERNAME_LENGTH + 1]) {
    DWORD size = MAX_COMPUTERNAME_LENGTH + 1;
    if (GetComputerNameW(name, &size) == FALSE || size != wcslen(name)) {
        name[0] = L'\0';
    }
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"computer_name", 0U, false};
    pp_test_line(&run, "computer_name: an %s build", PP_TEST_ARCHITECTURE);
    WCHAR name[MAX_COMPUTERNAME_LENGTH + 1] = L"";
    get_name(name);
    bool given = name[0] != L'\0';
    if (argc > 1) {
        given = is_expected(name, argv[1]);
    }
    report(&run, given, "GetComputerNameW gives the name");
    if (given) {
        bool same = ex_gives(ComputerNameNetBIOS, name);
        if (!ex_gives(ComputerNamePhysicalNetBIOS, name)) {
            same = false;
        }
        report(&run, same, "GetComputerNameExW gives the same NetBIOS name");
        report(&run, variable_is(L"COMPUTERNAME", L"", name), "COMPUTERNAME is the name");
        report(&run, variable_is(L"USERDOMAIN", L"", name), "USERDOMAIN is the name");
        report(&run, variable_is(L"LOGONSERVER", L"\\\\", name),
               "LOGONSERVER is the name after two backslashes");
    }
    return pp_test_finish(&run, 0);
}
