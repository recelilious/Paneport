// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit_guard.h"

#include <stdarg.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#ifdef __x86_64__

// How many threads the guard watches at once, the worker and its helpers, and how many ranges of
// generated code a check can name.
#define GUARD_THREADS 4
#define GUARD_RANGES 8

// The bytes between the safe stack pointer of a guarded thread and the frame of its entry
// function, which the thread never returns to once the guard has sent it to the bail-out.
#define GUARD_STACK_GAP 1024U

// What the guard saw of the fault that ended a thread.
struct guard_fault {
    volatile LONG seen;
    bool unhandled;
    bool reported;
    DWORD code;
    DWORD parameters;
    uint64_t address;
    uint64_t information[2];
};

// A guarded thread. used is set by the thread that starts it, id by the thread itself before it
// runs its function, so that the handler knows it from its first instruction on.
struct guard_thread {
    volatile LONG used;
    volatile LONG id;
    uintptr_t safe_stack;
    HANDLE handle;
    pp_jit_thread_function function;
    void *argument;
    struct guard_fault fault;
};

struct guard_range {
    const char *label;
    uintptr_t base;
    size_t size;
};

struct jit_guard {
    struct guard_thread threads[GUARD_THREADS];
    struct guard_range ranges[GUARD_RANGES];
    volatile LONG range_count;
    pp_jit_fault_hook hook;
    void *hook_context;
    void *handler;
    LPTOP_LEVEL_EXCEPTION_FILTER previous_filter;
};

// The guard's state. It is the only mutable global of the jit checks, because a vectored handler
// and an unhandled-exception filter get no context pointer, as for shared_data_check.c's
// g_write_report. The main thread sets it up before the first check and clears each check's part
// after the check; a check's worker sets its hook and ranges; the handler reads them.
static struct jit_guard g_jit_guard;

// The hardware exceptions that the guard turns into failures, with the names of the lines.
// Anything else, such as the software exception of the table checks, goes on to the frames.
struct code_name {
    DWORD code;
    const char *name;
};

static const struct code_name k_hardware_codes[] = {
    {EXCEPTION_ACCESS_VIOLATION, "access violation"},
    {EXCEPTION_ILLEGAL_INSTRUCTION, "illegal instruction"},
    {EXCEPTION_PRIV_INSTRUCTION, "privileged instruction"},
    {EXCEPTION_INT_DIVIDE_BY_ZERO, "integer divide by zero"},
    {EXCEPTION_INT_OVERFLOW, "integer overflow"},
    {EXCEPTION_BREAKPOINT, "breakpoint"},
    {EXCEPTION_SINGLE_STEP, "single step"},
    {EXCEPTION_DATATYPE_MISALIGNMENT, "datatype misalignment"},
    {EXCEPTION_IN_PAGE_ERROR, "in-page error"},
    {EXCEPTION_STACK_OVERFLOW, "stack overflow"},
    {EXCEPTION_GUARD_PAGE, "guard page"},
};

static const char *hardware_name(DWORD code) {
    for (size_t index = 0U; index < sizeof k_hardware_codes / sizeof k_hardware_codes[0]; index++) {
        if (k_hardware_codes[index].code == code) {
            return k_hardware_codes[index].name;
        }
    }
    return NULL;
}

void pp_jit_format(char *buffer, size_t size, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(buffer, size, format, arguments);
    va_end(arguments);
    if (length < 0 && size > 0U) {
        buffer[0] = '\0';
    }
}

void pp_jit_fail(struct pp_jit_env *env, const char *format, ...) {
    char detail[PP_TEST_LINE_MAX];
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(detail, sizeof detail, format, arguments);
    va_end(arguments);
    if (length < 0) {
        memcpy(detail, "a failure whose detail could not be formatted",
               sizeof "a failure whose detail could not be formatted");
    }
    char line[PP_TEST_LINE_MAX];
    pp_jit_format(line, sizeof line, "%s: %s", env->name, detail);
    pp_test_check(env->run, false, line);
}

bool pp_jit_env_passed(const struct pp_jit_env *env) { return env->run->failures == env->failures; }

void *pp_jit_pointer(uint64_t address) {
    return (void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr): a context's number.
}

uint64_t pp_jit_context_register(const void *context, unsigned reg) {
    uint64_t value = 0U;
    if (reg < 16U) {
        memcpy(&value, (const uint8_t *)context + offsetof(CONTEXT, Rax) + ((size_t)reg * 8U),
               sizeof value);
    }
    return value;
}

_Static_assert(offsetof(CONTEXT, R15) == offsetof(CONTEXT, Rax) + ((size_t)15U * 8U),
               "CONTEXT keeps RAX to R15 in the order of their numbers");

void pp_jit_function(void *function, size_t size, const uint8_t *code) {
    if (size == sizeof code) {
        memcpy(function, (const void *)&code, sizeof code);
    }
}

// The guarded thread that is running, or NULL.
static struct guard_thread *current_thread(void) {
    const LONG id = (LONG)GetCurrentThreadId();
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (thread->used != 0 && thread->id == id) {
            return thread;
        }
    }
    return NULL;
}

__attribute__((noreturn)) static void guard_bailout(void) { ExitThread(PP_JIT_GUARD_EXIT); }

// Records the fault and sends the thread to the bail-out, on a stack pointer near the top of its
// own stack, aligned as at a function's entry.
static void bail_out(struct guard_thread *thread, EXCEPTION_POINTERS *pointers, bool unhandled) {
    const EXCEPTION_RECORD *record = pointers->ExceptionRecord;
    struct guard_fault *fault = &thread->fault;
    fault->unhandled = unhandled;
    fault->code = record->ExceptionCode;
    fault->parameters = record->NumberParameters;
    fault->address = (uint64_t)(uintptr_t)record->ExceptionAddress;
    for (DWORD index = 0U; index < 2U; index++) {
        fault->information[index] =
            index < record->NumberParameters ? record->ExceptionInformation[index] : 0U;
    }
    InterlockedExchange(&fault->seen, 1);
    pointers->ContextRecord->Rsp = thread->safe_stack;
    pointers->ContextRecord->Rip = (DWORD64)(uintptr_t)&guard_bailout;
}

static LONG CALLBACK guard_vectored(EXCEPTION_POINTERS *pointers) {
    struct guard_thread *thread = current_thread();
    if (thread == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    const pp_jit_fault_hook hook = g_jit_guard.hook;
    if (hook != NULL && hook(pointers, g_jit_guard.hook_context) == EXCEPTION_CONTINUE_EXECUTION) {
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    if (hardware_name(pointers->ExceptionRecord->ExceptionCode) == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    bail_out(thread, pointers, false);
    return EXCEPTION_CONTINUE_EXECUTION;
}

static LONG WINAPI guard_unhandled(EXCEPTION_POINTERS *pointers) {
    struct guard_thread *thread = current_thread();
    if (thread == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    bail_out(thread, pointers, true);
    return EXCEPTION_CONTINUE_EXECUTION;
}

bool pp_jit_guard_install(struct pp_test_run *run) {
    memset(&g_jit_guard, 0, sizeof g_jit_guard);
    g_jit_guard.handler = AddVectoredExceptionHandler(1U, guard_vectored);
    if (!pp_test_check(run, g_jit_guard.handler != NULL,
                       "AddVectoredExceptionHandler adds the guard of the jit checks")) {
        return false;
    }
    g_jit_guard.previous_filter = SetUnhandledExceptionFilter(guard_unhandled);
    return true;
}

void pp_jit_guard_remove(void) {
    if (g_jit_guard.handler != NULL) {
        (void)RemoveVectoredExceptionHandler(g_jit_guard.handler);
        g_jit_guard.handler = NULL;
    }
    (void)SetUnhandledExceptionFilter(g_jit_guard.previous_filter);
}

void pp_jit_guard_set_hook(pp_jit_fault_hook hook, void *context) {
    g_jit_guard.hook_context = context;
    g_jit_guard.hook = hook;
}

void pp_jit_guard_clear_hook(void) {
    g_jit_guard.hook = NULL;
    g_jit_guard.hook_context = NULL;
}

void pp_jit_guard_add_range(const char *label, const void *base, size_t size) {
    const LONG index = g_jit_guard.range_count;
    if (index >= GUARD_RANGES) {
        return;
    }
    g_jit_guard.ranges[index].label = label;
    g_jit_guard.ranges[index].base = (uintptr_t)base;
    g_jit_guard.ranges[index].size = size;
    InterlockedExchange(&g_jit_guard.range_count, index + 1);
}

// Where an address lies: "+0x<offset> in <label> code" or "outside the generated code".
static void describe_place(char *buffer, size_t size, uint64_t address) {
    const LONG count = g_jit_guard.range_count;
    for (LONG index = 0; index < count && index < GUARD_RANGES; index++) {
        const struct guard_range *range = &g_jit_guard.ranges[index];
        if (address >= range->base && address - range->base < range->size) {
            pp_jit_format(buffer, size, "+0x%llx in %s code",
                          (unsigned long long)(address - range->base), range->label);
            return;
        }
    }
    pp_jit_format(buffer, size, "outside the generated code");
}

// The access of an access violation, as its first parameter gives it.
static const char *access_kind(uint64_t kind) {
    switch (kind) {
    case 0U:
        return "a read";
    case 1U:
        return "a write";
    case 8U:
        return "an execute";
    default:
        return "an access of another kind";
    }
}

static void report_fault(struct pp_jit_env *env, struct guard_fault *fault) {
    char place[PP_TEST_LINE_MAX];
    describe_place(place, sizeof place, fault->address);
    fault->reported = true;
    if (fault->unhandled) {
        pp_jit_fail(env,
                    "the raised exception was not caught: an unhandled exception 0x%08lx at %s",
                    (unsigned long)fault->code, place);
        return;
    }
    const char *name = hardware_name(fault->code);
    if (fault->code == EXCEPTION_ACCESS_VIOLATION && fault->parameters >= 2U) {
        char target[PP_TEST_LINE_MAX];
        describe_place(target, sizeof target, fault->information[1]);
        pp_jit_fail(env, "unexpected %s (0x%08lx), %s of %s, at %s", name,
                    (unsigned long)fault->code, access_kind(fault->information[0]), target, place);
        return;
    }
    pp_jit_fail(env, "unexpected %s (0x%08lx) at %s", name != NULL ? name : "exception",
                (unsigned long)fault->code, place);
}

static DWORD WINAPI guard_thread_entry(LPVOID argument) {
    struct guard_thread *thread = argument;
    volatile uint8_t marker = 0U;
    const uintptr_t top = (uintptr_t)&marker;
    thread->safe_stack = ((top - GUARD_STACK_GAP) & ~(uintptr_t)15U) - 8U;
    InterlockedExchange(&thread->id, (LONG)GetCurrentThreadId());
    return (DWORD)thread->function(thread->argument);
}

// Starts a guarded thread in a free slot. Returns the slot, or -1.
static int start_thread(pp_jit_thread_function function, void *argument) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (InterlockedCompareExchange(&thread->used, 1, 0) != 0) {
            continue;
        }
        thread->id = 0;
        thread->function = function;
        thread->argument = argument;
        memset(&thread->fault, 0, sizeof thread->fault);
        thread->handle = CreateThread(NULL, 0U, guard_thread_entry, thread, 0U, NULL);
        if (thread->handle == NULL) {
            InterlockedExchange(&thread->used, 0);
            return -1;
        }
        return index;
    }
    return -1;
}

int pp_jit_guard_start(struct pp_jit_env *env, pp_jit_thread_function function, void *argument) {
    const int slot = start_thread(function, argument);
    if (slot < 0) {
        pp_jit_fail(env, "a guarded thread could not be started (error %lu)",
                    (unsigned long)GetLastError());
    }
    return slot;
}

void *pp_jit_guard_handle(int slot) {
    if (slot < 0 || slot >= GUARD_THREADS) {
        return NULL;
    }
    return g_jit_guard.threads[slot].handle;
}

bool pp_jit_guard_join(struct pp_jit_env *env, int slot, unsigned long milliseconds,
                       unsigned long *exit_code) {
    if (slot < 0 || slot >= GUARD_THREADS || g_jit_guard.threads[slot].handle == NULL) {
        return false;
    }
    struct guard_thread *thread = &g_jit_guard.threads[slot];
    if (WaitForSingleObject(thread->handle, milliseconds) != WAIT_OBJECT_0) {
        return false;
    }
    DWORD code = 0U;
    (void)GetExitCodeThread(thread->handle, &code);
    *exit_code = code;
    if (code == PP_JIT_GUARD_EXIT && thread->fault.seen != 0 && !thread->fault.reported) {
        report_fault(env, &thread->fault);
    }
    return true;
}

bool pp_jit_wait(bool (*ready)(void *context), void *context, unsigned long milliseconds) {
    const ULONGLONG start = GetTickCount64();
    unsigned long spins = 0U;
    for (;;) {
        if (ready(context)) {
            return true;
        }
        spins++;
        if ((spins % 256U) == 0U && GetTickCount64() - start >= milliseconds) {
            return false;
        }
        if (spins > 100000U) {
            (void)SwitchToThread();
        }
    }
}

// What the worker runs: the check, with its environment.
struct worker_call {
    pp_jit_check_function check;
    struct pp_jit_env *env;
};

static unsigned long worker_main(void *argument) {
    const struct worker_call *call = argument;
    call->check(call->env);
    return 0U;
}

// After the worker: waits for each helper that still runs, ends one that passes the handshake
// bound, and reports a helper's fault that its owner did not report.
static void finish_helpers(struct pp_jit_env *env, int worker) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (index == worker || thread->used == 0 || thread->handle == NULL) {
            continue;
        }
        unsigned long code = 0U;
        if (!pp_jit_guard_join(env, index, PP_JIT_HANDSHAKE_MS, &code)) {
            pp_jit_fail(env, "a helper thread did not end within 30 s after the check");
            (void)TerminateThread(thread->handle, 1U);
        }
    }
}

// Ends every guarded thread; only after a hang.
static void terminate_threads(void) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (thread->used != 0 && thread->handle != NULL) {
            (void)TerminateThread(thread->handle, 1U);
        }
    }
}

// Closes the handles and frees the slots, the hook and the ranges of a check that has ended.
static void clear_check(void) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (thread->handle != NULL) {
            (void)CloseHandle(thread->handle);
        }
        memset(thread, 0, sizeof *thread);
    }
    pp_jit_guard_clear_hook();
    g_jit_guard.range_count = 0;
}

// Runs the started worker to its end or its bound.
static enum pp_jit_outcome await_worker(struct pp_jit_env *env, int worker) {
    struct guard_thread *thread = &g_jit_guard.threads[worker];
    if (WaitForSingleObject(thread->handle, PP_JIT_CHECK_MS) != WAIT_OBJECT_0) {
        terminate_threads();
        pp_jit_fail(env, "did not finish within 120 s");
        return PP_JIT_HUNG;
    }
    DWORD code = 0U;
    (void)GetExitCodeThread(thread->handle, &code);
    enum pp_jit_outcome outcome = PP_JIT_FINISHED;
    if (code == PP_JIT_GUARD_EXIT && thread->fault.seen != 0) {
        report_fault(env, &thread->fault);
        outcome = PP_JIT_BAILED_OUT;
    }
    finish_helpers(env, worker);
    return outcome;
}

enum pp_jit_outcome pp_jit_guard_run(struct pp_jit_env *env, pp_jit_check_function check,
                                     const char *description) {
    env->failures = env->run->failures;
    struct worker_call call = {check, env};
    enum pp_jit_outcome outcome = PP_JIT_FINISHED;
    const int worker = start_thread(worker_main, &call);
    if (worker < 0) {
        pp_jit_fail(env, "the worker thread could not be started (error %lu)",
                    (unsigned long)GetLastError());
    } else {
        outcome = await_worker(env, worker);
    }
    clear_check();
    pp_test_line(env->run, "%s: %s: %s: %s", env->area, env->name, description,
                 pp_test_verdict(pp_jit_env_passed(env)));
    return outcome;
}

#endif
