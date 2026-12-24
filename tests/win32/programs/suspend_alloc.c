// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// suspend_alloc.exe: suspends and ends threads that allocate and free memory in a loop, and
// allocates memory itself meanwhile (S7.0.4). A garbage collector does the same. A translator
// may hold a lock of its own over such a system call, and then the program hangs when a thread
// is stopped with that lock. Another part suspends threads that have only just been created,
// as a translator also holds the lock while it prepares a thread. With the argument "running"
// the program leaves that part out and suspends a thread only once it runs. A watchdog ends a
// program that hangs.

#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_SUSPEND_ROUNDS 2000U
#define PP_SUSPEND_TERMINATIONS 100U
#define PP_SUSPEND_STARTS 200U
#define PP_SUSPEND_BYTES 0x10000U
#define PP_SUSPEND_WAIT_MS 60000U
#define PP_SUSPEND_LIMIT_MS 90000U

static volatile LONG stop_workers;
static volatile LONG worker_rounds;
static volatile LONG worker_failures;

static bool allocate_and_free(void) {
    void *memory = VirtualAlloc(NULL, PP_SUSPEND_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    return (memory != NULL && VirtualFree(memory, 0, MEM_RELEASE)) != 0;
}

static DWORD WINAPI allocate_in_a_loop(void *argument) {
    (void)argument;
    while (InterlockedCompareExchange(&stop_workers, 0, 0) == 0) {
        if (!allocate_and_free()) {
            (void)InterlockedIncrement(&worker_failures);
        }
        (void)InterlockedIncrement(&worker_rounds);
    }
    return 0;
}

static DWORD WINAPI return_at_once(void *argument) {
    (void)argument;
    return 0;
}

// Writes without the C library, whose locks a stopped thread could hold.
static DWORD WINAPI end_a_hanging_program(void *argument) {
    static const char message[] = "FAIL suspend_alloc: the program hangs\n";
    if (WaitForSingleObject((HANDLE)argument, PP_SUSPEND_LIMIT_MS) == WAIT_TIMEOUT) {
        DWORD written = 0;
        (void)WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), message, sizeof message - 1, &written,
                        NULL);
        (void)TerminateProcess(GetCurrentProcess(), 1);
    }
    return 0;
}

// Stops the thread, reads where it stands, allocates memory while it stands, and lets it go on.
static bool stop_and_allocate(HANDLE thread) {
    CONTEXT context = {.ContextFlags = CONTEXT_CONTROL};
    if (SuspendThread(thread) == (DWORD)-1) {
        return false;
    }
    const bool read = GetThreadContext(thread, &context) != 0;
    const bool allocated = allocate_and_free();
    return (ResumeThread(thread) != (DWORD)-1 && read && allocated) != 0;
}

static bool suspend_a_worker(bool wait_until_it_runs) {
    HANDLE worker = CreateThread(NULL, 0, allocate_in_a_loop, NULL, 0, NULL);
    if (worker == NULL) {
        return false;
    }
    while (wait_until_it_runs && InterlockedCompareExchange(&worker_rounds, 0, 0) == 0) {
        Sleep(1);
    }
    bool good = true;
    for (unsigned round = 0; round < PP_SUSPEND_ROUNDS; round++) {
        good = (stop_and_allocate(worker) && good) != 0;
    }
    const LONG before = InterlockedCompareExchange(&worker_rounds, 0, 0);
    while (InterlockedCompareExchange(&worker_rounds, 0, 0) == before) {
        Sleep(1);
    }
    (void)InterlockedExchange(&stop_workers, 1);
    good = (WaitForSingleObject(worker, PP_SUSPEND_WAIT_MS) == WAIT_OBJECT_0 && good) != 0;
    (void)InterlockedExchange(&stop_workers, 0);
    (void)CloseHandle(worker);
    return good;
}

static bool terminate_workers(void) {
    bool good = true;
    for (unsigned round = 0; round < PP_SUSPEND_TERMINATIONS; round++) {
        const LONG before = InterlockedCompareExchange(&worker_rounds, 0, 0);
        HANDLE worker = CreateThread(NULL, 0, allocate_in_a_loop, NULL, 0, NULL);
        if (worker == NULL) {
            return false;
        }
        while (InterlockedCompareExchange(&worker_rounds, 0, 0) == before) {
            Sleep(0);
        }
        good = (TerminateThread(worker, 0) && good) != 0;
        good = (WaitForSingleObject(worker, PP_SUSPEND_WAIT_MS) == WAIT_OBJECT_0 && good) != 0;
        good = (allocate_and_free() && good) != 0;
        (void)CloseHandle(worker);
    }
    return good;
}

static bool suspend_new_threads(void) {
    bool good = true;
    for (unsigned round = 0; round < PP_SUSPEND_STARTS; round++) {
        HANDLE thread = CreateThread(NULL, 0, return_at_once, NULL, 0, NULL);
        if (thread == NULL) {
            return false;
        }
        // Different lengths of time, to meet the thread at different points of its start.
        for (volatile unsigned turn = 0; turn < round * 500U; turn++) {
        }
        if (SuspendThread(thread) != (DWORD)-1) {
            good = (allocate_and_free() && good) != 0;
            (void)ResumeThread(thread);
        }
        good = (WaitForSingleObject(thread, PP_SUSPEND_WAIT_MS) == WAIT_OBJECT_0 && good) != 0;
        (void)CloseHandle(thread);
    }
    return good;
}

int main(int argc, char **argv) {
    const bool running_only = (argc > 1 && strcmp(argv[1], "running") == 0) != 0;
    struct pp_test_run run = {"suspend_alloc", 0U, false};
    HANDLE done = CreateEventW(NULL, TRUE, FALSE, NULL);
    HANDLE watchdog = CreateThread(NULL, 0, end_a_hanging_program, done, 0, NULL);
    if (pp_test_check(&run, (done != NULL && watchdog != NULL) != 0, "the watchdog started")) {
        (void)pp_test_check(&run, suspend_a_worker(running_only),
                            "a thread that allocates was suspended");
        (void)pp_test_check(&run, terminate_workers(), "threads that allocate were terminated");
        (void)pp_test_check(&run, (running_only || suspend_new_threads()) != 0,
                            "new threads were suspended");
        (void)pp_test_check(&run, InterlockedCompareExchange(&worker_failures, 0, 0) == 0,
                            "every allocation of the threads worked");
        (void)SetEvent(done);
        (void)WaitForSingleObject(watchdog, PP_SUSPEND_WAIT_MS);
        pp_test_line(&run, "suspend_alloc: %u suspensions, %u terminations, %u new threads",
                     PP_SUSPEND_ROUNDS, PP_SUSPEND_TERMINATIONS,
                     running_only ? 0U : PP_SUSPEND_STARTS);
    }
    return pp_test_finish(&run, 0);
}
