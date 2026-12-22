// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The guard of the jit checks. Each check runs on a worker thread of its own, within a bound, and
// a vectored exception handler watches that thread and the helper threads that the check starts
// through the guard. A fault that a check does not expect, in generated code or anywhere else,
// becomes a failure line that names the exception and where it happened, and the thread leaves
// through ExitThread instead of crashing the program; an exception that nothing catches does the
// same through the unhandled-exception filter, and so does an exception that cannot be continued.
// A worker that ends before its check returned is a failure as well. A check that makes no
// progress within its bound becomes a failure line too; its threads are left running, and the next
// checks run beside them, so that one run measures every check.

#ifndef PP_JIT_GUARD_H
#define PP_JIT_GUARD_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "test_output.h"

// The exit code of a guarded thread that the guard ended after a fault.
#define PP_JIT_GUARD_EXIT 0x6A17U

// The bounds of the checks, in milliseconds: how long a check may go without progress (a new
// stage, see pp_jit_guard_stage) before it counts as hung, and a handshake between two threads.
// They only end a failure; passing never depends on them. A stage waits for two handshakes at
// most, so the first bound is longer than both. With the 20 s that the guard may then take to read
// the hung thread and to stop its helper, three hangs fit into the 300 s of the case.
#define PP_JIT_CHECK_MS 75000U
#define PP_JIT_HANDSHAKE_MS 30000U

// The page size that the checks lay their code out for, the allocation granularity, and the
// size of the allocations of most checks.
#define PP_JIT_PAGE 0x1000U
#define PP_JIT_GRANULE 0x10000U

// One check as it runs: the program's run, the area of its lines, the check's name, and the
// failures counted before it began. The caller owns it.
struct pp_jit_env {
    struct pp_test_run *run;
    const char *area;
    const char *name;
    unsigned failures;
};

// A check: it prints a failure line for each step that fails, through pp_jit_fail, and nothing
// else; the guard prints its verdict line.
typedef void (*pp_jit_check_function)(struct pp_jit_env *env);

// A hook for the faults that a check expects. It gets the exception's EXCEPTION_POINTERS and the
// context that the check gave pp_jit_guard_set_hook, and returns EXCEPTION_CONTINUE_EXECUTION
// (-1) when it handled the exception, which the guard then continues, or
// EXCEPTION_CONTINUE_SEARCH (0). The header names no Windows type, so the pointers come as void.
typedef long (*pp_jit_fault_hook)(void *pointers, void *context);

// The body of a helper thread, which returns its exit code.
typedef unsigned long (*pp_jit_thread_function)(void *argument);

// Formats a failure detail like printf and prints "<area>: check failed: <name>: <detail>",
// counted as a failed check. The detail holds only values that the check chose, never an address.
void pp_jit_fail(struct pp_jit_env *env, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// Whether the check has printed no failure so far.
bool pp_jit_env_passed(const struct pp_jit_env *env);

// Adds the vectored handler and the unhandled-exception filter. Returns false, with a failure
// line, when the handler could not be added. Called once by the main thread before the checks.
bool pp_jit_guard_install(struct pp_test_run *run);

// Removes them again, after the last check.
void pp_jit_guard_remove(void);

// Runs one check on a fresh worker thread and waits for it as long as it makes progress, then
// prints the check's verdict line, "<area>: <name>: <description>: pass|fail", with a failure
// line before it when a fault ended the worker, the worker ended before its check returned, or
// PP_JIT_CHECK_MS passed without progress. Returns false when a thread of the check hung. It never
// ends such a thread, because a lock of the process that the thread holds would stay held: the
// thread runs on, whatever it still reports is dropped, and the caller may run further checks.
// The handler then has to stay, and the program must end through TerminateProcess. Called by the
// main thread only.
bool pp_jit_guard_run(struct pp_jit_env *env, pp_jit_check_function check, const char *description);

// Names what the calling guarded thread does now, like printf, for example "round 17" or "walk
// through G_B". A failure line that the guard prints for the thread ends with it, and each call
// counts as progress of the check. At most 95 characters are kept.
void pp_jit_guard_stage(const char *format, ...) __attribute__((format(printf, 1, 2)));

// Called by a fault hook that declines a fault it has seen before: the guard's failure line for
// that fault ends with the note, which must be a string that outlives the check.
void pp_jit_guard_note(const char *note);

// Sets and clears the calling guarded thread's hook for the faults that it expects of itself. The
// hook stays set until it is cleared or the check ends.
void pp_jit_guard_set_hook(pp_jit_fault_hook hook, void *context);
void pp_jit_guard_clear_hook(void);

// Names a range of generated code, so that a fault inside it is reported as an offset from its
// start, with the label. Up to 8 ranges per check; they are cleared when the check ends.
void pp_jit_guard_add_range(const char *label, const void *base, size_t size);

// Starts a helper thread through the guard, which watches it like the worker. Returns its slot,
// or -1 with a failure line. The guard owns the thread's handle until the check ends. When the
// worker ends without finishing its check, the guard stores 1 in *stop, resumes the helper if it
// is suspended and waits for it, without reporting the helper's own faults, so the flag and the
// argument must live in memory that outlives the worker's stack.
int pp_jit_guard_start(struct pp_jit_env *env, pp_jit_thread_function function, void *argument,
                       volatile long *stop);

// The handle of a helper thread, for SuspendThread and its kind; valid until the check ends.
void *pp_jit_guard_handle(int slot);

// Waits up to milliseconds for a helper to end. Returns true with its exit code when it ended;
// a helper that the guard ended after a fault gets a failure line that names the fault.
bool pp_jit_guard_join(struct pp_jit_env *env, int slot, unsigned long milliseconds,
                       unsigned long *exit_code);

// Waits until ready(context) returns true, for at most milliseconds, yielding the processor after
// every try from the 64th on and reading the clock every 64 tries. When thread is not NULL, the
// wait also ends when that thread has ended, which it checks when it reads the clock. Returns
// whether ready came true.
bool pp_jit_wait(bool (*ready)(void *context), void *context, unsigned long milliseconds,
                 void *thread);

// The memory at an address that a context or an exception record gives as a number.
void *pp_jit_pointer(uint64_t address);

// A general register of a CONTEXT by its encoding number: 0 (RAX) to 15 (R15) in an x86-64 program,
// 0 (EAX) to 7 (EDI) in an i686 one. A register that the program does not have reads as 0.
uint64_t pp_jit_context_register(const void *context, unsigned reg);
void pp_jit_context_set_register(void *context, unsigned reg, uint64_t value);

// The instruction pointer of a CONTEXT, Rip or Eip, and its name for a failure line.
#ifdef __x86_64__
#define PP_JIT_PC_NAME "Rip"
#else
#define PP_JIT_PC_NAME "Eip"
#endif
uint64_t pp_jit_context_pc(const void *context);
void pp_jit_context_set_pc(void *context, uint64_t address);

// The low and the high half of an XMM register, 0 to 7, of a CONTEXT that holds the XMM registers.
// They read as 0 from one of an i686 program without CONTEXT_EXTENDED_REGISTERS.
void pp_jit_context_xmm(const void *context, unsigned xmm, uint64_t halves[2]);

// Formats like printf into a buffer of size bytes; a format that fails leaves it empty.
void pp_jit_format(char *buffer, size_t size, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

// Copies the address of generated code into a function pointer of any type, given as the
// address of the pointer and its size. ISO C has no conversion from an object pointer to a
// function pointer, so the address is copied.
void pp_jit_function(void *function, size_t size, const uint8_t *code);

#endif
