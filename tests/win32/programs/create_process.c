// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// create_process.exe: a program that tries to start a second program, twice, and goes on.
//
// Why it exists: a title may call CreateProcess (a launcher, a crash reporter, a program that
// starts its own updater), and a session refuses some programs. Such a title must survive the
// refusal: the call must fail with an error code, not end the program, and everything after it
// must work. This program shows that, and with it that a failed call leaves the process able to
// start a thread and to wait for it.
//
// The case create_process_blocked puts the program that this one starts on the list of programs
// that the session refuses to start, as a title's entry can name one (C-0008 section 2). Both
// attempts then fail with error 5, ERROR_ACCESS_DENIED. Without such a list the attempt starts the
// child, so that either outcome passes and each prints its own line.
//
//   create_process.exe         starts this program itself
//   create_process.exe NAME    copies this program into its own folder under the file name NAME,
//                              and starts the copy, so that a list can name the child alone
//   create_process.exe child   the child: exits with 7 and prints nothing, because its standard
//                              output may be the parent's, whose lines it would mix with its own
//
// The parent makes two attempts, one line each, then starts a thread that adds the numbers 1 to
// 1000, checks the sum 500500, and prints that it went on.

#include <stdbool.h>
#include <string.h>
#include <wchar.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_CREATE_PROCESS_ATTEMPTS 2U
#define PP_CREATE_PROCESS_CHILD_ARGUMENT "child"
#define PP_CREATE_PROCESS_CHILD_EXIT_CODE 7
#define PP_CREATE_PROCESS_PATH_MAX 1024U
#define PP_CREATE_PROCESS_COMMAND_MAX 2048U
#define PP_CREATE_PROCESS_WAIT_MS 60000U
#define PP_CREATE_PROCESS_SUM_LAST 1000U
#define PP_CREATE_PROCESS_SUM_EXPECTED 500500U

struct sum_task {
    unsigned total;
};

// Adds the numbers 1 to PP_CREATE_PROCESS_SUM_LAST. The main thread reads the total after it
// has waited for this thread, which orders the two.
static DWORD WINAPI sum_numbers(LPVOID parameter) {
    struct sum_task *task = parameter;
    unsigned total = 0U;
    for (unsigned number = 1U; number <= PP_CREATE_PROCESS_SUM_LAST; number++) {
        total += number;
    }
    task->total = total;
    return 0;
}

// Writes the path of the program to start into path, which holds PP_CREATE_PROCESS_PATH_MAX
// characters: this program's own, or, with a name, that of the copy that it makes of itself under
// the name in its own folder.
static bool choose_program(struct pp_test_run *run, const char *name, wchar_t *path) {
    wchar_t self[PP_CREATE_PROCESS_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, self, PP_CREATE_PROCESS_PATH_MAX);
    const bool path_read = (length > 0U && length < PP_CREATE_PROCESS_PATH_MAX) != 0;
    if (!pp_test_check(run, path_read, "the program's own path is read")) {
        return false;
    }
    memcpy(path, self, ((size_t)length + 1U) * sizeof *self);
    if (name == NULL) {
        return true;
    }
    const wchar_t *end = wcsrchr(self, L'\\');
    if (end == NULL) {
        return pp_test_check(run, false, "the program's path has a folder");
    }
    size_t used = (size_t)(end - self) + 1U;
    if (!pp_test_check(run, used + strlen(name) < PP_CREATE_PROCESS_PATH_MAX,
                       "the copy's path fits")) {
        return false;
    }
    for (size_t index = 0U; name[index] != '\0'; index++) {
        path[used++] = (wchar_t)(unsigned char)name[index];
    }
    path[used] = L'\0';
    return pp_test_check(run, CopyFileW(self, path, FALSE) != FALSE, "the program is copied");
}

// Writes "<program>" child as the command line, in a buffer that CreateProcessW may change.
static bool build_command(struct pp_test_run *run, const wchar_t *program, wchar_t *command,
                          size_t capacity) {
    const size_t length = wcslen(program);
    static const char k_child[] = " " PP_CREATE_PROCESS_CHILD_ARGUMENT;
    const size_t needed = length + 2U + sizeof k_child;
    if (!pp_test_check(run, needed <= capacity, "the command line fits")) {
        return false;
    }
    size_t used = 0U;
    command[used++] = L'"';
    for (size_t index = 0U; index < length; index++) {
        command[used++] = program[index];
    }
    command[used++] = L'"';
    for (size_t index = 0U; k_child[index] != '\0'; index++) {
        command[used++] = (wchar_t)(unsigned char)k_child[index];
    }
    command[used] = L'\0';
    return true;
}

// One attempt to start the child. The call fails or the child runs; each gives its line.
static void attempt(struct pp_test_run *run, const wchar_t *program, unsigned number) {
    wchar_t command[PP_CREATE_PROCESS_COMMAND_MAX];
    if (!build_command(run, program, command, PP_CREATE_PROCESS_COMMAND_MAX)) {
        return;
    }
    STARTUPINFOW startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = sizeof startup;
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);

    if (CreateProcessW(NULL, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, &child) ==
        FALSE) {
        pp_test_line(run, "create_process: attempt %u: failed with error %lu", number,
                     GetLastError());
        return;
    }

    DWORD code = 0U;
    const bool exited =
        WaitForSingleObject(child.hProcess, PP_CREATE_PROCESS_WAIT_MS) == WAIT_OBJECT_0;
    if (pp_test_check(run, exited, "the child exits within 60 seconds") &&
        pp_test_check(run, GetExitCodeProcess(child.hProcess, &code) != FALSE,
                      "the child's exit code is read")) {
        pp_test_line(run, "create_process: attempt %u: started, exit code %lu", number, code);
    }
    pp_test_check(run, CloseHandle(child.hThread) != FALSE, "the child's thread handle closes");
    pp_test_check(run, CloseHandle(child.hProcess) != FALSE, "the child's process handle closes");
}

// Starts the thread of sum_numbers, waits for it and checks the sum.
static void go_on(struct pp_test_run *run) {
    struct sum_task task = {0U};
    HANDLE thread = CreateThread(NULL, 0U, sum_numbers, &task, 0U, NULL);
    if (!pp_test_check(run, thread != NULL, "the thread starts")) {
        return;
    }
    const bool finished = WaitForSingleObject(thread, PP_CREATE_PROCESS_WAIT_MS) == WAIT_OBJECT_0;
    const bool waited = pp_test_check(run, finished, "the thread ends within 60 seconds");
    pp_test_check(run, CloseHandle(thread) != FALSE, "the thread handle closes");
    if (waited && pp_test_check(run, task.total == PP_CREATE_PROCESS_SUM_EXPECTED,
                                "the thread's sum of 1 to 1000 is 500500")) {
        pp_test_line(run, "create_process: went on after the attempts");
    }
}

int main(int argc, char **argv) {
    if (argc == 2 && strcmp(argv[1], PP_CREATE_PROCESS_CHILD_ARGUMENT) == 0) {
        return PP_CREATE_PROCESS_CHILD_EXIT_CODE;
    }
    struct pp_test_run run = {"create_process", 0U, false};
    wchar_t program[PP_CREATE_PROCESS_PATH_MAX];
    if (pp_test_check(&run, argc <= 2, "the program takes at most one argument") &&
        choose_program(&run, argc == 2 ? argv[1] : NULL, program)) {
        for (unsigned number = 1U; number <= PP_CREATE_PROCESS_ATTEMPTS; number++) {
            attempt(&run, program, number);
        }
        go_on(&run);
    }
    return pp_test_finish(&run, 0);
}
