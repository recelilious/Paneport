// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit_guard.h"

#include <stdarg.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// How many threads the guard can hold, and how many ranges of generated code a check can name. A
// check has a worker and at most one helper, and the threads of a check that hangs keep their
// slots, so each of the 18 checks may leave two behind.
#define GUARD_THREADS 36
#define GUARD_RANGES 8

// How often the main thread looks at a worker, how long it waits for a hung thread to stop so that
// its instruction pointer can be read, and how long for the helpers of a hung check, in
// milliseconds.
#define GUARD_POLL_MS 1000U
#define GUARD_PROBE_MS 10000U
#define GUARD_STOP_MS 10000U

// The bytes between the safe stack pointer of a guarded thread and the frame of its entry
// function, which the thread never returns to once the guard has sent it to the bail-out.
#define GUARD_STACK_GAP 1024U

// The encoding number of the stack pointer, RSP or ESP.
#define GUARD_STACK_POINTER 4U

// The size of a thread's stage text, and the modules whose offsets a failure line may name.
#define GUARD_STAGE 96U
#define GUARD_MODULES 2

// How the guard came to end a thread.
enum guard_kind {
    GUARD_HARDWARE,
    GUARD_UNHANDLED,
    GUARD_NONCONTINUABLE,
};

// What the guard saw of the fault that ended a thread.
struct guard_fault {
    volatile LONG seen;
    enum guard_kind kind;
    bool reported;
    DWORD code;
    DWORD parameters;
    uint64_t address;
    uint64_t information[2];
};

// The check of a worker, with the worker's own copy of its environment, and whether it returned.
struct worker_call {
    pp_jit_check_function check;
    struct pp_jit_env env;
    volatile LONG finished;
};

// Where a hung thread was: seen is set once pc holds its instruction pointer.
struct guard_probe {
    volatile LONG seen;
    uint64_t pc;
};

// A guarded thread. used is set by the thread that starts it, id by the thread itself before it
// runs its function, so that the handler knows it from its first instruction on, and cleared by it
// at its end, because Windows gives the number to a later thread. abandoned is set by the main
// thread when the thread did not end within its bound, and for every thread of a check whose worker
// hung: it may run on and use the handles of the others, its slot is never used again and keeps its
// handle, and nothing that it does counts any longer. The stage and the note are written by
// the thread itself and read by the main thread after the thread ended or hung; the hook belongs
// to the thread that set it.
struct guard_thread {
    volatile LONG used;
    volatile LONG abandoned;
    volatile LONG id;
    uintptr_t safe_stack;
    HANDLE handle;
    pp_jit_thread_function function;
    void *argument;
    volatile long *stop;
    const char *note;
    char stage[GUARD_STAGE];
    pp_jit_fault_hook hook;
    void *hook_context;
    struct guard_fault fault;
    struct worker_call call;
    struct guard_probe probe;
};

struct guard_range {
    const char *label;
    uintptr_t base;
    size_t size;
};

struct jit_guard {
    struct guard_thread threads[GUARD_THREADS];
    struct guard_range ranges[GUARD_RANGES];
    struct guard_range modules[GUARD_MODULES];
    volatile LONG range_count;
    volatile LONG progress;
    void *handler;
    LPTOP_LEVEL_EXCEPTION_FILTER previous_filter;
};

// The guard's state. It is the only mutable global of the jit checks, because a vectored handler
// and an unhandled-exception filter get no context pointer, as for shared_data_check.c's
// g_write_report. The main thread sets it up before the first check and clears each check's part
// after the check; a check's worker sets its hook and ranges; the handler reads them. A thread that
// hung keeps using its slot, which is why the slot also holds what the main thread gave it.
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

// Whether the running thread belongs to a check whose verdict is out.
static bool current_abandoned(void) {
    const struct guard_thread *thread = current_thread();
    return (thread != NULL && thread->abandoned != 0) != 0;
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
    if (!current_abandoned()) {
        pp_test_check(env->run, false, line);
    }
}

bool pp_jit_env_passed(const struct pp_jit_env *env) { return env->run->failures == env->failures; }

void *pp_jit_pointer(uint64_t address) {
    return (void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr): a context's number.
}

// Where a CONTEXT keeps the general registers, by their encoding numbers, and the instruction
// pointer.
#ifdef __x86_64__
#define GUARD_PC_OFFSET offsetof(CONTEXT, Rip)
static const size_t k_register_offsets[] = {
    offsetof(CONTEXT, Rax), offsetof(CONTEXT, Rcx), offsetof(CONTEXT, Rdx), offsetof(CONTEXT, Rbx),
    offsetof(CONTEXT, Rsp), offsetof(CONTEXT, Rbp), offsetof(CONTEXT, Rsi), offsetof(CONTEXT, Rdi),
    offsetof(CONTEXT, R8),  offsetof(CONTEXT, R9),  offsetof(CONTEXT, R10), offsetof(CONTEXT, R11),
    offsetof(CONTEXT, R12), offsetof(CONTEXT, R13), offsetof(CONTEXT, R14), offsetof(CONTEXT, R15),
};
#else
#define GUARD_PC_OFFSET offsetof(CONTEXT, Eip)
static const size_t k_register_offsets[] = {
    offsetof(CONTEXT, Eax), offsetof(CONTEXT, Ecx), offsetof(CONTEXT, Edx), offsetof(CONTEXT, Ebx),
    offsetof(CONTEXT, Esp), offsetof(CONTEXT, Ebp), offsetof(CONTEXT, Esi), offsetof(CONTEXT, Edi),
};
#endif

#define GUARD_REGISTERS (sizeof k_register_offsets / sizeof k_register_offsets[0])

static uint64_t read_context(const void *context, size_t offset) {
    uintptr_t value = 0U;
    memcpy(&value, (const uint8_t *)context + offset, sizeof value);
    return value;
}

static void write_context(void *context, size_t offset, uint64_t value) {
    const uintptr_t word = (uintptr_t)value;
    memcpy((uint8_t *)context + offset, &word, sizeof word);
}

uint64_t pp_jit_context_register(const void *context, unsigned reg) {
    return reg < GUARD_REGISTERS ? read_context(context, k_register_offsets[reg]) : 0U;
}

void pp_jit_context_set_register(void *context, unsigned reg, uint64_t value) {
    if (reg < GUARD_REGISTERS) {
        write_context(context, k_register_offsets[reg], value);
    }
}

uint64_t pp_jit_context_pc(const void *context) { return read_context(context, GUARD_PC_OFFSET); }

void pp_jit_context_set_pc(void *context, uint64_t address) {
    write_context(context, GUARD_PC_OFFSET, address);
}

void pp_jit_context_xmm(const void *context, unsigned xmm, uint64_t halves[2]) {
    const CONTEXT *registers = context;
#ifdef __x86_64__
    const uint8_t *first = (const uint8_t *)&registers->Xmm0;
#else
    // The image of FXSAVE, which keeps XMM0 at byte 160 and 16 bytes for each register.
    const uint8_t *first = registers->ExtendedRegisters + 160;
    if ((registers->ContextFlags & CONTEXT_EXTENDED_REGISTERS) != CONTEXT_EXTENDED_REGISTERS) {
        halves[0] = 0U;
        halves[1] = 0U;
        return;
    }
#endif
    memcpy(halves, first + ((size_t)(xmm & 7U) * 16U), 16U);
}

void pp_jit_function(void *function, size_t size, const uint8_t *code) {
    if (size == sizeof code) {
        memcpy(function, (const void *)&code, sizeof code);
    }
}

// Ends the running thread. Its number is free from here on.
__attribute__((noreturn)) static void end_thread(void) {
    struct guard_thread *thread = current_thread();
    if (thread != NULL) {
        InterlockedExchange(&thread->id, 0);
    }
    ExitThread(PP_JIT_GUARD_EXIT);
}

__attribute__((noreturn)) static void guard_bailout(void) { end_thread(); }

static void record_fault(struct guard_thread *thread, const EXCEPTION_RECORD *record,
                         enum guard_kind kind) {
    struct guard_fault *fault = &thread->fault;
    fault->kind = kind;
    fault->code = record->ExceptionCode;
    fault->parameters = record->NumberParameters;
    fault->address = (uint64_t)(uintptr_t)record->ExceptionAddress;
    for (DWORD index = 0U; index < 2U; index++) {
        fault->information[index] =
            index < record->NumberParameters ? record->ExceptionInformation[index] : 0U;
    }
    InterlockedExchange(&fault->seen, 1);
}

// Records the fault and sends the thread to the bail-out, on a stack pointer near the top of its
// own stack, aligned as at a function's entry.
static void bail_out(struct guard_thread *thread, EXCEPTION_POINTERS *pointers,
                     enum guard_kind kind) {
    record_fault(thread, pointers->ExceptionRecord, kind);
    pp_jit_context_set_register(pointers->ContextRecord, GUARD_STACK_POINTER, thread->safe_stack);
    pp_jit_context_set_pc(pointers->ContextRecord, (uintptr_t)&guard_bailout);
}

// An exception that cannot be continued: a continuation would only raise another one, so the
// thread ends here, on the handler's stack.
__attribute__((noreturn)) static void end_noncontinuable(struct guard_thread *thread,
                                                         const EXCEPTION_RECORD *record) {
    record_fault(thread, record, GUARD_NONCONTINUABLE);
    end_thread();
}

static bool noncontinuable(const EXCEPTION_RECORD *record) {
    return (record->ExceptionFlags & EXCEPTION_NONCONTINUABLE) != 0U;
}

static LONG CALLBACK guard_vectored(EXCEPTION_POINTERS *pointers) {
    struct guard_thread *thread = current_thread();
    if (thread == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    if (thread->hook != NULL &&
        thread->hook(pointers, thread->hook_context) == EXCEPTION_CONTINUE_EXECUTION) {
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    if (noncontinuable(pointers->ExceptionRecord)) {
        end_noncontinuable(thread, pointers->ExceptionRecord);
    }
    if (hardware_name(pointers->ExceptionRecord->ExceptionCode) == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    bail_out(thread, pointers, GUARD_HARDWARE);
    return EXCEPTION_CONTINUE_EXECUTION;
}

static LONG WINAPI guard_unhandled(EXCEPTION_POINTERS *pointers) {
    struct guard_thread *thread = current_thread();
    if (thread == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    if (noncontinuable(pointers->ExceptionRecord)) {
        end_noncontinuable(thread, pointers->ExceptionRecord);
    }
    bail_out(thread, pointers, GUARD_UNHANDLED);
    return EXCEPTION_CONTINUE_EXECUTION;
}

// The base and size of a loaded module, from SizeOfImage in its headers.
static void module_range(struct guard_range *range, const char *label, HMODULE module) {
    range->label = label;
    range->base = (uintptr_t)module;
    range->size = 0U;
    if (module == NULL) {
        return;
    }
    const uint8_t *image = (const uint8_t *)module;
    LONG header = 0;
    DWORD size = 0U;
    memcpy(&header, image + offsetof(IMAGE_DOS_HEADER, e_lfanew), sizeof header);
    memcpy(&size, image + header + offsetof(IMAGE_NT_HEADERS, OptionalHeader.SizeOfImage),
           sizeof size);
    range->size = size;
}

bool pp_jit_guard_install(struct pp_test_run *run) {
    memset(&g_jit_guard, 0, sizeof g_jit_guard);
    module_range(&g_jit_guard.modules[0], "the program", GetModuleHandleW(NULL));
    module_range(&g_jit_guard.modules[1], "ntdll.dll", GetModuleHandleW(L"ntdll.dll"));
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

void pp_jit_guard_stage(const char *format, ...) {
    struct guard_thread *thread = current_thread();
    if (thread != NULL && thread->abandoned != 0) {
        return;
    }
    if (thread != NULL) {
        va_list arguments;
        va_start(arguments, format);
        const int length = vsnprintf(thread->stage, sizeof thread->stage, format, arguments);
        va_end(arguments);
        if (length < 0) {
            thread->stage[0] = '\0';
        }
    }
    InterlockedIncrement(&g_jit_guard.progress);
}

void pp_jit_guard_note(const char *note) {
    struct guard_thread *thread = current_thread();
    if (thread != NULL) {
        thread->note = note;
    }
}

void pp_jit_guard_set_hook(pp_jit_fault_hook hook, void *context) {
    struct guard_thread *thread = current_thread();
    if (thread != NULL) {
        thread->hook_context = context;
        thread->hook = hook;
    }
}

void pp_jit_guard_clear_hook(void) { pp_jit_guard_set_hook(NULL, NULL); }

void pp_jit_guard_add_range(const char *label, const void *base, size_t size) {
    const LONG index = g_jit_guard.range_count;
    if (index >= GUARD_RANGES || current_abandoned()) {
        return;
    }
    g_jit_guard.ranges[index].label = label;
    g_jit_guard.ranges[index].base = (uintptr_t)base;
    g_jit_guard.ranges[index].size = size;
    InterlockedExchange(&g_jit_guard.range_count, index + 1);
}

static bool in_range(const struct guard_range *range, uint64_t address) {
    return (address >= range->base && address - range->base < range->size) != 0;
}

// Where an address lies: "+0x<offset> in <label> code", "+0x<offset> in the program" or "in
// ntdll.dll", each stable for one build, or "outside the generated code, the program and
// ntdll.dll".
static void describe_place(char *buffer, size_t size, uint64_t address) {
    const LONG count = g_jit_guard.range_count;
    for (LONG index = 0; index < count && index < GUARD_RANGES; index++) {
        const struct guard_range *range = &g_jit_guard.ranges[index];
        if (in_range(range, address)) {
            pp_jit_format(buffer, size, "+0x%llx in %s code",
                          (unsigned long long)(address - range->base), range->label);
            return;
        }
    }
    for (int index = 0; index < GUARD_MODULES; index++) {
        const struct guard_range *module = &g_jit_guard.modules[index];
        if (in_range(module, address)) {
            pp_jit_format(buffer, size, "+0x%llx in %s",
                          (unsigned long long)(address - module->base), module->label);
            return;
        }
    }
    pp_jit_format(buffer, size, "outside the generated code, the program and ntdll.dll");
}

// ", during <stage>" and "; <note>" of a thread, for the end of a failure line.
static void describe_stage(char *buffer, size_t size, const struct guard_thread *thread) {
    char stage[GUARD_STAGE + 16U];
    stage[0] = '\0';
    if (thread->stage[0] != '\0') {
        pp_jit_format(stage, sizeof stage, ", during %.*s", (int)(GUARD_STAGE - 1U), thread->stage);
    }
    pp_jit_format(buffer, size, "%s%s%s", stage, thread->note != NULL ? "; " : "",
                  thread->note != NULL ? thread->note : "");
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

static void report_fault(struct pp_jit_env *env, struct guard_thread *thread) {
    struct guard_fault *fault = &thread->fault;
    char place[128];
    char stage[PP_TEST_LINE_MAX / 2U];
    describe_place(place, sizeof place, fault->address);
    describe_stage(stage, sizeof stage, thread);
    fault->reported = true;
    if (fault->kind == GUARD_UNHANDLED) {
        pp_jit_fail(env,
                    "the raised exception was not caught: an unhandled exception 0x%08lx at %s%s",
                    (unsigned long)fault->code, place, stage);
        return;
    }
    if (fault->kind == GUARD_NONCONTINUABLE) {
        pp_jit_fail(env, "an exception 0x%08lx that cannot be continued, at %s%s",
                    (unsigned long)fault->code, place, stage);
        return;
    }
    const char *name = hardware_name(fault->code);
    if (fault->code == EXCEPTION_ACCESS_VIOLATION && fault->parameters >= 2U) {
        char target[128];
        describe_place(target, sizeof target, fault->information[1]);
        pp_jit_fail(env, "unexpected %s (0x%08lx), %s of %s, at %s%s", name,
                    (unsigned long)fault->code, access_kind(fault->information[0]), target, place,
                    stage);
        return;
    }
    pp_jit_fail(env, "unexpected %s (0x%08lx) at %s%s", name != NULL ? name : "exception",
                (unsigned long)fault->code, place, stage);
}

static DWORD WINAPI guard_thread_entry(LPVOID argument) {
    struct guard_thread *thread = argument;
    volatile uint8_t marker = 0U;
    const uintptr_t top = (uintptr_t)&marker;
    thread->safe_stack = ((top - GUARD_STACK_GAP) & ~(uintptr_t)15U) - sizeof(void *);
    InterlockedExchange(&thread->id, (LONG)GetCurrentThreadId());
    const DWORD code = (DWORD)thread->function(thread->argument);
    InterlockedExchange(&thread->id, 0);
    return code;
}

// Takes a free slot, which clear_check left empty. Returns its index, or -1.
static int take_slot(void) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        if (InterlockedCompareExchange(&g_jit_guard.threads[index].used, 1, 0) == 0) {
            return index;
        }
    }
    return -1;
}

// Starts a guarded thread in a slot that was just taken. Returns false, with the slot free again,
// when no thread could be made.
static bool start_thread(int slot, pp_jit_thread_function function, void *argument,
                         volatile long *stop) {
    struct guard_thread *thread = &g_jit_guard.threads[slot];
    thread->function = function;
    thread->argument = argument;
    thread->stop = stop;
    thread->handle = CreateThread(NULL, 0U, guard_thread_entry, thread, 0U, NULL);
    if (thread->handle == NULL) {
        InterlockedExchange(&thread->used, 0);
        return false;
    }
    return true;
}

int pp_jit_guard_start(struct pp_jit_env *env, pp_jit_thread_function function, void *argument,
                       volatile long *stop) {
    int slot = take_slot();
    if (slot >= 0 && !start_thread(slot, function, argument, stop)) {
        slot = -1;
    }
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
        report_fault(env, thread);
    }
    return true;
}

// The number of tries of pp_jit_wait between two readings of the clock, and before it yields.
#define GUARD_WAIT_TRIES 64U

bool pp_jit_wait(bool (*ready)(void *context), void *context, unsigned long milliseconds,
                 void *thread) {
    const ULONGLONG start = GetTickCount64();
    unsigned long tries = 0U;
    for (;;) {
        if (ready(context)) {
            return true;
        }
        tries++;
        if ((tries % GUARD_WAIT_TRIES) == 0U &&
            (GetTickCount64() - start >= milliseconds ||
             (thread != NULL && WaitForSingleObject(thread, 0U) == WAIT_OBJECT_0))) {
            return ready(context);
        }
        if (tries >= GUARD_WAIT_TRIES) {
            (void)SwitchToThread();
        }
    }
}

static unsigned long worker_main(void *argument) {
    struct worker_call *call = argument;
    call->check(&call->env);
    InterlockedExchange(&call->finished, 1);
    return 0U;
}

// Tells a helper to stop after its worker ended without finishing: sets its stop flag and
// resumes it if it is suspended. Its faults are no findings of their own, since they may come
// from the worker's state that is gone.
static void stop_helper(struct guard_thread *thread) {
    thread->fault.reported = true;
    if (thread->stop != NULL) {
        InterlockedExchange(thread->stop, 1);
    }
    DWORD count = 0U;
    do {
        count = ResumeThread(thread->handle);
    } while (count != (DWORD)-1 && count > 1U);
}

// After a worker that ended: waits for each helper of this check that still runs, abandons one that
// passes the handshake bound, and reports a helper's fault that its owner did not report. When the
// worker did not finish, each helper is told to stop first. Returns false when it abandoned one.
static bool finish_helpers(struct pp_jit_env *env, int worker, bool finished) {
    bool ended = true;
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (index == worker || thread->used == 0 || thread->abandoned != 0 ||
            thread->handle == NULL) {
            continue;
        }
        if (!finished) {
            stop_helper(thread);
        }
        unsigned long code = 0U;
        if (!pp_jit_guard_join(env, index, PP_JIT_HANDSHAKE_MS, &code)) {
            pp_jit_fail(env, "a helper thread did not end within 30 s after the check");
            InterlockedExchange(&thread->abandoned, 1);
            ended = false;
        }
    }
    return ended;
}

// After a worker that hung: tells each helper of this check to stop, so that it does not take the
// time of the next checks, and abandons it whether it ends or not, because the worker may come back
// to its handle.
static void abandon_helpers(int worker) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (index == worker || thread->used == 0 || thread->abandoned != 0 ||
            thread->handle == NULL) {
            continue;
        }
        InterlockedExchange(&thread->abandoned, 1);
        stop_helper(thread);
        (void)WaitForSingleObject(thread->handle, GUARD_STOP_MS);
    }
}

// Closes the handles and empties the slots of a check that has ended, and its ranges. The slots of
// abandoned threads stay as they are.
static void clear_check(void) {
    for (int index = 0; index < GUARD_THREADS; index++) {
        struct guard_thread *thread = &g_jit_guard.threads[index];
        if (thread->abandoned != 0) {
            continue;
        }
        if (thread->handle != NULL) {
            (void)CloseHandle(thread->handle);
        }
        memset(thread, 0, sizeof *thread);
    }
    g_jit_guard.range_count = 0;
}

// Reads the instruction pointer of a hung thread, on a thread of its own, because a runtime that
// cannot stop the hung thread may not come back from SuspendThread or GetThreadContext either.
static DWORD WINAPI probe_entry(LPVOID argument) {
    struct guard_thread *thread = argument;
    CONTEXT context;
    memset(&context, 0, sizeof context);
    context.ContextFlags = CONTEXT_FULL;
    if (SuspendThread(thread->handle) == (DWORD)-1) {
        return 1U;
    }
    if (GetThreadContext(thread->handle, &context) != FALSE) {
        thread->probe.pc = pp_jit_context_pc(&context);
        InterlockedExchange(&thread->probe.seen, 1);
    }
    (void)ResumeThread(thread->handle);
    return 0U;
}

// Reports a hung worker: its stage, and where its instruction pointer lies.
static void report_hang(struct pp_jit_env *env, struct guard_thread *thread) {
    char stage[PP_TEST_LINE_MAX / 2U];
    char place[160];
    describe_stage(stage, sizeof stage, thread);
    HANDLE prober = CreateThread(NULL, 0U, probe_entry, thread, 0U, NULL);
    if (prober != NULL) {
        (void)WaitForSingleObject(prober, GUARD_PROBE_MS);
        (void)CloseHandle(prober);
    }
    if (thread->probe.seen != 0) {
        char where[128];
        describe_place(where, sizeof where, thread->probe.pc);
        pp_jit_format(place, sizeof place, "its thread was at %s", where);
    } else {
        pp_jit_format(place, sizeof place, "its thread could not be suspended and read in 10 s");
    }
    pp_jit_fail(env, "made no progress for 75 s%s; %s", stage, place);
}

// Waits for the worker while it makes progress. It hangs when PP_JIT_CHECK_MS pass without a new
// stage of any guarded thread.
static bool worker_ended(const struct guard_thread *thread) {
    LONG progress = g_jit_guard.progress;
    ULONGLONG since = GetTickCount64();
    while (WaitForSingleObject(thread->handle, GUARD_POLL_MS) != WAIT_OBJECT_0) {
        const LONG now = g_jit_guard.progress;
        if (now != progress) {
            progress = now;
            since = GetTickCount64();
        } else if (GetTickCount64() - since >= PP_JIT_CHECK_MS) {
            return false;
        }
    }
    return true;
}

// Runs the started worker to its end, or until it hangs. Returns false when it left a thread
// running.
static bool await_worker(struct pp_jit_env *env, int worker) {
    struct guard_thread *thread = &g_jit_guard.threads[worker];
    if (!worker_ended(thread)) {
        report_hang(env, thread);
        InterlockedExchange(&thread->abandoned, 1);
        abandon_helpers(worker);
        return false;
    }
    DWORD code = 0U;
    (void)GetExitCodeThread(thread->handle, &code);
    bool finished = true;
    if (code == PP_JIT_GUARD_EXIT && thread->fault.seen != 0) {
        report_fault(env, thread);
        finished = false;
    } else if (thread->call.finished == 0) {
        char stage[PP_TEST_LINE_MAX / 2U];
        describe_stage(stage, sizeof stage, thread);
        pp_jit_fail(env,
                    "the check's thread ended with exit code 0x%lx before the check finished%s",
                    (unsigned long)code, stage);
        finished = false;
    }
    return finish_helpers(env, worker, finished);
}

bool pp_jit_guard_run(struct pp_jit_env *env, pp_jit_check_function check,
                      const char *description) {
    env->failures = env->run->failures;
    bool ended = true;
    const int worker = take_slot();
    struct worker_call *call = worker < 0 ? NULL : &g_jit_guard.threads[worker].call;
    if (call != NULL) {
        call->check = check;
        call->env = *env;
    }
    if (call == NULL || !start_thread(worker, worker_main, call, NULL)) {
        pp_jit_fail(env, "the worker thread could not be started (error %lu)",
                    (unsigned long)GetLastError());
    } else {
        ended = await_worker(env, worker);
    }
    clear_check();
    pp_test_line(env->run, "%s: %s: %s: %s", env->area, env->name, description,
                 pp_test_verdict(pp_jit_env_passed(env)));
    return ended;
}
