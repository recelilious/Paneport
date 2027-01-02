// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The exports of the host's test builds: the presets ios-device-test, macos-test,
 * asan-ubsan and tsan. The framework that the main app ships (ios-device) exports none of
 * them. They serve the interface conformance test of C-0005 section 5, which runs on macOS
 * in CI and on the device, and the binding tests of Paneport.Interop.
 */

#ifndef PP_TESTING_H
#define PP_TESTING_H

#include <stdint.h>

#include "paneport/common.h"
#include "paneport/input.h"

PP_EXTERN_C_BEGIN

/**
 * One member of a struct in the layout table. Like every struct of the interface, it starts
 * with struct_size (C-0005 section 1); a reader steps from one member to the next by it.
 */
typedef struct pp_test_layout_member_t {
    /** sizeof(pp_test_layout_member_t) in the host that built the table. */
    uint32_t struct_size;
    /** The member's name as the header spells it, UTF-8 and NUL-terminated. */
    const char *name;
    /** The member's offset from the start of the struct, in bytes. */
    uint32_t offset;
    /** The member's size, in bytes. */
    uint32_t size;
} pp_test_layout_member_t;

/**
 * One struct of the interface in the layout table. It starts with struct_size, and a reader
 * steps from one entry of the table to the next by it.
 */
typedef struct pp_test_layout_struct_t {
    /** sizeof(pp_test_layout_struct_t) in the host that built the table. */
    uint32_t struct_size;
    /** The struct's type name, such as "pp_memory_budget_t", UTF-8 and NUL-terminated. */
    const char *name;
    /** sizeof the struct, in bytes. */
    uint32_t size;
    /** How many members follow. */
    uint32_t member_count;
    /** The members, in declaration order. */
    const pp_test_layout_member_t *members;
} pp_test_layout_struct_t;

/**
 * Returns the size and the member offsets of every struct that crosses the interface,
 * including the two structs of this table, so that the .NET side can compare its
 * definitions with the host's (C-0005 section 5).
 *
 * Thread rule: [any]. Memory: the table is static host memory; never free it.
 *
 * @param table Receives the first entry.
 * @param count Receives the number of entries.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL.
 */
PP_EXPORT pp_status_t pp_test_get_layout_table(const pp_test_layout_struct_t **table,
                                               uint32_t *count);

/**
 * Writes a crash record that is marked as a test, with signal 0, through the same writer
 * that a fatal fault uses. It needs pp_init() with a crash record folder.
 *
 * Thread rule: [any]. Memory: the caller keeps ownership of message.
 *
 * @param message A short UTF-8 message, NUL-terminated; it is cut at a character boundary
 *                when it does not fit the record.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL; PP_E_NOT_INITIALIZED without a folder;
 *         PP_E_BUSY while another record is being written; PP_E_IO.
 */
PP_EXPORT pp_status_t pp_test_write_crash_record(const char *message);

/**
 * Sets the values that the memory stub reports on macOS, where os_proc_available_memory()
 * does not exist. Until it is called, both are 0.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param available_bytes The available memory to report.
 * @param footprint_bytes The footprint to report.
 * @return PP_OK; PP_E_UNSUPPORTED on iOS, where the host reads the system.
 */
PP_EXPORT pp_status_t pp_test_set_memory_stub(uint64_t available_bytes, uint64_t footprint_bytes);

/**
 * Sets the thermal state that the governor reads on macOS, until it is called the nominal state.
 * The governor reads it with its next reading, such as that of pp_memory_get_status(). Version
 * 1.10 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param state One of the PP_THERMAL_STATE_ values.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another value; PP_E_UNSUPPORTED on iOS, where the
 *         host reads the system.
 */
PP_EXPORT pp_status_t pp_test_set_thermal_stub(uint32_t state);

/**
 * Reports memory pressure of the system to the governor, as iOS does through libdispatch, on the
 * calling thread. Until pp_init() runs it changes nothing. Version 1.10 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param level One of the PP_MEMORY_PRESSURE_ values.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another value; PP_E_UNSUPPORTED on iOS.
 */
PP_EXPORT pp_status_t pp_test_report_system_pressure(uint32_t level);

/**
 * Opens the memory tier, which nothing in the app opens yet (docs/design/memory.md section 9),
 * so that the session's large commits go to it, as the runtime harness's tier case wants. Its
 * file is made in directory and unlinked at once. Version 1.11 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param directory The folder of the tier's file.
 * @param free_space_reserve_bytes The free space that the volume keeps: a commit that would leave
 *        less is refused and stays ordinary memory.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL or a folder name too long; PP_E_BUSY when the
 *         tier is open; PP_E_IO when the file cannot be made.
 */
PP_EXPORT pp_status_t pp_test_memory_tier_open(const char *directory,
                                               uint64_t free_space_reserve_bytes);

/**
 * Closes the memory tier: every page that it still backs becomes inaccessible reserved memory,
 * and its file goes. Nothing may use its pages any more, so a caller closes it only after the
 * session's process ended. Version 1.11 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @return PP_OK, also when it was not open.
 */
PP_EXPORT pp_status_t pp_test_memory_tier_close(void);

/**
 * Reads the counters of the memory tier, all 0 while it is closed. Each output may be NULL.
 * Version 1.11 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param mapped_bytes Receives the bytes that the tier backs now.
 * @param commits Receives the commits of which some part is still in the tier.
 * @param refused Receives the commits that the tier refused since it was opened.
 * @param punch_failures Receives the given-back runs whose blocks the system did not free.
 * @return PP_OK.
 */
PP_EXPORT pp_status_t pp_test_memory_tier_read(uint64_t *mapped_bytes, uint32_t *commits,
                                               uint32_t *refused, uint32_t *punch_failures);

/**
 * What the canary of the memory tier saw (pp_test_memory_tier_canary()). Version 1.11 added it.
 */
typedef struct pp_test_memory_tier_canary_t {
    /**
     * sizeof(pp_test_memory_tier_canary_t) as the caller knows it. Set by the caller: the host
     * refuses a smaller one.
     */
    uint32_t struct_size;
    /** The commits that went to the tier, of 64 MiB at most. */
    uint32_t commits;
    /** The bytes written through the tier: all that the call asked for, or 0 after a refusal. */
    uint64_t bytes;
    /** The pages of 16 KiB in which a word did not read back what was written. */
    uint64_t mismatched_pages;
    /** The app's phys_footprint before the first commit. */
    uint64_t footprint_before_bytes;
    /** The app's phys_footprint with every byte written. */
    uint64_t footprint_filled_bytes;
    /** The app's phys_footprint after every page was given back. */
    uint64_t footprint_after_bytes;
    /** What the tier's file took on the volume with every byte written. */
    uint64_t allocated_bytes;
    /** What the tier still backed after every page was given back: 0 when all went back. */
    uint64_t mapped_after_bytes;
} pp_test_memory_tier_canary_t;

/**
 * The device check of the memory tier (docs/design/memory.md section 9): opens the tier in
 * directory, writes bytes through it in commits of 64 MiB at most with a word that differs at
 * every offset, reads it all back, gives every page back and closes the tier. The tier passes
 * when the footprint grew by less than an eighth of bytes, every page read back and nothing is
 * still mapped; the caller judges. A footprint that the system did not report is 0, and the
 * caller then fails the tier. It takes a while and writes bytes to the volume. Version 1.11
 * added it.
 *
 * Thread rule: [any]. It blocks for a while, so never on the main thread. Memory: none.
 *
 * @param directory The folder of the tier's file.
 * @param bytes A multiple of 1 MiB from 1 MiB to 4 GiB.
 * @param result Receives what the canary saw; its struct_size is set by the caller.
 * @return PP_OK, also when pages did not read back; PP_E_INVALID_ARGUMENT; PP_E_BUSY when the
 *         tier is open; PP_E_OUT_OF_MEMORY when the addresses cannot be reserved or the tier
 *         refuses a commit; PP_E_IO; PP_E_SYSTEM.
 */
PP_EXPORT pp_status_t pp_test_memory_tier_canary(const char *directory, uint64_t bytes,
                                                 pp_test_memory_tier_canary_t *result);

/**
 * Version 1.3: makes pp_jit_get_state report a planted status instead of the provider's, so
 * that a binding test can tell every member apart, or the provider's own status again. The
 * state of the provider does not change. In each pattern no two numbers are equal. Across the
 * three patterns each of the four flags takes both values, and no two flags take the same
 * values.
 *
 * Pattern 1: state PP_JIT_STATE_FAILED and failure PP_JIT_FAILURE_SYSTEM; the flags
 * debugged_since_launch 1, attached_now 1, enabler_opened 0 and foreign_debugger 0;
 * requested_mib 601, pool_mib 602, regions_planned 5 and regions_mapped 7; and the six
 * durations, in_state_ms to authorization_ms in the order of the struct, 1001 to 1006.
 *
 * Pattern 2: state PP_JIT_STATE_VERIFYING and failure PP_JIT_FAILURE_MEMORY_LIMIT; the flags
 * 1, 0, 1 and 0; the sizes 603, 604, 2 and 3; and the durations 2001 to 2006.
 *
 * Pattern 3: state PP_JIT_STATE_WAITING_DETACH and failure PP_JIT_FAILURE_DEBUGGER_LOST; the
 * flags 0, 0, 1 and 1, those of pattern 1 inverted; the sizes 605, 606, 4 and 8; and the
 * durations 3001 to 3006.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param pattern 1 to 3, the pattern to report; 0 for the provider's own status.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another pattern.
 */
PP_EXPORT pp_status_t pp_test_jit_plant_status(uint32_t pattern);

/**
 * Posts an event from the calling thread, as the host's own components do.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param kind The event's kind; any value.
 * @param code The event's code.
 * @return PP_OK; PP_E_NOT_INITIALIZED; PP_E_BUSY when the event queue is full, which the
 *         queue counts.
 */
PP_EXPORT pp_status_t pp_test_post_event(uint32_t kind, int64_t code);

/**
 * Logs a line from the calling thread through the host's log pipeline.
 *
 * Thread rule: [any]. Memory: the caller keeps ownership of text.
 *
 * @param level One of the PP_LOG_ values.
 * @param text The line, UTF-8 and NUL-terminated; a line too long for the pipeline is cut.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL or an unknown level; PP_E_NOT_INITIALIZED;
 *         PP_E_BUSY when the log queue is full, which the queue counts.
 */
PP_EXPORT pp_status_t pp_test_log(int32_t level, const char *text);

/**
 * Logs a line from the calling thread through the host's log pipeline with a source and the
 * handle of a Windows process, as the reader of a program's output and the runtime queue theirs,
 * so that a binding test can read the members that version 1.4 appended to pp_log_line_t.
 * Version 1.4 added it.
 *
 * Thread rule: [any]. Memory: the caller keeps ownership of text.
 *
 * @param level One of the PP_LOG_ values.
 * @param source One of the PP_LOG_SOURCE_ values.
 * @param process The handle of the process that the line names, or 0.
 * @param text The line, UTF-8 and NUL-terminated; a line too long for the pipeline is cut.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL, an unknown level or an unknown source;
 *         PP_E_NOT_INITIALIZED; PP_E_BUSY when the log queue is full, which the queue counts.
 */
PP_EXPORT pp_status_t pp_test_log_with_source(int32_t level, uint32_t source, uint64_t process,
                                              const char *text);

/**
 * Logs a line as pp_test_log_with_source() does, with the flags and the dropped-line count that
 * version 1.5 appended to pp_log_line_t, so that a binding test can read them. Version 1.5
 * added it.
 *
 * Thread rule: [any]. Memory: the caller keeps ownership of text.
 *
 * @param level One of the PP_LOG_ values.
 * @param source One of the PP_LOG_SOURCE_ values.
 * @param process The handle of the process that the line names, or 0.
 * @param flags A combination of the PP_LOG_FLAG_ values.
 * @param dropped The count that a PP_LOG_FLAG_DROPPED line carries.
 * @param text The line, UTF-8 and NUL-terminated; a line too long for the pipeline is cut.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL, an unknown level, source or flag;
 *         PP_E_NOT_INITIALIZED; PP_E_BUSY when the log queue is full, which the queue counts.
 */
PP_EXPORT pp_status_t pp_test_log_with_flags(int32_t level, uint32_t source, uint64_t process,
                                             uint32_t flags, uint64_t dropped, const char *text);

/**
 * Copies a text into host memory, so that a caller can test pp_free().
 *
 * Thread rule: [any]. Memory: the caller frees *copy with pp_free().
 *
 * @param text The text, NUL-terminated.
 * @param copy Receives the copy.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL; PP_E_OUT_OF_MEMORY.
 */
PP_EXPORT pp_status_t pp_test_duplicate_text(const char *text, char **copy);

/**
 * Checks that each of SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT still has the signal
 * dispatcher's handler (C-0005 section 4), as test builds do at the end of pp_init().
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param replaced_signal Receives 0, or the number of the first signal whose handler was
 *                        replaced; may be NULL.
 * @return PP_OK; PP_E_NOT_INITIALIZED before pp_init(); PP_E_SYSTEM when a handler was
 *         replaced, with a message that names the signal.
 */
PP_EXPORT pp_status_t pp_test_signals_check_installed(int32_t *replaced_signal);

/** The comparison of the ownership check that names the exception port of the thread that called
 * pp_init(). */
#define PP_TEST_OWNERSHIP_THREAD_PORT 1000
/** The comparison of the ownership check that names the task's exception ports. */
#define PP_TEST_OWNERSHIP_TASK_PORTS 1001

/**
 * Runs the ownership check of C-0005 section 4, which test builds run after pp_session_start()
 * has started the session and again when the first guest process of the session reports its
 * start, so that a test can run it where no session can start. It fails at the first comparison
 * that fails: each of SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT still has the signal
 * dispatcher's handler; SIGUSR1, SIGTERM and SIGPIPE, and on iOS SIGINT and SIGQUIT, each still
 * have the action that pp_init() found, compared by handler and flags, and on CoreCLR SIGPIPE is
 * also ignored; the exception port for EXC_MASK_BAD_ACCESS of the thread that called pp_init()
 * is still the one that pp_init() found; and the task's exception ports for bad access,
 * arithmetic, bad instruction, emulation, breakpoint and software exceptions are still the ones
 * that pp_init() found.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param comparison Receives 0, or the comparison that failed: the number of a signal, or
 *                   PP_TEST_OWNERSHIP_THREAD_PORT or PP_TEST_OWNERSHIP_TASK_PORTS; may be NULL.
 * @return PP_OK; PP_E_NOT_INITIALIZED before pp_init(); PP_E_SYSTEM when a comparison failed,
 *         with a message that names it.
 */
PP_EXPORT pp_status_t pp_test_signals_check_ownership(int32_t *comparison);

/**
 * The facts of the start-up check that C-0005 section 4 asks the device test to show, in the
 * mask of pp_test_signals_startup_facts(): bit `index` (0 to 5) says that the host's
 * constructor installed the last-resort handler for the signal at that index of SIGSEGV, SIGBUS,
 * SIGILL, SIGFPE, SIGTRAP, SIGABRT, when the library was loaded.
 */
#define PP_TEST_FACT_LAST_RESORT_AT_LOAD(index) (UINT32_C(1) << (index))
/** The host decided that the .NET runtime is CoreCLR when pp_init() ran. */
#define PP_TEST_FACT_CORECLR (UINT32_C(1) << 8U)
/** The thread that called pp_init() had an exception port for EXC_MASK_BAD_ACCESS then. */
#define PP_TEST_FACT_THREAD_BAD_ACCESS_PORT (UINT32_C(1) << 9U)
/** SIGUSR1 had a handler other than the dispatcher's when pp_init() ran. */
#define PP_TEST_FACT_SIGUSR1_HANDLER (UINT32_C(1) << 10U)

/**
 * Reads the facts that the device test's start-up check shows (C-0005 section 4, "What each
 * runtime needs at start"). The three facts about the runtime, the main thread's exception port
 * and SIGUSR1 are 0 before pp_init() has recorded them.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param facts Receives the PP_TEST_FACT_ bits.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL.
 */
PP_EXPORT pp_status_t pp_test_signals_startup_facts(uint32_t *facts);

/**
 * How the stress harness of the signal gate runs (docs/design/signals.md section 9).
 */
typedef struct pp_test_signal_harness_config_t {
    /**
     * sizeof(pp_test_signal_harness_config_t) as the caller knows it, at least 4; the host reads
     * only the members inside it, and a member past it takes its default.
     */
    uint32_t struct_size;
    /**
     * Threads marked as guest threads that fault on a guard page and a read-only page; 0 to 16,
     * by default 4.
     */
    uint32_t marked_threads;
    /** Unmarked threads that fault inside a registered guest reservation; 0 to 16, by default 4. */
    uint32_t unmarked_threads;
    /**
     * The pause of each thread between two faults, in microseconds; at most 1,000,000, by
     * default 200.
     */
    uint32_t pause_microseconds;
} pp_test_signal_harness_config_t;

/**
 * The counters of the stress harness and of the signal dispatcher.
 */
typedef struct pp_test_signal_counters_t {
    /**
     * sizeof(pp_test_signal_counters_t) as the caller knows it, at least 4. Set by the caller:
     * the host writes only the members inside it and leaves it as it is.
     */
    uint32_t struct_size;
    /** 1 while the harness runs, else 0. */
    uint8_t running;
    /** Faults that the marked threads planted. */
    uint64_t guest_faults_raised_by_mark;
    /** Faults that the harness's guest fault handler took by the thread's mark. */
    uint64_t guest_faults_handled_by_mark;
    /** Faults that the unmarked threads planted in the reservation. */
    uint64_t guest_faults_raised_by_address;
    /** Faults that the harness's guest fault handler took by their address. */
    uint64_t guest_faults_handled_by_address;
    /** Faults that took a route the harness did not plant them for. */
    uint64_t unexpected_faults;
    /** Faults of any thread that the dispatcher passed to the runtime's handler. */
    uint64_t runtime_faults;
} pp_test_signal_counters_t;

/**
 * Starts the stress harness: it maps its pages, registers its reservation and its guest fault
 * handler, which counts each fault and skips the faulting instruction, and starts its threads.
 * It needs pp_init(), and no other guest fault handler.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param config How it runs; a struct_size of at least 4.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL, a struct_size below 4 or a value out of
 *         range; PP_E_NOT_INITIALIZED before pp_init(); PP_E_BUSY while it runs, or while
 *         another guest fault handler is set; PP_E_OUT_OF_MEMORY; PP_E_SYSTEM.
 */
PP_EXPORT pp_status_t pp_test_signal_harness_start(const pp_test_signal_harness_config_t *config);

/**
 * Stops the stress harness: its threads end, and its handler, reservation and pages go. Its
 * counters keep their final values until the next start.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @return PP_OK, also when it was not running.
 */
PP_EXPORT pp_status_t pp_test_signal_harness_stop(void);

/**
 * Reads the counters of the stress harness and of the signal dispatcher.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param counters Receives the counters; its struct_size, set by the caller, is at least 4.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL or a struct_size below 4.
 */
PP_EXPORT pp_status_t pp_test_signal_harness_read(pp_test_signal_counters_t *counters);

/**
 * Starts the thread control loop of the interplay suite (S10.1.4): `workers` threads, marked as
 * guest threads, count in user code, and one more thread suspends each of them in turn, reads
 * its registers, writes them back, reads them again and resumes it, with the Mach calls of
 * C-0005 section 4. It needs pp_init(). Version 1.18 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param workers The threads to suspend; 1 to 16.
 * @param pause_microseconds The pause after each round over the workers; at most 1,000,000.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a value out of range; PP_E_NOT_INITIALIZED before
 *         pp_init(); PP_E_BUSY while the loop runs; PP_E_SYSTEM.
 */
PP_EXPORT pp_status_t pp_test_thread_control_loop_start(uint32_t workers,
                                                        uint32_t pause_microseconds);

/**
 * Stops the thread control loop: the suspending thread ends, no worker stays suspended, and the
 * workers end. The counters keep their final values until the next start. Version 1.18 added
 * it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @return PP_OK, also when the loop was not running.
 */
PP_EXPORT pp_status_t pp_test_thread_control_loop_stop(void);

/**
 * Reads the counters of the thread control loop. Version 1.18 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param rounds Receives the rounds over all workers that the suspending thread finished.
 * @param failures Receives the calls that failed or read back other registers than they wrote.
 * @param progress Receives the sum of the workers' counts, which grows while they run.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL.
 */
PP_EXPORT pp_status_t pp_test_thread_control_loop_read(uint64_t *rounds, uint64_t *failures,
                                                       uint64_t *progress);

/** The kind of pp_test_signals_fault() that reads inside the stress harness's reservation. */
#define PP_TEST_FAULT_IN_RESERVATION 1U
/** The kind that reads a page that nothing registered, a native fault that no route takes. */
#define PP_TEST_FAULT_UNREGISTERED 2U
/** The kind that calls abort(). */
#define PP_TEST_FAULT_ABORT 3U

/**
 * Plants a fault on the calling thread, as a host call made from a managed thread does in the
 * interplay suite (S10.1.4, scenarios 2 and 8). PP_TEST_FAULT_IN_RESERVATION needs the stress
 * harness to run: the harness's guest fault handler takes it, counts it by address and skips
 * the instruction, and the call returns. The other two end the app with a crash record, unless
 * a handler of the runtime ends them differently. Version 1.18 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param kind PP_TEST_FAULT_IN_RESERVATION, PP_TEST_FAULT_UNREGISTERED or
 *             PP_TEST_FAULT_ABORT.
 * @return PP_OK after a fault that was handled; PP_E_INVALID_ARGUMENT for another kind;
 *         PP_E_NOT_INITIALIZED for the first kind while the harness does not run; PP_E_SYSTEM
 *         for the second kind if the fault did not end the app.
 */
PP_EXPORT pp_status_t pp_test_signals_fault(uint32_t kind);

/**
 * Sets whether the JIT state counts as ready for pp_session_start (C-0005 section 2) besides the
 * JIT provider's own state, which the macOS harness needs: there, FEX maps its code with MAP_JIT
 * and no pool exists. Until it is called, the provider's state alone answers. Version 1.4 added
 * it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param ready 1 for ready, 0 for not ready.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another value.
 */
PP_EXPORT pp_status_t pp_test_jit_set_ready(uint8_t ready);

/** The layout probes of pp_test_jit_layout_probe(). */
#define PP_TEST_JIT_LAYOUT_REPLACE 1U
#define PP_TEST_JIT_LAYOUT_REMAP 2U
#define PP_TEST_JIT_LAYOUT_PROTECT 3U

/** The outcomes of pp_test_jit_layout_probe(). */
#define PP_TEST_JIT_LAYOUT_PASSED 0U
#define PP_TEST_JIT_LAYOUT_REFUSED 1U
#define PP_TEST_JIT_LAYOUT_FAULTED 2U
#define PP_TEST_JIT_LAYOUT_WRONG_VALUE 3U

/**
 * Runs one layout probe on the last region of the JIT code pool, for the device test flavor:
 * each tries one way to hold the native code of PE images in the pool and runs a test routine
 * there. PP_TEST_JIT_LAYOUT_REPLACE replaces a range in the middle of the region by ordinary
 * memory and runs the pages before and after it; PP_TEST_JIT_LAYOUT_REMAP maps one prepared
 * page a second time, readable and executable, and runs it there; PP_TEST_JIT_LAYOUT_PROTECT
 * makes one prepared page writable, writes it, makes it executable again and runs it. A probe
 * changes the pool for good, so it runs in a launch that starts no session afterwards. Version
 * 1.6 added it.
 *
 * Thread rule: [any], one call at a time. Memory: none.
 *
 *  probe One of the PP_TEST_JIT_LAYOUT_ probes.
 *  outcome Receives PP_TEST_JIT_LAYOUT_PASSED, or what stopped the probe:
 *        PP_TEST_JIT_LAYOUT_REFUSED when the system refused a step,
 *        PP_TEST_JIT_LAYOUT_FAULTED when a routine faulted, PP_TEST_JIT_LAYOUT_WRONG_VALUE when
 *        one returned another value.
 *  detail Receives the kern_return_t of the refused step, the signal of the fault, or
 *        the value; 0 for a probe that passed.
 *  PP_OK; PP_E_INVALID_ARGUMENT for another probe or a NULL output; PP_E_JIT_NOT_READY
 *         without a ready pool; PP_E_BUSY while a session runs.
 */
PP_EXPORT pp_status_t pp_test_jit_layout_probe(uint32_t probe, uint32_t *outcome, int64_t *detail);

/** The outcomes of pp_test_jit_self_test(). */
#define PP_TEST_JIT_SELF_TEST_PASSED 0U
#define PP_TEST_JIT_SELF_TEST_FAULTED 1U
#define PP_TEST_JIT_SELF_TEST_WRONG_VALUE 2U
#define PP_TEST_JIT_SELF_TEST_PROTECTION 3U

/**
 * Runs the self-test of the JIT code pool, for the device test flavor: on the first page of
 * every region it checks that the executable view is readable and executable and the alias
 * readable and writable, writes a small routine of the host's own through the alias, makes it
 * visible to instruction fetches, runs it from the executable view with an argument, checks
 * what it returns and the protections again, and wipes it with zero words. The routine adds the
 * numbers from 1 up to an argument of its own in a loop, with a different argument and result
 * for each region. A fault is reported and never ends the app. The test stops at the first
 * region that fails. Version 1.7 added it.
 *
 * Thread rule: [any], one call at a time. Memory: none.
 *
 *  outcome Receives PP_TEST_JIT_SELF_TEST_PASSED, or what stopped the test:
 *        PP_TEST_JIT_SELF_TEST_FAULTED when the routine faulted,
 *        PP_TEST_JIT_SELF_TEST_WRONG_VALUE when it returned another value,
 *        PP_TEST_JIT_SELF_TEST_PROTECTION when a view had the wrong protection.
 *  detail Receives the signal of the fault, the value that the routine returned, or the
 *        index of the region with the wrong protection; 0 for a test that passed.
 *  regions Receives the number of regions that passed.
 *  PP_OK; PP_E_INVALID_ARGUMENT for a NULL output; PP_E_JIT_NOT_READY without a ready pool;
 *         PP_E_BUSY while a session runs.
 */
PP_EXPORT pp_status_t pp_test_jit_self_test(uint32_t *outcome, int64_t *detail, uint32_t *regions);

/** The layout plans of pp_test_jit_set_layout_plan(). */
#define PP_TEST_JIT_PLAN_PRODUCT 0U
#define PP_TEST_JIT_PLAN_SUITE 1U
#define PP_TEST_JIT_PLAN_SMALL 2U
#define PP_TEST_JIT_PLAN_IMAGES2 3U

/**
 * Chooses how the next JIT pool request lays the pool out, for the layout suite of the device
 * test flavor and for the harness. PP_TEST_JIT_PLAN_PRODUCT, the default, is the product's pool.
 * PP_TEST_JIT_PLAN_IMAGES2 is the product's pool with two regions kept for images instead of
 * one, for the cases whose images do not fit one region (a pool of two regions keeps one, since
 * a region of generated code must remain), and a session starts under it.
 * PP_TEST_JIT_PLAN_SUITE asks for the standard pool, in which the region before the last one
 * keeps its view's maximum protection, and has the host replace some pages of the last region
 * once the pool is complete. PP_TEST_JIT_PLAN_SMALL asks for 43 regions of 128 MiB, 1 MiB and
 * 64 KiB. Both diagnostic plans also map a tail of 1 MiB after each region and record what the
 * request saw. A launch that chose a diagnostic plan cannot start a session: pp_session_start
 * returns PP_E_JIT_STATE. The choice must come before the pool is requested. Version 1.14 added
 * it.
 *
 * Thread rule: [main]. Memory: none.
 *
 *  plan One of the PP_TEST_JIT_PLAN_ plans.
 *  PP_OK; PP_E_INVALID_ARGUMENT for another plan; PP_E_JIT_STATE once a pool was requested.
 */
PP_EXPORT pp_status_t pp_test_jit_set_layout_plan(uint32_t plan);

/** The probes of pp_test_jit_layout_suite(). */
#define PP_TEST_JIT_SUITE_E0 1U
#define PP_TEST_JIT_SUITE_E1 2U
#define PP_TEST_JIT_SUITE_E2 3U
#define PP_TEST_JIT_SUITE_A0 4U
#define PP_TEST_JIT_SUITE_A1 5U
#define PP_TEST_JIT_SUITE_B1 6U
#define PP_TEST_JIT_SUITE_B2 7U
#define PP_TEST_JIT_SUITE_B3 8U
#define PP_TEST_JIT_SUITE_B4 9U
#define PP_TEST_JIT_SUITE_B5 10U
#define PP_TEST_JIT_SUITE_B6 11U
#define PP_TEST_JIT_SUITE_B7 12U
#define PP_TEST_JIT_SUITE_U1 13U
#define PP_TEST_JIT_SUITE_U2 14U
#define PP_TEST_JIT_SUITE_P2B 15U
#define PP_TEST_JIT_SUITE_S1 16U
#define PP_TEST_JIT_SUITE_S2 17U
#define PP_TEST_JIT_SUITE_S3 18U
#define PP_TEST_JIT_SUITE_S4 19U
#define PP_TEST_JIT_SUITE_Z 20U
#define PP_TEST_JIT_SUITE_U3 21U

/**
 * Runs one probe of the layout suite on the ready JIT code pool, for the device test flavor,
 * and writes what it found as text. E0 to E2 report what the request saw while the debugger was
 * attached (addresses, remap protections, command times, tails, and a replacement of pages
 * that only maps); A0 and A1 the executable pages outside the pool and a routine on every
 * page; B1 to B7, U1 and U2 and P2B the ways to replace or remap pages next to code that must
 * keep running; U3 the calls of layout D2 on the top pages of the region that keeps its view's
 * maximum; S1 to S4 the small regions; Z the pool's self-test. A probe runs once per
 * launch. One that the plan or the pool does not fit, or that already ran, answers "not run:
 * <reason>" with PP_OK. The text is one line, or one line per region for E0, and never starts
 * with the probe's id. The probes change the pool for good, so a launch that runs them starts
 * no session afterwards. Version 1.14 added it.
 *
 * Thread rule: [any], one call at a time. Memory: none.
 *
 *  probe One of the PP_TEST_JIT_SUITE_ probes.
 *  text Receives the text, UTF-8 and NUL-terminated, cut to text_size.
 *  text_size The size of text in bytes: at least 64.
 *  PP_OK; PP_E_INVALID_ARGUMENT for another probe, a NULL text or a text_size below 64;
 *         PP_E_JIT_NOT_READY without a ready pool; PP_E_BUSY while a session runs or another
 *         probe does.
 */
PP_EXPORT pp_status_t pp_test_jit_layout_suite(uint32_t probe, char *text, uint32_t text_size);

/**
 * Walks the address map of the process and logs it through the host's log, one line for each
 * run of regions with the same protection and a last line of totals, for the evidence record
 * of a device: where the map ends, how much is free, and how many executable pages lie in the
 * JIT code pool, in the images of the system's loader, in the system's shared memory and
 * elsewhere. On a thread other than the main thread and the host event thread it waits for room in
 * the log queue, so that no line of the map is lost. Version 1.6 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 *  limit Where the count of free addresses ends, or 0 for the end of the map.
 *  free_bytes Receives the free addresses from 4 GiB up to the limit; may be NULL.
 *  other_executable_pages Receives the executable pages that lie neither in the pool nor
 *        in an image nor in shared memory; may be NULL.
 *  PP_OK; PP_E_NOT_INITIALIZED; PP_E_SYSTEM when the system refuses the walk.
 */
PP_EXPORT pp_status_t pp_test_log_address_map(uint64_t limit, uint64_t *free_bytes,
                                              uint64_t *other_executable_pages);

/** The protection bits that pp_test_region_range_t reports, as the system's VM_PROT_ bits. */
#define PP_TEST_REGION_READ 1U
#define PP_TEST_REGION_WRITE 2U
#define PP_TEST_REGION_EXECUTE 4U

/**
 * One mapping that pp_test_scan_regions() found writable and executable by its current
 * protection. Added with the function.
 */
typedef struct pp_test_region_range_t {
    /**
     * sizeof(pp_test_region_range_t) as the host knows it. The host sets it on every entry that
     * it writes.
     */
    uint32_t struct_size;
    /** The current protection: PP_TEST_REGION_ bits. Always writable and executable. */
    uint32_t protection;
    /** The most that the system would allow the mapping: PP_TEST_REGION_ bits. */
    uint32_t max_protection;
    /** Zero. */
    uint32_t reserved;
    /** Where the mapping starts. */
    uint64_t start;
    /** The mapping's size in bytes. */
    uint64_t size;
} pp_test_region_range_t;

/**
 * What one scan of the process's regions saw (pp_test_scan_regions()). Added with the function.
 */
typedef struct pp_test_region_scan_t {
    /**
     * sizeof(pp_test_region_scan_t) as the caller knows it. Set by the caller: the host refuses a
     * smaller one.
     */
    uint32_t struct_size;
    /** How many entries of the caller's array the scan wrote: the findings, up to its capacity. */
    uint32_t kept;
    /** How many regions the walk saw. */
    uint64_t regions;
    /** How many regions are writable and executable by their current protection. */
    uint64_t findings;
    /** How many regions have a maximum protection that allows both, a measure and no finding. */
    uint64_t max_both_regions;
    /** The size of those regions in bytes. */
    uint64_t max_both_bytes;
} pp_test_region_scan_t;

/**
 * Walks every region of the process, the maps that the system shares between processes
 * included, and reports each region whose current protection is both writable and executable
 * (C-0012 section 3), with its start, size, protection and maximum protection, up to a capacity
 * that the caller gives. result->findings is the true count even when it exceeds the capacity.
 * As a measure it also counts the regions, and their bytes, whose maximum protection allows
 * both. It is the check that a session's run repeats every ten seconds, so it logs nothing,
 * allocates nothing and does not read the loader's image list, and a map that changes while it
 * walks gives a count that is right for the instants at which it saw each region. It needs no
 * running host. Version 1.15 added it.
 *
 * Thread rule: [any]. Memory: none; the caller owns the array.
 *
 *  result Receives the counts; its struct_size is set by the caller.
 *  ranges Receives the first findings in address order, or is NULL when capacity is 0.
 *  capacity The number of entries of ranges.
 *  PP_OK; PP_E_INVALID_ARGUMENT for a NULL result, a short struct_size, or a NULL ranges with a
 *         capacity above 0; PP_E_SYSTEM when the system refuses the walk.
 */
PP_EXPORT pp_status_t pp_test_scan_regions(pp_test_region_scan_t *result,
                                           pp_test_region_range_t *ranges, uint32_t capacity);

/**
 * Records a present with a given time, as the runtime's report through the Wine bridge does with
 * the clock's time, so that the binding and tool tests can fill the ring of pp_frames_read().
 * Version 1.12 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param time_ns The time to record.
 * @return PP_OK.
 */
PP_EXPORT pp_status_t pp_test_record_present(uint64_t time_ns);

/**
 * Installs or removes a stand-in for the Wine fork's input driver, so that key, mouse and touch
 * events of pp_input_submit() are kept for pp_test_input_read() instead of being discarded, as
 * they are while no driver is registered. The stand-in's wake function only counts. Installing it
 * when it is installed already changes nothing; removing it drops the events that wait. Version
 * 1.16 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param on 1 to install the stand-in, 0 to remove it.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another value; PP_E_NOT_INITIALIZED; PP_E_BUSY while a
 *         Wine session is active, because the session's driver is the consumer then.
 */
PP_EXPORT pp_status_t pp_test_input_consume(uint8_t on);

/**
 * Takes up to capacity events out of the input queue in the driver's place, the oldest first,
 * as the bridge's drain_input does. Version 1.16 added it.
 *
 * Thread rule: [any], one call at a time. Memory: the caller owns events.
 *
 * @param events Receives the events, each with struct_size set to sizeof(pp_input_event_t). May
 *        be NULL only when capacity is 0.
 * @param capacity How many events fit.
 * @param count Receives how many events were written.
 * @param lost Receives how many events the full queue dropped, once the read has given out every
 *        event from before the gap, where it then stops; 0 until then.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL count or lost, or NULL events for a capacity;
 *         PP_E_NOT_INITIALIZED; PP_E_BUSY while a Wine session is active.
 */
PP_EXPORT pp_status_t pp_test_input_read(pp_input_event_t *events, uint32_t capacity,
                                         uint32_t *count, uint32_t *lost);

/**
 * Reads the newest state of a gamepad slot, as the fork's XInput does, and writes it as a
 * PP_INPUT_GAMEPAD event: id is the slot, state 1 while a gamepad is connected, and the other
 * members as pp_input_submit() takes them. Version 1.16 added it.
 *
 * Thread rule: [any]. Memory: the caller owns packet and state.
 *
 * @param slot The slot, 0 to 3.
 * @param packet Receives the slot's packet number, which grows with each change of the state.
 * @param state Receives the state; struct_size is sizeof(pp_input_event_t) and time_ns is 0.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a slot above 3 or a NULL pointer; PP_E_NOT_INITIALIZED.
 */
PP_EXPORT pp_status_t pp_test_input_read_gamepad(uint32_t slot, uint32_t *packet,
                                                 pp_input_event_t *state);

/**
 * Takes the Steam token in the Dock host's place, as the bridge's take_steam_token does, for the
 * binding tests, which run without a session. Version 1.21 added it.
 *
 * Thread rule: [any]. Memory: the caller owns buffer and size.
 *
 * @param buffer Receives the token's bytes. May be NULL only when capacity is 0.
 * @param capacity How many bytes fit.
 * @param size Receives how many bytes the token has, also when it does not fit; 0 without one.
 * @return PP_OK, also without a token; PP_E_INVALID_ARGUMENT for a NULL pointer or a buffer that
 *         is too small, which leaves the token in place; PP_E_NOT_INITIALIZED; PP_E_BUSY while a
 *         Wine session is active, because the session's Dock host takes the token then.
 */
PP_EXPORT pp_status_t pp_test_steam_take_token(uint8_t *buffer, uint32_t capacity, uint32_t *size);

/**
 * Tells whether the host's storage for the Steam token is zero in every byte, also after
 * pp_shutdown(). Version 1.21 added it.
 *
 * Thread rule: [any]. Memory: the caller owns zeroed.
 *
 * @param zeroed Receives 1 when every byte is zero, else 0.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL.
 */
PP_EXPORT pp_status_t pp_test_steam_token_is_zeroed(uint8_t *zeroed);

/** The flag of pp_test_vulkan_probe(): read memory through imported pages, not a plain map. */
#define PP_TEST_VULKAN_NO_PLAIN_MAP 1U

/** The flag of pp_test_vulkan_probe(): start the row with a new device of the driver. */
#define PP_TEST_VULKAN_NEW_DEVICE 2U

/**
 * Runs one row of the Vulkan probe (host/vulkan/vulkan_probe.h), for the device test flavor: does
 * KosmicKrisp run on the phone? Writes one line that starts with PASS, FAIL or SKIP; a row that
 * found a problem still returns PP_OK. It is not in a numbered version of the host's interface:
 * the branch that has it is never merged.
 *
 * Thread rule: [any], one call at a time; a row may block for minutes. Memory: none.
 *
 * @param library The path of the driver's library, used by the rows from K0 on; may be NULL for
 *                M1 to M3.
 * @param messages A file to which descriptor 2 appends while the row runs, or NULL.
 * @param row 1 to 3 for M1 to M3, 10 to 21 for K0 to K11.
 * @param flags A combination of the PP_TEST_VULKAN_ flags.
 * @param text Receives the line, UTF-8 and NUL-terminated, cut to text_size.
 * @param text_size The size of text in bytes: at least 64.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another row, a NULL text, a NULL library from K0 on or
 *         a text_size below 64; PP_E_BUSY while another row runs.
 */
PP_EXPORT pp_status_t pp_test_vulkan_probe(const char *library, const char *messages, uint32_t row,
                                           uint32_t flags, char *text, uint32_t text_size);

PP_EXTERN_C_END

#endif /* PP_TESTING_H */
