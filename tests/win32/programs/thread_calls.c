// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// thread_calls.exe: threads that another thread stops in the middle of a system call (S8.1.4,
// docs/design/pseudo-processes.md section 10.1). thread_waits.exe stops threads that wait; the
// threads here work in their calls, so a stop finds them with locks of Wine's Unix side, its
// memory allocator's among them. In single-process mode the wineserver takes that lock too, so one
// thread that stands still at the wrong moment freezes every program of the session. Therefore a
// thread goes on to the end of its call there, and stands still before it is back in its program.
//
//   1. A garbage collector stops four threads for ten seconds, over and over, reads their
//      registers and lets them go on. Each of their calls allocates memory on the Unix side.
//   2. A thread is stopped, let go, and stopped twice more before its call is over. It must stand
//      still until the last stop is taken back.
//   3. A thread in a call gets another value for a register that calls keep, and must find it there
//      after the call.
//   4. A thread sleeps until an APC comes. It gets one while it is stopped, and then its own
//      registers back with SetThreadContext. The APC must run all the same.
//   5. A thread stops itself, and goes on when the main thread says so.
//   6. A thread whose call goes back into the program, to a window procedure, is stopped on the way
//      there and back.
//   7. A process whose only thread reads from an empty pipe gets memory from another process, also
//      while that thread is stopped, and its read goes on.
//
// What the main thread reads from a stopped thread must come at once, and the stack pointer must
// lie in the thread's stack. The program takes no argument; "reader" is the role of its child.

#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include <windows.h>
#include <winternl.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "thread_calls"

// How many threads the collector stops, how long, and how often it must have stopped them.
#define CALLERS 4U
#define COLLECTOR_MS 10000U
#define COLLECTOR_STOPS 50U

// How many rounds the other parts have.
#define AGAIN_ROUNDS 500U
#define REGISTER_ROUNDS 200U
#define APC_ROUNDS 200U
#define SELF_ROUNDS 100U
#define CALLBACK_ROUNDS 500U
#define READER_ROUNDS 20U

// How many changed registers may get lost. In a 32-bit program a thread can miss the change when it
// is stopped in the 64-bit code of WoW64, on its way into the system call or back: a longer run
// lost 10 of 40,000 changes, all of them there. A 64-bit program lost none of 30,000.
#define REGISTER_LOST_MAX 2U

// How long an APC may take to run, in milliseconds, and after how many that did not run the part
// gives up.
#define APC_MS 5000U
#define APC_LOST_MAX 3U

// How long a thread may run between two stops, in microseconds, and the first number of the
// pseudo-random times.
#define RUN_US 300U
#define RANDOM_SEED 0x5BD1E995U

// The path of the calls: a folder that is not there, whose name changes with each call, and parts
// that make the path long, so that the memory for it does not come from a cache of the thread.
#define PATH_HEAD L"\\??\\C:\\windows\\no_such_folder_"
#define PATH_DIGITS 8U
#define PATH_PARTS 9U
#define PATH_PART_CHARS 200U
#define PATH_CHARS 2100U

// What the register holds before the call.
#define KEPT_VALUE 0x1234567U

#define WINDOW_CLASS L"thread_calls"

#define READER_ROLE "reader"
#define READER_EXIT 23
#define READER_BYTES 65536U

// What the main thread and a thread that it stops share.
struct caller {
    HANDLE thread;
    // The part that the thread plays.
    void (*step)(struct caller *caller);
    volatile LONG over;
    // How many calls the thread has begun or a callback of it has seen, and how many times it has
    // come back from one.
    volatile LONG begun;
    volatile LONG returned;
    volatile LONG wrong;
    volatile LONG apcs;
    volatile ULONG_PTR found;
    ULONG_PTR stack_low;
    ULONG_PTR stack_high;
    HWND window;
    unsigned number;
    USHORT path_bytes;
    WCHAR path[PATH_CHARS];
};

// What the child writes to its page.
struct reader_page {
    DWORD thread;
    HANDLE write_end;
};

typedef NTSTATUS(NTAPI *query_attributes_t)(OBJECT_ATTRIBUTES *attributes, void *information);

static struct caller g_callers[CALLERS];
static query_attributes_t g_query_attributes;
static ULONG_PTR g_image_low;
static ULONG_PTR g_image_high;

// ---- the calls ----

static void make_path(struct caller *caller, unsigned index) {
    static const WCHAR head[] = PATH_HEAD;
    size_t length = (sizeof head / sizeof head[0]) - 1U;
    memcpy(caller->path, head, length * sizeof head[0]);
    length += PATH_DIGITS;
    for (unsigned part = 0U; part < PATH_PARTS; part++) {
        caller->path[length++] = L'\\';
        for (unsigned count = 0U; count < PATH_PART_CHARS; count++) {
            caller->path[length++] = L'a';
        }
    }
    caller->path[length] = 0;
    caller->path_bytes = (USHORT)(length * sizeof caller->path[0]);
    caller->number = index << 28U;
}

// Names a folder that no call before has asked for.
static void next_path(struct caller *caller) {
    static const WCHAR digits[] = L"0123456789abcdef";
    WCHAR *place = caller->path + (sizeof PATH_HEAD / sizeof(WCHAR)) - 1U;
    for (unsigned index = 0U; index < PATH_DIGITS; index++) {
        place[index] = digits[(caller->number >> (28U - (4U * index))) & 15U];
    }
    caller->number++;
}

// Makes the call with the value in a register that a call keeps for its caller, and returns what
// the register holds after it. No compiler can say where it keeps a value meanwhile, so this is a
// function in assembly.
ULONG_PTR pp_call_with_register(ULONG_PTR value, query_attributes_t call,
                                OBJECT_ATTRIBUTES *attributes, void *information);

#ifdef __x86_64__
__asm__(".text\n"
        ".globl pp_call_with_register\n"
        ".p2align 4\n"
        ".seh_proc pp_call_with_register\n"
        "pp_call_with_register:\n\t"
        "pushq %rbx\n\t"
        ".seh_pushreg %rbx\n\t"
        "subq $32, %rsp\n\t"
        ".seh_stackalloc 32\n\t"
        ".seh_endprologue\n\t"
        "movq %rcx, %rbx\n\t"
        "movq %rdx, %rax\n\t"
        "movq %r8, %rcx\n\t"
        "movq %r9, %rdx\n\t"
        "callq *%rax\n\t"
        "movq %rbx, %rax\n\t"
        "addq $32, %rsp\n\t"
        "popq %rbx\n\t"
        "retq\n"
        ".seh_endproc\n");
#else
__asm__(".text\n"
        ".globl _pp_call_with_register\n"
        ".p2align 4\n"
        "_pp_call_with_register:\n\t"
        "pushl %ebx\n\t"
        "movl 8(%esp), %ebx\n\t"
        "pushl 20(%esp)\n\t"
        "pushl 20(%esp)\n\t"
        "calll *20(%esp)\n\t"
        "movl %ebx, %eax\n\t"
        "popl %ebx\n\t"
        "retl\n");
#endif

// One system call straight from the program's own code. Nothing else here may leave the program,
// not even for the length of a string: a thread that is stopped outside of it must be in the call,
// because the register that change_register changes belongs to the compiler everywhere else.
static void step_query(struct caller *caller) {
    UNICODE_STRING name;
    OBJECT_ATTRIBUTES attributes;
    LONGLONG information[8];
    next_path(caller);
    name.Buffer = caller->path;
    name.Length = caller->path_bytes;
    name.MaximumLength = caller->path_bytes;
    InitializeObjectAttributes(&attributes, &name, OBJ_CASE_INSENSITIVE, NULL, NULL);
    (void)InterlockedIncrement(&caller->begun);
    const ULONG_PTR found =
        pp_call_with_register(KEPT_VALUE, g_query_attributes, &attributes, information);
    if (found != KEPT_VALUE) {
        caller->found = found;
        (void)InterlockedIncrement(&caller->wrong);
    }
    (void)InterlockedIncrement(&caller->returned);
}

static VOID CALLBACK count_apc(ULONG_PTR index) {
    (void)InterlockedIncrement(&g_callers[index].apcs);
}

static void step_sleep(struct caller *caller) {
    (void)InterlockedIncrement(&caller->begun);
    if (SleepEx(INFINITE, TRUE) != WAIT_IO_COMPLETION) {
        (void)InterlockedIncrement(&caller->wrong);
    }
    (void)InterlockedIncrement(&caller->returned);
}

static void step_stop_itself(struct caller *caller) {
    if (caller->begun >= (LONG)SELF_ROUNDS) {
        caller->over = 1;
        return;
    }
    (void)InterlockedIncrement(&caller->begun);
    if (SuspendThread(GetCurrentThread()) == (DWORD)-1) {
        (void)InterlockedIncrement(&caller->wrong);
    }
    (void)InterlockedIncrement(&caller->returned);
}

static LRESULT answer(WPARAM number) { return ((LRESULT)number * 3) + 1; }

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM number, LPARAM index) {
    if (message != WM_APP) {
        return DefWindowProcW(window, message, number, index);
    }
    (void)InterlockedIncrement(&g_callers[index].begun);
    return answer(number);
}

static void step_send(struct caller *caller) {
    if (caller->window == NULL) {
        caller->window = CreateWindowExW(0U, WINDOW_CLASS, L"", 0U, 0, 0, 8, 8, HWND_MESSAGE, NULL,
                                         GetModuleHandleW(NULL), NULL);
    }
    const WPARAM number = (WPARAM)(caller->number++ & 0xFFFFU);
    if (SendMessageW(caller->window, WM_APP, number, (LPARAM)(caller - g_callers)) !=
        answer(number)) {
        (void)InterlockedIncrement(&caller->wrong);
    }
    (void)InterlockedIncrement(&caller->returned);
}

// ---- a thread and its stops ----

static DWORD WINAPI caller_thread(LPVOID argument) {
    struct caller *caller = argument;
    MEMORY_BASIC_INFORMATION info;
    memset(&info, 0, sizeof info);
    (void)VirtualQuery(&info, &info, sizeof info);
    // The thread's whole reservation, up to its base.
    caller->stack_low = (ULONG_PTR)info.AllocationBase;
    caller->stack_high = (ULONG_PTR)((const NT_TIB *)NtCurrentTeb())->StackBase;
    while (caller->over == 0) {
        caller->step(caller);
    }
    if (caller->window != NULL) {
        (void)DestroyWindow(caller->window);
    }
    return 0U;
}

// Starts the thread and waits until it has begun its first call.
static bool start_caller(struct pp_test_run *run, struct caller *caller, unsigned index,
                         void (*step)(struct caller *caller)) {
    memset((void *)caller, 0, sizeof *caller);
    make_path(caller, index);
    caller->step = step;
    caller->thread = CreateThread(NULL, 0U, caller_thread, caller, 0U, NULL);
    return (pp_test_check(run, caller->thread != NULL, "a thread starts") &&
            pp_test_check(run, pp_wait_for_count(caller->thread, &caller->begun, 1),
                          "the thread makes its first call")) != 0;
}

// Takes back every stop that is left after a failed check, and waits for the thread's end.
static void end_caller(struct pp_test_run *run, struct caller *caller) {
    if (caller->thread == NULL) {
        return;
    }
    caller->over = 1;
    DWORD stops = ResumeThread(caller->thread);
    while (stops != (DWORD)-1 && stops > 1U) {
        stops = ResumeThread(caller->thread);
    }
    (void)pp_test_check(run,
                        WaitForSingleObject(caller->thread, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0,
                        "the thread ends");
    (void)CloseHandle(caller->thread);
    caller->thread = NULL;
}

static ULONG_PTR stack_pointer(const CONTEXT *context) {
#ifdef __x86_64__
    return context->Rsp;
#else
    return context->Esp;
#endif
}

static ULONG_PTR program_counter(const CONTEXT *context) {
#ifdef __x86_64__
    return context->Rip;
#else
    return context->Eip;
#endif
}

static bool stop(struct pp_test_run *run, const struct caller *caller, DWORD stops_before) {
    return pp_test_check(run, SuspendThread(caller->thread) == stops_before,
                         "SuspendThread stops the thread and returns how often it was stopped");
}

static bool let_go(struct pp_test_run *run, const struct caller *caller, DWORD stops_before) {
    return pp_test_check(run, ResumeThread(caller->thread) == stops_before,
                         "ResumeThread takes a stop back and returns how often it was stopped");
}

static bool read_registers(struct pp_test_run *run, const struct caller *caller, CONTEXT *context) {
    memset(context, 0, sizeof *context);
    context->ContextFlags = CONTEXT_FULL;
    if (!pp_test_check(run, GetThreadContext(caller->thread, context) != FALSE,
                       "GetThreadContext reads the stopped thread")) {
        return false;
    }
    const ULONG_PTR pointer = stack_pointer(context);
    return pp_test_check(run, (pointer >= caller->stack_low && pointer < caller->stack_high) != 0,
                         "the stack pointer lies in the thread's stack");
}

// Whether the thread stands still: neither count may move while others run. Its registers have
// been read, so it has stopped.
static bool stands_still(struct pp_test_run *run, const struct caller *caller) {
    const LONG begun = caller->begun;
    const LONG returned = caller->returned;
    Sleep(1U);
    return pp_test_check(run, (caller->begun == begun && caller->returned == returned) != 0,
                         "a stopped thread stands still");
}

static bool goes_on(struct pp_test_run *run, const struct caller *caller, LONG returned) {
    return pp_test_check(run, pp_wait_for_count(caller->thread, &caller->returned, returned + 1),
                         "the thread goes on after its last stop");
}

// ---- the parts ----

static bool stop_all(struct pp_test_run *run) {
    CONTEXT context;
    bool good = true;
    for (unsigned index = 0U; index < CALLERS; index++) {
        good = (stop(run, &g_callers[index], 0U) && good) != 0;
    }
    for (unsigned index = 0U; good && index < CALLERS; index++) {
        good = read_registers(run, &g_callers[index], &context);
    }
    for (unsigned index = 0U; good && index < CALLERS; index++) {
        good = let_go(run, &g_callers[index], 1U);
    }
    return good;
}

static void run_collector(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    bool good = true;
    for (unsigned index = 0U; good && index < CALLERS; index++) {
        good = start_caller(run, &g_callers[index], index, step_query);
    }
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(COLLECTOR_MS);
    unsigned stops = 0U;
    while (good && pp_ticks_now() < end) {
        good = stop_all(run);
        stops++;
        Sleep(1U);
    }
    LONG calls = 0;
    for (unsigned index = 0U; index < CALLERS; index++) {
        struct caller *caller = &g_callers[index];
        good = (good && goes_on(run, caller, caller->returned)) != 0;
        end_caller(run, caller);
        (void)pp_test_check(run, caller->wrong == 0, "every call keeps the register");
        calls += caller->returned;
    }
    (void)pp_test_check(run, (!good || stops >= COLLECTOR_STOPS) != 0,
                        "the collector stops the threads often");
    pp_test_line(run, "info: %u stops of all threads in %ld calls", stops, (long)calls);
    pp_test_line(run, "%s: %u threads that a collector stops in their calls: %s", PROGRAM, CALLERS,
                 pp_test_verdict(run->failures == failures));
}

static bool stop_again(struct pp_test_run *run, struct caller *caller) {
    CONTEXT context;
    if (!stop(run, caller, 0U) || !let_go(run, caller, 1U) || !stop(run, caller, 0U) ||
        !stop(run, caller, 1U) || !read_registers(run, caller, &context)) {
        return false;
    }
    const LONG returned = caller->returned;
    return (stands_still(run, caller) && let_go(run, caller, 2U) && stands_still(run, caller) &&
            let_go(run, caller, 1U) && goes_on(run, caller, returned)) != 0;
}

static void run_again(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct caller *caller = &g_callers[0];
    unsigned state = RANDOM_SEED;
    bool good = start_caller(run, caller, 0U, step_query);
    for (unsigned round = 0U; good && round < AGAIN_ROUNDS; round++) {
        good = stop_again(run, caller);
        pp_wait_part_of(&state, RUN_US);
    }
    end_caller(run, caller);
    pp_test_line(run, "%s: a thread that is stopped again before its call is over, %u times: %s",
                 PROGRAM, AGAIN_ROUNDS, pp_test_verdict(run->failures == failures));
}

// The register that pp_call_with_register uses.
static void set_kept(CONTEXT *context, ULONG_PTR value) {
#ifdef __x86_64__
    context->Rbx = value;
#else
    context->Ebx = value;
#endif
}

static ULONG_PTR get_kept(const CONTEXT *context) {
#ifdef __x86_64__
    return context->Rbx;
#else
    return context->Ebx;
#endif
}

// Stops the thread until a stop finds it in its call, which is then the only place outside of the
// program where it can be, and reads its registers there.
static bool stop_in_call(struct pp_test_run *run, struct caller *caller, unsigned *state,
                         CONTEXT *context) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_COUNT_BOUND_MS);
    while (pp_ticks_now() < end) {
        if (!stop(run, caller, 0U) || !read_registers(run, caller, context)) {
            return false;
        }
        const ULONG_PTR counter = program_counter(context);
        if (counter < g_image_low || counter >= g_image_high) {
            return true;
        }
        if (!let_go(run, caller, 1U)) {
            return false;
        }
        pp_wait_part_of(state, RUN_US);
    }
    return pp_test_check(run, false, "a stop finds the thread in its call");
}

// Changes the register during a call. Sets *arrived when the thread finds the new value after it.
static bool change_register(struct pp_test_run *run, struct caller *caller, unsigned *state,
                            ULONG_PTR value, bool *arrived) {
    CONTEXT context;
    if (!stop_in_call(run, caller, state, &context)) {
        return false;
    }
    const LONG wrong = caller->wrong;
    const LONG returned = caller->returned;
    set_kept(&context, value);
    if (!pp_test_check(run, SetThreadContext(caller->thread, &context) != FALSE,
                       "SetThreadContext changes a thread in a call") ||
        !read_registers(run, caller, &context) ||
        !pp_test_check(run, get_kept(&context) == value, "GetThreadContext returns what was set") ||
        !let_go(run, caller, 1U)) {
        return false;
    }
    // The thread looks at the register before it counts the call.
    if (!goes_on(run, caller, returned)) {
        return false;
    }
    *arrived = caller->wrong != wrong;
    return pp_test_check(run, (!*arrived || caller->found == value) != 0,
                         "the register holds the new value after the call");
}

// The line says how many changes came through, since a few may be missing (REGISTER_LOST_MAX).
static void run_register(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct caller *caller = &g_callers[0];
    unsigned state = RANDOM_SEED;
    unsigned count = 0U;
    bool good = start_caller(run, caller, 0U, step_query);
    for (unsigned round = 0U; good && round < REGISTER_ROUNDS; round++) {
        bool arrived = false;
        good = change_register(run, caller, &state, (ULONG_PTR)KEPT_VALUE + 1U + round, &arrived);
        count += arrived ? 1U : 0U;
    }
    end_caller(run, caller);
    (void)pp_test_check(run, (!good || count + REGISTER_LOST_MAX >= REGISTER_ROUNDS) != 0,
                        "the thread finds nearly every change");
    pp_test_line(run, "info: %u of %u changed registers came through the call", count,
                 REGISTER_ROUNDS);
    pp_test_line(run, "%s: a register that changes during a call, %u times: %s", PROGRAM,
                 REGISTER_ROUNDS, pp_test_verdict(run->failures == failures));
}

static bool queue_apc(struct pp_test_run *run, const struct caller *caller) {
    return pp_test_check(
        run, QueueUserAPC(count_apc, caller->thread, (ULONG_PTR)(caller - g_callers)) != 0U,
        "QueueUserAPC takes the APC");
}

// Queues an APC while the thread is stopped, sets the registers that the thread has, and lets it go
// on. Sets *ran when the APC has run.
static bool queue_during_stop(struct pp_test_run *run, const struct caller *caller, bool *ran) {
    const LONG apcs = caller->apcs;
    CONTEXT context;
    memset(&context, 0, sizeof context);
    context.ContextFlags = CONTEXT_CONTROL;
    if (!stop(run, caller, 0U) ||
        !pp_test_check(run, GetThreadContext(caller->thread, &context) != FALSE,
                       "GetThreadContext reads the thread that sleeps") ||
        !queue_apc(run, caller) ||
        !pp_test_check(run, SetThreadContext(caller->thread, &context) != FALSE,
                       "SetThreadContext gives the thread its own registers") ||
        !let_go(run, caller, 1U)) {
        return false;
    }
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(APC_MS);
    while (caller->apcs == apcs && pp_ticks_now() < end) {
        SwitchToThread();
    }
    *ran = caller->apcs != apcs;
    return true;
}

static void run_apc(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct caller *caller = &g_callers[0];
    unsigned state = RANDOM_SEED;
    unsigned count = 0U;
    unsigned lost = 0U;
    bool good = start_caller(run, caller, 0U, step_sleep);
    for (unsigned round = 0U; good && round < APC_ROUNDS && lost < APC_LOST_MAX; round++) {
        bool ran = false;
        pp_wait_part_of(&state, RUN_US);
        good = queue_during_stop(run, caller, &ran);
        if (ran) {
            count++;
        } else {
            lost++;
        }
    }
    // The last APC ends the last sleep.
    caller->over = 1;
    if (caller->thread != NULL) {
        (void)queue_apc(run, caller);
    }
    end_caller(run, caller);
    (void)pp_test_check(run, count == APC_ROUNDS, "every APC runs");
    (void)pp_test_check(run, caller->wrong == 0, "each sleep ends because of its APC");
    pp_test_line(run, "%s: %u of %u APCs ran that came while their thread was stopped: %s", PROGRAM,
                 count, APC_ROUNDS, pp_test_verdict(run->failures == failures));
}

// Waits until the thread has stopped itself, which a stop of ours sees from the number of stops
// before it.
static bool wait_until_stopped(struct pp_test_run *run, const struct caller *caller) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_COUNT_BOUND_MS);
    while (pp_ticks_now() < end) {
        const DWORD stops = SuspendThread(caller->thread);
        (void)ResumeThread(caller->thread);
        if (stops == 1U) {
            return true;
        }
        SwitchToThread();
    }
    return pp_test_check(run, false, "the thread stops itself");
}

static void run_self(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct caller *caller = &g_callers[0];
    CONTEXT context;
    bool good = start_caller(run, caller, 0U, step_stop_itself);
    for (LONG round = 0; good && round < (LONG)SELF_ROUNDS; round++) {
        good = (pp_test_check(run, pp_wait_for_count(caller->thread, &caller->begun, round + 1),
                              "the thread comes to its next stop") &&
                wait_until_stopped(run, caller) && read_registers(run, caller, &context) &&
                pp_test_check(run, caller->returned == round, "the thread stays where it is") &&
                let_go(run, caller, 1U) && goes_on(run, caller, round)) != 0;
    }
    end_caller(run, caller);
    (void)pp_test_check(run, caller->wrong == 0, "SuspendThread works on its own thread");
    pp_test_line(run, "%s: a thread that stops itself, %u times: %s", PROGRAM, SELF_ROUNDS,
                 pp_test_verdict(run->failures == failures));
}

static void run_callback(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct caller *caller = &g_callers[0];
    WNDCLASSW window_class;
    memset(&window_class, 0, sizeof window_class);
    window_class.lpfnWndProc = window_procedure;
    window_class.hInstance = GetModuleHandleW(NULL);
    window_class.lpszClassName = WINDOW_CLASS;
    CONTEXT context;
    unsigned state = RANDOM_SEED;
    bool good =
        (pp_test_check(run, RegisterClassW(&window_class) != 0U, "a window class is made") &&
         start_caller(run, caller, 0U, step_send)) != 0;
    for (unsigned round = 0U; good && round < CALLBACK_ROUNDS; round++) {
        good = (stop(run, caller, 0U) && read_registers(run, caller, &context)) != 0;
        const LONG returned = caller->returned;
        good = (good && stands_still(run, caller) && let_go(run, caller, 1U) &&
                goes_on(run, caller, returned)) != 0;
        pp_wait_part_of(&state, RUN_US);
    }
    end_caller(run, caller);
    (void)pp_test_check(run, caller->wrong == 0, "every message gets its own answer");
    pp_test_line(run, "%s: a thread whose call goes back into the program, %u times: %s", PROGRAM,
                 CALLBACK_ROUNDS, pp_test_verdict(run->failures == failures));
}

// ---- the process that reads ----

// The child has one thread, which reads from a pipe that nobody writes to until the parent does.
static int run_reader_child(int argc, char *const *argv) {
    struct pp_child_self self;
    HANDLE read_end = NULL;
    HANDLE write_end = NULL;
    if (!pp_child_self_open(&self, PROGRAM, argc, argv) ||
        CreatePipe(&read_end, &write_end, NULL, 0U) == FALSE) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct reader_page *page = self.page;
    page->thread = GetCurrentThreadId();
    page->write_end = write_end;
    if (!pp_child_self_ready(&self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    char byte = 0;
    DWORD count = 0U;
    const BOOL read = ReadFile(read_end, &byte, 1U, &count, NULL);
    return (read != FALSE && count == 1U && byte == 'p') ? READER_EXIT : PP_TEST_EXIT_FAILURE;
}

// The parent's calls for the child's memory, on a thread of their own, so that one that does not
// return is seen.
struct memory_work {
    HANDLE process;
    bool allocated;
    bool kept;
    bool freed;
};

static DWORD WINAPI memory_thread(LPVOID argument) {
    static const char text[] = "what the parent wrote";
    struct memory_work *work = argument;
    char back[sizeof text];
    memset(back, 0, sizeof back);
    void *memory =
        VirtualAllocEx(work->process, NULL, READER_BYTES, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    work->allocated = memory != NULL;
    work->kept = (memory != NULL &&
                  WriteProcessMemory(work->process, memory, text, sizeof text, NULL) != FALSE &&
                  ReadProcessMemory(work->process, memory, back, sizeof back, NULL) != FALSE &&
                  memcmp(text, back, sizeof text) == 0) != 0;
    work->freed =
        (memory != NULL && VirtualFreeEx(work->process, memory, 0U, MEM_RELEASE) != FALSE) != 0;
    return 0U;
}

static bool use_memory(struct pp_test_run *run, const struct pp_child *child) {
    // Static, because a call that does not return keeps it.
    static struct memory_work work;
    memset(&work, 0, sizeof work);
    work.process = child->process;
    HANDLE thread = CreateThread(NULL, 0U, memory_thread, &work, 0U, NULL);
    if (!pp_test_check(run, thread != NULL, "a thread for the calls starts")) {
        return false;
    }
    const bool back =
        pp_test_check(run, WaitForSingleObject(thread, PP_CHILD_CALL_BOUND_MS) == WAIT_OBJECT_0,
                      "the calls for the memory of a process whose only thread reads return");
    (void)CloseHandle(thread);
    return (back && pp_test_check(run, work.allocated, "VirtualAllocEx gives memory") &&
            pp_test_check(run, work.kept, "the memory holds what was written") &&
            pp_test_check(run, work.freed, "VirtualFreeEx takes it back")) != 0;
}

static bool work_on_reader(struct pp_test_run *run, const struct pp_child *child) {
    const struct reader_page *page = child->page;
    for (unsigned round = 0U; round < READER_ROUNDS; round++) {
        if (!use_memory(run, child)) {
            return false;
        }
    }
    HANDLE thread = OpenThread(THREAD_SUSPEND_RESUME, FALSE, page->thread);
    if (!pp_test_check(run, thread != NULL, "the child's thread opens")) {
        return false;
    }
    bool good = pp_test_check(run, SuspendThread(thread) == 0U, "the child's thread is stopped");
    good = (good && use_memory(run, child)) != 0;
    good =
        (pp_test_check(run, ResumeThread(thread) == 1U, "the child's thread goes on") && good) != 0;
    (void)CloseHandle(thread);
    return (good && use_memory(run, child)) != 0;
}

static void run_reader(struct pp_test_run *run) {
    const unsigned failures = run->failures;
    struct pp_child child;
    if (pp_child_start(run, &child, READER_ROLE, 1U, NULL)) {
        const struct reader_page *page = child.page;
        HANDLE write_end = NULL;
        DWORD count = 0U;
        if (pp_child_wait_ready(run, &child) && work_on_reader(run, &child) &&
            pp_test_check(run,
                          DuplicateHandle(child.process, page->write_end, GetCurrentProcess(),
                                          &write_end, 0U, FALSE, DUPLICATE_SAME_ACCESS) != FALSE,
                          "the pipe's other end comes over") &&
            pp_test_check(run, WriteFile(write_end, "p", 1U, &count, NULL) != FALSE,
                          "the pipe takes a byte")) {
            (void)pp_child_ends_with(run, &child, READER_EXIT);
        }
        if (write_end != NULL) {
            (void)CloseHandle(write_end);
        }
        pp_child_release(&child);
    }
    pp_test_line(run, "%s: memory for a process whose only thread reads from a pipe: %s", PROGRAM,
                 pp_test_verdict(run->failures == failures));
}

// Finds the call that the threads make, and where the program's own code lies.
static bool find_places(void) {
    const char *image = (const char *)GetModuleHandleW(NULL);
    HMODULE module = GetModuleHandleW(L"ntdll.dll");
    if (image == NULL || module == NULL) {
        return false;
    }
    const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)image;
    const IMAGE_NT_HEADERS *headers = (const IMAGE_NT_HEADERS *)(image + dos->e_lfanew);
    g_image_low = (ULONG_PTR)image;
    g_image_high = g_image_low + headers->OptionalHeader.SizeOfImage;
    FARPROC function = GetProcAddress(module, "NtQueryAttributesFile");
    memcpy((void *)&g_query_attributes, (const void *)&function, sizeof g_query_attributes);
    return function != NULL;
}

int main(int argc, char **argv) {
    if (argc > 1 && strcmp(argv[1], READER_ROLE) == 0) {
        return run_reader_child(argc, argv);
    }
    struct pp_test_run run = {PROGRAM, 0U, false};
    pp_test_line(&run, "%s: an %s build", PROGRAM, PP_TEST_ARCHITECTURE);
    if (pp_test_check(&run, find_places(), "NtQueryAttributesFile is there")) {
        run_collector(&run);
        run_again(&run);
        run_register(&run);
        run_apc(&run);
        run_self(&run);
        run_callback(&run);
        run_reader(&run);
    }
    return pp_test_finish(&run, 0);
}
