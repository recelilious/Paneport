// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// procs.exe: the multi-process program of M8.1 (S8.1.7). Its first argument names a role. A
// parent role starts children by running its own path with a child role and arguments, and
// prints one line for each check that passed; a check that failed prints the failure line of
// test_output instead. A child role prints nothing at all, because a child's standard output
// may be the parent's; it reports only through its exit code and the objects it shares. The
// names of kernel objects carry the parent's process id, so that runs never collide. Every wait
// is bounded, 60 seconds, or 240 in the stress role, and a timeout is a failed check that
// names it.
//
// Parent roles, and the case that runs each:
//   start      Starts "exit 7", waits, checks the exit code 7 and that the child's process id is
//              not the parent's. Case child_start.
//   cross      An anonymous pipe whose write end the child inherits by the value on its command
//              line, a named auto-reset event, a named section of 64 KiB and the exit code 42:
//              the child writes a message to the pipe, fills the section with a pattern of the
//              byte offsets, sets the event and exits. Case cross_process.
//   stress N   N children, 1 to 60. Each increments a counter in a named section, waits for a
//              named manual-reset event "go" and exits with 100 + its index. The parent waits
//              until the counter is N, sets the event and checks every exit code. Case
//              children_stress, with N = 25.
//   posix      The parent sets an environment variable, notes its current directory and keeps a
//              file open; the child changes the variable, sets another, changes its current
//              directory and makes and deletes a file of its own; after the child's exit the
//              parent finds its environment, its directory and its file unchanged. Case
//              posix_child.
//   suspended  Starts "mark <event>" with CREATE_SUSPENDED, checks that the child has not run
//              after 500 ms, resumes it and checks that it ran and exited with 0. Case
//              child_suspended.
//
// The five cases run in multi mode only (Wine as upstream), until S8.1.4 gives single mode a
// CreateProcess path (docs/design/pseudo-processes.md section 11). The outputs hold in both
// modes, so the cases then need only their "modes" member changed.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_PROCS_WAIT_MS 60000U
#define PP_PROCS_STRESS_WAIT_MS 240000U
#define PP_PROCS_POLL_MS 10U
#define PP_PROCS_SUSPENDED_MS 500U
#define PP_PROCS_PATH_MAX 1024U
#define PP_PROCS_COMMAND_MAX 2048U
#define PP_PROCS_NAME_MAX 160U
#define PP_PROCS_MAX_CHILDREN 60U
#define PP_PROCS_SECTION_SIZE 65536U
#define PP_PROCS_COUNTER_SECTION_SIZE 4096U
#define PP_PROCS_MESSAGE "hello through the pipe"
#define PP_PROCS_CROSS_EXIT_CODE 42U
#define PP_PROCS_STRESS_EXIT_BASE 100U
#define PP_PROCS_POSIX_EXIT_CODE 3U
#define PP_PROCS_FAILURE_EXIT_CODE 1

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

static void wide_add_wide(struct wide_text *text, const wchar_t *source) {
    for (size_t index = 0U; source[index] != L'\0'; index++) {
        wide_add_char(text, source[index]);
    }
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

// The name of a kernel object that the parent with this process id makes and its children open.
static void object_name(char *name, size_t size, DWORD parent, const char *what) {
    format_text(name, size, "Local\\paneport-procs-%lu-%s", parent, what);
}

// The unsigned number that text spells in decimal, in *value; false for anything else.
static bool parse_number(const char *text, unsigned long long *value) {
    if (text[0] == '\0') {
        return false;
    }
    unsigned long long result = 0U;
    for (size_t index = 0U; text[index] != '\0'; index++) {
        if (text[index] < '0' || text[index] > '9' || index >= 19U) {
            return false;
        }
        result = (result * 10U) + (unsigned long long)(text[index] - '0');
    }
    *value = result;
    return true;
}

static void close_handle(HANDLE handle) {
    if (handle != NULL && handle != INVALID_HANDLE_VALUE) {
        (void)CloseHandle(handle);
    }
}

static void close_child(PROCESS_INFORMATION *child) {
    close_handle(child->hThread);
    close_handle(child->hProcess);
    child->hThread = NULL;
    child->hProcess = NULL;
}

// Starts this program again, as "<own path>" <arguments>, and fills in child.
static bool start_child(struct pp_test_run *run, const char *arguments, BOOL inherit, DWORD flags,
                        PROCESS_INFORMATION *child) {
    memset(child, 0, sizeof *child);
    wchar_t self[PP_PROCS_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, self, PP_PROCS_PATH_MAX);
    const bool path_read = (length > 0U && length < PP_PROCS_PATH_MAX) != 0;
    if (!pp_test_check(run, path_read, "the program's own path is read")) {
        return false;
    }
    wchar_t command[PP_PROCS_COMMAND_MAX];
    struct wide_text text = {command, PP_PROCS_COMMAND_MAX, 0U, false};
    wide_add_char(&text, L'"');
    wide_add_wide(&text, self);
    wide_add_ascii(&text, "\" ");
    wide_add_ascii(&text, arguments);
    if (text.overflow) {
        return pp_test_check(run, false, "the child's command line fits");
    }

    STARTUPINFOW startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = sizeof startup;
    return pp_test_check(run,
                         CreateProcessW(NULL, command, NULL, NULL, inherit, flags, NULL, NULL,
                                        &startup, child) != FALSE,
                         "the child starts");
}

// Waits for the child to exit, 60 seconds at most, and reads its exit code.
static bool wait_for_exit(struct pp_test_run *run, HANDLE process, DWORD *code) {
    const DWORD waited = WaitForSingleObject(process, PP_PROCS_WAIT_MS);
    if (!pp_test_check(run, waited == WAIT_OBJECT_0, "the child exits within 60 seconds")) {
        return false;
    }
    return pp_test_check(run, GetExitCodeProcess(process, code) != FALSE,
                         "the child's exit code is read");
}

// Waits for the child, and prints that it exited with the code that it must have.
static bool expect_exit(struct pp_test_run *run, HANDLE process, DWORD expected) {
    DWORD code = 0U;
    if (!wait_for_exit(run, process, &code)) {
        return false;
    }
    if (!pp_test_check(run, code == expected, "the child exits with the expected code")) {
        return false;
    }
    pp_test_line(run, "procs: child exited with %lu", code);
    return true;
}

// Waits up to 60 seconds for a named or inherited event or other waitable object.
static bool wait_for_object(struct pp_test_run *run, HANDLE object, const char *what) {
    return pp_test_check(run, WaitForSingleObject(object, PP_PROCS_WAIT_MS) == WAIT_OBJECT_0, what);
}

// ---- start ----

static void run_start(struct pp_test_run *run) {
    PROCESS_INFORMATION child;
    if (!start_child(run, "exit 7", FALSE, 0U, &child)) {
        return;
    }
    const bool exited = expect_exit(run, child.hProcess, 7U);
    const DWORD child_id = GetProcessId(child.hProcess);
    const bool own_id = (child_id != 0U && child_id != GetCurrentProcessId()) != 0;
    if (pp_test_check(run, own_id, "the child has a process id of its own") && exited) {
        pp_test_line(run, "procs: child has its own process id");
    }
    close_child(&child);
}

static int child_exit(int argc, char *const *argv) {
    unsigned long long code = 0U;
    if (argc != 3 || !parse_number(argv[2], &code) || code > 255U) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    return (int)code;
}

// ---- cross ----

// The byte that the cross child writes at an offset of the shared section.
static unsigned char pattern_byte(size_t offset) {
    return (unsigned char)(((offset * 31U) + 7U + (offset >> 8U)) & 0xFFU);
}

// The objects of the cross role: the pipe's two ends, the event and the section.
struct cross_objects {
    HANDLE pipe_read;
    HANDLE pipe_write;
    HANDLE event;
    HANDLE section;
};

static bool create_cross_objects(struct pp_test_run *run, struct cross_objects *objects,
                                 DWORD self_id) {
    SECURITY_ATTRIBUTES inheritable;
    memset(&inheritable, 0, sizeof inheritable);
    inheritable.nLength = sizeof inheritable;
    inheritable.bInheritHandle = TRUE;
    if (!pp_test_check(
            run, CreatePipe(&objects->pipe_read, &objects->pipe_write, &inheritable, 0U) != FALSE,
            "the pipe is made")) {
        return false;
    }
    // Only the write end goes to the child.
    if (!pp_test_check(run,
                       SetHandleInformation(objects->pipe_read, HANDLE_FLAG_INHERIT, 0U) != FALSE,
                       "the read end is made private")) {
        return false;
    }
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, self_id, "cross-event");
    objects->event = CreateEventA(NULL, FALSE, FALSE, name);
    if (!pp_test_check(run, objects->event != NULL, "the event is made")) {
        return false;
    }
    object_name(name, sizeof name, self_id, "cross-section");
    objects->section = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                                          PP_PROCS_SECTION_SIZE, name);
    return pp_test_check(run, objects->section != NULL, "the section is made");
}

// Reads the pipe to its end, which comes when the child has exited and the parent holds no
// write end, and compares the text with the message.
static bool pipe_carried_message(struct pp_test_run *run, HANDLE pipe_read) {
    char text[sizeof PP_PROCS_MESSAGE + 8U];
    size_t total = 0U;
    for (;;) {
        DWORD done = 0U;
        if (ReadFile(pipe_read, text + total, (DWORD)(sizeof text - 1U - total), &done, NULL) ==
                FALSE ||
            done == 0U) {
            break;
        }
        total += done;
        if (total >= sizeof text - 1U) {
            break;
        }
    }
    text[total] = '\0';
    return pp_test_check(run, strcmp(text, PP_PROCS_MESSAGE) == 0,
                         "the pipe carried the child's message");
}

static bool section_holds_pattern(struct pp_test_run *run, HANDLE section) {
    const unsigned char *view = MapViewOfFile(section, FILE_MAP_READ, 0U, 0U, 0U);
    if (view == NULL) {
        return pp_test_check(run, false, "the section is mapped");
    }
    bool same = true;
    for (size_t offset = 0U; offset < PP_PROCS_SECTION_SIZE; offset++) {
        if (view[offset] != pattern_byte(offset)) {
            same = false;
            break;
        }
    }
    (void)UnmapViewOfFile(view);
    return pp_test_check(run, same, "the section holds the child's pattern");
}

static void report_cross(struct pp_test_run *run, struct cross_objects *objects, HANDLE process) {
    DWORD code = 0U;
    if (!wait_for_exit(run, process, &code)) {
        return;
    }
    if (pipe_carried_message(run, objects->pipe_read)) {
        pp_test_line(run, "procs: pipe carried \"%s\"", PP_PROCS_MESSAGE);
    }
    if (wait_for_object(run, objects->event, "the child sets the event within 60 seconds")) {
        pp_test_line(run, "procs: named event set by the child");
    }
    if (section_holds_pattern(run, objects->section)) {
        pp_test_line(run, "procs: shared memory holds the child's pattern");
    }
    if (pp_test_check(run, code == PP_PROCS_CROSS_EXIT_CODE, "the child exits with 42")) {
        pp_test_line(run, "procs: child exited with %lu", code);
    }
}

static void run_cross(struct pp_test_run *run) {
    struct cross_objects objects = {NULL, NULL, NULL, NULL};
    if (create_cross_objects(run, &objects, GetCurrentProcessId())) {
        char arguments[PP_PROCS_NAME_MAX];
        format_text(arguments, sizeof arguments, "cross-child %lu %llu", GetCurrentProcessId(),
                    (unsigned long long)(uintptr_t)objects.pipe_write);
        PROCESS_INFORMATION child;
        if (start_child(run, arguments, TRUE, 0U, &child)) {
            // The child holds its own copy, and the end of the pipe comes when it exits.
            close_handle(objects.pipe_write);
            objects.pipe_write = NULL;
            report_cross(run, &objects, child.hProcess);
            close_child(&child);
        }
    }
    close_handle(objects.pipe_write);
    close_handle(objects.pipe_read);
    close_handle(objects.event);
    close_handle(objects.section);
}

static bool child_write_pipe(HANDLE pipe) {
    DWORD done = 0U;
    const DWORD size = (DWORD)strlen(PP_PROCS_MESSAGE);
    const bool written = WriteFile(pipe, PP_PROCS_MESSAGE, size, &done, NULL) != FALSE;
    return (written && done == size) != 0;
}

static bool child_fill_section(DWORD parent) {
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, parent, "cross-section");
    HANDLE section = OpenFileMappingA(FILE_MAP_WRITE, FALSE, name);
    if (section == NULL) {
        return false;
    }
    unsigned char *view = MapViewOfFile(section, FILE_MAP_WRITE, 0U, 0U, 0U);
    if (view != NULL) {
        for (size_t offset = 0U; offset < PP_PROCS_SECTION_SIZE; offset++) {
            view[offset] = pattern_byte(offset);
        }
        (void)UnmapViewOfFile(view);
    }
    close_handle(section);
    return view != NULL;
}

static bool child_set_event(DWORD parent) {
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, parent, "cross-event");
    HANDLE event = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (event == NULL) {
        return false;
    }
    const bool set = SetEvent(event) != FALSE;
    close_handle(event);
    return set;
}

static int child_cross(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long pipe_value = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &pipe_value)) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    // The handle value that the parent passed: an inherited handle has the same value here.
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    HANDLE pipe = (HANDLE)(uintptr_t)pipe_value;
    const bool wrote = child_write_pipe(pipe);
    close_handle(pipe);
    const bool filled = child_fill_section((DWORD)parent);
    const bool set = child_set_event((DWORD)parent);
    if (wrote && filled && set) {
        return (int)PP_PROCS_CROSS_EXIT_CODE;
    }
    return PP_PROCS_FAILURE_EXIT_CODE;
}

// ---- stress ----

// The children of the stress role, with their process handles.
struct stress_children {
    HANDLE processes[PP_PROCS_MAX_CHILDREN];
    unsigned started;
};

static void stress_start_children(struct pp_test_run *run, struct stress_children *children,
                                  unsigned count) {
    for (unsigned index = 0U; index < count; index++) {
        char arguments[PP_PROCS_NAME_MAX];
        format_text(arguments, sizeof arguments, "stress-child %lu %u", GetCurrentProcessId(),
                    index);
        PROCESS_INFORMATION child;
        if (!start_child(run, arguments, FALSE, 0U, &child)) {
            return;
        }
        close_handle(child.hThread);
        children->processes[index] = child.hProcess;
        children->started++;
    }
}

// Waits until the counter shows every child, 240 seconds at most; a child that exits before
// "go" ends the wait.
static bool stress_wait_live(struct pp_test_run *run, const struct stress_children *children,
                             const volatile LONG *counter, unsigned count) {
    const ULONGLONG deadline = GetTickCount64() + PP_PROCS_STRESS_WAIT_MS;
    while ((unsigned)*counter < count) {
        for (unsigned index = 0U; index < children->started; index++) {
            if (WaitForSingleObject(children->processes[index], 0U) == WAIT_OBJECT_0) {
                return pp_test_check(run, false, "no child exits before the event is set");
            }
        }
        if (GetTickCount64() >= deadline) {
            return pp_test_check(run, false, "every child is live within 240 seconds");
        }
        Sleep(PP_PROCS_POLL_MS);
    }
    return true;
}

// Waits for every child with one limit of 240 seconds and checks each exit code.
static bool stress_wait_exits(struct pp_test_run *run, const struct stress_children *children) {
    const ULONGLONG deadline = GetTickCount64() + PP_PROCS_STRESS_WAIT_MS;
    bool all = true;
    for (unsigned index = 0U; index < children->started; index++) {
        const ULONGLONG now = GetTickCount64();
        const DWORD remaining = now < deadline ? (DWORD)(deadline - now) : 0U;
        DWORD code = 0U;
        const bool exited =
            WaitForSingleObject(children->processes[index], remaining) == WAIT_OBJECT_0;
        if (!pp_test_check(run, exited, "every child exits within 240 seconds")) {
            all = false;
            continue;
        }
        const bool read = GetExitCodeProcess(children->processes[index], &code) != FALSE;
        const bool expected = (read && code == PP_PROCS_STRESS_EXIT_BASE + index) != 0;
        if (!pp_test_check(run, expected, "every child exits with 100 plus its index")) {
            all = false;
        }
    }
    return all;
}

static void stress_stop_children(struct stress_children *children) {
    for (unsigned index = 0U; index < children->started; index++) {
        if (WaitForSingleObject(children->processes[index], 0U) != WAIT_OBJECT_0) {
            (void)TerminateProcess(children->processes[index], PP_PROCS_FAILURE_EXIT_CODE);
        }
        close_handle(children->processes[index]);
    }
}

static void stress_with_objects(struct pp_test_run *run, HANDLE go, volatile LONG *counter,
                                unsigned count) {
    struct stress_children children;
    memset(&children, 0, sizeof children);
    stress_start_children(run, &children, count);
    const bool live =
        (children.started == count && stress_wait_live(run, &children, counter, count)) != 0;
    if (live) {
        pp_test_line(run, "procs: %u children live", count);
    }
    const bool released = pp_test_check(run, SetEvent(go) != FALSE, "the event \"go\" is set");
    if (live && released && stress_wait_exits(run, &children)) {
        pp_test_line(run, "procs: %u children exited with their codes", count);
    }
    stress_stop_children(&children);
}

static void run_stress(struct pp_test_run *run, int argc, char *const *argv) {
    unsigned long long count = 0U;
    const bool valid = (argc == 3 && parse_number(argv[2], &count)) != 0;
    if (!valid || count < 1U || count > PP_PROCS_MAX_CHILDREN) {
        (void)pp_test_check(run, false, "the stress role takes a count from 1 to 60");
        return;
    }
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "stress-go");
    HANDLE go = CreateEventA(NULL, TRUE, FALSE, name);
    object_name(name, sizeof name, GetCurrentProcessId(), "stress-counter");
    HANDLE section = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                                        PP_PROCS_COUNTER_SECTION_SIZE, name);
    volatile LONG *counter = NULL;
    if (section != NULL) {
        counter = MapViewOfFile(section, FILE_MAP_WRITE, 0U, 0U, 0U);
    }
    if (go != NULL && section != NULL && counter != NULL) {
        *counter = 0;
        stress_with_objects(run, go, counter, (unsigned)count);
    } else {
        (void)pp_test_check(run, false, "the event and the counter's section are made");
    }
    if (counter != NULL) {
        (void)UnmapViewOfFile((LPCVOID)counter);
    }
    close_handle(section);
    close_handle(go);
}

static int child_stress(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long index = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &index) ||
        index >= PP_PROCS_MAX_CHILDREN) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "stress-counter");
    HANDLE section = OpenFileMappingA(FILE_MAP_WRITE, FALSE, name);
    object_name(name, sizeof name, (DWORD)parent, "stress-go");
    HANDLE go = OpenEventA(SYNCHRONIZE, FALSE, name);
    volatile LONG *counter = NULL;
    if (section != NULL) {
        counter = MapViewOfFile(section, FILE_MAP_WRITE, 0U, 0U, 0U);
    }
    int code = PP_PROCS_FAILURE_EXIT_CODE;
    if (go != NULL && counter != NULL) {
        (void)InterlockedIncrement(counter);
        if (WaitForSingleObject(go, PP_PROCS_STRESS_WAIT_MS) == WAIT_OBJECT_0) {
            code = (int)(PP_PROCS_STRESS_EXIT_BASE + (unsigned)index);
        }
    }
    if (counter != NULL) {
        (void)UnmapViewOfFile((LPCVOID)counter);
    }
    close_handle(section);
    close_handle(go);
    return code;
}

// ---- posix ----

#define PP_PROCS_PARENT_VARIABLE "PP_PROCS_PARENT"
#define PP_PROCS_CHILD_VARIABLE "PP_PROCS_CHILD"
#define PP_PROCS_FILE_TEXT "kept open by the parent"

// The path of a file with this name in the folder of GetTempPathW.
static bool temp_file_path(wchar_t *path, size_t capacity, const char *name) {
    const DWORD length = GetTempPathW((DWORD)capacity, path);
    if (length == 0U || length >= capacity) {
        return false;
    }
    struct wide_text text = {path, capacity, length, false};
    wide_add_ascii(&text, name);
    if (text.overflow) {
        return false;
    }
    return true;
}

static bool same_wide(const wchar_t *left, const wchar_t *right) {
    size_t index = 0U;
    while (left[index] != L'\0' && left[index] == right[index]) {
        index++;
    }
    return left[index] == right[index];
}

// Whether the variable has this value.
static bool variable_is(const char *name, const char *value) {
    char text[PP_PROCS_NAME_MAX];
    const DWORD length = GetEnvironmentVariableA(name, text, (DWORD)sizeof text);
    return (length > 0U && length < sizeof text && strcmp(text, value) == 0) != 0;
}

static bool variable_is_unset(const char *name) {
    char text[PP_PROCS_NAME_MAX];
    return (GetEnvironmentVariableA(name, text, (DWORD)sizeof text) == 0U &&
            GetLastError() == ERROR_ENVVAR_NOT_FOUND) != 0;
}

// The parent's state that the child must leave alone.
struct posix_parent {
    wchar_t directory[PP_PROCS_PATH_MAX];
    wchar_t file_path[PP_PROCS_PATH_MAX];
    HANDLE file;
};

static bool posix_prepare(struct pp_test_run *run, struct posix_parent *parent) {
    char name[PP_PROCS_NAME_MAX];
    format_text(name, sizeof name, "paneport-procs-%lu-parent.tmp", GetCurrentProcessId());
    const DWORD length = GetCurrentDirectoryW(PP_PROCS_PATH_MAX, parent->directory);
    const bool directory_read = (length > 0U && length < PP_PROCS_PATH_MAX) != 0;
    if (!pp_test_check(run, SetEnvironmentVariableA(PP_PROCS_PARENT_VARIABLE, "kept") != FALSE,
                       "the variable is set") ||
        !pp_test_check(run, directory_read, "the current directory is read") ||
        !pp_test_check(run, temp_file_path(parent->file_path, PP_PROCS_PATH_MAX, name),
                       "the temporary file's path is made")) {
        return false;
    }
    parent->file = CreateFileW(parent->file_path, GENERIC_READ | GENERIC_WRITE,
                               FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL,
                               CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    return pp_test_check(run, parent->file != INVALID_HANDLE_VALUE, "the file is made");
}

// Writes through the parent's handle, reads back from the start, and deletes the file.
static bool posix_file_still_works(struct pp_test_run *run, struct posix_parent *parent) {
    char text[sizeof PP_PROCS_FILE_TEXT];
    DWORD done = 0U;
    const DWORD size = (DWORD)strlen(PP_PROCS_FILE_TEXT);
    bool works = (WriteFile(parent->file, PP_PROCS_FILE_TEXT, size, &done, NULL) != FALSE &&
                  done == size && SetFilePointer(parent->file, 0, NULL, FILE_BEGIN) == 0U) != 0;
    if (works) {
        memset(text, 0, sizeof text);
        works = (ReadFile(parent->file, text, size, &done, NULL) != FALSE && done == size &&
                 strcmp(text, PP_PROCS_FILE_TEXT) == 0) != 0;
    }
    close_handle(parent->file);
    parent->file = INVALID_HANDLE_VALUE;
    const bool deleted = DeleteFileW(parent->file_path) != FALSE;
    const bool read_back =
        pp_test_check(run, works, "the file reads back what was written through its handle");
    const bool removed = pp_test_check(run, deleted, "the file is deleted");
    return (read_back && removed) != 0;
}

static void posix_report(struct pp_test_run *run, struct posix_parent *parent, HANDLE process) {
    if (!expect_exit(run, process, PP_PROCS_POSIX_EXIT_CODE)) {
        return;
    }
    const bool environment_kept = (variable_is_unset(PP_PROCS_CHILD_VARIABLE) &&
                                   variable_is(PP_PROCS_PARENT_VARIABLE, "kept")) != 0;
    if (pp_test_check(run, environment_kept,
                      "the child's changes to the environment stay in the child")) {
        pp_test_line(run, "procs: environment unchanged");
    }
    wchar_t directory[PP_PROCS_PATH_MAX];
    const DWORD length = GetCurrentDirectoryW(PP_PROCS_PATH_MAX, directory);
    const bool directory_kept =
        (length > 0U && length < PP_PROCS_PATH_MAX && same_wide(directory, parent->directory)) != 0;
    if (pp_test_check(run, directory_kept, "the child's change of directory stays in the child")) {
        pp_test_line(run, "procs: current directory unchanged");
    }
    if (posix_file_still_works(run, parent)) {
        pp_test_line(run, "procs: file handle still works");
    }
}

static void run_posix(struct pp_test_run *run) {
    struct posix_parent parent;
    memset(&parent, 0, sizeof parent);
    parent.file = INVALID_HANDLE_VALUE;
    if (posix_prepare(run, &parent)) {
        PROCESS_INFORMATION child;
        if (start_child(run, "posix-child", FALSE, 0U, &child)) {
            posix_report(run, &parent, child.hProcess);
            close_child(&child);
        }
    }
    close_handle(parent.file);
    if (parent.file_path[0] != L'\0') {
        (void)DeleteFileW(parent.file_path);
    }
}

// Makes, writes and deletes a file of the child's own.
static bool child_own_file(void) {
    char name[PP_PROCS_NAME_MAX];
    format_text(name, sizeof name, "paneport-procs-%lu-child.tmp", GetCurrentProcessId());
    wchar_t path[PP_PROCS_PATH_MAX];
    if (!temp_file_path(path, PP_PROCS_PATH_MAX, name)) {
        return false;
    }
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD done = 0U;
    const DWORD size = (DWORD)strlen(PP_PROCS_FILE_TEXT);
    const bool written =
        (WriteFile(file, PP_PROCS_FILE_TEXT, size, &done, NULL) != FALSE && done == size) != 0;
    close_handle(file);
    const bool deleted = DeleteFileW(path) != FALSE;
    return (written && deleted) != 0;
}

static int child_posix(int argc, char *const *argv) {
    (void)argv;
    if (argc != 2) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    const bool child_set = SetEnvironmentVariableA(PP_PROCS_CHILD_VARIABLE, "set") != FALSE;
    const bool parent_changed =
        SetEnvironmentVariableA(PP_PROCS_PARENT_VARIABLE, "changed") != FALSE;
    const bool moved = SetCurrentDirectoryW(L"C:\\") != FALSE;
    if (child_set && parent_changed && moved && child_own_file()) {
        return (int)PP_PROCS_POSIX_EXIT_CODE;
    }
    return PP_PROCS_FAILURE_EXIT_CODE;
}

// ---- suspended ----

static void suspended_report(struct pp_test_run *run, PROCESS_INFORMATION *child, HANDLE mark) {
    Sleep(PP_PROCS_SUSPENDED_MS);
    const bool idle = (WaitForSingleObject(mark, 0U) == WAIT_TIMEOUT &&
                       WaitForSingleObject(child->hProcess, 0U) == WAIT_TIMEOUT) != 0;
    if (pp_test_check(run, idle, "the suspended child has not run")) {
        pp_test_line(run, "procs: suspended child has not run");
    }
    if (!pp_test_check(run, ResumeThread(child->hThread) == 1U,
                       "the child's thread resumes from a suspend count of 1")) {
        return;
    }
    if (wait_for_object(run, mark, "the resumed child sets the event within 60 seconds")) {
        pp_test_line(run, "procs: resumed child ran");
    }
    (void)expect_exit(run, child->hProcess, 0U);
}

static void run_suspended(struct pp_test_run *run) {
    char name[PP_PROCS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "mark");
    HANDLE mark = CreateEventA(NULL, TRUE, FALSE, name);
    if (pp_test_check(run, mark != NULL, "the event is made")) {
        char arguments[PP_PROCS_NAME_MAX];
        format_text(arguments, sizeof arguments, "mark %s", name);
        PROCESS_INFORMATION child;
        if (start_child(run, arguments, FALSE, CREATE_SUSPENDED, &child)) {
            suspended_report(run, &child, mark);
            close_child(&child);
        }
    }
    close_handle(mark);
}

static int child_mark(int argc, char *const *argv) {
    if (argc != 3) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    HANDLE mark = OpenEventA(EVENT_MODIFY_STATE, FALSE, argv[2]);
    if (mark == NULL) {
        return PP_PROCS_FAILURE_EXIT_CODE;
    }
    const bool set = SetEvent(mark) != FALSE;
    close_handle(mark);
    if (set) {
        return 0;
    }
    return PP_PROCS_FAILURE_EXIT_CODE;
}

// ---- main ----

struct parent_role {
    const char *name;
    void (*run)(struct pp_test_run *run);
};

struct child_role {
    const char *name;
    int (*run)(int argc, char *const *argv);
};

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"exit", child_exit},         {"cross-child", child_cross}, {"stress-child", child_stress},
        {"posix-child", child_posix}, {"mark", child_mark},
    };
    static const struct parent_role k_parent_roles[] = {
        {"start", run_start},
        {"cross", run_cross},
        {"posix", run_posix},
        {"suspended", run_suspended},
    };

    struct pp_test_run run = {"procs", 0U, false};
    if (!pp_test_check(&run, argc >= 2, "the first argument names a role")) {
        return pp_test_finish(&run, 0);
    }
    for (size_t index = 0U; index < sizeof k_child_roles / sizeof k_child_roles[0]; index++) {
        if (strcmp(argv[1], k_child_roles[index].name) == 0) {
            return k_child_roles[index].run(argc, argv);
        }
    }
    bool found = false;
    for (size_t index = 0U; index < sizeof k_parent_roles / sizeof k_parent_roles[0]; index++) {
        if (strcmp(argv[1], k_parent_roles[index].name) == 0 && argc == 2) {
            found = true;
            k_parent_roles[index].run(&run);
        }
    }
    if (strcmp(argv[1], "stress") == 0) {
        found = true;
        run_stress(&run, argc, argv);
    }
    pp_test_check(&run, found, "the arguments are a role of the program");
    return pp_test_finish(&run, 0);
}
