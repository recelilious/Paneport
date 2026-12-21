// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The guard of the jit checks. Each check runs on a worker thread of its own, within a bound, and
// a vectored exception handler watches that thread and the helper threads that the check starts
// through the guard. A fault that a check does not expect, in generated code or anywhere else,
// becomes a failure line that names the exception and where it happened, and the thread leaves
// through ExitThread instead of crashing the program; an exception that nothing catches does the
// same through the unhandled-exception filter. A check that passes its bound becomes a failure
// line too, and the remaining checks are not run. Only the x86-64 build has the guard: the jit
// checks have no i686 version before M7.3.

#ifndef PP_JIT_GUARD_H
#define PP_JIT_GUARD_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "test_output.h"

// The exit code of a guarded thread that the guard ended after a fault.
#define PP_JIT_GUARD_EXIT 0x6A17U

// The bounds of the checks, in milliseconds: a check, a handshake between two threads, and how
// long a check keeps looking for a patched value before it calls the old one stale.
#define PP_JIT_CHECK_MS 120000U
#define PP_JIT_HANDSHAKE_MS 30000U
#define PP_JIT_STALE_MS 10000U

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

// How a check ended.
enum pp_jit_outcome {
    PP_JIT_FINISHED,
    PP_JIT_BAILED_OUT,
    PP_JIT_HUNG,
};

#ifdef __x86_64__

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

// Runs one check on a fresh worker thread and waits up to PP_JIT_CHECK_MS for it, then prints
// the check's verdict line, "<area>: <name>: <description>: pass|fail", with a failure line
// before it when a fault ended the worker or the bound passed. After a hang it ends the worker
// and its helpers with TerminateThread, which may leave a lock of the process held, so the
// caller runs no further check. Called by the main thread only.
enum pp_jit_outcome pp_jit_guard_run(struct pp_jit_env *env, pp_jit_check_function check,
                                     const char *description);

// Sets and clears the hook for expected faults. Called by the check's own worker only; the hook
// stays set until it is cleared or the check ends.
void pp_jit_guard_set_hook(pp_jit_fault_hook hook, void *context);
void pp_jit_guard_clear_hook(void);

// Names a range of generated code, so that a fault inside it is reported as an offset from its
// start, with the label. Up to 8 ranges per check; they are cleared when the check ends.
void pp_jit_guard_add_range(const char *label, const void *base, size_t size);

// Starts a helper thread through the guard, which watches it like the worker. Returns its slot,
// or -1 with a failure line. The guard owns the thread's handle until the check ends.
int pp_jit_guard_start(struct pp_jit_env *env, pp_jit_thread_function function, void *argument);

// The handle of a helper thread, for SuspendThread and its kind; valid until the check ends.
void *pp_jit_guard_handle(int slot);

// Waits up to milliseconds for a helper to end. Returns true with its exit code when it ended;
// a helper that the guard ended after a fault gets a failure line that names the fault.
bool pp_jit_guard_join(struct pp_jit_env *env, int slot, unsigned long milliseconds,
                       unsigned long *exit_code);

// Waits until ready(context) returns true, for at most milliseconds, reading the clock every
// 256 tries and yielding the processor after 100000. Returns whether ready came true.
bool pp_jit_wait(bool (*ready)(void *context), void *context, unsigned long milliseconds);

// The memory at an address that a context or an exception record gives as a number.
void *pp_jit_pointer(uint64_t address);

// The general register of a CONTEXT by its encoding number, 0 (RAX) to 15 (R15), which CONTEXT
// keeps in that order.
uint64_t pp_jit_context_register(const void *context, unsigned reg);

// Formats like printf into a buffer of size bytes; a format that fails leaves it empty.
void pp_jit_format(char *buffer, size_t size, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

// Copies the address of generated code into a function pointer of any type, given as the
// address of the pointer and its size. ISO C has no conversion from an object pointer to a
// function pointer, so the address is copied.
void pp_jit_function(void *function, size_t size, const uint8_t *code);

#endif

#endif
