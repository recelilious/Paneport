// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_leftovers.exe: the end-of-process programs of M8.1 (S8.1.7), for the four cases of
// docs/design/pseudo-processes.md section 11 that a Windows program can judge from its own side.
// Its first argument names a role. A parent role starts children by running its own path with a
// child role and arguments, and prints one line for each group of checks that passed; a check
// that failed prints the failure line of test_output instead. A child role prints nothing at
// all, because a child's standard output may be the parent's; it reports only through its exit
// code and the objects it shares, and it runs until it is ended, with a watch on the parent that
// ends it after 120 seconds if the parent is gone. The names of kernel objects carry the
// parent's process id, so that runs never collide, and so do the names of temporary files. Every
// wait is bounded, and a failed round ends and closes its child.
//
// Time is judged with the performance counter and generous bounds: a call of the parent may take
// 10 seconds before the check says it hung, which catches a stuck call and never a slow runner.
// A passing run prints fixed lines, with no measured value and no count of rounds. The one
// fixed duration is the stability window of 300 ms in which counters must not move.
//
// Parent roles, and the case that runs each:
//   exceptions N  N rounds, 1 to 1000. Each round starts a child whose six threads raise and
//                 handle exceptions with a vectored handler (one with a payload), loop on
//                 NtContinue after RtlCaptureContext, set their own context with
//                 SetThreadContext, take the slow path of a return (a user APC delivered in an
//                 alertable wait), and fault on guard pages that the handler re-arms. Each
//                 thread counts its iterations in a named section. The parent ends the child
//                 with TerminateProcess at pseudo-random moments (a fixed seed), among them
//                 those before the child's threads exist and, in every fourth round and the last,
//                 one after each thread has counted; after the child's handle is signalled no
//                 counter may move for 300 ms. Cases kill_in_exception, with N = 100, and
//                 kill_in_exception_short, with N = 20.
//   files N       N rounds, 1 to 1000. Each round starts a child with 128 open files of its own,
//                 whose four threads loop on ReadFile, WriteFile, CloseHandle with a reopen, and
//                 DuplicateHandle with DUPLICATE_CLOSE_SOURCE. The parent keeps 16 files of its
//                 own, which it opens, writes, reads and checks (content and size) before, while
//                 and after the child runs, and ends the child after a pseudo-random delay. In
//                 the end the parent's files are closed, opened again by name and checked, and
//                 every temporary file is deleted. Cases fd_reuse, with N = 80, and
//                 fd_reuse_short, with N = 20.
//   under_lock    Five rounds in which the child ends itself with ExitProcess and five in which
//                 the parent calls TerminateProcess, while the child's five threads loop on
//                 message-only window creation and DestroyWindow, the display devices
//                 (EnumDisplayDevicesW, EnumDisplaySettingsW), MapViewOfFile and UnmapViewOfFile
//                 of a section, CreateFileA and CloseHandle, and heap allocation. A thread of the
//                 parent calls the same window and display functions, allocates, takes a handled
//                 guard-page fault and reads a system metric, from before the child starts until
//                 200 ms after its end, and no call may take longer than the bound. Case
//                 exit_under_lock.
//   relaunch      Ten children, each started when the last has ended, each running a thread and
//                 a mapping and ending with its own known code; then ten children each killed
//                 while a thread of it is blocked in ReadFile on a pipe. Case relaunch_slots.
//
// The outputs hold in every mode. Single and pool mode, where all processes share one Unix process,
// run exceptions and files with fewer rounds, in the two short cases. What such a mode shows
// besides is checked elsewhere: the harness sees in the host's events that each child is reported
// once and that none is left behind, proc_states.exe compares the open descriptors and the memory
// after many children, proc_d3d11.exe ends children with a live Direct3D device, and proc_audio.exe
// ends children that play sound.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_LEFTOVERS_WAIT_MS 60000U
#define PP_LEFTOVERS_CLEANUP_MS 10000U
#define PP_LEFTOVERS_WATCH_MS 120000U
#define PP_LEFTOVERS_POLL_MS 5U
#define PP_LEFTOVERS_STILL_MS 300U
#define PP_LEFTOVERS_AFTER_END_MS 200U
#define PP_LEFTOVERS_CALL_BOUND_MS 10000ULL
#define PP_LEFTOVERS_PATH_MAX 1024U
#define PP_LEFTOVERS_COMMAND_MAX 2048U
#define PP_LEFTOVERS_NAME_MAX 160U
#define PP_LEFTOVERS_PAGE 4096U
// The two guarded pages lie apart by the allocation granularity, which is a multiple of every page
// size that a host of the runtime has. A page that shares a page of the host with a guarded one
// faults as long as that one is guarded, and two such pages would fault for ever.
#define PP_LEFTOVERS_GUARD_STRIDE 65536U
#define PP_LEFTOVERS_GUARD_BYTES ((size_t)PP_LEFTOVERS_GUARD_STRIDE + PP_LEFTOVERS_PAGE)
#define PP_LEFTOVERS_KILL_CODE 9U
#define PP_LEFTOVERS_EXIT_CODE 77U
#define PP_LEFTOVERS_WORK_CODE_BASE 20U
#define PP_LEFTOVERS_FAILURE_EXIT_CODE 1
#define PP_LEFTOVERS_WATCH_EXIT_CODE 2
#define PP_LEFTOVERS_SETUP_EXIT_CODE 3
#define PP_LEFTOVERS_MAX_ROUNDS 1000ULL
#define PP_LEFTOVERS_SEED 0x2545F491U
#define PP_LEFTOVERS_RAISE_CODE 0xE0505001UL
#define PP_LEFTOVERS_GUARD_CODE 0x80000001UL
#define PP_LEFTOVERS_RELAUNCH_COUNT 10U
#define PP_LEFTOVERS_LOCK_ROUNDS 5U

// The state of a pseudo-random sequence: a xorshift generator with a fixed seed, so that every
// run kills at the same moments.
struct random_state {
    unsigned value;
};

static unsigned random_next(struct random_state *state) {
    unsigned value = state->value;
    value ^= value << 13U;
    value ^= value >> 17U;
    value ^= value << 5U;
    state->value = value;
    return value;
}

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
static void object_name(char *name, size_t size, DWORD parent, const char *what, unsigned round) {
    format_text(name, size, "Local\\paneport-leftovers-%lu-%s-%u", parent, what, round);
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

// ---- time ----

static LONGLONG g_frequency = 1;

static LONGLONG counter_now(void) {
    LARGE_INTEGER counter;
    counter.QuadPart = 0;
    (void)QueryPerformanceCounter(&counter);
    return counter.QuadPart;
}

static void read_frequency(void) {
    LARGE_INTEGER frequency;
    frequency.QuadPart = 0;
    if (QueryPerformanceFrequency(&frequency) != FALSE && frequency.QuadPart > 0) {
        g_frequency = frequency.QuadPart;
    }
}

static unsigned long long ticks_to_ms(LONGLONG ticks) {
    return (unsigned long long)ticks * 1000ULL / (unsigned long long)g_frequency;
}

// A deadline and its test on QueryPerformanceCounter, not on the tick count, which Wine reads from
// shared data that the wineserver writes and which can come late on a loaded runner.
static LONGLONG deadline_after_ms(unsigned long long milliseconds) {
    return counter_now() + (LONGLONG)(milliseconds * (unsigned long long)g_frequency / 1000ULL);
}

static bool deadline_passed(LONGLONG deadline) { return counter_now() >= deadline; }

// ---- children ----

static void close_child(PROCESS_INFORMATION *child) {
    close_handle(child->hThread);
    close_handle(child->hProcess);
    child->hThread = NULL;
    child->hProcess = NULL;
}

// Ends a child that may still run, whatever the state of the round, and closes its handles.
static void end_child(PROCESS_INFORMATION *child) {
    if (child->hProcess != NULL && WaitForSingleObject(child->hProcess, 0U) != WAIT_OBJECT_0) {
        (void)TerminateProcess(child->hProcess, PP_LEFTOVERS_KILL_CODE);
        (void)WaitForSingleObject(child->hProcess, PP_LEFTOVERS_CLEANUP_MS);
    }
    close_child(child);
}

// Starts this program again, as "<own path>" <arguments>, and fills in child.
static bool start_child(struct pp_test_run *run, const char *arguments,
                        PROCESS_INFORMATION *child) {
    memset(child, 0, sizeof *child);
    wchar_t self[PP_LEFTOVERS_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, self, PP_LEFTOVERS_PATH_MAX);
    const bool path_read = (length > 0U && length < PP_LEFTOVERS_PATH_MAX) != 0;
    if (!pp_test_check(run, path_read, "the program's own path is read")) {
        return false;
    }
    wchar_t command[PP_LEFTOVERS_COMMAND_MAX];
    struct wide_text text = {command, PP_LEFTOVERS_COMMAND_MAX, 0U, false};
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
    return pp_test_check(
        run,
        CreateProcessW(NULL, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, child) != FALSE,
        "the child starts");
}

static bool kill_child(struct pp_test_run *run, HANDLE process) {
    return pp_test_check(run, TerminateProcess(process, PP_LEFTOVERS_KILL_CODE) != FALSE,
                         "the child is terminated");
}

// Waits for the child to end, 60 seconds at most, and checks its exit code.
static bool expect_exit_code(struct pp_test_run *run, HANDLE process, DWORD expected) {
    DWORD code = 0U;
    if (!pp_test_check(run, WaitForSingleObject(process, PP_LEFTOVERS_WAIT_MS) == WAIT_OBJECT_0,
                       "the child ends within 60 seconds")) {
        return false;
    }
    if (!pp_test_check(run, GetExitCodeProcess(process, &code) != FALSE,
                       "the child's exit code is read")) {
        return false;
    }
    if (code != expected) {
        pp_test_line(run, "proc_leftovers: the child's exit code was %lu, not %lu", code, expected);
    }
    return pp_test_check(run, code == expected, "the child ends with the exit code it was given");
}

// What a child does last: waits for its parent to end, 120 seconds at most.
static void watch_parent(DWORD parent) {
    HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, parent);
    if (process != NULL) {
        (void)WaitForSingleObject(process, PP_LEFTOVERS_WATCH_MS);
        close_handle(process);
    }
}

// A page of memory that the parent makes by name and its child opens.
struct shared_page {
    HANDLE section;
    void *view;
};

static bool shared_page_create(struct pp_test_run *run, struct shared_page *page,
                               const char *name) {
    page->view = NULL;
    page->section =
        CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U, PP_LEFTOVERS_PAGE, name);
    if (!pp_test_check(run, page->section != NULL, "the section is made")) {
        return false;
    }
    page->view = MapViewOfFile(page->section, FILE_MAP_WRITE, 0U, 0U, 0U);
    return pp_test_check(run, page->view != NULL, "the section is mapped");
}

static bool shared_page_open(struct shared_page *page, const char *name) {
    page->view = NULL;
    page->section = OpenFileMappingA(FILE_MAP_WRITE, FALSE, name);
    if (page->section != NULL) {
        page->view = MapViewOfFile(page->section, FILE_MAP_WRITE, 0U, 0U, 0U);
    }
    return page->view != NULL;
}

static void shared_page_close(struct shared_page *page) {
    if (page->view != NULL) {
        (void)UnmapViewOfFile(page->view);
    }
    close_handle(page->section);
    page->view = NULL;
    page->section = NULL;
}

// The temporary folder, with its closing backslash, as the process reads it.
static char g_temp_path[MAX_PATH];

static bool read_temp_path(void) {
    const DWORD length = GetTempPathA(MAX_PATH, g_temp_path);
    return (length > 0U && length < MAX_PATH) != 0;
}

// Deletes a file that a child may have had open: a file that is not there counts as deleted, and
// one that is still in use is tried again for a second.
static bool delete_file_again(const char *name) {
    for (unsigned attempt = 0U; attempt < 100U; attempt++) {
        if (DeleteFileA(name) != FALSE) {
            return true;
        }
        const DWORD error = GetLastError();
        if (error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND) {
            return true;
        }
        Sleep(10U);
    }
    return false;
}

// ---- guard pages and the vectored handler ----

// Two pages that both start guarded. Touching one of them faults once, and the handler guards
// the other one again, so that every later touch of the pair faults once as well.
static unsigned char *volatile g_guard_base;

static bool guard_page(unsigned char *page) {
    DWORD old = 0U;
    return VirtualProtect(page, PP_LEFTOVERS_PAGE, PAGE_READWRITE | PAGE_GUARD, &old) != FALSE;
}

static LONG WINAPI leftovers_handler(PEXCEPTION_POINTERS information) {
    const EXCEPTION_RECORD *record = information->ExceptionRecord;
    if (record->ExceptionCode == PP_LEFTOVERS_RAISE_CODE) {
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    unsigned char *base = g_guard_base;
    if (record->ExceptionCode == PP_LEFTOVERS_GUARD_CODE && record->NumberParameters >= 2U &&
        base != NULL) {
        const uintptr_t address = (uintptr_t)record->ExceptionInformation[1];
        const uintptr_t start = (uintptr_t)base;
        if (address >= start && address < start + PP_LEFTOVERS_GUARD_BYTES) {
            const size_t touched = (size_t)((address - start) / PP_LEFTOVERS_GUARD_STRIDE);
            (void)guard_page(base + ((1U - touched) * PP_LEFTOVERS_GUARD_STRIDE));
            return EXCEPTION_CONTINUE_EXECUTION;
        }
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

// Installs the handler and makes the guarded pair; false when either fails.
static bool install_guard_pages(void) {
    if (AddVectoredExceptionHandler(1U, leftovers_handler) == NULL) {
        return false;
    }
    unsigned char *base =
        VirtualAlloc(NULL, PP_LEFTOVERS_GUARD_BYTES, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (base == NULL) {
        return false;
    }
    if (!guard_page(base) || !guard_page(base + PP_LEFTOVERS_GUARD_STRIDE)) {
        return false;
    }
    g_guard_base = base;
    return true;
}

// Two writes, one to each page of the pair: each one faults, and the handler lets it go on.
static void touch_guard_pages(void) {
    volatile unsigned char *base = g_guard_base;
    base[0] = 1U;
    base[PP_LEFTOVERS_GUARD_STRIDE] = 1U;
}

// ---- exceptions ----

#define PP_LEFTOVERS_EXC_THREADS 6U

// What the exceptions child shares with its parent: one counter for each thread, the count of
// user APCs that ran, and the count of calls that failed, which no thread of a working system
// makes.
struct exc_shared {
    volatile LONG counts[PP_LEFTOVERS_EXC_THREADS];
    volatile LONG apcs;
    volatile LONG failures;
};

static volatile struct exc_shared *g_exc_shared;

// ntdll's NtContinue, which no header of mingw-w64 declares.
DECLSPEC_IMPORT LONG NTAPI NtContinue(CONTEXT *context, BOOLEAN test_alert);

static void exc_step_raise(volatile struct exc_shared *shared) {
    (void)shared;
    RaiseException(PP_LEFTOVERS_RAISE_CODE, 0U, 0U, NULL);
}

static void exc_step_raise_data(volatile struct exc_shared *shared) {
    static const ULONG_PTR k_information[3] = {1U, 2U, 3U};
    (void)shared;
    RaiseException(PP_LEFTOVERS_RAISE_CODE, 0U, 3U, k_information);
}

// Gives the calling function a frame-pointer frame. clang leaves the frame pointer out of an i686
// build, also of a function that it does not optimize, except where a function uses the address of
// its own frame.
#define PP_LEFTOVERS_KEEP_FRAME_POINTER()                                                          \
    do {                                                                                           \
        void *volatile frame = __builtin_frame_address(0);                                         \
        (void)frame;                                                                               \
    } while (false)

// Captures the thread's context, and continues from the capture once, through NtContinue. The
// local that tells the second pass from the first is volatile, and the function is built without
// optimization, so that it and its caller (exc_thread) keep nothing in registers and address
// their locals through the frame pointer. RtlCaptureContext does not capture the same point
// everywhere: Wine's returns to the instruction after the call, and the x86 one of Windows
// captures the return of the calling function, with the stack and frame pointers of its frame.
// With a frame-pointer frame in the function and in its caller, both give a thread that goes on
// in this function or in its caller, as if this function had returned, and the caller counts
// the step.
static void __attribute__((noinline, optnone))
exc_step_continue(volatile struct exc_shared *shared) {
    PP_LEFTOVERS_KEEP_FRAME_POINTER();
    CONTEXT context;
    volatile LONG resumed = 0;
    RtlCaptureContext(&context);
    if (resumed == 0) {
        resumed = 1;
        (void)NtContinue(&context, FALSE);
        // NtContinue returns only when it failed.
        (void)InterlockedIncrement(&shared->failures);
    }
}

// As exc_step_continue, with SetThreadContext on the thread's own handle.
static void __attribute__((noinline, optnone))
exc_step_set_context(volatile struct exc_shared *shared) {
    PP_LEFTOVERS_KEEP_FRAME_POINTER();
    CONTEXT context;
    volatile LONG resumed = 0;
    RtlCaptureContext(&context);
    if (resumed == 0) {
        resumed = 1;
        if (SetThreadContext(GetCurrentThread(), &context) == FALSE) {
            (void)InterlockedIncrement(&shared->failures);
        }
    }
}

static void WINAPI exc_apc(ULONG_PTR parameter) {
    (void)parameter;
    (void)InterlockedIncrement(&g_exc_shared->apcs);
}

// A user APC that the thread queues for itself runs in the alertable wait, and the wait's return
// is the slow path of the return to guest code.
static void exc_step_apc(volatile struct exc_shared *shared) {
    if (QueueUserAPC(exc_apc, GetCurrentThread(), 0U) == 0U) {
        (void)InterlockedIncrement(&shared->failures);
        return;
    }
    if (SleepEx(0U, TRUE) != WAIT_IO_COMPLETION) {
        (void)InterlockedIncrement(&shared->failures);
    }
}

static void exc_step_guard(volatile struct exc_shared *shared) {
    (void)shared;
    touch_guard_pages();
}

typedef void (*exc_step_function)(volatile struct exc_shared *shared);

static const exc_step_function k_exc_steps[PP_LEFTOVERS_EXC_THREADS] = {
    exc_step_raise,       exc_step_raise_data, exc_step_continue,
    exc_step_set_context, exc_step_apc,        exc_step_guard,
};

static const unsigned k_exc_slots[PP_LEFTOVERS_EXC_THREADS] = {0U, 1U, 2U, 3U, 4U, 5U};

static DWORD WINAPI __attribute__((optnone)) exc_thread(LPVOID parameter) {
    PP_LEFTOVERS_KEEP_FRAME_POINTER();
    const unsigned slot = *(const unsigned *)parameter;
    for (;;) {
        k_exc_steps[slot](g_exc_shared);
        (void)InterlockedIncrement(&g_exc_shared->counts[slot]);
    }
}

static int child_exceptions(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long round = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &round)) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "exceptions", (unsigned)round);
    struct shared_page page = {NULL, NULL};
    if (!shared_page_open(&page, name) || !install_guard_pages()) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    g_exc_shared = page.view;
    for (unsigned index = 0U; index < PP_LEFTOVERS_EXC_THREADS; index++) {
        HANDLE thread = CreateThread(NULL, 0U, exc_thread, (LPVOID)&k_exc_slots[index], 0U, NULL);
        if (thread == NULL) {
            return PP_LEFTOVERS_SETUP_EXIT_CODE;
        }
        close_handle(thread);
    }
    watch_parent((DWORD)parent);
    return PP_LEFTOVERS_WATCH_EXIT_CODE;
}

// Waits until every thread of the child has counted, 60 seconds at most; a child that ends
// before that fails the wait.
static bool exc_wait_progress(struct pp_test_run *run, const volatile struct exc_shared *shared,
                              HANDLE process) {
    const LONGLONG deadline = deadline_after_ms(PP_LEFTOVERS_WAIT_MS);
    for (;;) {
        bool all = true;
        for (unsigned index = 0U; index < PP_LEFTOVERS_EXC_THREADS; index++) {
            if (shared->counts[index] == 0) {
                all = false;
            }
        }
        if (all) {
            return true;
        }
        if (WaitForSingleObject(process, 0U) == WAIT_OBJECT_0) {
            return pp_test_check(run, false, "the child's threads count before it ends");
        }
        if (deadline_passed(deadline)) {
            return pp_test_check(run, false, "the child's threads count within 60 seconds");
        }
        Sleep(PP_LEFTOVERS_POLL_MS);
    }
}

// After the child's end no counter may move for 300 ms, and no call of the child failed.
static bool exc_counts_still(struct pp_test_run *run, const volatile struct exc_shared *shared) {
    LONG before[PP_LEFTOVERS_EXC_THREADS];
    for (unsigned index = 0U; index < PP_LEFTOVERS_EXC_THREADS; index++) {
        before[index] = shared->counts[index];
    }
    Sleep(PP_LEFTOVERS_STILL_MS);
    bool still = true;
    for (unsigned index = 0U; index < PP_LEFTOVERS_EXC_THREADS; index++) {
        if (shared->counts[index] != before[index]) {
            still = false;
        }
    }
    if (!pp_test_check(run, still, "no counter of the child moves after its end")) {
        return false;
    }
    return pp_test_check(run, shared->failures == 0, "no call of the child's threads failed");
}

// Ends the child at a pseudo-random moment, after the counting of a progress round or not.
static bool exc_end_child(struct pp_test_run *run, struct random_state *random,
                          const struct shared_page *page, PROCESS_INFORMATION *child,
                          bool progress) {
    const volatile struct exc_shared *shared = page->view;
    if (progress && !exc_wait_progress(run, shared, child->hProcess)) {
        return false;
    }
    unsigned range = 400U;
    if (progress) {
        range = 100U;
    }
    Sleep(random_next(random) % range);
    return (kill_child(run, child->hProcess) &&
            expect_exit_code(run, child->hProcess, PP_LEFTOVERS_KILL_CODE)) != 0;
}

static bool exc_round(struct pp_test_run *run, struct random_state *random, unsigned round,
                      bool progress) {
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "exceptions", round);
    struct shared_page page = {NULL, NULL};
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    bool ok = shared_page_create(run, &page, name);
    if (ok) {
        char arguments[PP_LEFTOVERS_NAME_MAX];
        format_text(arguments, sizeof arguments, "exceptions-child %lu %u", GetCurrentProcessId(),
                    round);
        ok = start_child(run, arguments, &child);
    }
    if (ok) {
        ok = (exc_end_child(run, random, &page, &child, progress) &&
              exc_counts_still(run, page.view)) != 0;
    }
    end_child(&child);
    shared_page_close(&page);
    return ok;
}

static void run_exceptions(struct pp_test_run *run, int argc, char *const *argv) {
    unsigned long long count = 0U;
    if (argc != 3 || !parse_number(argv[2], &count) || count < 1U ||
        count > PP_LEFTOVERS_MAX_ROUNDS) {
        (void)pp_test_check(run, false, "the count of rounds is from 1 to 1000");
        return;
    }
    struct random_state random = {PP_LEFTOVERS_SEED};
    bool ok = true;
    for (unsigned round = 0U; ok && round < (unsigned)count; round++) {
        const bool progress = ((round % 4U) == 3U || round + 1U == (unsigned)count) != 0;
        ok = exc_round(run, &random, round, progress);
    }
    if (ok) {
        pp_test_line(run, "proc_leftovers: every thread of a child counted before its kill");
        pp_test_line(run, "proc_leftovers: no counter moved after a child's end");
    }
}

// ---- files ----

#define PP_LEFTOVERS_OWN_FILES 16U
#define PP_LEFTOVERS_OWN_SIZE 4096U
#define PP_LEFTOVERS_CHILD_THREADS 4U
#define PP_LEFTOVERS_CHILD_SLOTS 32U
#define PP_LEFTOVERS_CHILD_FILES (PP_LEFTOVERS_CHILD_THREADS * PP_LEFTOVERS_CHILD_SLOTS)
#define PP_LEFTOVERS_CHUNK 64U

// The name of the child file with this index, for the parent with this process id and a round.
static void child_file_name(char *name, size_t size, DWORD parent, unsigned round, unsigned index) {
    format_text(name, size, "%splf-%lu-c%u-%u.tmp", g_temp_path, parent, round, index);
}

static HANDLE open_file(const char *name, DWORD access, DWORD disposition) {
    return CreateFileA(name, access, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL,
                       disposition, FILE_ATTRIBUTE_NORMAL, NULL);
}

static DWORD g_files_parent;
static unsigned g_files_round;
static HANDLE g_file_handles[PP_LEFTOVERS_CHILD_FILES];

static HANDLE open_slot_file(unsigned index, DWORD disposition) {
    char name[MAX_PATH];
    child_file_name(name, sizeof name, g_files_parent, g_files_round, index);
    return open_file(name, GENERIC_READ | GENERIC_WRITE, disposition);
}

static void files_step_read(unsigned base, unsigned iteration) {
    (void)iteration;
    unsigned char buffer[PP_LEFTOVERS_CHUNK];
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_CHILD_SLOTS; slot++) {
        DWORD done = 0U;
        HANDLE handle = g_file_handles[base + slot];
        (void)SetFilePointer(handle, 0, NULL, FILE_BEGIN);
        (void)ReadFile(handle, buffer, PP_LEFTOVERS_CHUNK, &done, NULL);
    }
}

static void files_step_write(unsigned base, unsigned iteration) {
    unsigned char buffer[PP_LEFTOVERS_CHUNK];
    memset(buffer, (int)(iteration & 0x7FU), sizeof buffer);
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_CHILD_SLOTS; slot++) {
        DWORD done = 0U;
        HANDLE handle = g_file_handles[base + slot];
        (void)SetFilePointer(handle, (LONG)((iteration % 64U) * PP_LEFTOVERS_CHUNK), NULL,
                             FILE_BEGIN);
        (void)WriteFile(handle, buffer, PP_LEFTOVERS_CHUNK, &done, NULL);
    }
}

static void files_step_reopen(unsigned base, unsigned iteration) {
    (void)iteration;
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_CHILD_SLOTS; slot++) {
        close_handle(g_file_handles[base + slot]);
        g_file_handles[base + slot] = open_slot_file(base + slot, OPEN_EXISTING);
    }
}

static void files_step_duplicate(unsigned base, unsigned iteration) {
    (void)iteration;
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_CHILD_SLOTS; slot++) {
        HANDLE handle = g_file_handles[base + slot];
        HANDLE copy = NULL;
        if (handle != INVALID_HANDLE_VALUE &&
            DuplicateHandle(GetCurrentProcess(), handle, GetCurrentProcess(), &copy, 0U, FALSE,
                            DUPLICATE_CLOSE_SOURCE | DUPLICATE_SAME_ACCESS) != FALSE) {
            g_file_handles[base + slot] = copy;
        }
    }
}

typedef void (*files_step_function)(unsigned base, unsigned iteration);

static const files_step_function k_files_steps[PP_LEFTOVERS_CHILD_THREADS] = {
    files_step_read,
    files_step_write,
    files_step_reopen,
    files_step_duplicate,
};

static const unsigned k_files_threads[PP_LEFTOVERS_CHILD_THREADS] = {0U, 1U, 2U, 3U};

// Each thread works on its own 32 files, so that no thread uses a handle another has closed;
// the handle table of the process is what they share.
static DWORD WINAPI files_thread(LPVOID parameter) {
    const unsigned thread = *(const unsigned *)parameter;
    for (unsigned iteration = 0U;; iteration++) {
        k_files_steps[thread](thread * PP_LEFTOVERS_CHILD_SLOTS, iteration);
    }
}

// Opens the child's 128 files, each with 64 bytes.
static bool files_open_all(void) {
    unsigned char buffer[PP_LEFTOVERS_CHUNK];
    memset(buffer, 0x5A, sizeof buffer);
    for (unsigned index = 0U; index < PP_LEFTOVERS_CHILD_FILES; index++) {
        DWORD done = 0U;
        HANDLE handle = open_slot_file(index, CREATE_ALWAYS);
        if (handle == INVALID_HANDLE_VALUE ||
            WriteFile(handle, buffer, PP_LEFTOVERS_CHUNK, &done, NULL) == FALSE) {
            return false;
        }
        g_file_handles[index] = handle;
    }
    return true;
}

static int child_files(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long round = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &round)) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    g_files_parent = (DWORD)parent;
    g_files_round = (unsigned)round;
    if (!read_temp_path() || !files_open_all()) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    for (unsigned index = 0U; index < PP_LEFTOVERS_CHILD_THREADS; index++) {
        HANDLE thread =
            CreateThread(NULL, 0U, files_thread, (LPVOID)&k_files_threads[index], 0U, NULL);
        if (thread == NULL) {
            return PP_LEFTOVERS_SETUP_EXIT_CODE;
        }
        close_handle(thread);
    }
    watch_parent((DWORD)parent);
    return PP_LEFTOVERS_WATCH_EXIT_CODE;
}

// The parent's own files: 16 of 4096 bytes, whose content follows from the slot and from the
// generation, the number of times the slot's file was made again.
struct own_files {
    HANDLE handle[PP_LEFTOVERS_OWN_FILES];
    char name[PP_LEFTOVERS_OWN_FILES][MAX_PATH];
    unsigned generation[PP_LEFTOVERS_OWN_FILES];
};

static unsigned char own_byte(unsigned slot, unsigned generation, unsigned offset) {
    return (unsigned char)(((offset * 5U) + (slot * 17U) + (generation * 29U) + 3U) & 0xFFU);
}

static void own_fill(unsigned char *buffer, unsigned slot, unsigned generation) {
    for (unsigned offset = 0U; offset < PP_LEFTOVERS_OWN_SIZE; offset++) {
        buffer[offset] = own_byte(slot, generation, offset);
    }
}

// Writes the whole content of the slot's file from its start.
static bool own_write(const struct own_files *files, unsigned slot) {
    unsigned char buffer[PP_LEFTOVERS_OWN_SIZE];
    own_fill(buffer, slot, files->generation[slot]);
    DWORD done = 0U;
    return (SetFilePointer(files->handle[slot], 0, NULL, FILE_BEGIN) == 0U &&
            WriteFile(files->handle[slot], buffer, PP_LEFTOVERS_OWN_SIZE, &done, NULL) != FALSE &&
            done == PP_LEFTOVERS_OWN_SIZE) != 0;
}

// Reads a file from its start and compares size and content with the slot's generation.
static bool own_matches(HANDLE handle, unsigned slot, unsigned generation) {
    unsigned char expected[PP_LEFTOVERS_OWN_SIZE];
    unsigned char buffer[PP_LEFTOVERS_OWN_SIZE];
    own_fill(expected, slot, generation);
    DWORD done = 0U;
    return (SetFilePointer(handle, 0, NULL, FILE_BEGIN) == 0U &&
            GetFileSize(handle, NULL) == PP_LEFTOVERS_OWN_SIZE &&
            ReadFile(handle, buffer, PP_LEFTOVERS_OWN_SIZE, &done, NULL) != FALSE &&
            done == PP_LEFTOVERS_OWN_SIZE && memcmp(buffer, expected, sizeof buffer) == 0) != 0;
}

// Makes the slot's file again, as the next generation, and writes it.
static bool own_open(struct own_files *files, unsigned slot) {
    close_handle(files->handle[slot]);
    files->generation[slot]++;
    files->handle[slot] = open_file(files->name[slot], GENERIC_READ | GENERIC_WRITE, CREATE_ALWAYS);
    return (files->handle[slot] != INVALID_HANDLE_VALUE && own_write(files, slot) &&
            own_matches(files->handle[slot], slot, files->generation[slot])) != 0;
}

static bool own_check_all(const struct own_files *files) {
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_OWN_FILES; slot++) {
        if (!own_matches(files->handle[slot], slot, files->generation[slot])) {
            return false;
        }
    }
    return true;
}

// Reads every file, then writes every file again and reads it, until the time is up.
static bool own_busy(const struct own_files *files, LONGLONG until) {
    do {
        if (!own_check_all(files)) {
            return false;
        }
        for (unsigned slot = 0U; slot < PP_LEFTOVERS_OWN_FILES; slot++) {
            if (!own_write(files, slot)) {
                return false;
            }
        }
    } while (!deadline_passed(until));
    return own_check_all(files);
}

static bool own_open_all(struct pp_test_run *run, struct own_files *files) {
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_OWN_FILES; slot++) {
        format_text(files->name[slot], MAX_PATH, "%splp-%lu-p%u.tmp", g_temp_path,
                    GetCurrentProcessId(), slot);
        files->handle[slot] = INVALID_HANDLE_VALUE;
        files->generation[slot] = 0U;
        if (!pp_test_check(run, own_open(files, slot), "the parent's file is made and written")) {
            return false;
        }
    }
    return true;
}

// Closes the parent's files, opens each by its name for reading, and compares it again; the
// files are deleted after that, whatever the result.
static bool own_finish(struct own_files *files) {
    bool ok = true;
    for (unsigned slot = 0U; slot < PP_LEFTOVERS_OWN_FILES; slot++) {
        close_handle(files->handle[slot]);
        files->handle[slot] = INVALID_HANDLE_VALUE;
        HANDLE handle = open_file(files->name[slot], GENERIC_READ, OPEN_EXISTING);
        if (handle == INVALID_HANDLE_VALUE || !own_matches(handle, slot, files->generation[slot])) {
            ok = false;
        }
        close_handle(handle);
        if (!delete_file_again(files->name[slot])) {
            ok = false;
        }
    }
    return ok;
}

static bool remove_child_files(struct pp_test_run *run, unsigned round) {
    bool ok = true;
    for (unsigned index = 0U; index < PP_LEFTOVERS_CHILD_FILES; index++) {
        char name[MAX_PATH];
        child_file_name(name, sizeof name, GetCurrentProcessId(), round, index);
        if (!delete_file_again(name)) {
            ok = false;
        }
    }
    return pp_test_check(run, ok, "the child's temporary files are deleted");
}

static bool files_end_child(struct pp_test_run *run, struct random_state *random,
                            struct own_files *files, PROCESS_INFORMATION *child, unsigned round) {
    const LONGLONG until = deadline_after_ms(random_next(random) % 300U);
    if (!pp_test_check(run, own_busy(files, until),
                       "the parent's files hold their content and size while the child runs")) {
        return false;
    }
    if (!kill_child(run, child->hProcess) ||
        !expect_exit_code(run, child->hProcess, PP_LEFTOVERS_KILL_CODE)) {
        return false;
    }
    // The first file made after the end may get a descriptor that the child's process held.
    return (pp_test_check(run, own_check_all(files),
                          "the parent's files hold their content and size after the child's end") &&
            pp_test_check(run, own_open(files, (round + 7U) % PP_LEFTOVERS_OWN_FILES),
                          "a file made after the child's end works")) != 0;
}

static bool files_round(struct pp_test_run *run, struct random_state *random,
                        struct own_files *files, unsigned round) {
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    bool ok = pp_test_check(run, own_open(files, round % PP_LEFTOVERS_OWN_FILES),
                            "a file made before the child starts works");
    if (ok) {
        char arguments[PP_LEFTOVERS_NAME_MAX];
        format_text(arguments, sizeof arguments, "files-child %lu %u", GetCurrentProcessId(),
                    round);
        ok = start_child(run, arguments, &child);
    }
    if (ok) {
        ok = files_end_child(run, random, files, &child, round);
    }
    end_child(&child);
    // The files go even after a failed round, so that no run leaves any behind.
    const bool removed = remove_child_files(run, round);
    return (ok && removed) != 0;
}

static void run_files(struct pp_test_run *run, int argc, char *const *argv) {
    unsigned long long count = 0U;
    if (argc != 3 || !parse_number(argv[2], &count) || count < 1U ||
        count > PP_LEFTOVERS_MAX_ROUNDS) {
        (void)pp_test_check(run, false, "the count of rounds is from 1 to 1000");
        return;
    }
    if (!pp_test_check(run, read_temp_path(), "the temporary folder is read")) {
        return;
    }
    static struct own_files files;
    struct random_state random = {PP_LEFTOVERS_SEED};
    bool ok = own_open_all(run, &files);
    for (unsigned round = 0U; ok && round < (unsigned)count; round++) {
        ok = files_round(run, &random, &files, round);
    }
    const bool finished = own_finish(&files);
    if (ok &&
        pp_test_check(run, finished, "the parent's files are the same when they are read again")) {
        pp_test_line(run, "proc_leftovers: the parent's files held their content and size");
        pp_test_line(run, "proc_leftovers: files made after each end worked");
        pp_test_line(run, "proc_leftovers: every temporary file was deleted");
    }
}

// ---- under_lock ----

#define PP_LEFTOVERS_LOCK_THREADS 5U

static volatile LONG g_lock_ready[PP_LEFTOVERS_LOCK_THREADS];
static HANDLE g_lock_section;
static char g_lock_file[MAX_PATH];

// Makes and destroys a message-only window, which goes through the window code of win32u and
// needs no display.
static void lock_step_window(unsigned iteration) {
    (void)iteration;
    HWND window = CreateWindowExW(0U, L"STATIC", L"", 0U, 0, 0, 1, 1, HWND_MESSAGE, NULL,
                                  GetModuleHandleW(NULL), NULL);
    if (window != NULL) {
        (void)DestroyWindow(window);
    }
}

static void lock_step_display(unsigned iteration) {
    (void)iteration;
    DISPLAY_DEVICEW device;
    memset(&device, 0, sizeof device);
    device.cb = (DWORD)sizeof device;
    (void)EnumDisplayDevicesW(NULL, 0U, &device, 0U);
    DEVMODEW mode;
    memset(&mode, 0, sizeof mode);
    mode.dmSize = (WORD)sizeof mode;
    (void)EnumDisplaySettingsW(NULL, ENUM_CURRENT_SETTINGS, &mode);
}

static void lock_step_map(unsigned iteration) {
    (void)iteration;
    unsigned char *view = MapViewOfFile(g_lock_section, FILE_MAP_WRITE, 0U, 0U, 0U);
    if (view != NULL) {
        view[0] = 1U;
        (void)UnmapViewOfFile(view);
    }
}

static void lock_step_file(unsigned iteration) {
    (void)iteration;
    HANDLE handle = open_file(g_lock_file, GENERIC_READ | GENERIC_WRITE, OPEN_ALWAYS);
    close_handle(handle);
}

static void lock_step_heap(unsigned iteration) {
    const size_t size = 16U + ((size_t)(iteration % 64U) * 128U);
    unsigned char *block = HeapAlloc(GetProcessHeap(), 0U, size);
    if (block != NULL) {
        memset(block, 0x11, size);
        (void)HeapFree(GetProcessHeap(), 0U, block);
    }
}

typedef void (*lock_step_function)(unsigned iteration);

static const lock_step_function k_lock_steps[PP_LEFTOVERS_LOCK_THREADS] = {
    lock_step_window, lock_step_display, lock_step_map, lock_step_file, lock_step_heap,
};

static const unsigned k_lock_slots[PP_LEFTOVERS_LOCK_THREADS] = {0U, 1U, 2U, 3U, 4U};

static DWORD WINAPI lock_thread(LPVOID parameter) {
    const unsigned slot = *(const unsigned *)parameter;
    for (unsigned iteration = 0U;; iteration++) {
        k_lock_steps[slot](iteration);
        if (iteration == 0U) {
            (void)InterlockedIncrement(&g_lock_ready[slot]);
        }
    }
}

// Starts the five loops of the child and waits until each has run once; false when one does not
// start or does not run within 60 seconds.
static bool lock_start_threads(void) {
    for (unsigned index = 0U; index < PP_LEFTOVERS_LOCK_THREADS; index++) {
        HANDLE thread = CreateThread(NULL, 0U, lock_thread, (LPVOID)&k_lock_slots[index], 0U, NULL);
        if (thread == NULL) {
            return false;
        }
        close_handle(thread);
    }
    const LONGLONG deadline = deadline_after_ms(PP_LEFTOVERS_WAIT_MS);
    for (;;) {
        bool all = true;
        for (unsigned index = 0U; index < PP_LEFTOVERS_LOCK_THREADS; index++) {
            if (g_lock_ready[index] == 0) {
                all = false;
            }
        }
        if (all) {
            return true;
        }
        if (deadline_passed(deadline)) {
            return false;
        }
        Sleep(PP_LEFTOVERS_POLL_MS);
    }
}

// The child's exit by itself or its wait for the parent's TerminateProcess.
static int child_lock(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long round = 0U;
    if (argc != 5 || !parse_number(argv[2], &parent) || !parse_number(argv[4], &round)) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    const bool self_exit = strcmp(argv[3], "exit") == 0;
    if (!self_exit && strcmp(argv[3], "kill") != 0) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    if (!read_temp_path()) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    format_text(g_lock_file, sizeof g_lock_file, "%splu-%lu-%u.tmp", g_temp_path, (DWORD)parent,
                (unsigned)round);
    g_lock_section =
        CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U, 65536U, NULL);
    if (g_lock_section == NULL || !lock_start_threads()) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    if (self_exit) {
        Sleep(10U + (((unsigned)round % 5U) * 10U));
        ExitProcess(PP_LEFTOVERS_EXIT_CODE);
    }
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "lock-ready", (unsigned)round);
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (ready == NULL || SetEvent(ready) == FALSE) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    watch_parent((DWORD)parent);
    return PP_LEFTOVERS_WATCH_EXIT_CODE;
}

// What the parent's calling thread notes: how many calls it made and the longest one, in
// counter ticks. The thread writes them, and the parent reads them after the thread's end.
struct probe {
    volatile LONG stop;
    volatile LONG calls;
    LONGLONG longest;
};

static struct probe g_probe;

static void probe_call(void (*call)(unsigned iteration), unsigned iteration) {
    const LONGLONG start = counter_now();
    call(iteration);
    const LONGLONG elapsed = counter_now() - start;
    if (elapsed > g_probe.longest) {
        g_probe.longest = elapsed;
    }
    (void)InterlockedIncrement(&g_probe.calls);
}

static void probe_guard(unsigned iteration) {
    (void)iteration;
    touch_guard_pages();
}

static void probe_metrics(unsigned iteration) {
    (void)iteration;
    (void)GetSystemMetrics(SM_CXSCREEN);
}

static DWORD WINAPI probe_thread(LPVOID parameter) {
    (void)parameter;
    for (unsigned iteration = 0U; g_probe.stop == 0; iteration++) {
        probe_call(lock_step_window, iteration);
        probe_call(lock_step_display, iteration);
        probe_call(lock_step_heap, iteration);
        probe_call(probe_guard, iteration);
        probe_call(probe_metrics, iteration);
        Sleep(1U);
    }
    return 0U;
}

// Waits for the child's "ready" event, which a child that ends first never sets; what names the
// check of a failure.
static bool wait_ready_or_end(struct pp_test_run *run, HANDLE ready, HANDLE process,
                              const char *what) {
    const HANDLE handles[2] = {ready, process};
    const DWORD waited = WaitForMultipleObjects(2U, handles, FALSE, PP_LEFTOVERS_WAIT_MS);
    return pp_test_check(run, waited == WAIT_OBJECT_0, what);
}

static bool lock_end_child(struct pp_test_run *run, struct random_state *random,
                           PROCESS_INFORMATION *child, HANDLE ready, bool self_exit) {
    if (self_exit) {
        return expect_exit_code(run, child->hProcess, PP_LEFTOVERS_EXIT_CODE);
    }
    if (!wait_ready_or_end(run, ready, child->hProcess, "the child's threads run before the end")) {
        return false;
    }
    Sleep(random_next(random) % 80U);
    return (kill_child(run, child->hProcess) &&
            expect_exit_code(run, child->hProcess, PP_LEFTOVERS_KILL_CODE)) != 0;
}

// Stops the calling thread of the parent and checks that it made calls and that none was long.
static bool lock_finish_probe(struct pp_test_run *run, HANDLE thread) {
    g_probe.stop = 1;
    const bool joined = WaitForSingleObject(thread, PP_LEFTOVERS_WAIT_MS) == WAIT_OBJECT_0;
    if (!pp_test_check(run, joined, "the parent's calling thread ends within 60 seconds")) {
        return false;
    }
    const unsigned long long longest = ticks_to_ms(g_probe.longest);
    if (longest > PP_LEFTOVERS_CALL_BOUND_MS) {
        pp_test_line(run, "proc_leftovers: a call of the parent took %llu ms", longest);
    }
    return (pp_test_check(run, g_probe.calls > 0, "the parent made calls during the round") &&
            pp_test_check(run, longest <= PP_LEFTOVERS_CALL_BOUND_MS,
                          "no call of the parent took longer than its bound")) != 0;
}

static bool lock_round(struct pp_test_run *run, struct random_state *random, unsigned round,
                       bool self_exit) {
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "lock-ready", round);
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    g_probe.stop = 0;
    g_probe.calls = 0;
    g_probe.longest = 0;
    bool ok = pp_test_check(run, ready != NULL, "the event is made");
    HANDLE thread = NULL;
    if (ok) {
        thread = CreateThread(NULL, 0U, probe_thread, NULL, 0U, NULL);
        ok = pp_test_check(run, thread != NULL, "the parent's calling thread starts");
    }
    if (ok) {
        char arguments[PP_LEFTOVERS_NAME_MAX];
        const char *mode = "kill";
        if (self_exit) {
            mode = "exit";
        }
        format_text(arguments, sizeof arguments, "lock-child %lu %s %u", GetCurrentProcessId(),
                    mode, round);
        ok = start_child(run, arguments, &child);
    }
    if (ok) {
        ok = lock_end_child(run, random, &child, ready, self_exit);
        Sleep(PP_LEFTOVERS_AFTER_END_MS);
    }
    if (thread != NULL) {
        ok = (lock_finish_probe(run, thread) && ok) != 0;
    }
    end_child(&child);
    close_handle(thread);
    close_handle(ready);
    char file[MAX_PATH];
    format_text(file, sizeof file, "%splu-%lu-%u.tmp", g_temp_path, GetCurrentProcessId(), round);
    return (delete_file_again(file) && ok) != 0;
}

static void run_under_lock(struct pp_test_run *run, int argc, char *const *argv) {
    (void)argv;
    if (!pp_test_check(run, argc == 2, "the role takes no argument") ||
        !pp_test_check(run, read_temp_path(), "the temporary folder is read") ||
        !pp_test_check(run, install_guard_pages(), "the guard pages are made")) {
        return;
    }
    struct random_state random = {PP_LEFTOVERS_SEED};
    bool exit_ok = true;
    for (unsigned round = 0U; exit_ok && round < PP_LEFTOVERS_LOCK_ROUNDS; round++) {
        exit_ok = lock_round(run, &random, round, true);
    }
    bool kill_ok = exit_ok;
    for (unsigned round = 0U; kill_ok && round < PP_LEFTOVERS_LOCK_ROUNDS; round++) {
        kill_ok = lock_round(run, &random, PP_LEFTOVERS_LOCK_ROUNDS + round, false);
    }
    if (exit_ok) {
        pp_test_line(run, "proc_leftovers: a child ended by its own ExitProcess while its "
                          "threads ran");
    }
    if (kill_ok) {
        pp_test_line(run, "proc_leftovers: a child ended by TerminateProcess while its threads "
                          "ran");
        pp_test_line(run, "proc_leftovers: no call of the parent took longer than its bound");
    }
}

// ---- relaunch ----

#define PP_LEFTOVERS_MARK_THREAD 0xA5000000UL
#define PP_LEFTOVERS_MARK_MAIN 0x5A000000UL

static DWORD WINAPI work_thread(LPVOID parameter) {
    volatile unsigned long *words = parameter;
    words[0] = PP_LEFTOVERS_MARK_THREAD;
    return 0U;
}

// A thread, a mapping of the parent's section and one of the child's own, and a known exit code.
static int child_work(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long round = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &round)) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "relaunch", (unsigned)round);
    struct shared_page page = {NULL, NULL};
    if (!shared_page_open(&page, name)) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    volatile unsigned long *words = page.view;
    HANDLE thread = CreateThread(NULL, 0U, work_thread, page.view, 0U, NULL);
    const bool joined =
        (thread != NULL && WaitForSingleObject(thread, PP_LEFTOVERS_WAIT_MS) == WAIT_OBJECT_0) != 0;
    close_handle(thread);
    HANDLE own = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U, 65536U, NULL);
    unsigned char *view = own != NULL ? MapViewOfFile(own, FILE_MAP_WRITE, 0U, 0U, 0U) : NULL;
    bool filled = view != NULL;
    for (size_t offset = 0U; view != NULL && offset < 65536U; offset++) {
        view[offset] = (unsigned char)(offset & 0xFFU);
    }
    for (size_t offset = 0U; view != NULL && offset < 65536U; offset++) {
        if (view[offset] != (unsigned char)(offset & 0xFFU)) {
            filled = false;
        }
    }
    if (view != NULL) {
        (void)UnmapViewOfFile(view);
    }
    close_handle(own);
    words[1] = PP_LEFTOVERS_MARK_MAIN + (unsigned long)round;
    shared_page_close(&page);
    if (joined && filled) {
        return (int)(PP_LEFTOVERS_WORK_CODE_BASE + (unsigned)round);
    }
    return PP_LEFTOVERS_FAILURE_EXIT_CODE;
}

static bool relaunch_work_round(struct pp_test_run *run, unsigned round) {
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "relaunch", round);
    struct shared_page page = {NULL, NULL};
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    bool ok = shared_page_create(run, &page, name);
    if (ok) {
        char arguments[PP_LEFTOVERS_NAME_MAX];
        format_text(arguments, sizeof arguments, "work-child %lu %u", GetCurrentProcessId(), round);
        ok = (start_child(run, arguments, &child) &&
              expect_exit_code(run, child.hProcess, PP_LEFTOVERS_WORK_CODE_BASE + round)) != 0;
    }
    if (ok) {
        const volatile unsigned long *words = page.view;
        ok = (pp_test_check(run, words[0] == PP_LEFTOVERS_MARK_THREAD,
                            "the child's thread wrote to the section") &&
              pp_test_check(run, words[1] == PP_LEFTOVERS_MARK_MAIN + round,
                            "the child's main thread wrote to the section")) != 0;
    }
    end_child(&child);
    shared_page_close(&page);
    return ok;
}

// The child of the second kind: a thread blocks in ReadFile on a pipe that nobody writes to.
static volatile LONG g_pipe_blocking;
static HANDLE g_pipe_read;

static DWORD WINAPI pipe_thread(LPVOID parameter) {
    (void)parameter;
    unsigned char byte = 0U;
    DWORD done = 0U;
    g_pipe_blocking = 1;
    (void)ReadFile(g_pipe_read, &byte, 1U, &done, NULL);
    return 0U;
}

static int child_pipe(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    unsigned long long round = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent) || !parse_number(argv[3], &round)) {
        return PP_LEFTOVERS_FAILURE_EXIT_CODE;
    }
    HANDLE write_end = NULL;
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "relaunch-pipe", (unsigned)round);
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (ready == NULL || CreatePipe(&g_pipe_read, &write_end, NULL, 0U) == FALSE ||
        CreateThread(NULL, 0U, pipe_thread, NULL, 0U, NULL) == NULL) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    const LONGLONG deadline = deadline_after_ms(PP_LEFTOVERS_WAIT_MS);
    while (g_pipe_blocking == 0 && !deadline_passed(deadline)) {
        Sleep(PP_LEFTOVERS_POLL_MS);
    }
    // The thread has set its flag; it is in the read, or about to be, when the event comes.
    Sleep(50U);
    if (g_pipe_blocking == 0 || SetEvent(ready) == FALSE) {
        return PP_LEFTOVERS_SETUP_EXIT_CODE;
    }
    watch_parent((DWORD)parent);
    return PP_LEFTOVERS_WATCH_EXIT_CODE;
}

static bool relaunch_pipe_round(struct pp_test_run *run, unsigned round) {
    char name[PP_LEFTOVERS_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "relaunch-pipe", round);
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    bool ok = pp_test_check(run, ready != NULL, "the event is made");
    if (ok) {
        char arguments[PP_LEFTOVERS_NAME_MAX];
        format_text(arguments, sizeof arguments, "pipe-child %lu %u", GetCurrentProcessId(), round);
        ok = (start_child(run, arguments, &child) &&
              wait_ready_or_end(run, ready, child.hProcess,
                                "the child's thread is in its pipe read before the end") &&
              kill_child(run, child.hProcess) &&
              expect_exit_code(run, child.hProcess, PP_LEFTOVERS_KILL_CODE)) != 0;
    }
    end_child(&child);
    close_handle(ready);
    return ok;
}

static void run_relaunch(struct pp_test_run *run, int argc, char *const *argv) {
    (void)argv;
    if (!pp_test_check(run, argc == 2, "the role takes no argument")) {
        return;
    }
    bool ok = true;
    for (unsigned round = 0U; ok && round < PP_LEFTOVERS_RELAUNCH_COUNT; round++) {
        ok = relaunch_work_round(run, round);
    }
    if (ok) {
        pp_test_line(run, "proc_leftovers: ten children ran a thread and a mapping and ended with "
                          "their own codes");
    }
    for (unsigned round = 0U; ok && round < PP_LEFTOVERS_RELAUNCH_COUNT; round++) {
        ok = relaunch_pipe_round(run, round);
    }
    if (ok) {
        pp_test_line(run, "proc_leftovers: ten children were killed in a read of a pipe, each "
                          "started after the last");
    }
}

// ---- main ----

struct parent_role {
    const char *name;
    void (*run)(struct pp_test_run *run, int argc, char *const *argv);
};

struct child_role {
    const char *name;
    int (*run)(int argc, char *const *argv);
};

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"exceptions-child", child_exceptions},
        {"files-child", child_files},
        {"lock-child", child_lock},
        {"work-child", child_work},
        {"pipe-child", child_pipe},
    };
    static const struct parent_role k_parent_roles[] = {
        {"exceptions", run_exceptions},
        {"files", run_files},
        {"under_lock", run_under_lock},
        {"relaunch", run_relaunch},
    };

    struct pp_test_run run = {"proc_leftovers", 0U, false};
    if (!pp_test_check(&run, argc >= 2, "the first argument names a role")) {
        return pp_test_finish(&run, 0);
    }
    read_frequency();
    for (size_t index = 0U; index < sizeof k_child_roles / sizeof k_child_roles[0]; index++) {
        if (strcmp(argv[1], k_child_roles[index].name) == 0) {
            return k_child_roles[index].run(argc, argv);
        }
    }
    bool found = false;
    for (size_t index = 0U; index < sizeof k_parent_roles / sizeof k_parent_roles[0]; index++) {
        if (strcmp(argv[1], k_parent_roles[index].name) == 0) {
            found = true;
            k_parent_roles[index].run(&run, argc, argv);
        }
    }
    pp_test_check(&run, found, "the arguments are a role of the program");
    return pp_test_finish(&run, 0);
}
