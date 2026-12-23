// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// thread_waits.exe: what a garbage collector does to the threads of its program. A thread waits in
// each of the ways that programs use. The main thread stops it there with SuspendThread, reads its
// registers with GetThreadContext and lets it go on, twenty times. Then it stops it once more, ends
// the wait while the thread stands still, and lets it go on.
//
// The registers must come at once, although the thread's wait is not over: a collector waits for
// them while the other threads of the program stand still, so a program would hang here for ever.
// The stack pointer must lie in the thread's stack, which the collector reads from there on. The
// thread must not go on while it is stopped, and its wait must end with its own result, as if
// nobody had stopped it. It takes no argument.

#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PROGRAM "thread_waits"

// How often a thread is stopped in one wait.
#define ROUNDS 20U

// How long the registers of a stopped thread may take, and how long a sleep lasts that ends by
// itself: longer than that, so that the registers cannot be those of a thread that woke up.
#define REGISTERS_MS 5000U
#define SLEEP_MS 9000U

// How long a thread gets to park in its wait, how long the main thread looks whether a stopped
// thread stands still, and how long anything else may take.
#define PARK_MS 100U
#define STILL_MS 50U
#define BOUND_MS 60000U

// What the main thread and a waiting thread share. The thread's exit code is 1 when its wait ended
// with the result that it should.
struct waiter {
    HANDLE thread;
    DWORD id;
    HANDLE first;
    HANDLE second;
    HANDLE pipe_read;
    HANDLE pipe_write;
    CRITICAL_SECTION section;
    SRWLOCK lock;
    CONDITION_VARIABLE condition;
    volatile LONG word;
    volatile LONG waits;
    volatile LONG went_on;
    ULONG_PTR stack_low;
    ULONG_PTR stack_high;
};

// A way to wait. `prepare` runs on the main thread before the thread starts and `release` ends
// the wait; NULL for a wait that needs none.
struct way {
    const char *what;
    void (*prepare)(struct waiter *waiter);
    bool (*wait)(struct waiter *waiter);
    void (*release)(struct waiter *waiter);
};

typedef BOOL(WINAPI *wait_on_address_t)(volatile VOID *address, PVOID compare, SIZE_T size,
                                        DWORD milliseconds);
typedef VOID(WINAPI *wake_by_address_t)(PVOID address);

static wait_on_address_t g_wait_on_address;
static wake_by_address_t g_wake_by_address;

static struct waiter g_waiter;

// The thread says that it is about to wait. It has a message queue by then.
static void about_to_wait(struct waiter *waiter) { (void)InterlockedExchange(&waiter->waits, 1); }

static bool wait_event(struct waiter *waiter) {
    return WaitForSingleObject(waiter->first, INFINITE) == WAIT_OBJECT_0;
}

static void release_event(struct waiter *waiter) { (void)SetEvent(waiter->first); }

static bool wait_two_events(struct waiter *waiter) {
    const HANDLE both[2] = {waiter->first, waiter->second};
    return WaitForMultipleObjects(2U, both, TRUE, INFINITE) == WAIT_OBJECT_0;
}

static void release_two_events(struct waiter *waiter) {
    (void)SetEvent(waiter->first);
    (void)SetEvent(waiter->second);
}

static VOID CALLBACK count_call(ULONG_PTR parameter) {
    (void)parameter;
    (void)InterlockedIncrement(&g_waiter.word);
}

static bool wait_alertable(struct waiter *waiter) {
    const DWORD result = WaitForSingleObjectEx(waiter->first, INFINITE, TRUE);
    return (result == WAIT_IO_COMPLETION && waiter->word == 1) != 0;
}

static void release_alertable(struct waiter *waiter) {
    (void)QueueUserAPC(count_call, waiter->thread, 0U);
}

// A sleep that ends by itself, and neither early nor late.
static bool wait_sleep(struct waiter *waiter) {
    (void)waiter;
    const ULONGLONG start = GetTickCount64();
    Sleep(SLEEP_MS);
    const ULONGLONG slept = GetTickCount64() - start;
    // The clock that GetTickCount64 reads moves in steps of up to 16 ms.
    return (slept + 16U >= SLEEP_MS && slept < SLEEP_MS + BOUND_MS) != 0;
}

static void prepare_section(struct waiter *waiter) { EnterCriticalSection(&waiter->section); }

static bool wait_section(struct waiter *waiter) {
    EnterCriticalSection(&waiter->section);
    LeaveCriticalSection(&waiter->section);
    return true;
}

static void release_section(struct waiter *waiter) { LeaveCriticalSection(&waiter->section); }

static void prepare_lock(struct waiter *waiter) { AcquireSRWLockExclusive(&waiter->lock); }

static bool wait_lock(struct waiter *waiter) {
    AcquireSRWLockExclusive(&waiter->lock);
    ReleaseSRWLockExclusive(&waiter->lock);
    return true;
}

static void release_lock(struct waiter *waiter) { ReleaseSRWLockExclusive(&waiter->lock); }

static bool wait_condition(struct waiter *waiter) {
    bool good = true;
    AcquireSRWLockExclusive(&waiter->lock);
    while (good && waiter->word == 0) {
        good = SleepConditionVariableSRW(&waiter->condition, &waiter->lock, INFINITE, 0U) != FALSE;
    }
    ReleaseSRWLockExclusive(&waiter->lock);
    return good;
}

static void release_condition(struct waiter *waiter) {
    AcquireSRWLockExclusive(&waiter->lock);
    waiter->word = 1;
    ReleaseSRWLockExclusive(&waiter->lock);
    WakeConditionVariable(&waiter->condition);
}

static bool wait_address(struct waiter *waiter) {
    LONG undesired = 0;
    bool good = true;
    while (good && waiter->word == 0) {
        good = g_wait_on_address(&waiter->word, &undesired, sizeof undesired, INFINITE) != FALSE;
    }
    return good;
}

static void release_address(struct waiter *waiter) {
    (void)InterlockedExchange(&waiter->word, 1);
    g_wake_by_address((PVOID)&waiter->word);
}

static bool wait_message(struct waiter *waiter) {
    (void)waiter;
    MSG message;
    return (GetMessageA(&message, NULL, 0U, 0U) > 0 && message.message == WM_USER) != 0;
}

static void release_message(struct waiter *waiter) {
    (void)PostThreadMessageA(waiter->id, WM_USER, 0U, 0);
}

static bool wait_pipe(struct waiter *waiter) {
    char byte = 0;
    DWORD count = 0U;
    return (ReadFile(waiter->pipe_read, &byte, 1U, &count, NULL) != FALSE && count == 1U &&
            byte == 'p') != 0;
}

static void release_pipe(struct waiter *waiter) {
    DWORD count = 0U;
    (void)WriteFile(waiter->pipe_write, "p", 1U, &count, NULL);
}

static const struct way k_ways[] = {
    {"an event", NULL, wait_event, release_event},
    {"two events at once", NULL, wait_two_events, release_two_events},
    {"an alertable wait", NULL, wait_alertable, release_alertable},
    {"a critical section", prepare_section, wait_section, release_section},
    {"an SRW lock", prepare_lock, wait_lock, release_lock},
    {"a condition variable", NULL, wait_condition, release_condition},
    {"an address", NULL, wait_address, release_address},
    {"a message", NULL, wait_message, release_message},
    {"a pipe", NULL, wait_pipe, release_pipe},
    {"a sleep", NULL, wait_sleep, NULL},
};

static const struct way *g_way;

// Notes where the calling thread's stack lies: its whole reservation, up to its base.
static bool note_stack(struct waiter *waiter) {
    MEMORY_BASIC_INFORMATION info;
    memset(&info, 0, sizeof info);
    if (VirtualQuery(&info, &info, sizeof info) == 0U) {
        return false;
    }
    const NT_TIB *tib = (const NT_TIB *)NtCurrentTeb();
    waiter->stack_low = (ULONG_PTR)info.AllocationBase;
    waiter->stack_high = (ULONG_PTR)tib->StackBase;
    return true;
}

static DWORD WINAPI wait_thread(LPVOID argument) {
    struct waiter *waiter = argument;
    MSG message;
    // The first query makes the thread's message queue, which a posted message needs.
    (void)PeekMessageA(&message, NULL, WM_USER, WM_USER, PM_NOREMOVE);
    const bool noted = note_stack(waiter);
    about_to_wait(waiter);
    const bool good = (g_way->wait(waiter) && noted) != 0;
    (void)InterlockedExchange(&waiter->went_on, 1);
    return good ? 1U : 0U;
}

// GetThreadContext on a thread of its own, so that one that does not return is seen.
struct reading {
    CONTEXT context;
    HANDLE thread;
    BOOL read;
};

static struct reading g_reading;

static DWORD WINAPI read_thread(LPVOID argument) {
    struct reading *reading = argument;
    reading->read = GetThreadContext(reading->thread, &reading->context);
    return 0U;
}

static ULONG_PTR stack_pointer(const CONTEXT *context) {
#ifdef __x86_64__
    return context->Rsp;
#else
    return context->Esp;
#endif
}

// Reads the registers of the stopped thread. A reader that is late is left in *late, and it ends
// once the wait is over.
static bool read_registers(struct pp_test_run *run, struct waiter *waiter, HANDLE *late) {
    memset(&g_reading, 0, sizeof g_reading);
    g_reading.context.ContextFlags = CONTEXT_FULL;
    g_reading.thread = waiter->thread;
    HANDLE reader = CreateThread(NULL, 0U, read_thread, &g_reading, 0U, NULL);
    if (!pp_test_check(run, reader != NULL, "a thread for the registers starts")) {
        return false;
    }
    if (!pp_test_check(run, WaitForSingleObject(reader, REGISTERS_MS) == WAIT_OBJECT_0,
                       "the registers of a thread that waits come at once")) {
        *late = reader;
        return false;
    }
    (void)CloseHandle(reader);
    if (!pp_test_check(run, g_reading.read != FALSE, "GetThreadContext reads the thread")) {
        return false;
    }
    const ULONG_PTR pointer = stack_pointer(&g_reading.context);
    return pp_test_check(run, (pointer >= waiter->stack_low && pointer < waiter->stack_high) != 0,
                         "the stack pointer lies in the thread's stack");
}

// Stops the thread, reads its registers and lets it go on. `release` ends the wait in between.
static bool stop_and_go(struct pp_test_run *run, struct waiter *waiter, bool release,
                        HANDLE *late) {
    if (!pp_test_check(run, SuspendThread(waiter->thread) == 0U, "SuspendThread stops it")) {
        return false;
    }
    bool good = read_registers(run, waiter, late);
    if (release && g_way->release != NULL) {
        g_way->release(waiter);
        Sleep(STILL_MS);
        good = (pp_test_check(run, waiter->went_on == 0, "a stopped thread stands still") &&
                good) != 0;
    }
    return (pp_test_check(run, ResumeThread(waiter->thread) == 1U, "ResumeThread lets it go on") &&
            good) != 0;
}

static bool wait_until_waiting(const struct waiter *waiter) {
    for (unsigned waited = 0U; waited < BOUND_MS && waiter->waits == 0; waited++) {
        Sleep(1U);
    }
    Sleep(PARK_MS);
    return waiter->waits != 0;
}

static bool make_waiter(struct waiter *waiter) {
    memset((void *)waiter, 0, sizeof *waiter);
    InitializeCriticalSection(&waiter->section);
    InitializeSRWLock(&waiter->lock);
    InitializeConditionVariable(&waiter->condition);
    waiter->first = CreateEventA(NULL, FALSE, FALSE, NULL);
    waiter->second = CreateEventA(NULL, FALSE, FALSE, NULL);
    return (waiter->first != NULL && waiter->second != NULL &&
            CreatePipe(&waiter->pipe_read, &waiter->pipe_write, NULL, 0U) != FALSE) != 0;
}

static void free_waiter(struct waiter *waiter) {
    (void)CloseHandle(waiter->first);
    (void)CloseHandle(waiter->second);
    (void)CloseHandle(waiter->pipe_read);
    (void)CloseHandle(waiter->pipe_write);
    DeleteCriticalSection(&waiter->section);
}

// Checks how the thread's wait and the thread end, and waits for a reader that was late.
static void wait_for_end(struct pp_test_run *run, const struct waiter *waiter, HANDLE late) {
    DWORD code = 0U;
    if (pp_test_check(run, WaitForSingleObject(waiter->thread, BOUND_MS) == WAIT_OBJECT_0,
                      "the thread ends once its wait is over")) {
        const bool read = GetExitCodeThread(waiter->thread, &code) != FALSE;
        (void)pp_test_check(run, (read && code == 1U) != 0, "the wait ends with its own result");
    }
    if (late != NULL) {
        (void)pp_test_check(run, WaitForSingleObject(late, BOUND_MS) == WAIT_OBJECT_0,
                            "the registers come once the wait is over");
        (void)CloseHandle(late);
    }
}

static void run_way(struct pp_test_run *run, const struct way *way) {
    struct waiter *waiter = &g_waiter;
    const unsigned failures = run->failures;
    if (!pp_test_check(run, make_waiter(waiter), "the objects of the wait are made")) {
        return;
    }
    g_way = way;
    if (way->prepare != NULL) {
        way->prepare(waiter);
    }
    waiter->thread = CreateThread(NULL, 0U, wait_thread, waiter, 0U, &waiter->id);
    if (!pp_test_check(run, waiter->thread != NULL, "the thread starts")) {
        return;
    }
    HANDLE late = NULL;
    bool good = pp_test_check(run, wait_until_waiting(waiter), "the thread gets to its wait");
    for (unsigned round = 0U; good && round < ROUNDS; round++) {
        good = stop_and_go(run, waiter, false, &late);
    }
    good = (good && pp_test_check(run, waiter->went_on == 0, "the wait goes on")) != 0;
    if (good) {
        (void)stop_and_go(run, waiter, true, &late);
    } else if (way->release != NULL) {
        way->release(waiter);
    }
    wait_for_end(run, waiter, late);
    (void)CloseHandle(waiter->thread);
    free_waiter(waiter);
    pp_test_line(run, "%s: %s: stopped %u times, and the wait went on: %s", PROGRAM, way->what,
                 ROUNDS, pp_test_verdict(run->failures == failures));
}

// WaitOnAddress has no import library that every toolchain names the same.
static bool find_functions(void) {
    HMODULE module = GetModuleHandleA("kernelbase.dll");
    if (module == NULL) {
        return false;
    }
    FARPROC wait = GetProcAddress(module, "WaitOnAddress");
    FARPROC wake = GetProcAddress(module, "WakeByAddressSingle");
    memcpy((void *)&g_wait_on_address, (const void *)&wait, sizeof g_wait_on_address);
    memcpy((void *)&g_wake_by_address, (const void *)&wake, sizeof g_wake_by_address);
    return (wait != NULL && wake != NULL) != 0;
}

int main(void) {
    struct pp_test_run run = {PROGRAM, 0U, false};
    pp_test_line(&run, "%s: an %s build", PROGRAM, PP_TEST_ARCHITECTURE);
    if (pp_test_check(&run, find_functions(), "WaitOnAddress is there")) {
        for (size_t index = 0U; index < sizeof k_ways / sizeof k_ways[0]; index++) {
            run_way(&run, &k_ways[index]);
        }
    }
    return pp_test_finish(&run, 0);
}
