// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S10.1.3: what the dispatcher does differently when the host counts the .NET runtime as CoreCLR
// (C-0005 section 4, docs/design/signals.md section 5). This program exports a function named
// coreclr_initialize, the hosting entry point that the host looks up when pp_init runs, so the
// host takes the process for a CoreCLR host, with a stand-in handler in the runtime's place. The
// cases show that
//   - the record before the runtime's handler follows the signals for which the host's
//     constructor did not install the last-resort handler, not Mono's rules of an address above
//     4 KiB or a SIGILL (a fault below the limit gets a record, a fault above it does not when
//     the constructor installed the handler);
//   - SIGPIPE must be ignored for the ownership check to pass;
//   - the start-up facts name CoreCLR.
// Test programs without that function stay on Mono's rules, which test_signal_chain.c holds.

#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include "paneport/testing.h"
#include "pp_check.h"
#include "runtime_stand_in.h"
#include "signal_test_support.h"
#include "signals/signal_state.h"
#include "signals/signals.h"
#include "test_support.h"

// The documented singleton of this program (C-0010 section 3): what the stand-in handler saw.
static pp_stand_in_t s_stand_in;

// The stand-in for the hosting function that the host looks up (runtime_stand_in.h). It starts
// nothing; only its name in the process's global scope matters.
int coreclr_initialize(void) { return 0; }

static void stand_in_handler(int signal_number, siginfo_t *info, void *context) {
    pp_stand_in_handle(&s_stand_in, signal_number, info, context);
}

// The address of a fault that Mono resolves as a null reference (up to 4 KiB, signals.md
// section 5) and one above it.
#define LOW_ADDRESS UINT64_C(16)
#define HIGH_ADDRESS UINT64_C(8192)

static void *fault_low(void *argument) {
    (void)argument;
    pp_signal_plant_read(pp_test_address(LOW_ADDRESS));
    return NULL;
}

static void *fault_high(void *argument) {
    (void)argument;
    pp_signal_plant_read(pp_test_address(HIGH_ADDRESS));
    return NULL;
}

static void *send_fpe(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pthread_kill(pthread_self(), SIGFPE), 0);
    return NULL;
}

static void *send_abrt(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pthread_kill(pthread_self(), SIGABRT), 0);
    return NULL;
}

// Starts the host with the stand-in as the runtime's handler, which resolves every fault of an
// instruction in the first pages. The folder receives the crash record.
static void start_with_stand_in(char *folder, size_t size) {
    pp_stand_in_own(&s_stand_in, NULL, (size_t)(4U * HIGH_ADDRESS));
    pp_stand_in_install(&s_stand_in, stand_in_handler);
    pp_make_folder(folder, size);
    pp_start_host(folder);
}

static void set_constructor_flag(int signal_number, bool installed) {
    const int index = pp_signal_index(signal_number);
    PP_CHECK(index >= 0);
    atomic_store(&pp_signal_state.last_resort_at_load[index], installed);
}

static void detected_as_coreclr(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(atomic_load(&pp_signal_state.runtime), PP_SIGNAL_RUNTIME_CORECLR);
    uint32_t facts = 0U;
    PP_CHECK_EQUAL(pp_test_signals_startup_facts(&facts), PP_OK);
    PP_CHECK((facts & PP_TEST_FACT_CORECLR) != 0U);
}

// A signal for which the constructor installed no last-resort handler gets the record first,
// whatever its kind: a SIGFPE, which Mono's rules never write first, and a fault below 4 KiB,
// which Mono resolves itself.
static void record_first_without_the_constructor_handler(void) {
    char folder[64];
    start_with_stand_in(folder, sizeof folder);
    set_constructor_flag(SIGFPE, false);
    set_constructor_flag(SIGSEGV, false);

    pp_run_on_thread(send_fpe, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGFPE), 1U);
    pp_test_record_t record;
    pp_read_crash_record(folder, &record);
    PP_CHECK_EQUAL(record.signal, SIGFPE);
    PP_CHECK_TEXT(record.message, PP_TEST_MESSAGE_CRASH_PATH);
    pp_remove_file(folder, "crash-record.bin");

    pp_run_on_thread(fault_low, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGSEGV), 1U);
    pp_read_crash_record(folder, &record);
    PP_CHECK_EQUAL(record.signal, SIGSEGV);
    PP_CHECK_EQUAL(record.fault_address, LOW_ADDRESS);
    PP_CHECK_TEXT(record.message, PP_TEST_MESSAGE_CRASH_PATH);
    pp_remove_record_folder(folder);
}

// For a signal that the constructor took, the runtime's handler reaches the last-resort handler,
// which writes the record, so the dispatcher writes none: not for a SIGSEGV above 4 KiB or a
// SIGABRT, which Mono's rule would write first. A SIGILL has no case: the stand-in ends it in its
// crash path before any handler of the host could write a record. (Mono's rule writes no SIGFPE
// record first, so the SIGFPE here holds the rule for the signal and not the difference from
// Mono.)
static void no_record_first_with_the_constructor_handler(void) {
    char folder[64];
    start_with_stand_in(folder, sizeof folder);
    set_constructor_flag(SIGFPE, true);
    set_constructor_flag(SIGSEGV, true);
    set_constructor_flag(SIGABRT, true);

    pp_run_on_thread(send_fpe, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGFPE), 1U);
    PP_CHECK(!pp_has_crash_record(folder));

    pp_run_on_thread(send_abrt, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGABRT), 1U);
    PP_CHECK(!pp_has_crash_record(folder));

    pp_run_on_thread(fault_high, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGSEGV), 1U);
    PP_CHECK(!pp_has_crash_record(folder));
    pp_remove_record_folder(folder);
}

// The same fault above 4 KiB gets its record when the constructor did not take the signal: the
// flag decides on CoreCLR, and the address does not.
static void the_flag_decides_not_the_address(void) {
    char folder[64];
    start_with_stand_in(folder, sizeof folder);
    set_constructor_flag(SIGSEGV, false);
    pp_run_on_thread(fault_high, NULL);
    PP_CHECK_EQUAL(pp_stand_in_count(&s_stand_in, SIGSEGV), 1U);
    pp_test_record_t record;
    pp_read_crash_record(folder, &record);
    PP_CHECK_EQUAL(record.signal, SIGSEGV);
    PP_CHECK_EQUAL(record.fault_address, HIGH_ADDRESS);
    pp_remove_record_folder(folder);
}

static void sigpipe_handler(int signal_number) { (void)signal_number; }

static struct sigaction set_sigpipe(void (*handler)(int)) {
    struct sigaction action;
    memset(&action, 0, sizeof action);
    action.sa_handler = handler;
    PP_CHECK_EQUAL(sigemptyset(&action.sa_mask), 0);
    struct sigaction previous;
    PP_CHECK_EQUAL(sigaction(SIGPIPE, &action, &previous), 0);
    return previous;
}

// On CoreCLR SIGPIPE must also be ignored, as the runtime sets it: a SIGPIPE that stayed the
// default action when pp_init found it fails the check, naming SIGPIPE.
static void sigpipe_must_be_ignored(void) {
    (void)set_sigpipe(SIG_DFL);
    pp_start_host(NULL);
    int32_t comparison = 0;
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&comparison), PP_E_SYSTEM);
    PP_CHECK_EQUAL(comparison, SIGPIPE);
    PP_CHECK(strstr(pp_last_error(), "SIGPIPE") != NULL);
    PP_CHECK(strstr(pp_last_error(), "not ignored") != NULL);
}

static void sigpipe_ignored_passes(void) {
    (void)set_sigpipe(SIG_IGN);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(NULL), PP_OK);
}

// Wine's server_init_process ignores SIGPIPE with no flags after pp_init: on CoreCLR, where pp_init
// found it ignored already, any flags pass while it stays ignored.
static void sigpipe_ignored_with_other_flags_passes(void) {
    (void)set_sigpipe(SIG_IGN);
    pp_start_host(NULL);
    struct sigaction action;
    memset(&action, 0, sizeof action);
    action.sa_handler = SIG_IGN;
    action.sa_flags = SA_RESTART;
    PP_CHECK_EQUAL(sigemptyset(&action.sa_mask), 0);
    PP_CHECK_EQUAL(sigaction(SIGPIPE, &action, NULL), 0);
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(NULL), PP_OK);
}

// A handler on SIGPIPE fails the check on CoreCLR, and so does the default action after pp_init
// found it ignored.
static void sigpipe_handler_or_default_fails(void) {
    (void)set_sigpipe(SIG_IGN);
    pp_start_host(NULL);
    int32_t comparison = 0;
    (void)set_sigpipe(sigpipe_handler);
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&comparison), PP_E_SYSTEM);
    PP_CHECK_EQUAL(comparison, SIGPIPE);
    (void)set_sigpipe(SIG_DFL);
    comparison = 0;
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&comparison), PP_E_SYSTEM);
    PP_CHECK_EQUAL(comparison, SIGPIPE);
    PP_CHECK(strstr(pp_last_error(), "not ignored") != NULL);
    (void)set_sigpipe(SIG_IGN);
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(NULL), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"detected_as_coreclr", detected_as_coreclr},
        {
            "record_first_without_the_constructor_handler",
            record_first_without_the_constructor_handler,
        },
        {
            "no_record_first_with_the_constructor_handler",
            no_record_first_with_the_constructor_handler,
        },
        {"the_flag_decides_not_the_address", the_flag_decides_not_the_address},
        {"sigpipe_must_be_ignored", sigpipe_must_be_ignored},
        {"sigpipe_ignored_passes", sigpipe_ignored_passes},
        {"sigpipe_ignored_with_other_flags_passes", sigpipe_ignored_with_other_flags_passes},
        {"sigpipe_handler_or_default_fails", sigpipe_handler_or_default_fails},
    };
    return pp_signal_test_main(argc, argv, cases, PP_CASE_COUNT(cases), NULL, 0U);
}
