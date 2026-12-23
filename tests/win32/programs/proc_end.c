// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_end.exe: the end-of-process program of M8.1 (S8.1.7). Its first argument names a role. A
// parent role starts children by running its own path with a child role and arguments, and
// prints one fixed line for each stage that passed; a check that failed prints the failure line
// of test_output instead. A child role prints nothing, because a child's standard output may be
// the parent's; it reports only through its exit code and the objects it shares, and the one
// exception is the launcher's child, whose late line is the point of its case. The names of
// kernel objects carry the parent's process id. Every wait is bounded, and no check depends on a
// small fixed duration: "the parent's wait returns at once" is a wait of at most 30 seconds that
// must return WAIT_OBJECT_0, timed with QueryPerformanceCounter, and the time appears only in
// the line of a failure. A passing run prints fixed lines with no measured value and no count of
// children, so that one expected file serves every count. A parent that fails a check ends and
// closes any child that is still running before it goes on.
//
// Parent roles, and the case that runs each (the design's table is in
// docs/design/pseudo-processes.md section 11, "The end-of-process cases"):
//   parked          A child with eleven threads, each about to park in one wait: a critical
//                   section that the main thread holds, an SRW lock held exclusively, a condition
//                   variable, WaitOnAddress, Sleep(INFINITE), a long finite Sleep,
//                   WaitForSingleObject, an alertable SleepEx, GetMessage, a thread that owns a
//                   message-only window and never pumps it, and a thread whose SendMessage to
//                   that window is never answered. The child tells the parent once every thread
//                   has counted itself in, and the main thread waits a moment more. Then the
//                   parent ends it with TerminateProcess and its own code; a second child ends
//                   itself with ExitProcess from its main thread. Case kill_parked.
//   suspended       A child with a thread that the main thread suspended while it spins in guest
//                   code, one suspended inside a loop of system calls (SetEvent) and one created
//                   suspended; the parent terminates the child. Then the child_suspended variant:
//                   the parent creates a child CREATE_SUSPENDED and terminates it instead of
//                   resuming it. Case kill_suspended. The design also asks for a native program
//                   next to the x86-64 one, for FEX's cooperative path; the build has no ARM64
//                   target, so that program is left for later.
//   start_sweep N   N children, 1 to 1000, each ended by TerminateProcess after a delay that
//                   grows from 0 in steps of 2 ms and starts again at 0 after 50 ms; a child
//                   role never ends on its own (it waits 5 minutes at most, then exits with
//                   code 3), so the exit code is always the termination code. Then three
//                   children terminated while they create threads in a loop, and then a child
//                   that creates a message-only window and exits with code 5. The case passes
//                   N = 100 in multi mode, where every start costs real time, and 52, two rounds
//                   of the delays, in single and pool mode. Cases kill_at_start and
//                   kill_at_start_short.
//   stack_overflow  A child whose main thread grows its stack past the last page (frames
//                   of 1 KiB each, called one from the next) and ends with STATUS_STACK_OVERFLOW
//                   0xC00000FD as its exit code; then a second child that runs normally. No
//                   frame of the child handles the fault. A process-wide filter that returns
//                   EXCEPTION_EXECUTE_HANDLER ends the process with the exception code, so
//                   that Wine's own report of an unhandled exception, which the harness counts
//                   as a failure of the run, does not appear in the error output. Case
//                   fault_then_start.
//   launcher [ms]   The program starts a child that inherits its standard handles and a
//                   duplicate of the parent's own process handle, passed by value on the command
//                   line, and then ends. The child checks that its standard output is a handle
//                   of a known type and sets a named event, which the parent waits for (60
//                   seconds at most, and a child that ends first fails the wait at once) before
//                   it prints its line and ends. The child then waits for the parent's end on
//                   that handle (at most 60 seconds), waits ms milliseconds more (5000 when the
//                   argument is left out), writes one line to its standard output and exits.
//                   Cases launcher_exit_event and launcher_exit_event_single; see below.
//
// What the harness does with the launcher's child in multi mode (tests/runtime/harness/child.c,
// collect): it waits for the program's own process to end, reads the output for
// PP_CHILD_DRAIN_MS, 2000 ms, more while a pipe is still open, and then ends the whole process
// group. A line that the child writes after that is lost, and a line that it writes before it is
// captured after "result: pass", so a child that wrote at once would make the output depend on
// how fast the runner wakes it. The default delay of 5000 ms puts the line past the drain, so in
// multi mode the output is exactly the parent's lines, whichever way the runner is loaded. The
// expected file of the case is that output. The check of the host's exit event (Q8 (c), section
// 7.4 of the design) is for single and pool mode, where the case launcher_exit_event_single runs
// with the argument 2000, which leaves the host the time to report the launcher's end before the
// child writes. Its expected file has one more line after the result line, "proc_end: the
// launcher's child ran after the launcher ended", which is what the child writes.
//
// What this program leaves to S8.1.4, because a Windows program cannot see it: the reaper's line
// ("the record reaped within 1 s"), every record reaped, no thread left in read, the host's test
// hooks (the guest fault handler's count of callers read as 0 after the stack overflow, and
// setting the handler again within a bound), the test pause points before init_first_thread,
// get_startup_info and init_process_done, the kill during the session's first init_user, the run
// that delays the server's read, and the host's exit event of the launcher case. This program
// checks what the parent sees: the waits return, the exit codes are right, and the next child
// starts.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The bound of a wait for a process to end after its termination, and of the waits that a
// child's setup needs.
#define PP_END_BOUND_MS 30000U
#define PP_END_SETUP_MS 60000U
// A child that nothing ends waits this long, then exits with PP_END_FAILURE_CODE.
#define PP_END_IDLE_MS 300000U
#define PP_END_SETTLE_MS 300U
#define PP_END_NOT_RUN_MS 500U
#define PP_END_PATH_MAX 1024U
#define PP_END_COMMAND_MAX 2048U
#define PP_END_NAME_MAX 160U
#define PP_END_LONG_SLEEP_MS 3600000U

#define PP_END_FAILURE_CODE 3UL
#define PP_END_PARKED_TERMINATE_CODE 77UL
#define PP_END_PARKED_EXIT_CODE 23UL
#define PP_END_SUSPENDED_TERMINATE_CODE 78UL
#define PP_END_CREATED_SUSPENDED_CODE 79UL
#define PP_END_SWEEP_TERMINATE_CODE 91UL
#define PP_END_SPAWN_TERMINATE_CODE 92UL
#define PP_END_WINDOW_EXIT_CODE 5UL
#define PP_END_NEXT_EXIT_CODE 9UL
#define PP_END_STACK_OVERFLOW_CODE 0xC00000FDUL

#define PP_END_SWEEP_STEPS 26U
#define PP_END_SWEEP_STEP_MS 2U
#define PP_END_SWEEP_MAX 1000U
#define PP_END_SPAWN_ROUNDS 3U
#define PP_END_SPAWN_ENOUGH 20U
#define PP_END_SPAWN_STACK_BYTES 65536U
#define PP_END_FRAME_BYTES 1024U
#define PP_END_GUARANTEE_BYTES 65536U
#define PP_END_OVERFLOW_DEPTH 1000000U
#define PP_END_LAUNCHER_DELAY_MS 5000U
#define PP_END_LAUNCHER_LINE "proc_end: the launcher's child ran after the launcher ended\n"

// ---- helpers ----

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
    format_text(name, size, "Local\\paneport-proc-end-%lu-%s", parent, what);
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

// A stopwatch on QueryPerformanceCounter, for the deadlines and for the line of a failure; the
// reading never goes into a line of a passing run.
struct stopwatch {
    LARGE_INTEGER start;
    LARGE_INTEGER frequency;
};

static void stopwatch_start(struct stopwatch *watch) {
    (void)QueryPerformanceFrequency(&watch->frequency);
    (void)QueryPerformanceCounter(&watch->start);
}

static unsigned long long stopwatch_milliseconds(const struct stopwatch *watch) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    if (watch->frequency.QuadPart <= 0) {
        return 0U;
    }
    return (unsigned long long)(((now.QuadPart - watch->start.QuadPart) * 1000) /
                                watch->frequency.QuadPart);
}

// Whether the stopwatch has run for limit milliseconds or more, on QueryPerformanceCounter and not
// on the tick count, which Wine reads from shared data that the wineserver writes and which can
// come late on a loaded runner.
static bool stopwatch_expired(const struct stopwatch *watch, unsigned long long limit) {
    return stopwatch_milliseconds(watch) >= limit;
}

// Ends a child that is still running, waits for it within the bound, and closes its handles.
static void release_child(PROCESS_INFORMATION *child) {
    if (child->hProcess != NULL) {
        if (WaitForSingleObject(child->hProcess, 0U) == WAIT_TIMEOUT) {
            (void)TerminateProcess(child->hProcess, PP_END_FAILURE_CODE);
            (void)WaitForSingleObject(child->hProcess, PP_END_BOUND_MS);
        }
    }
    close_handle(child->hThread);
    close_handle(child->hProcess);
    child->hThread = NULL;
    child->hProcess = NULL;
}

// Starts this program again, as "<own path>" <arguments>, and fills in child. A null startup
// means no startup information beyond its size.
static bool start_child(struct pp_test_run *run, const char *arguments, BOOL inherit, DWORD flags,
                        STARTUPINFOA *startup, PROCESS_INFORMATION *child) {
    memset(child, 0, sizeof *child);
    char self[PP_END_PATH_MAX];
    const DWORD length = GetModuleFileNameA(NULL, self, PP_END_PATH_MAX);
    const bool path_read = (length > 0U && length < PP_END_PATH_MAX) != 0;
    if (!pp_test_check(run, path_read, "the program's own path is read")) {
        return false;
    }
    char command[PP_END_COMMAND_MAX];
    format_text(command, sizeof command, "\"%s\" %s", self, arguments);
    if (!pp_test_check(run, command[0] != '\0', "the child's command line fits")) {
        return false;
    }
    STARTUPINFOA plain;
    memset(&plain, 0, sizeof plain);
    plain.cb = sizeof plain;
    return pp_test_check(run,
                         CreateProcessA(NULL, command, NULL, NULL, inherit, flags, NULL, NULL,
                                        startup != NULL ? startup : &plain, child) != FALSE,
                         "the child starts");
}

// Waits for the process to end, 30 seconds at most, and requires WAIT_OBJECT_0.
static bool wait_ended(struct pp_test_run *run, HANDLE process, const char *what) {
    struct stopwatch watch;
    stopwatch_start(&watch);
    const DWORD waited = WaitForSingleObject(process, PP_END_BOUND_MS);
    const bool ended = pp_test_check(run, waited == WAIT_OBJECT_0, what);
    if (!ended) {
        pp_test_line(run, "proc_end: the wait returned %lu after %llu ms", waited,
                     stopwatch_milliseconds(&watch));
    }
    return ended;
}

// Reads the exit code of an ended process and requires it to be the expected one.
static bool exit_code_is(struct pp_test_run *run, HANDLE process, DWORD expected) {
    DWORD code = 0U;
    if (!pp_test_check(run, GetExitCodeProcess(process, &code) != FALSE,
                       "the child's exit code is read")) {
        return false;
    }
    const bool same = pp_test_check(run, code == expected, "the child's exit code is the expected");
    if (!same) {
        pp_test_line(run, "proc_end: the exit code was %lu, not %lu", code, expected);
    }
    return same;
}

// Waits for the event that a child sets, or for the child's end, whichever comes first, 60
// seconds at most. The event is the first handle, so it wins when both are signalled.
static bool wait_ready(struct pp_test_run *run, HANDLE ready, HANDLE process) {
    const HANDLE handles[2] = {ready, process};
    const DWORD waited = WaitForMultipleObjects(2U, handles, FALSE, PP_END_SETUP_MS);
    return pp_test_check(run, waited == WAIT_OBJECT_0, "the child reports before it ends");
}

// A child that nothing has ended waits here, which is 5 minutes at most, and then fails.
static int idle_until_ended(void) {
    HANDLE never = CreateEventA(NULL, TRUE, FALSE, NULL);
    if (never != NULL) {
        (void)WaitForSingleObject(never, PP_END_IDLE_MS);
    }
    return (int)PP_END_FAILURE_CODE;
}

static HWND make_message_window(void) {
    return CreateWindowExA(0U, "STATIC", "", 0U, 0, 0, 0, 0, HWND_MESSAGE, NULL,
                           GetModuleHandleA(NULL), NULL);
}

// ---- parked ----

// What the threads of the parked child share. The main thread holds `contended` and `exclusive`
// from before the threads start.
struct parked_state {
    CRITICAL_SECTION contended;
    SRWLOCK exclusive;
    SRWLOCK condition_lock;
    CONDITION_VARIABLE condition;
    volatile LONG address_word;
    HANDLE never;
    HANDLE window_ready;
    HWND window;
    volatile LONG parked;
    volatile LONG failed;
};

static struct parked_state g_parked;

typedef BOOL(WINAPI *wait_on_address_function)(volatile VOID *address, PVOID compare, SIZE_T size,
                                               DWORD milliseconds);

static wait_on_address_function g_wait_on_address;

// Every thread counts itself in just before the call that parks it.
static void about_to_park(void) { (void)InterlockedIncrement(&g_parked.parked); }

static DWORD WINAPI park_critical_section(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    EnterCriticalSection(&g_parked.contended);
    return 0U;
}

static DWORD WINAPI park_srw_lock(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    AcquireSRWLockExclusive(&g_parked.exclusive);
    return 0U;
}

static DWORD WINAPI park_condition_variable(LPVOID parameter) {
    (void)parameter;
    AcquireSRWLockExclusive(&g_parked.condition_lock);
    about_to_park();
    (void)SleepConditionVariableSRW(&g_parked.condition, &g_parked.condition_lock, INFINITE, 0U);
    ReleaseSRWLockExclusive(&g_parked.condition_lock);
    return 0U;
}

static DWORD WINAPI park_wait_on_address(LPVOID parameter) {
    (void)parameter;
    LONG undesired = 0;
    about_to_park();
    (void)g_wait_on_address(&g_parked.address_word, &undesired, sizeof undesired, INFINITE);
    return 0U;
}

static DWORD WINAPI park_sleep_infinite(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    Sleep(INFINITE);
    return 0U;
}

static DWORD WINAPI park_sleep_finite(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    Sleep(PP_END_LONG_SLEEP_MS);
    return 0U;
}

static DWORD WINAPI park_wait_for_object(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    (void)WaitForSingleObject(g_parked.never, INFINITE);
    return 0U;
}

static DWORD WINAPI park_alertable_sleep(LPVOID parameter) {
    (void)parameter;
    about_to_park();
    while (SleepEx(INFINITE, TRUE) == WAIT_IO_COMPLETION) {
        // An APC that nobody queues would end the wait; the loop parks again.
    }
    return 0U;
}

static DWORD WINAPI park_get_message(LPVOID parameter) {
    (void)parameter;
    MSG message;
    // The first query makes the thread's message queue, so that the wait below is the parked one.
    (void)PeekMessageA(&message, NULL, WM_USER, WM_USER, PM_NOREMOVE);
    about_to_park();
    while (GetMessageA(&message, NULL, 0U, 0U) > 0) {
        // No message is ever posted to this thread.
    }
    return 0U;
}

// Owns a message-only window and never pumps it: a SendMessage to it waits for ever.
static DWORD WINAPI park_window_owner(LPVOID parameter) {
    (void)parameter;
    g_parked.window = make_message_window();
    if (g_parked.window == NULL) {
        (void)InterlockedIncrement(&g_parked.failed);
    }
    (void)SetEvent(g_parked.window_ready);
    about_to_park();
    (void)WaitForSingleObject(g_parked.never, INFINITE);
    return 0U;
}

static DWORD WINAPI park_send_message(LPVOID parameter) {
    (void)parameter;
    if (WaitForSingleObject(g_parked.window_ready, PP_END_SETUP_MS) != WAIT_OBJECT_0) {
        (void)InterlockedIncrement(&g_parked.failed);
        return 0U;
    }
    about_to_park();
    (void)SendMessageA(g_parked.window, WM_USER, 0U, 0);
    return 0U;
}

// Resolves WaitOnAddress, which the default import libraries of the build do not carry.
static bool find_wait_on_address(void) {
    static const char *const k_libraries[] = {"kernelbase.dll", "kernel32.dll"};
    for (size_t index = 0U; index < sizeof k_libraries / sizeof k_libraries[0]; index++) {
        const HMODULE library = GetModuleHandleA(k_libraries[index]);
        if (library != NULL) {
            g_wait_on_address =
                (wait_on_address_function)(void (*)(void))GetProcAddress(library, "WaitOnAddress");
        }
        if (g_wait_on_address != NULL) {
            return true;
        }
    }
    return false;
}

// One body for each way of parking, each on a thread of its own.
static const LPTHREAD_START_ROUTINE k_parked_bodies[] = {
    park_critical_section, park_srw_lock,     park_condition_variable, park_wait_on_address,
    park_sleep_infinite,   park_sleep_finite, park_wait_for_object,    park_alertable_sleep,
    park_get_message,      park_window_owner, park_send_message,
};

static bool start_parked_threads(void) {
    for (size_t index = 0U; index < sizeof k_parked_bodies / sizeof k_parked_bodies[0]; index++) {
        HANDLE thread = CreateThread(NULL, 0U, k_parked_bodies[index], NULL, 0U, NULL);
        if (thread == NULL) {
            return false;
        }
        close_handle(thread);
    }
    return true;
}

// Waits for every thread to count itself in, 30 seconds at most, and for none to have failed.
static bool all_parked(void) {
    const LONG threads = (LONG)(sizeof k_parked_bodies / sizeof k_parked_bodies[0]);
    struct stopwatch watch;
    stopwatch_start(&watch);
    while (g_parked.parked < threads && g_parked.failed == 0) {
        if (stopwatch_expired(&watch, PP_END_BOUND_MS)) {
            return false;
        }
        Sleep(10U);
    }
    return g_parked.failed == 0;
}

// The parked child: argv is parked-child, the parent's process id and "wait" or "exit".
static int child_parked(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    if (argc != 4 || !parse_number(argv[2], &parent)) {
        return (int)PP_END_FAILURE_CODE;
    }
    const bool exits = strcmp(argv[3], "exit") == 0;
    if (!exits && strcmp(argv[3], "wait") != 0) {
        return (int)PP_END_FAILURE_CODE;
    }
    char name[PP_END_NAME_MAX];
    char what[PP_END_NAME_MAX];
    format_text(what, sizeof what, "parked-%s", argv[3]);
    object_name(name, sizeof name, (DWORD)parent, what);
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    g_parked.never = CreateEventA(NULL, TRUE, FALSE, NULL);
    g_parked.window_ready = CreateEventA(NULL, TRUE, FALSE, NULL);
    if (ready == NULL || g_parked.never == NULL || g_parked.window_ready == NULL ||
        !find_wait_on_address()) {
        return (int)PP_END_FAILURE_CODE;
    }
    InitializeCriticalSection(&g_parked.contended);
    InitializeSRWLock(&g_parked.exclusive);
    InitializeSRWLock(&g_parked.condition_lock);
    InitializeConditionVariable(&g_parked.condition);
    EnterCriticalSection(&g_parked.contended);
    AcquireSRWLockExclusive(&g_parked.exclusive);
    if (!start_parked_threads() || !all_parked()) {
        return (int)PP_END_FAILURE_CODE;
    }
    Sleep(PP_END_SETTLE_MS);
    if (SetEvent(ready) == FALSE) {
        return (int)PP_END_FAILURE_CODE;
    }
    if (exits) {
        ExitProcess(PP_END_PARKED_EXIT_CODE);
    }
    return idle_until_ended();
}

// One round of the parent: starts the parked child, waits for its report, and ends it either
// by TerminateProcess or by letting its main thread call ExitProcess.
static void parked_round(struct pp_test_run *run, bool terminate) {
    const char *mode = "exit";
    DWORD expected = PP_END_PARKED_EXIT_CODE;
    if (terminate) {
        mode = "wait";
        expected = PP_END_PARKED_TERMINATE_CODE;
    }
    char name[PP_END_NAME_MAX];
    char what[PP_END_NAME_MAX];
    format_text(what, sizeof what, "parked-%s", mode);
    object_name(name, sizeof name, GetCurrentProcessId(), what);
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    if (pp_test_check(run, ready != NULL, "the ready event is made")) {
        char arguments[PP_END_NAME_MAX];
        format_text(arguments, sizeof arguments, "parked-child %lu %s", GetCurrentProcessId(),
                    mode);
        if (start_child(run, arguments, FALSE, 0U, NULL, &child) &&
            wait_ready(run, ready, child.hProcess) &&
            (!terminate || pp_test_check(run, TerminateProcess(child.hProcess, expected) != FALSE,
                                         "the parent terminates the child")) &&
            wait_ended(run, child.hProcess, "the parked child ends within 30 seconds") &&
            exit_code_is(run, child.hProcess, expected)) {
            if (terminate) {
                pp_test_line(run, "proc_end: parked child ended by TerminateProcess with %lu",
                             expected);
            } else {
                pp_test_line(run, "proc_end: parked child ended by its own ExitProcess with %lu",
                             expected);
            }
        }
    }
    release_child(&child);
    close_handle(ready);
}

static void run_parked(struct pp_test_run *run, int argc, char *const *argv) {
    (void)argv;
    if (pp_test_check(run, argc == 2, "the role takes no argument")) {
        parked_round(run, true);
        parked_round(run, false);
    }
}

// ---- suspended ----

static volatile unsigned g_spin_count;
static volatile unsigned g_call_count;
static volatile LONG g_stop;
static HANDLE g_call_event;

// Spins in guest code until the end of the process.
static DWORD WINAPI spin_in_guest_code(LPVOID parameter) {
    (void)parameter;
    while (g_stop == 0) {
        g_spin_count++;
    }
    return 0U;
}

// Calls the system in a loop: each SetEvent is a system call.
static DWORD WINAPI loop_of_system_calls(LPVOID parameter) {
    (void)parameter;
    while (g_stop == 0) {
        (void)SetEvent(g_call_event);
        g_call_count++;
    }
    return 0U;
}

static DWORD WINAPI never_runs(LPVOID parameter) {
    (void)parameter;
    return 0U;
}

// Waits until both counters have moved, 30 seconds at most.
static bool both_threads_run(void) {
    struct stopwatch watch;
    stopwatch_start(&watch);
    while (g_spin_count == 0U || g_call_count == 0U) {
        if (stopwatch_expired(&watch, PP_END_BOUND_MS)) {
            return false;
        }
        Sleep(1U);
    }
    return true;
}

// Suspends the thread and requires the call to succeed.
static bool suspend_thread(HANDLE thread) { return SuspendThread(thread) != (DWORD)-1; }

// The suspended child: argv is suspended-child and the parent's process id.
static int child_suspended(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    if (argc != 3 || !parse_number(argv[2], &parent)) {
        return (int)PP_END_FAILURE_CODE;
    }
    char name[PP_END_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "suspended-ready");
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    g_call_event = CreateEventA(NULL, TRUE, FALSE, NULL);
    if (ready == NULL || g_call_event == NULL) {
        return (int)PP_END_FAILURE_CODE;
    }
    HANDLE spinner = CreateThread(NULL, 0U, spin_in_guest_code, NULL, 0U, NULL);
    HANDLE caller = CreateThread(NULL, 0U, loop_of_system_calls, NULL, 0U, NULL);
    HANDLE created = CreateThread(NULL, 0U, never_runs, NULL, CREATE_SUSPENDED, NULL);
    if (spinner == NULL || caller == NULL || created == NULL || !both_threads_run() ||
        !suspend_thread(spinner) || !suspend_thread(caller)) {
        return (int)PP_END_FAILURE_CODE;
    }
    if (SetEvent(ready) == FALSE) {
        return (int)PP_END_FAILURE_CODE;
    }
    return idle_until_ended();
}

// The child that the parent creates suspended: if it ever runs, it sets the mark and waits.
static int child_idle(int argc, char *const *argv) {
    unsigned long long parent = 0U;
    if (argc != 3 || !parse_number(argv[2], &parent)) {
        return (int)PP_END_FAILURE_CODE;
    }
    char name[PP_END_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent, "suspended-mark");
    HANDLE mark = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (mark != NULL) {
        (void)SetEvent(mark);
    }
    return idle_until_ended();
}

// The first part: a child with its threads suspended in three ways, ended by the parent.
static void suspended_threads(struct pp_test_run *run) {
    char name[PP_END_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "suspended-ready");
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    if (pp_test_check(run, ready != NULL, "the ready event is made")) {
        char arguments[PP_END_NAME_MAX];
        format_text(arguments, sizeof arguments, "suspended-child %lu", GetCurrentProcessId());
        if (start_child(run, arguments, FALSE, 0U, NULL, &child) &&
            wait_ready(run, ready, child.hProcess) &&
            pp_test_check(
                run, TerminateProcess(child.hProcess, PP_END_SUSPENDED_TERMINATE_CODE) != FALSE,
                "the parent terminates the child") &&
            wait_ended(run, child.hProcess, "the child with suspended threads ends within 30 s") &&
            exit_code_is(run, child.hProcess, PP_END_SUSPENDED_TERMINATE_CODE)) {
            pp_test_line(run,
                         "proc_end: child with suspended threads ended by TerminateProcess "
                         "with %lu",
                         PP_END_SUSPENDED_TERMINATE_CODE);
        }
    }
    release_child(&child);
    close_handle(ready);
}

// The second part: a child created suspended is terminated instead of resumed.
static void suspended_child(struct pp_test_run *run) {
    char name[PP_END_NAME_MAX];
    object_name(name, sizeof name, GetCurrentProcessId(), "suspended-mark");
    HANDLE mark = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    if (pp_test_check(run, mark != NULL, "the mark event is made")) {
        char arguments[PP_END_NAME_MAX];
        format_text(arguments, sizeof arguments, "suspended-idle %lu", GetCurrentProcessId());
        if (start_child(run, arguments, FALSE, CREATE_SUSPENDED, NULL, &child)) {
            Sleep(PP_END_NOT_RUN_MS);
            const bool idle = (WaitForSingleObject(mark, 0U) == WAIT_TIMEOUT &&
                               WaitForSingleObject(child.hProcess, 0U) == WAIT_TIMEOUT) != 0;
            if (pp_test_check(run, idle, "the suspended child has not run") &&
                pp_test_check(
                    run, TerminateProcess(child.hProcess, PP_END_CREATED_SUSPENDED_CODE) != FALSE,
                    "the parent terminates the suspended child") &&
                wait_ended(run, child.hProcess, "the suspended child ends within 30 seconds") &&
                exit_code_is(run, child.hProcess, PP_END_CREATED_SUSPENDED_CODE) &&
                pp_test_check(run, WaitForSingleObject(mark, 0U) == WAIT_TIMEOUT,
                              "the terminated child never ran")) {
                pp_test_line(run,
                             "proc_end: child created suspended ended by TerminateProcess "
                             "with %lu",
                             PP_END_CREATED_SUSPENDED_CODE);
            }
        }
    }
    release_child(&child);
    close_handle(mark);
}

static void run_suspended(struct pp_test_run *run, int argc, char *const *argv) {
    (void)argv;
    if (pp_test_check(run, argc == 2, "the role takes no argument")) {
        suspended_threads(run);
        suspended_child(run);
    }
}

// ---- start_sweep ----

// The child that the sweep ends: it does nothing until it is ended.
static int child_linger(void) { return idle_until_ended(); }

// The child that creates threads in a loop until it is ended: argv is spawner and the name of
// an event that it sets after PP_END_SPAWN_ENOUGH threads, which have each lived a moment.
static DWORD WINAPI brief_thread(LPVOID parameter) {
    (void)parameter;
    Sleep(1U);
    return 0U;
}

static int child_spawner(int argc, char *const *argv) {
    if (argc != 3) {
        return (int)PP_END_FAILURE_CODE;
    }
    HANDLE enough = OpenEventA(EVENT_MODIFY_STATE, FALSE, argv[2]);
    if (enough == NULL) {
        return (int)PP_END_FAILURE_CODE;
    }
    struct stopwatch watch;
    stopwatch_start(&watch);
    unsigned created = 0U;
    while (!stopwatch_expired(&watch, PP_END_IDLE_MS)) {
        HANDLE thread = CreateThread(NULL, PP_END_SPAWN_STACK_BYTES, brief_thread, NULL, 0U, NULL);
        if (thread == NULL) {
            Sleep(1U);
        } else {
            close_handle(thread);
            created++;
            if (created == PP_END_SPAWN_ENOUGH) {
                (void)SetEvent(enough);
            }
        }
    }
    return (int)PP_END_FAILURE_CODE;
}

// The child that makes a window and ends normally.
static int child_window(void) {
    HWND window = make_message_window();
    if (window == NULL) {
        return (int)PP_END_FAILURE_CODE;
    }
    if (DestroyWindow(window) == FALSE) {
        return (int)PP_END_FAILURE_CODE;
    }
    return (int)PP_END_WINDOW_EXIT_CODE;
}

// Starts a child, waits the delay, terminates it, and checks its end and exit code.
static bool terminate_after(struct pp_test_run *run, DWORD delay_ms) {
    PROCESS_INFORMATION child;
    bool good = start_child(run, "linger", FALSE, 0U, NULL, &child);
    if (good) {
        if (delay_ms > 0U) {
            Sleep(delay_ms);
        }
        good = (pp_test_check(
                    run, TerminateProcess(child.hProcess, PP_END_SWEEP_TERMINATE_CODE) != FALSE,
                    "the parent terminates the child") &&
                wait_ended(run, child.hProcess, "the child ends within 30 seconds") &&
                exit_code_is(run, child.hProcess, PP_END_SWEEP_TERMINATE_CODE)) != 0;
    }
    release_child(&child);
    return good;
}

static bool sweep_delays(struct pp_test_run *run, unsigned count) {
    for (unsigned index = 0U; index < count; index++) {
        const DWORD delay = (DWORD)((index % PP_END_SWEEP_STEPS) * PP_END_SWEEP_STEP_MS);
        if (!terminate_after(run, delay)) {
            return false;
        }
    }
    pp_test_line(run, "proc_end: every child ended with the termination code");
    return true;
}

// One child that creates threads in a loop, terminated once it has made a number of them.
static bool terminate_spawner(struct pp_test_run *run, unsigned round) {
    char name[PP_END_NAME_MAX];
    char what[PP_END_NAME_MAX];
    format_text(what, sizeof what, "spawning-%u", round);
    object_name(name, sizeof name, GetCurrentProcessId(), what);
    HANDLE enough = CreateEventA(NULL, TRUE, FALSE, name);
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    bool good = pp_test_check(run, enough != NULL, "the spawning event is made");
    if (good) {
        char arguments[PP_END_NAME_MAX];
        format_text(arguments, sizeof arguments, "spawner %s", name);
        good = (start_child(run, arguments, FALSE, 0U, NULL, &child) &&
                wait_ready(run, enough, child.hProcess) &&
                pp_test_check(
                    run, TerminateProcess(child.hProcess, PP_END_SPAWN_TERMINATE_CODE) != FALSE,
                    "the parent terminates the spawning child") &&
                wait_ended(run, child.hProcess, "the spawning child ends within 30 seconds") &&
                exit_code_is(run, child.hProcess, PP_END_SPAWN_TERMINATE_CODE)) != 0;
    }
    release_child(&child);
    close_handle(enough);
    return good;
}

static bool sweep_spawners(struct pp_test_run *run) {
    for (unsigned round = 0U; round < PP_END_SPAWN_ROUNDS; round++) {
        if (!terminate_spawner(run, round)) {
            return false;
        }
    }
    pp_test_line(run, "proc_end: a child that creates threads ended with the termination code");
    return true;
}

// The next child after the terminated ones: it makes a window and ends with a normal code.
static bool next_child_makes_window(struct pp_test_run *run) {
    PROCESS_INFORMATION child;
    const bool good = (start_child(run, "window-child", FALSE, 0U, NULL, &child) &&
                       wait_ended(run, child.hProcess, "the window child ends within 30 seconds") &&
                       exit_code_is(run, child.hProcess, PP_END_WINDOW_EXIT_CODE)) != 0;
    release_child(&child);
    if (good) {
        pp_test_line(run, "proc_end: the next child created a window and exited with %lu",
                     PP_END_WINDOW_EXIT_CODE);
    }
    return good;
}

static void run_start_sweep(struct pp_test_run *run, int argc, char *const *argv) {
    unsigned long long count = 0U;
    if (pp_test_check(run, (argc == 3 && parse_number(argv[2], &count)) != 0,
                      "the count is a number") &&
        pp_test_check(run, (count >= 1U && count <= PP_END_SWEEP_MAX) != 0,
                      "the count is from 1 to 1000")) {
        (void)(sweep_delays(run, (unsigned)count) && sweep_spawners(run) &&
               next_child_makes_window(run));
    }
}

// ---- stack_overflow ----

// Ends the process with the exception code, for any exception that no frame has handled.
static LONG WINAPI end_with_exception_code(EXCEPTION_POINTERS *information) {
    (void)information;
    return EXCEPTION_EXECUTE_HANDLER;
}

// Grows the stack by calls: each frame holds 1 KiB that is written and read through volatile
// accesses, so that the compiler can neither drop the frame nor turn the calls into a loop, and
// the call to the next frame goes through a pointer that the compiler cannot see through. No
// frame's size needs a probe call of the runtime. The depth limit is far past any stack.
typedef unsigned (*grow_function)(unsigned depth);

static unsigned grow_one_frame(unsigned depth);

static grow_function volatile g_grow_next = grow_one_frame;

static unsigned grow_one_frame(unsigned depth) {
    volatile unsigned char frame[PP_END_FRAME_BYTES];
    frame[0] = (unsigned char)depth;
    frame[PP_END_FRAME_BYTES - 1U] = (unsigned char)(depth >> 8U);
    unsigned below = 0U;
    if (depth < PP_END_OVERFLOW_DEPTH) {
        grow_function next = g_grow_next;
        below = next(depth + 1U);
    }
    return below + frame[0] + frame[PP_END_FRAME_BYTES - 1U];
}

static unsigned grow_past_the_stack(void) { return grow_one_frame(0U); }

static int child_overflow(void) {
    (void)SetErrorMode(SEM_NOGPFAULTERRORBOX | SEM_FAILCRITICALERRORS);
    ULONG guarantee = PP_END_GUARANTEE_BYTES;
    (void)SetThreadStackGuarantee(&guarantee);
    (void)SetUnhandledExceptionFilter(end_with_exception_code);
    return (int)grow_past_the_stack();
}

static int child_normal(void) { return (int)PP_END_NEXT_EXIT_CODE; }

static bool overflow_child_ends(struct pp_test_run *run) {
    PROCESS_INFORMATION child;
    const bool good = (start_child(run, "overflow", FALSE, 0U, NULL, &child) &&
                       wait_ended(run, child.hProcess, "the overflowing child ends within 30 s") &&
                       exit_code_is(run, child.hProcess, PP_END_STACK_OVERFLOW_CODE)) != 0;
    release_child(&child);
    if (good) {
        pp_test_line(run, "proc_end: the child whose stack overflowed ended with 0x%lX",
                     PP_END_STACK_OVERFLOW_CODE);
    }
    return good;
}

static bool next_child_runs(struct pp_test_run *run) {
    PROCESS_INFORMATION child;
    const bool good = (start_child(run, "normal", FALSE, 0U, NULL, &child) &&
                       wait_ended(run, child.hProcess, "the next child ends within 30 seconds") &&
                       exit_code_is(run, child.hProcess, PP_END_NEXT_EXIT_CODE)) != 0;
    release_child(&child);
    if (good) {
        pp_test_line(run, "proc_end: the next child ran and exited with %lu",
                     PP_END_NEXT_EXIT_CODE);
    }
    return good;
}

static void run_stack_overflow(struct pp_test_run *run, int argc, char *const *argv) {
    (void)argv;
    if (pp_test_check(run, argc == 2, "the role takes no argument")) {
        (void)(overflow_child_ends(run) && next_child_runs(run));
    }
}

// ---- launcher ----

// Whether the standard output of this process is a handle of a known type: the child's evidence
// that it inherited the standard handles that the parent gave it.
static bool standard_output_is_usable(void) {
    HANDLE output = GetStdHandle(STD_OUTPUT_HANDLE);
    if (output == NULL || output == INVALID_HANDLE_VALUE) {
        return false;
    }
    return GetFileType(output) != FILE_TYPE_UNKNOWN;
}

// The launcher's child: argv is launcher-child, the value of the handle that the parent
// duplicated for it, the delay in milliseconds and the parent's process id. It checks its
// standard output and sets the event that the parent waits for, waits for the parent's end,
// waits the delay, writes one line to its standard output and exits.
static int child_launcher(int argc, char *const *argv) {
    unsigned long long handle_value = 0U;
    unsigned long long delay = 0U;
    unsigned long long parent_id = 0U;
    if (argc != 5 || !parse_number(argv[2], &handle_value) || !parse_number(argv[3], &delay) ||
        !parse_number(argv[4], &parent_id) || delay > PP_END_SETUP_MS) {
        return (int)PP_END_FAILURE_CODE;
    }
    char name[PP_END_NAME_MAX];
    object_name(name, sizeof name, (DWORD)parent_id, "launcher-ready");
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    if (ready == NULL || !standard_output_is_usable() || SetEvent(ready) == FALSE) {
        return (int)PP_END_FAILURE_CODE;
    }
    close_handle(ready);
    // The handle value that the parent passed: an inherited handle has the same value here.
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    HANDLE parent = (HANDLE)(uintptr_t)handle_value;
    if (WaitForSingleObject(parent, PP_END_SETUP_MS) != WAIT_OBJECT_0) {
        return (int)PP_END_FAILURE_CODE;
    }
    if (delay > 0U) {
        Sleep((DWORD)delay);
    }
    DWORD done = 0U;
    const DWORD size = (DWORD)strlen(PP_END_LAUNCHER_LINE);
    const bool written = (WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), PP_END_LAUNCHER_LINE, size,
                                    &done, NULL) != FALSE &&
                          done == size) != 0;
    if (written) {
        return 0;
    }
    return (int)PP_END_FAILURE_CODE;
}

// Makes the standard handle inheritable if it is a handle at all, and returns it.
static HANDLE inheritable_standard_handle(DWORD which) {
    HANDLE handle = GetStdHandle(which);
    if (handle == NULL || handle == INVALID_HANDLE_VALUE) {
        return NULL;
    }
    (void)SetHandleInformation(handle, HANDLE_FLAG_INHERIT, HANDLE_FLAG_INHERIT);
    return handle;
}

// Starts the launcher's child with the standard handles, the duplicated process handle and the
// parent's id, and waits for the event that the child sets once it has checked its standard
// output, 60 seconds at most; a child that ends first fails the wait at once. On a failure the
// child is ended and false returned; on success it is left running, with its handles closed.
static bool start_launcher_child(struct pp_test_run *run, HANDLE ready, HANDLE own,
                                 unsigned long long delay) {
    STARTUPINFOA startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = sizeof startup;
    startup.dwFlags = STARTF_USESTDHANDLES;
    startup.hStdInput = inheritable_standard_handle(STD_INPUT_HANDLE);
    startup.hStdOutput = inheritable_standard_handle(STD_OUTPUT_HANDLE);
    startup.hStdError = inheritable_standard_handle(STD_ERROR_HANDLE);
    char arguments[PP_END_NAME_MAX];
    format_text(arguments, sizeof arguments, "launcher-child %llu %llu %lu",
                (unsigned long long)(uintptr_t)own, delay, GetCurrentProcessId());
    PROCESS_INFORMATION child;
    if (!start_child(run, arguments, TRUE, 0U, &startup, &child)) {
        return false;
    }
    const bool reported = wait_ready(run, ready, child.hProcess);
    if (!reported) {
        release_child(&child);
        return false;
    }
    // The child outlives the parent: its handles close here, and it is not ended.
    close_handle(child.hThread);
    close_handle(child.hProcess);
    return true;
}

static void run_launcher(struct pp_test_run *run, int argc, char *const *argv) {
    unsigned long long delay = PP_END_LAUNCHER_DELAY_MS;
    if (!pp_test_check(run, (argc == 2 || (argc == 3 && parse_number(argv[2], &delay))) != 0,
                       "the argument is a delay in milliseconds")) {
        return;
    }
    char event_name[PP_END_NAME_MAX];
    object_name(event_name, sizeof event_name, GetCurrentProcessId(), "launcher-ready");
    HANDLE ready = CreateEventA(NULL, TRUE, FALSE, event_name);
    HANDLE own = NULL;
    if (pp_test_check(run, ready != NULL, "the ready event is made") &&
        pp_test_check(run,
                      DuplicateHandle(GetCurrentProcess(), GetCurrentProcess(), GetCurrentProcess(),
                                      &own, SYNCHRONIZE, TRUE, 0U) != FALSE,
                      "the parent's own process handle is duplicated") &&
        start_launcher_child(run, ready, own, delay)) {
        pp_test_line(run, "proc_end: the launcher started a child that keeps its standard "
                          "handles");
    }
    close_handle(own);
    close_handle(ready);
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

// The child roles that take no argument ignore their arguments; their parent never gives any.
static int child_linger_role(int argc, char *const *argv) {
    (void)argc;
    (void)argv;
    return child_linger();
}

static int child_window_role(int argc, char *const *argv) {
    (void)argc;
    (void)argv;
    return child_window();
}

static int child_overflow_role(int argc, char *const *argv) {
    (void)argc;
    (void)argv;
    return child_overflow();
}

static int child_normal_role(int argc, char *const *argv) {
    (void)argc;
    (void)argv;
    return child_normal();
}

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"parked-child", child_parked},     {"suspended-child", child_suspended},
        {"suspended-idle", child_idle},     {"linger", child_linger_role},
        {"spawner", child_spawner},         {"window-child", child_window_role},
        {"overflow", child_overflow_role},  {"normal", child_normal_role},
        {"launcher-child", child_launcher},
    };
    static const struct parent_role k_parent_roles[] = {
        {"parked", run_parked},           {"suspended", run_suspended},
        {"start_sweep", run_start_sweep}, {"stack_overflow", run_stack_overflow},
        {"launcher", run_launcher},
    };

    struct pp_test_run run = {"proc_end", 0U, false};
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
        if (strcmp(argv[1], k_parent_roles[index].name) == 0) {
            found = true;
            k_parent_roles[index].run(&run, argc, argv);
        }
    }
    pp_test_check(&run, found, "the arguments are a role of the program");
    return pp_test_finish(&run, 0);
}
