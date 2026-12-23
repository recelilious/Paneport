// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_policy.exe, the program of the policy cases (S8.1.6, docs/design/pseudo-processes.md
// section 10.2): which programs a session refuses to start, and what their caller sees.
//
//   proc_policy.exe steam      Steam's client, by the name of its file in any folder
//   proc_policy.exe reporter   crash reporters, by the names of their files in any folder
//   proc_policy.exe wine       Wine's own programs that a session has no use for, in the Windows
//                              folder only
//   proc_policy.exe console    children that ask for a console, whose host is one of those
//   proc_policy.exe chromium   children of Chromium, which nothing holds back or changes
//   proc_policy.exe helper     installers of runtimes, which run and do not keep the session: the
//                              program leaves them running, and the session ends with it
//   proc_policy.exe named      the same for a program that no list of Paneport's own names, but the
//                              case's "helper_programs" does, beside one that nothing names
//   proc_policy.exe exit N     a child: ends with N
//   proc_policy.exe command    a child: ends with a number made of its command line
//   proc_policy.exe stay NAME  a child: sets the event of that name, and stays for four minutes
//
// No real program of these names takes part: the program copies itself under them. A refused start
// fails with ERROR_ACCESS_DENIED, and the program goes on, as a game does that finds its crash
// reporter missing. Each role also starts a copy whose name is only like one of them, which must
// run. On Windows every start succeeds, and a run there tells the roles steam, reporter and wine
// by their failed checks.

#include <stdbool.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include <windows.h>

#include "test_output.h"

#define PROGRAM "proc_policy"

#define WAIT_MS 60000U
// Longer than the case of the role helper may take.
#define STAY_MS 240000U
#define PATH_CAPACITY 512U
#define COMMAND_CAPACITY 1024U

// The exit code of a child that must run, and the one of a role that was called wrongly.
#define RAN_CODE 41U
#define FAILURE_CODE 1

// One start: the name for the line that it prints, the program's path below a folder, the
// arguments, and whether the session refuses it.
struct start {
    const char *name;
    const wchar_t *path;
    const wchar_t *arguments;
    bool refused;
};

// ---- paths ----

static bool join(wchar_t *path, size_t capacity, const wchar_t *folder, const wchar_t *name) {
    const int length = _snwprintf(path, capacity, L"%ls\\%ls", folder, name);
    return (length > 0 && (size_t)length < capacity) != 0;
}

// The folder of this program, without the backslash at its end, and the program itself.
static bool find_self(struct pp_test_run *run, wchar_t *folder, wchar_t *self) {
    const DWORD length = GetModuleFileNameW(NULL, self, PATH_CAPACITY);
    if (!pp_test_check(run, (length > 0U && length < PATH_CAPACITY) != 0,
                       "the program's path is read")) {
        return false;
    }
    memcpy(folder, self, ((size_t)length + 1U) * sizeof *self);
    wchar_t *end = wcsrchr(folder, L'\\');
    if (end == NULL) {
        return pp_test_check(run, false, "the program's path has a folder");
    }
    *end = L'\0';
    return true;
}

// ---- starts ----

// Starts the program with the command line "<path>" <arguments>. Returns 0 and the exit code of the
// program, or the error of the start.
static DWORD start_program(struct pp_test_run *run, const wchar_t *path, const wchar_t *arguments,
                           DWORD flags, DWORD *code) {
    wchar_t command[COMMAND_CAPACITY];
    const int length = _snwprintf(command, COMMAND_CAPACITY, L"\"%ls\" %ls", path, arguments);
    if (!pp_test_check(run, (length > 0 && (size_t)length < COMMAND_CAPACITY) != 0,
                       "the command line fits")) {
        return ERROR_BAD_LENGTH;
    }
    STARTUPINFOW startup = {.cb = sizeof startup};
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    if (CreateProcessW(path, command, NULL, NULL, FALSE, flags, NULL, NULL, &startup, &child) ==
        FALSE) {
        return GetLastError();
    }
    const bool ended = WaitForSingleObject(child.hProcess, WAIT_MS) == WAIT_OBJECT_0;
    if (!pp_test_check(run, ended, "the child ends within 60 seconds")) {
        (void)TerminateProcess(child.hProcess, FAILURE_CODE);
    }
    (void)GetExitCodeProcess(child.hProcess, code);
    (void)CloseHandle(child.hThread);
    (void)CloseHandle(child.hProcess);
    return 0U;
}

// Starts a program and prints what became of it.
static void check_start(struct pp_test_run *run, const wchar_t *folder, const struct start *start) {
    wchar_t path[PATH_CAPACITY];
    if (!pp_test_check(run, join(path, PATH_CAPACITY, folder, start->path), "the path fits")) {
        return;
    }
    DWORD code = 0U;
    const DWORD error = start_program(run, path, start->arguments, 0U, &code);
    if (start->refused) {
        if (pp_test_check(run, error == ERROR_ACCESS_DENIED, "the program is refused")) {
            pp_test_line(run, PROGRAM ": %s is refused", start->name);
        } else {
            pp_test_line(run, PROGRAM ": %s: error %lu, exit code %lu", start->name, error, code);
        }
        return;
    }
    if (pp_test_check(run, (error == 0U && code == RAN_CODE) != 0, "the program runs")) {
        pp_test_line(run, PROGRAM ": %s runs", start->name);
    } else {
        pp_test_line(run, PROGRAM ": %s: error %lu, exit code %lu", start->name, error, code);
    }
}

// Copies this program under the name of each start, and starts the copies.
static void check_copies(struct pp_test_run *run, const struct start *starts, size_t count) {
    wchar_t folder[PATH_CAPACITY];
    wchar_t self[PATH_CAPACITY];
    if (!find_self(run, folder, self)) {
        return;
    }
    for (size_t index = 0U; index < count; index++) {
        wchar_t copy[PATH_CAPACITY];
        const bool copied = (join(copy, PATH_CAPACITY, folder, starts[index].path) &&
                             CopyFileW(self, copy, FALSE) != FALSE) != 0;
        if (pp_test_check(run, copied, "the program is copied")) {
            check_start(run, folder, &starts[index]);
        }
    }
}

// ---- the roles ----

#define RUN_ARGUMENTS L"exit 41"

static void run_steam(struct pp_test_run *run) {
    static const struct start k_starts[] = {
        {"steam.exe", L"steam.exe", RUN_ARGUMENTS, true},
        {"SteamWebHelper.exe", L"SteamWebHelper.exe", RUN_ARGUMENTS, true},
        {"STEAM.EXE in a folder", L"policy\\STEAM.EXE", RUN_ARGUMENTS, true},
        {"mysteam.exe", L"mysteam.exe", RUN_ARGUMENTS, false},
    };
    wchar_t folder[PATH_CAPACITY];
    wchar_t self[PATH_CAPACITY];
    wchar_t below[PATH_CAPACITY];
    if (!find_self(run, folder, self)) {
        return;
    }
    const bool made =
        (join(below, PATH_CAPACITY, folder, L"policy") &&
         (CreateDirectoryW(below, NULL) != FALSE || GetLastError() == ERROR_ALREADY_EXISTS)) != 0;
    if (pp_test_check(run, made, "the folder is made")) {
        check_copies(run, k_starts, sizeof k_starts / sizeof k_starts[0]);
    }
}

static void run_reporter(struct pp_test_run *run) {
    static const struct start k_starts[] = {
        {"UnityCrashHandler64.exe", L"UnityCrashHandler64.exe", RUN_ARGUMENTS, true},
        {"CrashReportClient.exe", L"CrashReportClient.exe", RUN_ARGUMENTS, true},
        {"CRASHPAD_HANDLER.EXE", L"CRASHPAD_HANDLER.EXE", RUN_ARGUMENTS, true},
        {"BugSplatMonitor.exe", L"BugSplatMonitor.exe", RUN_ARGUMENTS, true},
        // The digits are the version of the library that the program belongs to.
        {"CrashSender1403.exe", L"CrashSender1403.exe", RUN_ARGUMENTS, true},
        {"CrashSenderTest.exe", L"CrashSenderTest.exe", RUN_ARGUMENTS, false},
        {"CrashReportClientTest.exe", L"CrashReportClientTest.exe", RUN_ARGUMENTS, false},
    };
    check_copies(run, k_starts, sizeof k_starts / sizeof k_starts[0]);
}

static void run_wine(struct pp_test_run *run) {
    // cmd.exe stands for the others of Wine's programs, which run.
    static const struct start k_windows[] = {
        {"winedbg.exe", L"winedbg.exe", L"--auto 0 0", true},
        {"conhost.exe", L"conhost.exe", L"--server 0x4", true},
        {"wineboot.exe", L"wineboot.exe", L"--init", true},
        {"services.exe", L"services.exe", L"", true},
        {"winemenubuilder.exe", L"winemenubuilder.exe", L"-a -r", true},
        {"start.exe with /exec", L"start.exe", L"/exec nothing.exe", true},
        {"explorer.exe with /desktop", L"explorer.exe", L"/desktop=policy,640x480 x.exe", true},
        {"cmd.exe", L"cmd.exe", L"/d /c exit 41", false},
    };
    static const struct start k_own[] = {
        {"another winedbg.exe", L"winedbg.exe", RUN_ARGUMENTS, false},
    };
    wchar_t system[PATH_CAPACITY];
    const UINT length = GetSystemDirectoryW(system, PATH_CAPACITY);
    if (!pp_test_check(run, (length > 0U && length < PATH_CAPACITY) != 0,
                       "the system folder is read")) {
        return;
    }
    for (size_t index = 0U; index < sizeof k_windows / sizeof k_windows[0]; index++) {
        check_start(run, system, &k_windows[index]);
    }
    check_copies(run, k_own, sizeof k_own / sizeof k_own[0]);
}

static void run_console(struct pp_test_run *run) {
    static const struct {
        const char *name;
        DWORD flags;
    } k_children[] = {
        {"a console child without a window", CREATE_NO_WINDOW},
        {"a console child with a console of its own", CREATE_NEW_CONSOLE},
        {"a console child without a console", DETACHED_PROCESS},
    };
    wchar_t folder[PATH_CAPACITY];
    wchar_t self[PATH_CAPACITY];
    if (!find_self(run, folder, self)) {
        return;
    }
    for (size_t index = 0U; index < sizeof k_children / sizeof k_children[0]; index++) {
        DWORD code = 0U;
        const DWORD error = start_program(run, self, RUN_ARGUMENTS, k_children[index].flags, &code);
        if (pp_test_check(run, (error == 0U && code == RAN_CODE) != 0, "the console child runs")) {
            pp_test_line(run, PROGRAM ": %s runs to its end", k_children[index].name);
        } else {
            pp_test_line(run, PROGRAM ": %s: error %lu, exit code %lu", k_children[index].name,
                         error, code);
        }
    }
}

// A number made of a command line, which a child returns as its exit code. It is no number that the
// system gives a program that fails.
static DWORD number_of(const wchar_t *command) {
    unsigned number = 17U;
    for (size_t index = 0U; command[index] != L'\0'; index++) {
        number = (number * 31U) + (unsigned)command[index];
    }
    return (number & 0x0FFFFFFFU) | 1U;
}

static void run_chromium(struct pp_test_run *run) {
    static const wchar_t *const k_arguments[] = {
        L"command --type=renderer --lang=en-US \"--user-agent=a b\"",
        L"command --type=gpu-process",
        L"command --start-page=about:blank",
    };
    wchar_t folder[PATH_CAPACITY];
    wchar_t self[PATH_CAPACITY];
    wchar_t library[PATH_CAPACITY];
    if (!find_self(run, folder, self) ||
        !pp_test_check(run, join(library, PATH_CAPACITY, folder, L"libcef.dll"), "the path fits")) {
        return;
    }
    // An empty file: what a rule could look for beside the program is its name.
    HANDLE file =
        CreateFileW(library, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (!pp_test_check(run, file != INVALID_HANDLE_VALUE, "libcef.dll is made")) {
        return;
    }
    (void)CloseHandle(file);
    for (size_t index = 0U; index < sizeof k_arguments / sizeof k_arguments[0]; index++) {
        wchar_t command[COMMAND_CAPACITY];
        DWORD code = 0U;
        (void)_snwprintf(command, COMMAND_CAPACITY, L"\"%ls\" %ls", self, k_arguments[index]);
        const DWORD error = start_program(run, self, k_arguments[index], 0U, &code);
        if (pp_test_check(run, (error == 0U && code == number_of(command)) != 0,
                          "the child gets its command line")) {
            pp_test_line(run, PROGRAM ": a child with%ls has its command line unchanged",
                         k_arguments[index] + wcslen(L"command"));
        }
    }
    (void)DeleteFileW(library);
}

// Starts a copy of the program that stays, and waits until it runs.
static bool start_helper(struct pp_test_run *run, const wchar_t *folder, const wchar_t *self,
                         const wchar_t *name) {
    wchar_t copy[PATH_CAPACITY];
    wchar_t command[COMMAND_CAPACITY];
    const bool copied =
        (join(copy, PATH_CAPACITY, folder, name) && CopyFileW(self, copy, FALSE) != FALSE) != 0;
    if (!pp_test_check(run, copied, "the program is copied")) {
        return false;
    }
    (void)_snwprintf(command, COMMAND_CAPACITY, L"\"%ls\" stay %ls", copy, name);
    command[COMMAND_CAPACITY - 1U] = L'\0';
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, name);
    if (!pp_test_check(run, event != NULL, "the event is made")) {
        return false;
    }
    STARTUPINFOW startup = {.cb = sizeof startup};
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    const bool started =
        CreateProcessW(copy, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, &child) != FALSE;
    bool runs = pp_test_check(run, started, "the helper starts");
    if (started) {
        runs = pp_test_check(run, WaitForSingleObject(event, WAIT_MS) == WAIT_OBJECT_0,
                             "the helper runs within 60 seconds");
        (void)CloseHandle(child.hThread);
        (void)CloseHandle(child.hProcess);
    }
    (void)CloseHandle(event);
    return runs;
}

// A helper that the program leaves running, by the name of its file.
struct helper {
    const char *name;
    const wchar_t *file;
};

static void leave_running(struct pp_test_run *run, const struct helper *helpers, size_t count) {
    wchar_t folder[PATH_CAPACITY];
    wchar_t self[PATH_CAPACITY];
    if (!find_self(run, folder, self)) {
        return;
    }
    for (size_t index = 0U; index < count; index++) {
        if (start_helper(run, folder, self, helpers[index].file)) {
            pp_test_line(run, PROGRAM ": %s is left running", helpers[index].name);
        }
    }
}

static void run_helper(struct pp_test_run *run) {
    static const struct helper k_helpers[] = {
        {"vc_redist.x64.exe", L"vc_redist.x64.exe"},
        {"windowsdesktop-runtime-8.0.11-win-x64.exe", L"windowsdesktop-runtime-8.0.11-win-x64.exe"},
    };
    leave_running(run, k_helpers, sizeof k_helpers / sizeof k_helpers[0]);
}

static void run_named(struct pp_test_run *run) {
    static const struct start k_starts[] = {
        {"title_game.exe", L"title_game.exe", RUN_ARGUMENTS, false},
    };
    static const struct helper k_helpers[] = {
        {"title_tool.exe", L"title_tool.exe"},
    };
    check_copies(run, k_starts, sizeof k_starts / sizeof k_starts[0]);
    leave_running(run, k_helpers, sizeof k_helpers / sizeof k_helpers[0]);
}

// The helper's part: says that it runs, and stays longer than the case may take.
static int stay(const char *name) {
    HANDLE event = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (event == NULL || SetEvent(event) == FALSE) {
        return FAILURE_CODE;
    }
    Sleep(STAY_MS);
    return 0;
}

// ---- main ----

struct role {
    const char *name;
    void (*run)(struct pp_test_run *run);
};

int main(int argc, char **argv) {
    static const struct role k_roles[] = {
        {"steam", run_steam},     {"reporter", run_reporter}, {"wine", run_wine},
        {"console", run_console}, {"chromium", run_chromium}, {"helper", run_helper},
        {"named", run_named},
    };
    if (argc == 3 && strcmp(argv[1], "exit") == 0) {
        return (int)strtol(argv[2], NULL, 10);
    }
    if (argc == 3 && strcmp(argv[1], "stay") == 0) {
        return stay(argv[2]);
    }
    if (argc >= 2 && strcmp(argv[1], "command") == 0) {
        return (int)number_of(GetCommandLineW());
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    bool found = false;
    for (size_t index = 0U; index < sizeof k_roles / sizeof k_roles[0] && argc == 2; index++) {
        if (strcmp(argv[1], k_roles[index].name) == 0) {
            found = true;
            k_roles[index].run(&run);
        }
    }
    (void)pp_test_check(&run, found, "the argument is a role of the program");
    return pp_test_finish(&run, 0);
}
