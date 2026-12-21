// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The ownership check of test builds (C-0005 section 4, docs/design/signals.md section 11): who
// owns each signal and exception port after pp_session_start and when the first guest process
// reports its start. Every comparison is with what pp_init found, so it holds on both runtimes.
// Test builds only; none of this runs in a signal handler.

#include <TargetConditionals.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#include "error.h"
#include "signal_ownership.h"
#include "signal_ports.h"
#include "signal_state.h"
#include "signals.h"

// The signals that belong to the .NET runtime (C-0005 section 4), in the order that the check
// compares them. The first PP_OWNED_EVERYWHERE are compared on every system; SIGINT and SIGQUIT
// only on iOS, because on macOS the .NET class library may install handlers for them after
// pp_init, on demand, for console support, and on iOS it has none.
#define PP_OWNED_COUNT 5U
#define PP_OWNED_EVERYWHERE 3U
static const int k_owned_signals[PP_OWNED_COUNT] = {SIGUSR1, SIGTERM, SIGPIPE, SIGINT, SIGQUIT};

// The actions that pp_init found: a process-wide singleton (C-0010 section 3), written by the
// thread that calls pp_init before pp_signals_install returns, and read by the check on any
// thread after that.
static struct {
    bool recorded;
    struct sigaction actions[PP_OWNED_COUNT];
} s_owned;

static bool is_compared(size_t index) {
#if TARGET_OS_IOS
    (void)index;
    return true;
#else
    return index < PP_OWNED_EVERYWHERE;
#endif
}

// The flags of an action that POSIX defines. The system adds flags of its own to an action that a
// process sets through the C library, such as Darwin's SA_USERTRAMP when the library supplies the
// signal trampoline, so an action that was read, set again and read once more must compare equal
// to the first reading, which the other bits would not always allow.
#define PP_PUBLIC_ACTION_FLAGS                                                                     \
    ((unsigned)SA_NOCLDSTOP | (unsigned)SA_NOCLDWAIT | (unsigned)SA_SIGINFO |                      \
     (unsigned)SA_ONSTACK | (unsigned)SA_RESTART | (unsigned)SA_RESETHAND | (unsigned)SA_NODEFER)

// Whether two actions are the same by handler and flags. sa_handler and sa_sigaction share their
// storage, so the handler compares as one whatever the flags say.
static bool same_action(const struct sigaction *first, const struct sigaction *second) {
    if (first->sa_handler != second->sa_handler) {
        return false;
    }
    return ((unsigned)first->sa_flags & PP_PUBLIC_ACTION_FLAGS) ==
           ((unsigned)second->sa_flags & PP_PUBLIC_ACTION_FLAGS);
}

// The runtime that the host decided on when the dispatcher was installed.
static bool on_coreclr(void) {
    return atomic_load_explicit(&pp_signal_state.runtime, memory_order_relaxed) ==
           PP_SIGNAL_RUNTIME_CORECLR;
}

pp_status_t pp_signal_ownership_record(void) {
    for (size_t index = 0U; index < PP_OWNED_COUNT; index++) {
        if (sigaction(k_owned_signals[index], NULL, &s_owned.actions[index]) != 0) {
            return pp_error_set(PP_E_SYSTEM, "The action of %s could not be read.",
                                pp_signals_comparison_name(k_owned_signals[index]));
        }
    }
    const pp_status_t status = pp_signal_ports_record();
    if (status != PP_OK) {
        return status;
    }
    s_owned.recorded = true;
    return PP_OK;
}

void pp_signal_ownership_forget(void) {
    pp_signal_ports_forget();
    s_owned.recorded = false;
}

// Fails the check with the comparison named, and reports which one.
static pp_status_t fail(int32_t *reported, int32_t comparison, const char *what) {
    if (reported != NULL) {
        *reported = comparison;
    }
    return pp_error_set(PP_E_SYSTEM, "%s %s", pp_signals_comparison_name(comparison), what);
}

// Fails the check for a port that could not be read, with the Mach result of the read.
static pp_status_t fail_unreadable(int32_t *reported, int32_t comparison, int32_t mach_result) {
    if (reported != NULL) {
        *reported = comparison;
    }
    return pp_error_set(PP_E_SYSTEM, "%s could not be read (Mach error %d).",
                        pp_signals_comparison_name(comparison), (int)mach_result);
}

// Whether SIGPIPE's current action is acceptable. Wine's server_init_process calls
// sigaction(SIGPIPE, SIG_IGN, no flags) in the first guest process, after pp_init, and CoreCLR
// ignores SIGPIPE too, so an ignored SIGPIPE passes whatever its flags. On CoreCLR it must be
// ignored; on Mono it passes also with the action that pp_init found. A handler on it fails, and so
// does SIG_DFL after pp_init found SIG_IGN.
static bool sigpipe_acceptable(const struct sigaction *current, const struct sigaction *found) {
    if (pp_signal_is_ignored(current)) {
        return true;
    }
    if (on_coreclr()) {
        return false;
    }
    return same_action(current, found);
}

// Compares the actions of the runtime's signals with what pp_init found, SIGPIPE by its own rule.
static pp_status_t check_actions(int32_t *comparison) {
    for (size_t index = 0U; index < PP_OWNED_COUNT; index++) {
        if (!is_compared(index)) {
            continue;
        }
        const int signal_number = k_owned_signals[index];
        struct sigaction current;
        if (sigaction(signal_number, NULL, &current) != 0) {
            return fail(comparison, signal_number, "could not be read.");
        }
        if (signal_number == SIGPIPE) {
            if (!sigpipe_acceptable(&current, &s_owned.actions[index])) {
                if (on_coreclr()) {
                    return fail(comparison, signal_number, "is not ignored, as CoreCLR sets it.");
                }
                return fail(comparison, signal_number,
                            "is neither ignored nor the action that pp_init found.");
            }
        } else if (!same_action(&current, &s_owned.actions[index])) {
            return fail(comparison, signal_number,
                        "no longer has the action that pp_init found, by handler and flags.");
        }
    }
    return PP_OK;
}

pp_status_t pp_signals_check_ownership(int32_t *comparison) {
    if (comparison != NULL) {
        *comparison = 0;
    }
    pp_status_t status = pp_signals_check_installed(comparison);
    if (status != PP_OK) {
        return status;
    }
    if (!s_owned.recorded) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "The signal dispatcher recorded no ownership: pp_init does.");
    }
    status = check_actions(comparison);
    if (status != PP_OK) {
        return status;
    }
    int32_t mach_result = 0;
    switch (pp_signal_ports_compare(&mach_result)) {
    case PP_PORTS_SAME:
        return PP_OK;
    case PP_PORTS_THREAD_CHANGED:
        return fail(comparison, PP_TEST_OWNERSHIP_THREAD_PORT,
                    "is no longer the one that pp_init found.");
    case PP_PORTS_THREAD_UNREADABLE:
        return fail_unreadable(comparison, PP_TEST_OWNERSHIP_THREAD_PORT, mach_result);
    case PP_PORTS_TASK_CHANGED:
        return fail(comparison, PP_TEST_OWNERSHIP_TASK_PORTS, "are no longer what pp_init found.");
    default:
        return fail_unreadable(comparison, PP_TEST_OWNERSHIP_TASK_PORTS, mach_result);
    }
}

uint32_t pp_signals_startup_facts(void) {
    uint32_t facts = 0U;
    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        if (atomic_load_explicit(&pp_signal_state.last_resort_at_load[index],
                                 memory_order_relaxed)) {
            facts |= PP_TEST_FACT_LAST_RESORT_AT_LOAD(index);
        }
    }
    if (!s_owned.recorded) {
        return facts;
    }
    if (on_coreclr()) {
        facts |= PP_TEST_FACT_CORECLR;
    }
    if (pp_signal_ports_thread_has_bad_access()) {
        facts |= PP_TEST_FACT_THREAD_BAD_ACCESS_PORT;
    }
    const struct sigaction *usr1 = &s_owned.actions[0];
    if (!pp_signal_is_default(usr1) && !pp_signal_is_ignored(usr1) &&
        usr1->sa_sigaction != pp_signal_dispatch) {
        facts |= PP_TEST_FACT_SIGUSR1_HANDLER;
    }
    return facts;
}
