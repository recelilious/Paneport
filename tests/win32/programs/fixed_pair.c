// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// fixed_pair.exe: two instances of a fixed-base program at the same time (S8.1.7). Its child,
// fixed_hold.exe beside it, is linked at a fixed base with no base relocations, so each
// instance must run at that base. On Windows, and under Wine with a real process for each
// instance, the two address spaces are separate and both instances load there. The runtime's
// single-process mode keeps one address space for every image, so a second instance finds the
// base taken and fails with STATUS_CONFLICTING_ADDRESSES (0xC0000018) as its exit code, until
// the first one has ended and the base is free again (docs/design/pseudo-processes.md
// section 5).
//
// The program starts a holder, which checks its base, signals that it is ready and waits to be
// released. While the holder lives it starts a probe, which checks its base and exits, and
// prints the probe's exit code: 0, or 0xC0000018 when the base is taken. It then releases the
// holder, checks that the holder exited with 0, and starts a second probe, which must exit with
// 0 because the base is free. The lines that the two modes print differ only in the exit code of
// the probe beside the holder. Every wait is bounded, 60 seconds, and a child that is left when
// a check fails is terminated. Kernel object names carry this process's id.
//
// Cases fixed_pair, in multi mode, and fixed_pair_single, in single and pool mode. Their member
// "companions" makes the harness copy fixed_hold.exe into the prefix beside this program, where
// the path of the child points.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_PAIR_WAIT_MS 60000U
#define PP_PAIR_PATH_MAX 1024U
#define PP_PAIR_COMMAND_MAX 2048U
#define PP_PAIR_NAME_MAX 160U
#define PP_PAIR_CONFLICTING_ADDRESSES 0xC0000018UL
#define PP_PAIR_CHILD_NAME "fixed_hold.exe"
#define PP_PAIR_FAILURE_EXIT_CODE 1U

// The text that a wide string under construction holds: it keeps the room, never writes past
// it, and notes an overflow.
struct wide_text {
    wchar_t *characters;
    size_t capacity;
    size_t used;
    bool overflow;
};

static void wide_add_char(struct wide_text *text, wchar_t character) {
    if (text->used + 1U >= text->capacity) {
        text->overflow = true;
        return;
    }
    text->characters[text->used] = character;
    text->used++;
    text->characters[text->used] = L'\0';
}

static void wide_add_ascii(struct wide_text *text, const char *source) {
    for (size_t index = 0U; source[index] != '\0'; index++) {
        wide_add_char(text, (wchar_t)(unsigned char)source[index]);
    }
}

static void format_text(char *text, size_t size, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

static void format_text(char *text, size_t size, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(text, size, format, arguments);
    va_end(arguments);
    if (length < 0 || (size_t)length >= size) {
        text[0] = '\0';
    }
}

static void close_handle(HANDLE handle) {
    if (handle != NULL) {
        (void)CloseHandle(handle);
    }
}

// A child process, with its handles; process is NULL when none runs.
struct child {
    HANDLE process;
    HANDLE thread;
};

// Ends a child that is still running and closes its handles.
static void drop_child(struct child *child) {
    if (child->process != NULL && WaitForSingleObject(child->process, 0U) != WAIT_OBJECT_0) {
        (void)TerminateProcess(child->process, PP_PAIR_FAILURE_EXIT_CODE);
    }
    close_handle(child->thread);
    close_handle(child->process);
    child->thread = NULL;
    child->process = NULL;
}

// The path of fixed_hold.exe: this program's own path with the file name replaced. The path is
// in text, whose room holds it; false when it does not.
static bool child_path(struct wide_text *text) {
    wchar_t self[PP_PAIR_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, self, PP_PAIR_PATH_MAX);
    if (length == 0U || length >= PP_PAIR_PATH_MAX) {
        return false;
    }
    size_t folder = 0U;
    for (size_t index = 0U; index < length; index++) {
        if (self[index] == L'\\' || self[index] == L'/') {
            folder = index + 1U;
        }
    }
    for (size_t index = 0U; index < folder; index++) {
        wide_add_char(text, self[index]);
    }
    wide_add_ascii(text, PP_PAIR_CHILD_NAME);
    return (!text->overflow) != 0;
}

// Starts fixed_hold.exe with the arguments, as "<path>" <arguments>.
static bool start_child(struct pp_test_run *run, const char *arguments, struct child *child) {
    child->process = NULL;
    child->thread = NULL;
    wchar_t path[PP_PAIR_PATH_MAX] = {L'\0'};
    struct wide_text path_text = {path, PP_PAIR_PATH_MAX, 0U, false};
    if (!pp_test_check(run, child_path(&path_text), "the path of fixed_hold.exe is made")) {
        return false;
    }
    wchar_t command[PP_PAIR_COMMAND_MAX];
    struct wide_text text = {command, PP_PAIR_COMMAND_MAX, 0U, false};
    wide_add_char(&text, L'"');
    for (size_t index = 0U; path[index] != L'\0'; index++) {
        wide_add_char(&text, path[index]);
    }
    wide_add_ascii(&text, "\" ");
    wide_add_ascii(&text, arguments);
    if (!pp_test_check(run, (!text.overflow) != 0, "the child's command line fits")) {
        return false;
    }
    STARTUPINFOW startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = sizeof startup;
    PROCESS_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (!pp_test_check(run,
                       CreateProcessW(NULL, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup,
                                      &information) != FALSE,
                       "the child starts")) {
        return false;
    }
    child->process = information.hProcess;
    child->thread = information.hThread;
    return true;
}

// Waits for the child to exit, 60 seconds at most, and reads its exit code.
static bool wait_for_exit(struct pp_test_run *run, const struct child *child, DWORD *code) {
    if (!pp_test_check(run, WaitForSingleObject(child->process, PP_PAIR_WAIT_MS) == WAIT_OBJECT_0,
                       "the child exits within 60 seconds")) {
        return false;
    }
    return pp_test_check(run, GetExitCodeProcess(child->process, code) != FALSE,
                         "the child's exit code is read");
}

// Waits until the holder has set the event "ready", 60 seconds at most; a holder that exits
// first, as it does when its base is wrong, is a failed check.
static bool wait_for_ready(struct pp_test_run *run, HANDLE ready, const struct child *holder) {
    const HANDLE objects[2] = {ready, holder->process};
    const DWORD waited = WaitForMultipleObjects(2U, objects, FALSE, PP_PAIR_WAIT_MS);
    return pp_test_check(run, waited == WAIT_OBJECT_0,
                         "the holder signals that it is ready within 60 seconds");
}

// An exit code as the lines show it: a small one in decimal, a status as 0x and eight digits.
static void format_code(char *text, size_t size, DWORD code) {
    if (code <= 0xFFFFU) {
        format_text(text, size, "%lu", code);
    } else {
        format_text(text, size, "0x%08lX", code);
    }
}

// Starts a probe, waits for it and reads its exit code.
static bool run_probe(struct pp_test_run *run, DWORD *code) {
    struct child probe;
    bool done = false;
    if (start_child(run, "probe", &probe)) {
        done = wait_for_exit(run, &probe, code);
    }
    drop_child(&probe);
    return done;
}

// While the holder lives: a probe beside it, whose exit code is 0, or STATUS_CONFLICTING_ADDRESSES
// where the address space has room for one image of the base only.
static void probe_beside_holder(struct pp_test_run *run) {
    DWORD code = 0U;
    if (!run_probe(run, &code)) {
        return;
    }
    const bool known = (code == 0U || code == PP_PAIR_CONFLICTING_ADDRESSES) != 0;
    char text[PP_PAIR_NAME_MAX];
    format_code(text, sizeof text, code);
    if (pp_test_check(run, known, "the second instance exits with 0 or 0xC0000018")) {
        pp_test_line(run, "fixed_pair: a second instance beside the holder exited with %s", text);
    }
}

static void probe_after_holder(struct pp_test_run *run) {
    DWORD code = 0U;
    if (!run_probe(run, &code)) {
        return;
    }
    if (pp_test_check(run, code == 0U, "an instance after the holder's end exits with 0")) {
        pp_test_line(run, "fixed_pair: an instance after the holder's end exited with 0");
    }
}

// The run with the two events made and the holder started.
static void run_with_holder(struct pp_test_run *run, HANDLE ready, HANDLE release,
                            struct child *holder) {
    if (!wait_for_ready(run, ready, holder)) {
        return;
    }
    pp_test_line(run, "fixed_pair: the holder runs at its base");
    probe_beside_holder(run);
    if (!pp_test_check(run, SetEvent(release) != FALSE, "the holder is released")) {
        return;
    }
    DWORD code = 0U;
    if (!wait_for_exit(run, holder, &code)) {
        return;
    }
    if (pp_test_check(run, code == 0U, "the holder exits with 0")) {
        pp_test_line(run, "fixed_pair: the holder exited with %lu", code);
        probe_after_holder(run);
    }
}

int main(void) {
    struct pp_test_run run = {"fixed_pair", 0U, false};
    char ready_name[PP_PAIR_NAME_MAX];
    char release_name[PP_PAIR_NAME_MAX];
    format_text(ready_name, sizeof ready_name, "Local\\paneport-fixed-%lu-ready",
                GetCurrentProcessId());
    format_text(release_name, sizeof release_name, "Local\\paneport-fixed-%lu-release",
                GetCurrentProcessId());
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, ready_name);
    HANDLE release = CreateEventA(NULL, TRUE, FALSE, release_name);
    if (pp_test_check(&run, (ready != NULL && release != NULL) != 0, "the two events are made")) {
        char arguments[PP_PAIR_COMMAND_MAX / 4U];
        format_text(arguments, sizeof arguments, "hold %s %s", ready_name, release_name);
        struct child holder;
        if (start_child(&run, arguments, &holder)) {
            run_with_holder(&run, ready, release, &holder);
        }
        drop_child(&holder);
    }
    close_handle(release);
    close_handle(ready);
    return pp_test_finish(&run, 0);
}
