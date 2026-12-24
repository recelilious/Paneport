// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// failures.exe: a game that fails after its start, in one of the ways that the app shall name. It
// prints "failures: <way>" and then fails, so that a case can hold the exit code and the line of
// Wine that belong to the cause. A program that gets past its failure says what happened and
// exits with 1.
//
//   failures.exe [--no-dialog] <way>
//
//   null-read          reads from address 0, a crash
//   missing-function   calls FindNextVolumeMountPointW, which Windows has and Wine only names, so
//                      that the call raises the exception of an unimplemented function, 0x80000100
//   dotnet             does what the start of a .NET program does: loads mscoree.dll and calls
//                      _CorExeMain, which under a Wine without Wine Mono ends the process
//
// --no-dialog turns off the dialogs that Windows shows for a failed program, for a run by hand.
// The cases run without it, because Wine then leaves out the line about a crash. An unknown or
// missing argument exits with 2. The way "dotnet" exits with 3 where the program does not run
// under Wine, because Windows' own .NET would answer there.

#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_FAILURES_EXIT_ARGUMENTS 2
#define PP_FAILURES_EXIT_NOT_WINE 3
#define PP_FAILURES_PATH_MAX 1024U

typedef int(WINAPI *cor_exe_main_function)(void);

// Reads from address 0. The pointer itself is volatile, so that the compiler cannot know its value
// and has to emit the read.
static int read_from_address_zero(void) {
    const volatile int *volatile address = NULL;
    // NOLINTNEXTLINE(clang-analyzer-core.NullDereference): the crash is what the way is for.
    return *address;
}

static void crash(struct pp_test_run *run) {
    const int value = read_from_address_zero();
    pp_test_line(run, "failures: the read gave %d", value);
}

static void call_missing_function(struct pp_test_run *run) {
    wchar_t path[MAX_PATH];
    const BOOL answered = FindNextVolumeMountPointW(INVALID_HANDLE_VALUE, path, MAX_PATH);
    const DWORD error = GetLastError();
    pp_test_line(run, "failures: the function answered %d, error %lu", answered, error);
}

static bool runs_under_wine(void) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// Writes <program>.config beside the program, which names the .NET runtime 4. Wine's mscoree reads
// it to choose a runtime for a program that holds no managed code itself.
static bool write_config(struct pp_test_run *run) {
    static const char k_config[] = "<?xml version=\"1.0\"?>\r\n"
                                   "<configuration>\r\n"
                                   "  <startup>\r\n"
                                   "    <supportedRuntime version=\"v4.0.30319\"/>\r\n"
                                   "  </startup>\r\n"
                                   "</configuration>\r\n";
    static const wchar_t k_suffix[] = L".config";
    wchar_t path[PP_FAILURES_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, path, PP_FAILURES_PATH_MAX);
    const size_t suffix = sizeof k_suffix / sizeof k_suffix[0];
    const bool fits = (length > 0U && length + suffix <= PP_FAILURES_PATH_MAX) != 0;
    if (!pp_test_check(run, fits, "the program's own path is read")) {
        return false;
    }
    memcpy(path + length, k_suffix, sizeof k_suffix);
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (!pp_test_check(run, file != INVALID_HANDLE_VALUE, "the configuration file is made")) {
        return false;
    }
    const DWORD size = (DWORD)(sizeof k_config - 1U);
    DWORD written = 0U;
    const bool complete =
        (WriteFile(file, k_config, size, &written, NULL) != FALSE && written == size) != 0;
    const bool closed = (CloseHandle(file) != FALSE) != 0;
    return pp_test_check(run, (complete && closed) != 0, "the configuration file is written");
}

static void start_dotnet(struct pp_test_run *run) {
    if (!write_config(run)) {
        return;
    }
    HMODULE mscoree = LoadLibraryW(L"mscoree.dll");
    if (!pp_test_check(run, mscoree != NULL, "mscoree.dll loads")) {
        return;
    }
    cor_exe_main_function start =
        (cor_exe_main_function)(void (*)(void))GetProcAddress(mscoree, "_CorExeMain");
    if (start == NULL) {
        (void)pp_test_check(run, false, "mscoree.dll exports _CorExeMain");
        return;
    }
    const int result = start();
    pp_test_line(run, "failures: _CorExeMain returned %d", result);
}

int main(int argc, char **argv) {
    const bool no_dialog = (argc > 1 && strcmp(argv[1], "--no-dialog") == 0) != 0;
    const int first = no_dialog ? 2 : 1;
    const char *way = argc == first + 1 ? argv[first] : "";
    const bool null_read = strcmp(way, "null-read") == 0;
    const bool missing_function = strcmp(way, "missing-function") == 0;
    const bool dotnet = strcmp(way, "dotnet") == 0;
    if (!null_read && !missing_function && !dotnet) {
        (void)fprintf(stderr, "failures: the arguments are [--no-dialog] and one of null-read, "
                              "missing-function and dotnet\n");
        return PP_FAILURES_EXIT_ARGUMENTS;
    }
    if (no_dialog) {
        (void)SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    }
    struct pp_test_run run = {"failures", 0U, false};
    pp_test_line(&run, "failures: %s", way);
    if (dotnet && !runs_under_wine()) {
        pp_test_line(&run, "failures: not under Wine");
        return PP_FAILURES_EXIT_NOT_WINE;
    }
    if (null_read) {
        crash(&run);
    } else if (missing_function) {
        call_missing_function(&run);
    } else {
        start_dotnet(&run);
    }
    // Every way ends the process where it works, so that to arrive here is a failure.
    return PP_TEST_EXIT_FAILURE;
}
