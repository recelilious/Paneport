// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "child_process.h"

#include <stdarg.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#define PP_CHILD_PATH_MAX 1024U
#define PP_CHILD_COMMAND_MAX 2048U
#define PP_CHILD_NAME_MAX 160U
#define PP_CHILD_CALL_NAME_MAX 120U

// The page as it is mapped: the program's bytes, and the call that stopped the child. The result
// is written after the name, and the parent reads both only once the child has ended.
struct shared_page {
    unsigned char program[PP_CHILD_PAGE_BYTES];
    LONG result;
    char call[PP_CHILD_CALL_NAME_MAX];
};

// ---- time ----

// QueryPerformanceCounter does not fail on a system that Paneport's programs run on, and its
// frequency never changes. The fallback of one tick for each microsecond keeps the arithmetic
// defined all the same.
static LONGLONG ticks_per_second(void) {
    LARGE_INTEGER frequency;
    frequency.QuadPart = 0;
    if (QueryPerformanceFrequency(&frequency) == FALSE || frequency.QuadPart <= 0) {
        return 1000000;
    }
    return frequency.QuadPart;
}

LONGLONG pp_ticks_now(void) {
    LARGE_INTEGER counter;
    counter.QuadPart = 0;
    (void)QueryPerformanceCounter(&counter);
    return counter.QuadPart;
}

LONGLONG pp_ticks_of_us(unsigned long long microseconds) {
    return (LONGLONG)(microseconds * (unsigned long long)ticks_per_second() / 1000000ULL);
}

LONGLONG pp_ticks_of_ms(unsigned long long milliseconds) {
    return pp_ticks_of_us(milliseconds * 1000ULL);
}

unsigned long long pp_ticks_to_us(LONGLONG ticks) {
    if (ticks <= 0) {
        return 0ULL;
    }
    return (unsigned long long)ticks * 1000000ULL / (unsigned long long)ticks_per_second();
}

bool pp_wait_for_count(HANDLE writer, const volatile LONG *counter, LONG value) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_COUNT_BOUND_MS);
    while (*counter < value) {
        // The wait is the pause between two looks. The writer may have raised the counter just
        // before it ended, so the last look comes after that.
        if (WaitForSingleObject(writer, 1U) != WAIT_TIMEOUT || pp_ticks_now() >= end) {
            return *counter >= value;
        }
    }
    return true;
}

// ---- the calls of a thread ----

void pp_calls_begin(struct pp_calls *calls) { calls->start = pp_ticks_now(); }

bool pp_calls_note(struct pp_calls *calls, const char *name, HRESULT result) {
    const LONGLONG ticks = pp_ticks_now() - calls->start;
    if (calls->longest == NULL || ticks > calls->longest_ticks) {
        calls->longest_ticks = ticks;
        calls->longest = name;
    }
    if (ticks > pp_ticks_of_ms(PP_CHILD_CALL_BOUND_MS)) {
        calls->slow++;
    }
    if (FAILED(result) && calls->failed == NULL) {
        calls->failed = name;
        calls->result = result;
    }
    return SUCCEEDED(result);
}

bool pp_calls_check(struct pp_test_run *run, const struct pp_calls *calls) {
    const bool worked = calls->failed == NULL;
    if (!pp_test_check(run, worked, "every call of the parent succeeds")) {
        pp_test_line(run, "%s: %s failed with 0x%08lx", run->program, calls->failed,
                     (unsigned long)calls->result);
    }
    const bool quick = calls->slow <= PP_CHILD_SLOW_CALLS;
    if (!pp_test_check(run, quick, "the calls of the parent stay quick")) {
        pp_test_line(run, "%s: %u calls took more than %u ms, the longest, %s, %llu ms",
                     run->program, calls->slow, PP_CHILD_CALL_BOUND_MS, calls->longest,
                     pp_ticks_to_us(calls->longest_ticks) / 1000ULL);
    }
    return (worked && quick) != 0;
}

// ---- a pseudo-random moment ----

// The next number of a xorshift sequence, which never comes to 0 from another number.
static unsigned next_random(unsigned *state) {
    unsigned value = *state;
    value ^= value << 13U;
    value ^= value >> 17U;
    value ^= value << 5U;
    *state = value;
    return value;
}

void pp_wait_part_of(unsigned *state, unsigned long long microseconds) {
    const unsigned long long permille = next_random(state) % 1000U;
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_us(microseconds * permille / 1000ULL);
    while (pp_ticks_now() < end) {
        (void)SwitchToThread();
    }
}

// ---- both sides ----

static void format_text(char *text, size_t size, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

// Formats a text that is known to fit; one that does not becomes empty, which no name is, so that
// the call that takes it fails.
static void format_text(char *text, size_t size, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(text, size, format, arguments);
    va_end(arguments);
    if (length < 0 || (size_t)length >= size) {
        text[0] = '\0';
    }
}

// The name of what the parent with this process id shares with its child of this number.
static void object_name(char *name, size_t size, const char *program, DWORD parent, unsigned number,
                        const char *what) {
    format_text(name, size, "Local\\paneport-%s-%lu-%u-%s", program, parent, number, what);
}

static void close_handle(HANDLE *handle) {
    if (*handle != NULL) {
        (void)CloseHandle(*handle);
        *handle = NULL;
    }
}

// ---- the parent's side of a child ----

static bool make_shared_objects(struct pp_test_run *run, struct pp_child *child, unsigned number) {
    char name[PP_CHILD_NAME_MAX];
    object_name(name, sizeof name, run->program, GetCurrentProcessId(), number, "page");
    child->section = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                                        sizeof(struct shared_page), name);
    if (!pp_test_check(run, child->section != NULL, "the child's page is made")) {
        return false;
    }
    child->page = MapViewOfFile(child->section, FILE_MAP_WRITE, 0U, 0U, 0U);
    if (!pp_test_check(run, child->page != NULL, "the child's page is mapped")) {
        return false;
    }
    object_name(name, sizeof name, run->program, GetCurrentProcessId(), number, "ready");
    child->ready = CreateEventA(NULL, TRUE, FALSE, name);
    return pp_test_check(run, child->ready != NULL, "the child's event is made");
}

// Writes the child's command line. The path is wide, because it may hold what no code page has; the
// rest is ASCII.
static bool make_command(wchar_t *command, size_t size, const char *role, unsigned number,
                         const char *option) {
    wchar_t self[PP_CHILD_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, self, PP_CHILD_PATH_MAX);
    if (length == 0U || length >= PP_CHILD_PATH_MAX) {
        return false;
    }
    const int written = swprintf(command, size, L"\"%ls\" %hs %lu %u %hs", self, role,
                                 GetCurrentProcessId(), number, option != NULL ? option : "");
    return written > 0;
}

// Returns the error of CreateProcess, or ERROR_SUCCESS once the child has started.
static DWORD start_process(struct pp_test_run *run, struct pp_child *child, const char *role,
                           unsigned number, const char *option) {
    wchar_t command[PP_CHILD_COMMAND_MAX];
    if (!pp_test_check(run, make_command(command, PP_CHILD_COMMAND_MAX, role, number, option),
                       "the child's command line is made")) {
        return ERROR_BAD_LENGTH;
    }
    STARTUPINFOW startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = sizeof startup;
    PROCESS_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (CreateProcessW(NULL, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, &information) ==
        FALSE) {
        const DWORD error = GetLastError();
        return error != ERROR_SUCCESS ? error : ERROR_GEN_FAILURE;
    }
    (void)CloseHandle(information.hThread);
    child->process = information.hProcess;
    return ERROR_SUCCESS;
}

bool pp_child_start(struct pp_test_run *run, struct pp_child *child, const char *role,
                    unsigned number, const char *option) {
    const DWORD error = pp_child_try_start(run, child, role, number, option);
    if (pp_test_check(run, error == ERROR_SUCCESS, "the child starts")) {
        return true;
    }
    pp_test_line(run, "%s: the start of the child failed with %lu", run->program, error);
    return false;
}

DWORD pp_child_try_start(struct pp_test_run *run, struct pp_child *child, const char *role,
                         unsigned number, const char *option) {
    memset(child, 0, sizeof *child);
    const DWORD error = make_shared_objects(run, child, number)
                            ? start_process(run, child, role, number, option)
                            : ERROR_OUTOFMEMORY;
    if (error != ERROR_SUCCESS) {
        pp_child_release(child);
    }
    return error;
}

// Prints the call that the ended child says stopped it, if it says one.
static void print_failed_call(struct pp_test_run *run, const struct pp_child *child) {
    const struct shared_page *page = child->page;
    if (page->call[0] != '\0') {
        pp_test_line(run, "%s: in the child, %.*s failed with 0x%08lx", run->program,
                     (int)PP_CHILD_CALL_NAME_MAX, page->call, (unsigned long)page->result);
    }
}

bool pp_child_wait_ready(struct pp_test_run *run, const struct pp_child *child) {
    // The event is the first handle, so it wins when the child ends right after it was ready.
    const HANDLE handles[2] = {child->ready, child->process};
    const DWORD waited = WaitForMultipleObjects(2U, handles, FALSE, PP_CHILD_SETUP_BOUND_MS);
    if (pp_test_check(run, waited == WAIT_OBJECT_0, "the child gets ready")) {
        return true;
    }
    DWORD code = 0U;
    if (waited == WAIT_OBJECT_0 + 1U && GetExitCodeProcess(child->process, &code) != FALSE) {
        pp_test_line(run, "%s: the child ended with %lu before it was ready", run->program, code);
        print_failed_call(run, child);
    } else {
        pp_test_line(run, "%s: the wait for the child returned %lu", run->program, waited);
    }
    return false;
}

bool pp_child_runs(const struct pp_child *child) {
    return WaitForSingleObject(child->process, 0U) == WAIT_TIMEOUT;
}

bool pp_child_ends_with(struct pp_test_run *run, const struct pp_child *child, DWORD code) {
    const LONGLONG start = pp_ticks_now();
    const DWORD waited = WaitForSingleObject(child->process, PP_CHILD_END_BOUND_MS);
    if (!pp_test_check(run, waited == WAIT_OBJECT_0, "the wait for the child's end returns")) {
        pp_test_line(run, "%s: the wait returned %lu after %llu ms", run->program, waited,
                     pp_ticks_to_us(pp_ticks_now() - start) / 1000ULL);
        return false;
    }
    DWORD actual = 0U;
    if (!pp_test_check(run, GetExitCodeProcess(child->process, &actual) != FALSE,
                       "the child's exit code is read")) {
        return false;
    }
    if (!pp_test_check(run, actual == code, "the child's exit code is right")) {
        pp_test_line(run, "%s: the exit code was %lu, not %lu", run->program, actual, code);
        print_failed_call(run, child);
        return false;
    }
    return true;
}

bool pp_child_kill(struct pp_test_run *run, const struct pp_child *child, DWORD code) {
    if (TerminateProcess(child->process, code) == FALSE) {
        // A process that has already ended refuses this, and its own exit code says why it did.
        const DWORD error = GetLastError();
        (void)pp_test_check(run, false, "the parent terminates the child");
        pp_test_line(run, "%s: TerminateProcess failed with %lu", run->program, error);
    }
    return pp_child_ends_with(run, child, code);
}

void pp_child_release(struct pp_child *child) {
    if (child->process != NULL && pp_child_runs(child)) {
        (void)TerminateProcess(child->process, PP_CHILD_EXIT_ORPHAN);
        (void)WaitForSingleObject(child->process, PP_CHILD_END_BOUND_MS);
    }
    close_handle(&child->process);
    if (child->page != NULL) {
        (void)UnmapViewOfFile(child->page);
        child->page = NULL;
    }
    close_handle(&child->section);
    close_handle(&child->ready);
}

// ---- the child's own side ----

// The number that text spells with one to ten decimal digits, or -1.
static long long parse_number(const char *text) {
    const size_t length = strlen(text);
    if (length == 0U || length > 10U) {
        return -1;
    }
    long long value = 0;
    for (size_t index = 0U; index < length; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return -1;
        }
        value = (value * 10) + (text[index] - '0');
    }
    return value;
}

bool pp_child_self_open(struct pp_child_self *self, const char *program, int argc,
                        char *const *argv) {
    memset(self, 0, sizeof *self);
    if (argc < 4 || argc > 5) {
        return false;
    }
    const long long parent = parse_number(argv[2]);
    const long long number = parse_number(argv[3]);
    if (parent < 0 || number < 0) {
        return false;
    }
    self->option = argc == 5 ? argv[4] : "";
    self->end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_LIFE_MS);
    self->parent = OpenProcess(SYNCHRONIZE, FALSE, (DWORD)parent);
    char name[PP_CHILD_NAME_MAX];
    object_name(name, sizeof name, program, (DWORD)parent, (unsigned)number, "ready");
    self->ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    object_name(name, sizeof name, program, (DWORD)parent, (unsigned)number, "page");
    self->section = OpenFileMappingA(FILE_MAP_WRITE, FALSE, name);
    if (self->parent == NULL || self->ready == NULL || self->section == NULL) {
        return false;
    }
    self->page = MapViewOfFile(self->section, FILE_MAP_WRITE, 0U, 0U, 0U);
    return self->page != NULL;
}

bool pp_child_self_ready(const struct pp_child_self *self) {
    return SetEvent(self->ready) != FALSE;
}

int pp_child_self_fail(const struct pp_child_self *self, const struct pp_calls *calls) {
    struct shared_page *page = self->page;
    if (calls->failed != NULL) {
        format_text(page->call, sizeof page->call, "%s", calls->failed);
        page->result = calls->result;
    }
    return PP_CHILD_EXIT_SETUP;
}

bool pp_child_self_over(const struct pp_child_self *self) {
    if (pp_ticks_now() >= self->end) {
        return true;
    }
    return WaitForSingleObject(self->parent, 0U) != WAIT_TIMEOUT;
}
