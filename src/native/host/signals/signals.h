// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The signal dispatcher of C-0005 section 4: the process's single handler of SIGSEGV, SIGBUS,
// SIGILL, SIGFPE, SIGTRAP and SIGABRT, which pp_init installs. A fault takes the guest path
// when its thread carries a guest or translator mark, or when it lies in a registered JIT pool
// range or guest reservation; while the probe mode is on, a fault in the pool goes to the JIT
// probe instead. Every other fault goes to the action that was installed before the
// dispatcher, which is the .NET runtime's. docs/design/signals.md describes it.
//
// The registration functions follow the conventions of C-0005 section 1, so that the Wine
// bridge (paneport/wine_bridge.h) offers them unchanged; the thread marks, the routes, the
// fault and the guest fault handler's type are declared there. They run on any thread,
// outside signal context: no signal handler, guest fault handler or probe handler may call
// them. Their writers serialize on a mutex, and the dispatcher reads what they publish without
// a lock and without allocating.

#ifndef PANEPORT_HOST_SIGNALS_H
#define PANEPORT_HOST_SIGNALS_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "paneport/common.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#ifdef PANEPORT_TEST_BUILD
#include "fault_trail.h"
#endif

// The number of signals that the dispatcher owns.
#define PP_SIGNAL_COUNT 6

// The capacities of the routing tables (signals.md section 4). A registration that finds its
// table full fails with PP_E_OUT_OF_MEMORY.
#define PP_SIGNAL_MARKED_THREADS 1024U
// Two for each region of the registry (PP_JIT_REGISTRY_REGIONS), and the layout suite's
// temporary range, so a test build takes 128.
#ifdef PANEPORT_TEST_BUILD
#define PP_SIGNAL_POOL_RANGES 128U
#else
#define PP_SIGNAL_POOL_RANGES 64U
#endif
// 256 for the fork and the harnesses, and one for each commit that the memory tier can hold
// (PP_TIER_MAX_COMMITS in tier/tier.h).
#define PP_SIGNAL_RESERVATIONS 768U

// The marks of a thread (PP_THREAD_MARK_), the routes of a fault (PP_FAULT_ROUTE_), what a
// handler returns (PP_GUEST_FAULT_), the fault (pp_guest_fault_t) and the type of the guest fault
// handler and of the probe handler (pp_guest_fault_handler_t) are those of
// paneport/wine_bridge.h. A guest fault handler sees the three guest routes and the probe
// handler the probe route; the runtime route is counted only. The signal stays unblocked while a
// handler runs: a fault inside the handler on a marked thread ends the app with a record of its
// own, and on another thread is routed again like any fault.

// How many faults the dispatcher has sent each way since the process started.
typedef struct pp_signal_counters_t {
    uint32_t struct_size;    // sizeof(pp_signal_counters_t).
    uint64_t runtime;        // Passed to the runtime's saved action.
    uint64_t guest_handled;  // Handled by the guest fault handler.
    uint64_t guest_declined; // Declined by it, or with no handler set.
    uint64_t probe_handled;  // Handled by the probe handler.
    uint64_t probe_declined; // Declined by it, or with no handler set.
} pp_signal_counters_t;

// Installs the dispatcher for the six signals and saves the action that each had, and gives
// the calling thread an alternate signal stack unless it has one. pp_init calls it once, on
// the main thread. Returns PP_OK; PP_E_ALREADY_INITIALIZED; PP_E_OUT_OF_MEMORY when the stack
// cannot be allocated; PP_E_SYSTEM when the system refuses an action, or when an action
// changed while the dispatcher was installed. On an error the dispatcher is gone: the saved
// actions are back, except that a changed action stays as the other party left it.
pp_status_t pp_signals_install(void);

#ifdef PANEPORT_TEST_BUILD
// A function that pp_signals_install runs after it saved the actions and before it installs
// the dispatcher, so that a test can change an action in that window.
typedef void (*pp_signals_saved_hook_t)(void);

// Test builds only: sets the hook, or none for NULL. Call it before pp_signals_install, from the
// thread that calls that.
void pp_signals_set_saved_hook(pp_signals_saved_hook_t hook);
#endif

// Puts the saved actions back and takes away the alternate stack that pp_signals_install gave
// the calling thread. pp_init calls it, on the thread that installed the dispatcher, when it
// fails after pp_signals_install.
void pp_signals_uninstall(void);

// Checks that each of the six signals still has the dispatcher's handler. Test builds run it
// at the end of pp_init, and as the first comparison of the ownership check below. Sets
// *replaced_signal, unless it is NULL, to 0 or to the first signal whose handler was replaced.
// Returns PP_OK; PP_E_NOT_INITIALIZED before pp_signals_install; PP_E_SYSTEM, with a message
// that names the signal, when a handler was replaced.
pp_status_t pp_signals_check_installed(int32_t *replaced_signal);

// Returns the name of one of the six signals, such as "SIGSEGV", or "an unknown signal".
const char *pp_signals_name(int32_t signal);

// Returns the name of a comparison of the ownership check: a signal's name, such as "SIGUSR1", or
// a text that names the exception port of the thread that called pp_init or the task's ports.
// Any other number gets pp_signals_name's text.
const char *pp_signals_comparison_name(int32_t comparison);

#ifdef PANEPORT_TEST_BUILD
// The ownership check of C-0005 section 4, which test builds run after pp_session_start and
// when the first guest process reports its start, and which pp_test_signals_check_ownership
// exports. It fails at the first comparison that fails: each of the six fault signals still has
// the dispatcher's handler; SIGUSR1 and SIGTERM, and on iOS SIGINT and SIGQUIT, each still have the
// action that pp_init found, compared by handler and flags; SIGPIPE is ignored, with any flags
// (Wine ignores it after pp_init), or on Mono still has the action that pp_init found; the
// exception port for EXC_MASK_BAD_ACCESS of the thread that called pp_init is still the one it
// found; and the task's exception ports for the kinds that CoreCLR takes are still what it found.
// Sets *comparison, unless it is NULL, to 0 or to the failed comparison: a signal number,
// PP_TEST_OWNERSHIP_THREAD_PORT or PP_TEST_OWNERSHIP_TASK_PORTS. Returns PP_OK;
// PP_E_NOT_INITIALIZED before pp_signals_install; PP_E_SYSTEM, with a message that names the
// comparison, when one failed. Any thread.
pp_status_t pp_signals_check_ownership(int32_t *comparison);

// The facts that the device test's start-up check shows (C-0005 section 4, "What each runtime
// needs at start") as the mask of pp_test_signals_startup_facts: the bits of paneport/testing.h.
// The last three are 0 before pp_signals_install has recorded them.
uint32_t pp_signals_startup_facts(void);

// Ends the app with a crash record, as a fault does: the record of SIGABRT with message, which
// must be at most 63 bytes, then the signal's default action. Test builds use it where the host
// finds that it broke a rule of C-0005 section 4 itself, such as a managed callback that does
// not run on the host event thread. Any thread. It returns only when the thread blocks SIGABRT,
// so a caller follows it with abort().
void pp_signals_end_app(const char *message);
#endif

// Marks the calling thread as a guest or translator thread, or changes its mark; it keeps the
// mark until pp_signals_unmark_thread or until it ends. The thread gets an alternate signal
// stack unless it has one. Returns PP_OK; PP_E_INVALID_ARGUMENT for another mark;
// PP_E_OUT_OF_MEMORY when the table of marked threads is full or the stack cannot be
// allocated; PP_E_SYSTEM.
pp_status_t pp_signals_mark_thread(uint32_t mark);

// Takes the calling thread's mark away, if it has one, and frees the alternate stack that
// pp_signals_mark_thread set. Returns PP_OK.
pp_status_t pp_signals_unmark_thread(void);

// Returns whether the thread, a pthread_self() value, is marked. Any thread. It needs no lock: a
// slot's thread is one atomic that only that thread writes, the value is compared and never
// followed, and a mark that is set or taken away during the call counts as before or after it.
bool pp_signals_is_marked(uintptr_t thread);

// Returns the calling thread's mark (PP_THREAD_MARK_), or PP_THREAD_MARK_NONE for a thread without
// one. It reads the table of marked threads without a lock and calls nothing but pthread_self, as
// the dispatcher does. Any thread; the uncaught-exception handler of the host reads it
// (uncaught_guard.h).
uint32_t pp_signals_current_mark(void);

// Registers a range of the JIT code pool, from start for size bytes, and returns its handle.
// Returns PP_OK; PP_E_INVALID_ARGUMENT for a NULL handle, a start of 0, a size of 0 or a range
// past the end of the address space; PP_E_OUT_OF_MEMORY when the table is full.
pp_status_t pp_signals_add_pool_range(uint64_t start, uint64_t size, uint64_t *handle);

// Removes a range of the JIT code pool. Returns PP_OK; PP_E_INVALID_ARGUMENT for a handle that
// names no registered range.
pp_status_t pp_signals_remove_pool_range(uint64_t handle);

// Registers a guest address reservation, from start for size bytes, and returns its handle.
// The results are those of pp_signals_add_pool_range.
pp_status_t pp_signals_add_reservation(uint64_t start, uint64_t size, uint64_t *handle);

// Removes a guest address reservation. The results are those of pp_signals_remove_pool_range.
pp_status_t pp_signals_remove_reservation(uint64_t handle);

// Turns the probe mode on (1) or off (0): while it is on, a fault in the JIT code pool goes to
// the probe handler (C-0006 section 3). Returns PP_OK; PP_E_INVALID_ARGUMENT for another value.
pp_status_t pp_signals_set_probe_mode(uint8_t on);

// Sets the guest fault handler, or removes it with NULL. When it returns, no fault is still in
// the handler it replaced, so it waits for a handler that has not returned yet; a handler that
// never returns, which the rules above forbid, makes it wait for ever. Returns PP_OK.
pp_status_t pp_signals_set_guest_handler(pp_guest_fault_handler_t handler, void *user_data);

// Sets the probe handler, or removes it with NULL, as pp_signals_set_guest_handler does.
pp_status_t pp_signals_set_probe_handler(pp_guest_fault_handler_t handler, void *user_data);

// Returns whether a guest fault handler is set.
bool pp_signals_has_guest_handler(void);

// Reads the counters. Any thread.
void pp_signals_read_counters(pp_signal_counters_t *counters);

#ifdef PANEPORT_TEST_BUILD
// Test builds only: copies the fault trail, the first PP_FAULT_TRAIL_SLOTS faults that reached the
// guest fault handler, with the count of all of them (signals/fault_trail.h). The dispatcher
// records a fault before it calls the handler, so a fault whose handler never returns is in it
// although the counters above do not hold it. Any thread.
void pp_signals_read_fault_trail(pp_fault_trail_snapshot_t *snapshot);
#endif

// Keeps one line of a log text of level error, or the name of an Objective-C exception that the
// host's handler noted, for the crash record of an abort that follows it:
// the Wine fork logs why it ends the app and then calls abort(), and the abort's record would
// otherwise carry only a fixed text. The directories of paths are taken out (redact.h), and a
// text longer than the record's message keeps its last 60 bytes after "...". The newest line
// wins; the dispatcher uses it only for an abort on the thread that logged it, within seconds.
// Any thread, outside signal context; the text is copied, and length counts bytes without a NUL.
void pp_signals_note_fatal_text(const char *line, size_t length);

#endif // PANEPORT_HOST_SIGNALS_H
