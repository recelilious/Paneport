// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The session and process groups of paneport/session.h, and the members of the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). wine_session.h says what it does.

#include "wine_session.h"

#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <inttypes.h>
#include <limits.h>
#include <pthread.h>
#include <signal.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#include "address_space.h"
#include "audio_state.h"
#include "display_state.h"
#include "error.h"
#include "event_thread.h"
#include "frame_pacer.h"
#include "frames.h"
#include "governor/governor.h"
#include "governor/physical_memory.h"
#include "guest_output.h"
#include "host_state.h"
#include "input_state.h"
#include "jit/jit_machine.h"
#include "jit/jit_provider.h"
#include "jit_state.h"
#include "log.h"
#include "paneport/host.h"
#include "paneport/input.h"
#include "paneport/session.h"
#include "paneport/wine_bridge.h"
#include "platform.h"
#include "process_table.h"
#include "signals/signals.h"
#include "steam_token.h"
#ifdef PANEPORT_FAULT_TRAIL
#include "fault_report.h"
#include "fault_text.h"
#include "jit/jit_pool_report.h"
#endif
#ifdef PANEPORT_STDERR_CAPTURE
#include "stderr_capture.h"
#endif
#include "thread_qos.h"
#include "tier/tier.h"
#include "uncaught_guard.h"
#include "wine/paneport.h"

// The bridge's values are those of the host interface, which its header cannot include.
_Static_assert(PP_WINE_OK == PP_OK, "PP_WINE_OK differs from PP_OK.");
_Static_assert(PP_WINE_E_INVALID_ARGUMENT == PP_E_INVALID_ARGUMENT, "A status code differs.");
_Static_assert(PP_WINE_E_OUT_OF_MEMORY == PP_E_OUT_OF_MEMORY, "A status code differs.");
_Static_assert(PP_WINE_E_IO == PP_E_IO, "A status code differs.");
_Static_assert(PP_WINE_E_UNSUPPORTED == PP_E_UNSUPPORTED, "A status code differs.");
_Static_assert(PP_WINE_E_BUSY == PP_E_BUSY, "A status code differs.");
_Static_assert(PP_WINE_E_SYSTEM == PP_E_SYSTEM, "A status code differs.");
_Static_assert(PP_WINE_TIER_MIN_COMMIT_BYTES == PP_TIER_MIN_COMMIT_BYTES,
               "The bridge's smallest commit of the tier differs from the tier's.");
_Static_assert(PP_WINE_LOG_DEBUG == PP_LOG_DEBUG, "The bridge's log levels differ from PP_LOG_.");
_Static_assert(PP_WINE_LOG_ERROR == PP_LOG_ERROR, "The bridge's log levels differ from PP_LOG_.");

// The bridge's input events have the layout of the host's, so a drain copies them as they are.
_Static_assert(PP_WINE_INPUT_KEY == PP_INPUT_KEY, "A kind of input differs.");
_Static_assert(PP_WINE_INPUT_MOUSE_MOVE == PP_INPUT_MOUSE_MOVE, "A kind of input differs.");
_Static_assert(PP_WINE_INPUT_MOUSE_POSITION == PP_INPUT_MOUSE_POSITION, "A kind of input differs.");
_Static_assert(PP_WINE_INPUT_MOUSE_BUTTON == PP_INPUT_MOUSE_BUTTON, "A kind of input differs.");
_Static_assert(PP_WINE_INPUT_MOUSE_WHEEL == PP_INPUT_MOUSE_WHEEL, "A kind of input differs.");
_Static_assert(PP_WINE_INPUT_TOUCH == PP_INPUT_TOUCH, "A kind of input differs.");
_Static_assert(PP_WINE_GAMEPAD_SLOTS == PP_INPUT_GAMEPAD_SLOTS, "The gamepad slots differ.");
_Static_assert(PP_WINE_INPUT_POSITION_MAX == PP_INPUT_POSITION_MAX, "The positions differ.");
#define PP_SAME_INPUT_MEMBER(member)                                                               \
    _Static_assert(offsetof(pp_wine_input_event_t, member) == offsetof(pp_input_event_t, member),  \
                   "The member " #member " of an input event differs.")
PP_SAME_INPUT_MEMBER(struct_size);
PP_SAME_INPUT_MEMBER(kind);
PP_SAME_INPUT_MEMBER(time_ns);
PP_SAME_INPUT_MEMBER(id);
PP_SAME_INPUT_MEMBER(code);
PP_SAME_INPUT_MEMBER(state);
PP_SAME_INPUT_MEMBER(x);
PP_SAME_INPUT_MEMBER(y);
PP_SAME_INPUT_MEMBER(right_x);
PP_SAME_INPUT_MEMBER(right_y);
PP_SAME_INPUT_MEMBER(left_trigger);
PP_SAME_INPUT_MEMBER(right_trigger);
PP_SAME_INPUT_MEMBER(reserved);
_Static_assert(sizeof(pp_wine_input_event_t) == sizeof(pp_input_event_t),
               "The bridge's input event differs from pp_input_event_t.");

// The states that the fork's query reports are those of paneport/session.h.
_Static_assert(WINE_PANEPORT_PROCESS_STARTING == PP_PROCESS_STARTING, "A process state differs.");
_Static_assert(WINE_PANEPORT_PROCESS_RUNNING == PP_PROCESS_RUNNING, "A process state differs.");
_Static_assert(WINE_PANEPORT_PROCESS_EXITED == PP_PROCESS_EXITED, "A process state differs.");

// The kinds of a launched program are those of paneport/session.h too, and so are the roles that
// the bridge knows.
_Static_assert(WINE_PANEPORT_PROGRAM_TITLE == PP_PROGRAM_TITLE, "A kind of program differs.");
_Static_assert(WINE_PANEPORT_PROGRAM_DOCK_HOST == PP_PROGRAM_DOCK_HOST,
               "A kind of program differs.");
_Static_assert(PP_WINE_ROLE_TITLE == PP_PROGRAM_TITLE, "The role of a process differs.");
_Static_assert(PP_WINE_ROLE_DOCK_HOST == PP_PROGRAM_DOCK_HOST, "The role of a process differs.");
_Static_assert(PP_WINE_ROLE_HELPER == PP_PROGRAM_HELPER, "The role of a process differs.");

// The shares of the JIT pool are those of paneport/session.h, whose 0 is the fork's own choice.
_Static_assert(WINE_PANEPORT_SHARE_TINY == PP_CODE_SHARE_TINY, "A share of the pool differs.");
_Static_assert(WINE_PANEPORT_SHARE_SMALL == PP_CODE_SHARE_SMALL, "A share of the pool differs.");
_Static_assert(WINE_PANEPORT_SHARE_MEDIUM == PP_CODE_SHARE_MEDIUM, "A share of the pool differs.");
_Static_assert(WINE_PANEPORT_SHARE_LARGE == PP_CODE_SHARE_LARGE, "A share of the pool differs.");

// The life of the launch's one session. ENDING is a session that pp_session_begin_stop ends and
// that nobody waits for, so that the end of the fork's threads reports its end, as in RUNNING.
// STOPPING is one that pp_session_stop ends or waits for, which then reports the end itself.
enum {
    PP_SESSION_NONE = 0,
    PP_SESSION_STARTING = 1,
    PP_SESSION_RUNNING = 2,
    PP_SESSION_ENDING = 3,
    PP_SESSION_STOPPING = 4,
    PP_SESSION_ENDED = 5,
};

// How many threads the fork may have the host create for a session, and their stack size, that
// of a main thread (paneport/wine_bridge.h).
#define PP_SESSION_THREADS 4U
#define PP_SESSION_THREAD_STACK ((size_t)8U * 1024U * 1024U)

// The limits of the blocks of environment variables and arguments, and of each list of programs.
#define PP_ENVIRONMENT_MAX ((size_t)64U * 1024U)
#define PP_ARGUMENTS_MAX ((size_t)32U * 1024U)
#define PP_PROGRAM_LIST_MAX ((size_t)32U * 1024U)

// How long pp_process_launch waits for the process to finish its start, and pp_session_stop for
// the runtime to report the end of the launched program that it terminated and for the reader of
// that program's output to reach the end of its pipes.
#define PP_LAUNCH_WAIT_SECONDS 120
#define PP_STOP_WAIT_SECONDS 30

// How often pp_process_terminate asks for the end of a process that the runtime does not know, with
// a pause of 1 ms between two calls.
#define PP_TERMINATE_TRIES 100U

// A thread that the host created for the fork.
typedef struct session_thread_t {
    pthread_t thread;
    pp_wine_thread_body_t body;
    void *argument;
    char name[64];
    bool joined;
} session_thread_t;

// What only the launched program has. record is its record in the table, which stays its own for
// good, and NULL until pp_process_launch starts it. output is the reader of its output, from the
// moment before the runtime hears of the program until finish_session joins it, or NULL without
// one.
//
// Its process-exited event waits for more than its end (launched_exit_is_ready): for the
// runtime's launch, while it runs (launching), so that a refused launch decides the exit code; for
// the last line of its output (output_done), so that the lines arrive before the event
// (paneport/session.h), or, once a program of the session has started another one, which may hold
// the output open, only for the drain that is asked for at the program's end (drain_requested and
// output_drained); and for the start of a process that it started and that is still starting.
//
// start_awaited says that pp_process_launch still waits for the start, from its call into the
// runtime until its wait ends. start_check_failed says that the ownership check of the test builds
// failed when the runtime reported the start, and replaced_signal names the comparison that failed
// first: a signal number or one of the PP_TEST_OWNERSHIP_ values.
typedef struct launched_program_t {
    pp_process_record_t *record;
    pp_guest_output_t *output;
    int32_t replaced_signal;
    bool start_awaited;
    bool start_check_failed;
    bool launching;
    bool drain_requested;
    bool output_drained;
    bool output_done;
} launched_program_t;

// The session: a process-wide singleton (C-0010 section 3). The mutex guards every member, and
// the condition variable announces every change of the state of the session or of a process.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t changed;
    int state;
    void *library;
    wine_paneport_session_stop_t stop;
    wine_paneport_process_launch_t launch;
    wine_paneport_process_terminate_t terminate;
    wine_paneport_process_query_t query;
    session_thread_t threads[PP_SESSION_THREADS];
    uint32_t thread_count;
    uint32_t threads_running;
    bool ended_reported;
    bool end_pending;
    pp_status_t end_status;
    // A failure of the running session, which its end reports instead of PP_OK.
    pp_status_t failure;
    pp_process_table_t processes;
    launched_program_t launched;
    // Whether a process of the session has registered another one.
    bool has_children;
    // How many processes the runtime left behind, which the session's end reports.
    uint32_t left_behind;
} s_session = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .changed = PTHREAD_COND_INITIALIZER,
};

#ifdef PANEPORT_TEST_BUILD
// The hooks and the waits of the test builds, guarded by the session's mutex.
static pp_session_hook_t s_started_hook;
static void *s_started_hook_argument;
static pp_session_hook_t s_launch_hook;
static void *s_launch_hook_argument;
static uint32_t s_stop_wait_milliseconds;
static uint32_t s_launch_wait_milliseconds;

void pp_session_set_started_hook(pp_session_hook_t hook, void *argument) {
    (void)pthread_mutex_lock(&s_session.mutex);
    s_started_hook = hook;
    s_started_hook_argument = argument;
    (void)pthread_mutex_unlock(&s_session.mutex);
}

void pp_session_set_launch_hook(pp_session_hook_t hook, void *argument) {
    (void)pthread_mutex_lock(&s_session.mutex);
    s_launch_hook = hook;
    s_launch_hook_argument = argument;
    (void)pthread_mutex_unlock(&s_session.mutex);
}

void pp_session_set_stop_wait(uint32_t milliseconds) {
    (void)pthread_mutex_lock(&s_session.mutex);
    s_stop_wait_milliseconds = milliseconds;
    (void)pthread_mutex_unlock(&s_session.mutex);
}

void pp_session_set_launch_wait(uint32_t milliseconds) {
    (void)pthread_mutex_lock(&s_session.mutex);
    s_launch_wait_milliseconds = milliseconds;
    (void)pthread_mutex_unlock(&s_session.mutex);
}
#endif

// Returns how long pp_session_stop waits, in milliseconds. The caller holds the mutex.
static uint64_t stop_wait_milliseconds(void) {
#ifdef PANEPORT_TEST_BUILD
    if (s_stop_wait_milliseconds != 0U) {
        return s_stop_wait_milliseconds;
    }
#endif
    return (uint64_t)PP_STOP_WAIT_SECONDS * 1000U;
}

// Returns how long pp_process_launch waits for the process's start, in milliseconds. The caller
// holds the mutex.
static uint64_t launch_wait_milliseconds(void) {
#ifdef PANEPORT_TEST_BUILD
    if (s_launch_wait_milliseconds != 0U) {
        return s_launch_wait_milliseconds;
    }
#endif
    return (uint64_t)PP_LAUNCH_WAIT_SECONDS * 1000U;
}

// Returns when a wait of the given milliseconds that starts now ends, for
// pthread_cond_timedwait.
static struct timespec deadline_after(uint64_t milliseconds) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    const uint64_t nanoseconds = (uint64_t)until.tv_nsec + ((milliseconds % 1000U) * 1000000U);
    until.tv_sec += (time_t)(milliseconds / 1000U) + (time_t)(nanoseconds / 1000000000U);
    until.tv_nsec = (long)(nanoseconds % 1000000000U);
    return until;
}

// --- Events ---------------------------------------------------------------------------------

// The monotonic clock in milliseconds, for the lifetime that the end of a process reports.
static uint64_t monotonic_milliseconds(void) {
    struct timespec now;
    if (clock_gettime(CLOCK_MONOTONIC, &now) != 0) {
        return 0U;
    }
    return ((uint64_t)now.tv_sec * 1000U) + ((uint64_t)now.tv_nsec / 1000000U);
}

// Posts an event about a process.
static void post_process_event(uint32_t kind, const pp_process_record_t *process, int64_t code) {
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = kind,
        .code = code,
        .handle = process->handle,
        .parent = process->parent,
        .role = process->role,
    };
    // A full queue counts the event and the event thread reports it; nothing is left to do.
    (void)pp_event_thread_post_event(&event);
}

// Returns whether the session-ended event has to wait: for the process-exited event of a process,
// or for the last line of the launched program's output, which a process that it started may still
// write into. The caller holds the mutex.
static bool session_end_must_wait(void) {
    if (s_session.launched.record != NULL && !s_session.launched.output_done) {
        return true;
    }
    return pp_process_table_next_open(&s_session.processes, 0U) != NULL;
}

// Reports the end of the session once, after everything that it waits for, with the failure of the
// running session in place of PP_OK. The caller holds the mutex.
static void report_session_ended(pp_status_t status) {
    if (s_session.ended_reported) {
        return;
    }
    if (status == PP_OK) {
        status = s_session.failure;
    }
    if (session_end_must_wait()) {
        s_session.end_pending = true;
        s_session.end_status = status;
        return;
    }
    s_session.ended_reported = true;
    s_session.end_pending = false;
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = PP_EVENT_SESSION_ENDED,
        .code = status,
        .left_behind = s_session.left_behind,
    };
    (void)pp_event_thread_post_event(&event);
}

// Marks the session as ended, whichever way it ended, and zeroes the Steam token first, so that no
// one who sees or hears of the end finds the host still holding it (C-0005 section 2). The caller
// holds the mutex and reports the end afterwards.
static void mark_session_ended(void) {
    pp_steam_token_end();
    s_session.state = PP_SESSION_ENDED;
}

// Posts the process-exited event of a process that ended. The caller holds the mutex.
static void post_exit(pp_process_record_t *process) {
    post_process_event(PP_EVENT_PROCESS_EXITED, process, (int64_t)process->exit_code);
    pp_process_table_note_exit_posted(&s_session.processes, process);
}

// Returns whether the launched program's process-exited event may go out now, as the comment of
// launched_program_t says, and did not go out yet. The caller holds the mutex.
static bool launched_exit_is_ready(void) {
    const launched_program_t *launched = &s_session.launched;
    if (launched->record == NULL || launched->record->state != PP_PROCESS_EXITED ||
        launched->record->exit_place != 0U || launched->launching) {
        return false;
    }
    if (pp_process_table_has_starting(&s_session.processes, launched->record->handle)) {
        return false;
    }
    // A drain is asked for only once a program of the session has started another one.
    if (launched->output_done) {
        return true;
    }
    return launched->output_drained;
}

// Posts the launched program's process-exited event, and then a session-ended event that waited,
// once nothing holds them back any more. Every change of what they wait for calls it. The caller
// holds the mutex.
static void report_when_ready(void) {
    if (launched_exit_is_ready()) {
        post_exit(s_session.launched.record);
    }
    if (s_session.end_pending) {
        report_session_ended(s_session.end_status);
    }
}

// Asks the reader of the launched program's output for a drain once the program has ended and a
// program of the session has started another one, which can hold the output open for as long as it
// runs. The caller holds the mutex.
static void drain_output_when_needed(void) {
    launched_program_t *launched = &s_session.launched;
    if (launched->record == NULL || launched->record->state != PP_PROCESS_EXITED ||
        !s_session.has_children || launched->drain_requested) {
        return;
    }
    launched->drain_requested = true;
    pp_guest_output_drain(launched->output);
}

// Records the end of a process and posts its process-exited event, which only the launched
// program's has to wait for. The caller holds the mutex.
static void record_end(pp_process_record_t *process, uint32_t exit_code) {
    process->state = PP_PROCESS_EXITED;
    process->exit_code = exit_code;
    if (process == s_session.launched.record) {
        drain_output_when_needed();
    } else {
        post_exit(process);
    }
    report_when_ready();
    (void)pthread_cond_broadcast(&s_session.changed);
}

// Names a process at the beginning of a line of the log.
static void name_process(const pp_process_record_t *process, char *text, size_t size) {
    if (process->parent == 0U) {
        (void)snprintf(text, size, "The Windows process");
    } else {
        (void)snprintf(text, size, "Windows process %llu, which process %llu started,",
                       (unsigned long long)process->handle, (unsigned long long)process->parent);
    }
}

// Ends the processes whose end the runtime did not report, in the order of their handles: each
// counts as terminated with exit code 1. The caller holds the mutex, once the runtime can report
// nothing any more.
static void end_unreported_processes(void) {
    pp_process_record_t *process = pp_process_table_next_open(&s_session.processes, 0U);
    while (process != NULL) {
        const uint64_t handle = process->handle;
        if (process->state != PP_PROCESS_EXITED) {
            char name[96];
            name_process(process, name, sizeof name);
            (void)pp_log(PP_LOG_WARNING,
                         "%s counts as ended with exit code 1: the Wine runtime stopped without "
                         "reporting its end.",
                         name);
            record_end(process, 1U);
        }
        process = pp_process_table_next_open(&s_session.processes, handle);
    }
}

// --- The bridge -------------------------------------------------------------------------------

static void bridge_log(int32_t level, const char *text) {
    if (text == NULL) {
        return;
    }
    if (level < PP_LOG_DEBUG || level > PP_LOG_ERROR) {
        level = PP_LOG_INFO;
    }
    // A text with line breaks becomes one log line per line.
    const char *line = text;
    while (*line != '\0') {
        const char *end = strchr(line, '\n');
        const size_t length = end == NULL ? strlen(line) : (size_t)(end - line);
        pp_log_entry_t entry;
        pp_log_text(&entry, level, PP_LOG_SOURCE_RUNTIME, 0U, line, length);
        // The fork logs why it ends the app and then calls abort(), whose crash record would
        // otherwise carry a fixed text; the signal dispatcher keeps the last error line for it,
        // before the line is queued, because the abort may come before the event thread runs.
        if (level == PP_LOG_ERROR && length != 0U) {
            pp_signals_note_fatal_text(line, length);
        }
        (void)pp_event_thread_post_log_waiting(&entry);
        if (end == NULL) {
            break;
        }
        line = end + 1;
    }
}

// Gives descriptor 2 back to the launch when the session ends, in the builds that capture it
// (stderr_capture.h): what it receives afterwards is not the runtime's. A call that finds no
// capture does nothing, so every way out of a session calls it, before it reports the session's
// end: the capture's last lines then arrive before that event. No lock is held.
static void end_stderr_capture(void) {
#ifdef PANEPORT_STDERR_CAPTURE
    pp_stderr_capture_stop();
#endif
}

static void *run_session_thread(void *argument) {
    session_thread_t *slot = argument;
    pp_platform_name_thread(slot->name);
    // The fork runs the wineserver on such a thread, and it answers every Win32 call of the
    // guest's threads, so the thread gets its class before its body runs. The fork's other one,
    // the reaper, gets the same class (thread_qos.h).
    (void)pp_thread_qos_apply(PP_QOS_ROLE_WINESERVER);
    slot->body(slot->argument);

    (void)pthread_mutex_lock(&s_session.mutex);
    s_session.threads_running--;
    const int state = s_session.state;
    bool reports_the_end = false;
    if (s_session.threads_running == 0U &&
        (state == PP_SESSION_RUNNING || state == PP_SESSION_ENDING ||
         state == PP_SESSION_STOPPING)) {
        // The fork's threads ended: the session is over. A stop that is in progress ends the
        // capture and reports the end itself, in finish_session, once it has waited for the
        // runtime's last reports, which the capture still takes in until then.
        reports_the_end = state != PP_SESSION_STOPPING;
        mark_session_ended();
        if (reports_the_end && (state == PP_SESSION_ENDING || s_session.has_children)) {
            // The end of a session with several processes, and of one that pp_session_begin_stop
            // ends, is what the app waits for, so its event waits for nothing that may never come:
            // not for a report that the runtime owes, nor for the end of the output, which a
            // process that was left behind can hold open for ever.
            end_unreported_processes();
            pp_guest_output_wake(s_session.launched.output);
        }
    }
    (void)pthread_cond_broadcast(&s_session.changed);
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (reports_the_end) {
        end_stderr_capture();
        (void)pthread_mutex_lock(&s_session.mutex);
        report_session_ended(PP_OK);
        (void)pthread_mutex_unlock(&s_session.mutex);
    }
    return NULL;
}

static int32_t bridge_start_thread(const char *name, pp_wine_thread_body_t body, void *argument) {
    if (name == NULL || body == NULL) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    (void)pthread_mutex_lock(&s_session.mutex);
    int32_t status = PP_WINE_OK;
    if (s_session.state != PP_SESSION_STARTING && s_session.state != PP_SESSION_RUNNING) {
        // A session that stops or ended gets no more threads; the bridge's codes have no other
        // for it.
        status = PP_WINE_E_SYSTEM;
    } else if (s_session.thread_count == PP_SESSION_THREADS) {
        status = PP_WINE_E_BUSY;
    } else {
        session_thread_t *slot = &s_session.threads[s_session.thread_count];
        slot->body = body;
        slot->argument = argument;
        slot->joined = false;
        (void)snprintf(slot->name, sizeof slot->name, "%s", name);
        s_session.threads_running++;
        // The wineserver runs on such a thread, which upstream runs on a process's main thread, so
        // each of them gets a main thread's stack.
        pthread_attr_t attributes;
        int created = pthread_attr_init(&attributes);
        if (created == 0) {
            created = pthread_attr_setstacksize(&attributes, PP_SESSION_THREAD_STACK);
            if (created == 0) {
                created = pthread_create(&slot->thread, &attributes, run_session_thread, slot);
            }
            (void)pthread_attr_destroy(&attributes);
        }
        if (created != 0) {
            s_session.threads_running--;
            status = PP_WINE_E_SYSTEM;
        } else {
            s_session.thread_count++;
        }
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    return status;
}

// Each thread of the fork marks itself as it starts, so the mark is also where the host gives a
// thread the class of the guest's threads (thread_qos.h). A mark that the dispatcher refuses
// changes nothing, and a class that the system refuses fails nothing: it is a hint.
static int32_t bridge_mark_thread(uint32_t mark) {
    const int32_t status = pp_signals_mark_thread(mark);
    if (status == PP_OK) {
        (void)pp_thread_qos_apply(PP_QOS_ROLE_GUEST);
    }
    return status;
}

static int32_t bridge_unmark_thread(void) { return pp_signals_unmark_thread(); }

static int32_t bridge_add_reservation(uint64_t start, uint64_t size, uint64_t *handle) {
    return pp_signals_add_reservation(start, size, handle);
}

static int32_t bridge_remove_reservation(uint64_t handle) {
    return pp_signals_remove_reservation(handle);
}

static int32_t bridge_set_guest_fault_handler(pp_guest_fault_handler_t handler, void *user_data) {
    return pp_signals_set_guest_handler(handler, user_data);
}

// The fork's thread control interrupts a guest thread through SIGUSR2 and waits while the thread
// has it blocked (docs/design/single-process-wine.md section 7). A report that the fork makes on
// such a thread therefore blocks it for as long as it holds the mutex, posts, logs or asks the
// runtime for something: an interruption, also the one that its own request brings, comes once the
// thread holds no lock of the host. previous keeps the thread's mask.
static void hold_off_interruption(sigset_t *previous) {
    sigset_t interruption;
    (void)sigemptyset(&interruption);
    (void)sigaddset(&interruption, SIGUSR2);
    (void)pthread_sigmask(SIG_BLOCK, &interruption, previous);
}

static void allow_interruption(const sigset_t *previous) {
    (void)pthread_sigmask(SIG_SETMASK, previous, NULL);
}

// A process of the session starts another one, which gets a record and a handle.
static int32_t bridge_register_process(uint64_t parent, uint32_t role, uint64_t *process) {
    if (process == NULL) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    *process = 0U;
    if (role > PP_WINE_ROLE_HELPER) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    sigset_t previous;
    hold_off_interruption(&previous);
    int32_t status = PP_WINE_OK;
    (void)pthread_mutex_lock(&s_session.mutex);
    if (s_session.state != PP_SESSION_RUNNING) {
        // A session that stops or ended starts no more programs.
        status = PP_WINE_E_SYSTEM;
    } else if (pp_process_table_find(&s_session.processes, parent) == NULL) {
        status = PP_WINE_E_INVALID_ARGUMENT;
    } else {
        const pp_process_record_t *record =
            pp_process_table_add(&s_session.processes, parent, role);
        if (record == NULL) {
            status = PP_WINE_E_BUSY;
        } else {
            *process = record->handle;
            s_session.has_children = true;
            // The launched program can register its first process on a thread that is still on its
            // way out when the runtime has reported its end.
            drain_output_when_needed();
        }
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (status == PP_WINE_E_BUSY) {
        (void)pp_log(PP_LOG_WARNING,
                     "Windows process %llu could not start another one: the host has room for %u.",
                     (unsigned long long)parent, (unsigned)PP_PROCESS_TABLE_SIZE);
    }
    allow_interruption(&previous);
    return status;
}

// Counts a process that the runtime left behind, once, for the session-ended event. The process may
// have ended so long ago that another one has its record. The call comes on a thread that the host
// created, which nothing interrupts.
static void bridge_process_left(uint64_t process) {
    bool counts = false;
    (void)pthread_mutex_lock(&s_session.mutex);
    if (process != 0U && process <= s_session.processes.last_handle) {
        pp_process_record_t *record = pp_process_table_find(&s_session.processes, process);
        if (record == NULL) {
            counts = true;
        } else if (!record->left_behind) {
            record->left_behind = true;
            counts = true;
        }
    }
    if (counts) {
        s_session.left_behind++;
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (counts) {
        (void)pp_log(PP_LOG_WARNING,
                     "Windows process %llu was left behind: one of its threads did not end, so its "
                     "memory stays in use until the app restarts.",
                     (unsigned long long)process);
    }
}

// Runs the ownership check of the test builds (C-0005 section 4) and returns whether it passed;
// replaced receives the first comparison that failed, a signal number or one of the
// PP_TEST_OWNERSHIP_ values, or 0. Always true in the shipped builds.
static bool dispatcher_kept(int32_t *replaced) {
    *replaced = 0;
#ifdef PANEPORT_TEST_BUILD
    return pp_signals_check_ownership(replaced) == PP_OK;
#else
    return true;
#endif
}

// Ends a process whose start failed the check after pp_process_launch had stopped waiting for
// it, so that no launch fails for it: the error names the signal, and the process ends with exit
// code 1. Called without the mutex, because the runtime's terminate may wait for a lock of its own.
static void end_unawaited_process(uint64_t process, int32_t replaced,
                                  wine_paneport_process_terminate_t terminate) {
    (void)pp_log(PP_LOG_ERROR,
                 "The Windows process's start, which the Wine runtime reported after "
                 "pp_process_launch had stopped waiting for it, failed the ownership check of the "
                 "signal dispatcher at: %s. The session fails and the process ends with exit code "
                 "1.",
                 pp_signals_comparison_name(replaced));
    if (terminate != NULL && terminate(process, 1U) != PP_WINE_OK) {
        (void)pp_log(PP_LOG_ERROR, "The Wine runtime refused to terminate the process.");
    }
}

// Whether a handle names the launched program. The caller holds the mutex.
static bool names_the_launched_program(uint64_t process) {
    if (s_session.launched.record == NULL) {
        return false;
    }
    return process == s_session.launched.record->handle;
}

// The runtime also reports a process of which the host has no record: one that somebody launched
// through its own entry point, as the test harness does with a second program
// (tests/runtime/README.md). No event is about such a process: its start and its end are a line of
// the log each.
static void bridge_process_started(uint64_t process) {
    // The process's first thread reports its start here, a guest thread that the runtime's server
    // knows.
    sigset_t previous;
    hold_off_interruption(&previous);
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool known = pp_process_table_find(&s_session.processes, process) != NULL;
    const bool launched = names_the_launched_program(process);
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (!known) {
        (void)pp_log(PP_LOG_INFO,
                     "A Windows process that the host did not launch started; its handle is %llu.",
                     (unsigned long long)process);
        allow_interruption(&previous);
        return;
    }

    // In single mode ntdll sets up Wine's signal handling on the first thread of the launched
    // program, and no other start sets it up again, so test builds check the dispatcher again here
    // for that one alone (C-0005 section 4). A failure is recorded before the start is reported,
    // while the process cannot have ended, so that the session's end carries it. A launch that
    // still waits for the start fails for it and ends the process; once no launch waits, the
    // report ends the process itself.
    int32_t replaced = 0;
    bool kept = true;
    if (launched) {
        kept = dispatcher_kept(&replaced);
    }
    bool end_here = false;
    (void)pthread_mutex_lock(&s_session.mutex);
    const wine_paneport_process_terminate_t terminate = s_session.terminate;
    pp_process_record_t *record = pp_process_table_find(&s_session.processes, process);
    if (record != NULL && record->state == PP_PROCESS_STARTING) {
        if (!kept) {
            s_session.failure = PP_E_SYSTEM;
            s_session.launched.start_check_failed = true;
            s_session.launched.replaced_signal = replaced;
            if (!s_session.launched.start_awaited) {
                end_here = true;
            }
        }
        record->state = PP_PROCESS_RUNNING;
        record->started = true;
        record->started_at = monotonic_milliseconds();
        post_process_event(PP_EVENT_PROCESS_STARTED, record, 0);
        // The process-exited event of the program that started this one may have waited for it.
        report_when_ready();
        (void)pthread_cond_broadcast(&s_session.changed);
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (end_here) {
        end_unawaited_process(process, replaced, terminate);
    }
    allow_interruption(&previous);
}

// Logs the end of a process, before its process-exited event is queued. The caller holds the mutex.
static void log_end(const pp_process_record_t *process, uint32_t exit_code) {
    char name[96];
    name_process(process, name, sizeof name);
    // How long the process lived tells a guest that was aborted at once from one that ran.
    const uint64_t now = monotonic_milliseconds();
    // A failure shows in the diagnostics export even when its log is full.
    const int32_t level = exit_code == 0U ? PP_LOG_INFO : PP_LOG_WARNING;
    if (process->started && now >= process->started_at) {
        (void)pp_log(level,
                     "%s ended with exit code %u, %llu ms after the runtime reported its start.",
                     name, (unsigned)exit_code, (unsigned long long)(now - process->started_at));
    } else {
        (void)pp_log(level, "%s ended with exit code %u without a report of its start.", name,
                     (unsigned)exit_code);
    }
#ifdef PANEPORT_FAULT_TRAIL
    // The faults that the dispatcher routed to the guest handler, which may be all that is known of
    // why a process ended at once. They are the whole session's, so the end of a program that
    // another one started brings them only when it failed.
    if (process == s_session.launched.record || exit_code != 0U) {
        pp_fault_report_log(level);
    }
#endif
}

// The runtime's server reports an end on its own thread. One that comes without a start, because
// the creation of the process failed, comes on a guest thread of the program that wanted it.
static void bridge_process_exited(uint64_t process, uint32_t exit_code) {
    sigset_t previous;
    hold_off_interruption(&previous);
    (void)pthread_mutex_lock(&s_session.mutex);
    pp_process_record_t *record = pp_process_table_find(&s_session.processes, process);
    const bool known = record != NULL;
    if (known && record->state != PP_PROCESS_EXITED) {
        log_end(record, exit_code);
        record_end(record, exit_code);
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (!known) {
        (void)pp_log(exit_code == 0U ? PP_LOG_INFO : PP_LOG_WARNING,
                     "A Windows process that the host did not launch ended with exit code %u; its "
                     "handle is %llu.",
                     (unsigned)exit_code, (unsigned long long)process);
    }
    allow_interruption(&previous);
}

// The reader of the launched program's output queued what the pipes held when the program ended.
static void output_drained(uint64_t process) {
    (void)pthread_mutex_lock(&s_session.mutex);
    if (names_the_launched_program(process)) {
        s_session.launched.output_drained = true;
        report_when_ready();
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
}

// That reader's end: every line of the output is queued.
static void output_ended(uint64_t process) {
    (void)pthread_mutex_lock(&s_session.mutex);
    if (names_the_launched_program(process)) {
        s_session.launched.output_done = true;
        report_when_ready();
        (void)pthread_cond_broadcast(&s_session.changed);
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
}

// Lists the pool's regions for the fork, without the dispatcher's handles, which stay with the
// host. The registry is complete, and no longer changes, only in the provider's ready state; a
// test build that reports ready without a pool lists nothing, and the fork then maps its
// translator's code as it does without a pool.
static int32_t bridge_get_jit_pool(pp_wine_jit_region_t *regions, uint32_t capacity,
                                   uint32_t *count) {
    if (count == NULL || (regions == NULL && capacity > 0U)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    pp_jit_pool_region_t pool[PP_JIT_MAX_REGIONS];
    uint32_t pool_count = 0U;
    if (pp_jit_is_ready()) {
        pp_jit_pool_copy(pool, PP_JIT_MAX_REGIONS, &pool_count);
    }
    for (uint32_t index = 0U; index < pool_count && index < capacity; index++) {
        regions[index].exec_address = pool[index].exec_address;
        regions[index].write_address = pool[index].write_address;
        regions[index].size = pool[index].size;
    }
    *count = pool_count;
    return PP_WINE_OK;
}

// The memory that the session reports to Windows (docs/design/memory.md section 3), from a reading
// that the governor records as one of its own.
static int32_t bridge_get_memory(pp_wine_memory_t *memory) {
    if (memory == NULL || memory->struct_size < sizeof(pp_wine_memory_t)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    pp_memory_budget_t budget;
    uint64_t physical = 0U;
    if (pp_governor_sample_for_session(&budget, &physical) != PP_OK) {
        return PP_WINE_E_SYSTEM;
    }
    memory->reserved = 0U;
    memory->physical_memory_bytes = physical;
    memory->available_physical_bytes =
        pp_physical_memory_available(physical, budget.footprint_bytes, budget.available_bytes);
    memory->limit_bytes = budget.limit_bytes;
    memory->available_bytes = budget.available_bytes;
    return PP_WINE_OK;
}

// The tier's codes are the bridge's, except that a tier that is not open is one that is off.
static int32_t bridge_tier_map(uint64_t address, uint64_t size) {
    const pp_status_t status = pp_tier_map(address, size);
    return status == PP_E_NOT_INITIALIZED ? PP_WINE_E_UNSUPPORTED : status;
}

// An off tier holds no page, so it has nothing to give back.
static int32_t bridge_tier_unmap(uint64_t address, uint64_t size) {
    const pp_status_t status = pp_tier_unmap(address, size);
    return status == PP_E_NOT_INITIALIZED ? PP_WINE_OK : status;
}

static int32_t bridge_set_input_handler(pp_wine_input_handler_t handler, void *user_data) {
    return pp_input_set_wake(handler, user_data);
}

static int32_t bridge_drain_input(pp_wine_input_event_t *events, uint32_t capacity, uint32_t *count,
                                  uint32_t *lost) {
    if (count == NULL || lost == NULL || (events == NULL && capacity > 0U)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    // Through a batch of the host's own type, since C keeps the two types apart. A fork that has
    // room for more gets it with its next call, which it makes until none is left.
    pp_input_event_t batch[64];
    const uint32_t room = (uint32_t)(sizeof batch / sizeof batch[0]);
    *count = pp_input_drain(batch, capacity < room ? capacity : room, lost);
    if (events != NULL && *count > 0U) {
        memcpy(events, batch, *count * sizeof batch[0]);
    }
    return PP_WINE_OK;
}

static int32_t bridge_get_gamepad(uint32_t slot, pp_wine_gamepad_t *gamepad) {
    if (gamepad == NULL || gamepad->struct_size < sizeof(pp_wine_gamepad_t) ||
        slot >= (uint32_t)PP_WINE_GAMEPAD_SLOTS) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    pp_gamepad_state_t state;
    pp_input_read_gamepad(slot, &state);
    gamepad->packet = state.packet;
    gamepad->connected = state.connected;
    gamepad->buttons = state.buttons;
    gamepad->left_trigger = state.left_trigger;
    gamepad->right_trigger = state.right_trigger;
    gamepad->left_x = state.left_x;
    gamepad->left_y = state.left_y;
    gamepad->right_x = state.right_x;
    gamepad->right_y = state.right_y;
    return PP_WINE_OK;
}

// The table that the fork receives; it stays valid until the process ends.
static const pp_wine_bridge_t k_bridge = {
    .struct_size = (uint32_t)sizeof(pp_wine_bridge_t),
    .version = PP_WINE_BRIDGE_VERSION,
    .log = bridge_log,
    .start_thread = bridge_start_thread,
    .mark_thread = bridge_mark_thread,
    .unmark_thread = bridge_unmark_thread,
    .add_reservation = bridge_add_reservation,
    .remove_reservation = bridge_remove_reservation,
    .set_guest_fault_handler = bridge_set_guest_fault_handler,
    .process_started = bridge_process_started,
    .process_exited = bridge_process_exited,
    .get_jit_pool = bridge_get_jit_pool,
    .get_display = pp_display_bridge_get,
    .set_display_handler = pp_display_bridge_set_handler,
    .get_memory = bridge_get_memory,
    .tier_map = bridge_tier_map,
    .tier_unmap = bridge_tier_unmap,
    .report_present = pp_frames_record_present,
    .get_audio_active = pp_audio_bridge_get_active,
    .set_audio_handler = pp_audio_bridge_set_handler,
    .set_input_handler = bridge_set_input_handler,
    .drain_input = bridge_drain_input,
    .get_gamepad = bridge_get_gamepad,
    .take_steam_token = pp_steam_token_take,
    .wait_for_present = pp_frame_pacer_wait,
    .register_process = bridge_register_process,
    .process_left = bridge_process_left,
};

// --- Checks of the arguments -------------------------------------------------------------------

// Checks that a path is absolute, short enough and names a folder.
static pp_status_t check_folder(const char *function, const char *member, const char *path) {
    if (path == NULL || path[0] != '/') {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs an absolute path in %s.", function,
                            member);
    }
    if (strnlen(path, PATH_MAX) >= PATH_MAX) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs a %s shorter than %d bytes.", function,
                            member, PATH_MAX);
    }
    struct stat status;
    if (stat(path, &status) != 0 || !S_ISDIR(status.st_mode)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs an existing folder in %s.", function,
                            member);
    }
    return PP_OK;
}

// How long a working folder may be in UTF-16 units. The current folder of a Windows process holds
// 260 with its end, and the drive's "D:\\", the final backslash and the end take five of them.
#define PP_WORKING_FOLDER_MAX 255U

// The bytes of the UTF-8 character at the start of a text, or 0 when none is there. The text ends
// with a zero byte, which continues no character.
static size_t utf8_character(const char *text) {
    const unsigned char first = (unsigned char)text[0];
    if (first < 0x80U) {
        return 1U;
    }
    size_t length = 4U;
    if (first < 0xE0U) {
        length = 2U;
    } else if (first < 0xF0U) {
        length = 3U;
    }
    if (first < 0xC2U || first > 0xF4U) {
        return 0U;
    }
    for (size_t index = 1U; index < length; index++) {
        if (((unsigned char)text[index] & 0xC0U) != 0x80U) {
            return 0U;
        }
    }
    // Longer forms than needed, surrogates and what lies past U+10FFFF differ in the second byte.
    const unsigned char second = (unsigned char)text[1];
    if ((first == 0xE0U && second < 0xA0U) || (first == 0xEDU && second > 0x9FU) ||
        (first == 0xF0U && second < 0x90U) || (first == 0xF4U && second > 0x8FU)) {
        return 0U;
    }
    return length;
}

// The UTF-16 units of the first bytes of a UTF-8 text: one for each character, and two for one of
// four bytes. A byte that belongs to no character takes one too, as the runtime replaces it.
static size_t utf16_length(const char *text, size_t bytes) {
    size_t units = 0U;
    for (size_t index = 0U; index < bytes;) {
        const size_t length = utf8_character(text + index);
        units += length == 4U ? 2U : 1U;
        index += length == 0U ? 1U : length;
    }
    return units;
}

// Whether a path, with forward slashes, names a folder below another one by names alone, which
// Windows takes as they are. None is empty and none ends with a dot or a space, which Windows
// drops, so "." and ".." are none. None holds a control character or one that no name may hold,
// such as the colon of a drive or a stream.
static bool is_path_below(const char *path) {
    for (const char *character = path; *character != '\0'; character++) {
        if ((unsigned char)*character < 0x20U || strchr("<>:\"|?*", *character) != NULL) {
            return false;
        }
    }
    const char *name = path;
    while (true) {
        const size_t length = strcspn(name, "/");
        if (length == 0U || name[length - 1U] == '.' || name[length - 1U] == ' ') {
            return false;
        }
        if (name[length] == '\0') {
            return true;
        }
        name += length + 1U;
    }
}

// Whether the inner folder, once its links are followed, is the outer one or lies below it.
static bool is_real_path_in(const char *outer, const char *inner) {
    char real_outer[PATH_MAX];
    char real_inner[PATH_MAX];
    if (realpath(outer, real_outer) == NULL || realpath(inner, real_inner) == NULL) {
        return false;
    }
    const size_t length = strlen(real_outer);
    if (strncmp(real_inner, real_outer, length) != 0) {
        return false;
    }
    // The root ends with its slash; any other real path ends with a name.
    const char next = real_inner[length];
    return (next == '\0' || next == '/' || real_outer[length - 1U] == '/') != 0;
}

// Checks the folder that a program starts in, which program_folder holds.
static pp_status_t check_working_folder(const char *program_folder, const char *working_folder) {
    if (program_folder == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a program_folder for a working_folder.");
    }
    if (strcmp(working_folder, ".") == 0) {
        return PP_OK;
    }
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/%s", program_folder, working_folder);
    if (length < 0 || (size_t)length >= sizeof path ||
        utf16_length(working_folder, strlen(working_folder)) > PP_WORKING_FOLDER_MAX) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a shorter working_folder.");
    }
    char *const below = path + strlen(program_folder) + 1U;
    for (char *separator = strchr(below, '\\'); separator != NULL;
         separator = strchr(separator, '\\')) {
        *separator = '/';
    }
    if (!is_path_below(below)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a working_folder that names a folder below "
                            "program_folder, or \".\".");
    }
    const pp_status_t status = check_folder("pp_process_launch", "working_folder", path);
    if (status != PP_OK) {
        return status;
    }
    if (!is_real_path_in(program_folder, path)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a working_folder that stays in "
                            "program_folder.");
    }
    return PP_OK;
}

static bool is_name_character(char character, bool first) {
    if ((character >= 'A' && character <= 'Z') || character == '_') {
        return true;
    }
    if (first || character < '0' || character > '9') {
        return false;
    }
    return true;
}

// Checks a block of strings, each NUL-terminated, that ends with an empty string within limit
// bytes; with names, each string is NAME=value.
static pp_status_t check_block(const char *function, const char *member, const char *block,
                               size_t limit, bool names) {
    if (block == NULL) {
        return PP_OK;
    }
    size_t offset = 0U;
    while (offset < limit) {
        const size_t length = strnlen(block + offset, limit - offset);
        if (length == limit - offset) {
            break;
        }
        if (length == 0U) {
            return PP_OK;
        }
        if (names) {
            const char *entry = block + offset;
            size_t index = 0U;
            while (index < length && is_name_character(entry[index], index == 0U)) {
                index++;
            }
            if (index == 0U || index == length || entry[index] != '=') {
                return pp_error_set(PP_E_INVALID_ARGUMENT,
                                    "%s needs NAME=value strings in %s, with a name of capital "
                                    "letters, digits and underscores.",
                                    function, member);
            }
        }
        offset += length + 1U;
    }
    return pp_error_set(PP_E_INVALID_ARGUMENT,
                        "%s needs %s to end with an empty string within %zu bytes.", function,
                        member, limit);
}

// --- The session --------------------------------------------------------------------------------

// Joins the threads that the host created for the session. The caller holds no lock; only the
// main thread joins.
static void join_session_threads(void) {
    for (uint32_t index = 0U; index < PP_SESSION_THREADS; index++) {
        (void)pthread_mutex_lock(&s_session.mutex);
        bool joinable = false;
        const pthread_t thread = s_session.threads[index].thread;
        if (index < s_session.thread_count && !s_session.threads[index].joined) {
            joinable = true;
            s_session.threads[index].joined = true;
        }
        (void)pthread_mutex_unlock(&s_session.mutex);
        if (joinable) {
            (void)pthread_join(thread, NULL);
        }
    }
}

// Ends a session whose start failed after the runtime was involved: it counts as having run.
static pp_status_t fail_started_session(pp_status_t status) {
    if (s_session.stop != NULL) {
        (void)s_session.stop();
    }
    join_session_threads();
    end_stderr_capture();
    (void)pthread_mutex_lock(&s_session.mutex);
    mark_session_ended();
    report_session_ended(status);
    (void)pthread_cond_broadcast(&s_session.changed);
    (void)pthread_mutex_unlock(&s_session.mutex);
    return status;
}

_Static_assert(sizeof(void *) == sizeof(wine_paneport_session_start_t),
               "A function pointer does not fit a data pointer.");

// Copies an entry point of the runtime into *entry, a function pointer of size bytes, and
// returns whether the runtime has it: ISO C has no cast between a data pointer and a function
// pointer.
static bool find_entry(void *library, const char *name, void *entry, size_t size) {
    void *symbol = dlsym(library, name);
    if (symbol == NULL) {
        (void)pp_error_set(PP_E_IO, "The Wine runtime has no entry point %s.", name);
        return false;
    }
    memcpy(entry, (const void *)&symbol, size);
    return true;
}

// Logs where the image that holds address is loaded, by its file's base name, never its path:
// with the nm listing of the same build, the address of a fault in a crash record then names
// its function (signals.md section 6).
static void log_image(const char *what, const void *address) {
    Dl_info image;
    if (address == NULL || dladdr(address, &image) == 0 || image.dli_fbase == NULL) {
        (void)pp_log(PP_LOG_INFO, "The image of %s could not be found.", what);
        return;
    }
    const char *name = "an unnamed file";
    if (image.dli_fname != NULL) {
        const char *slash = strrchr(image.dli_fname, '/');
        name = slash != NULL ? slash + 1 : image.dli_fname;
    }
    (void)pp_log(PP_LOG_INFO, "The image of %s, %s, is loaded at 0x%" PRIxPTR ".", what, name,
                 (uintptr_t)image.dli_fbase);
#ifdef PANEPORT_FAULT_TRAIL
    // The fault report places an address in the image from here to the end of its last segment.
    uint64_t extent = 0U;
    if (pp_platform_image_extent(image.dli_fbase, &extent)) {
        const pp_fault_image_t known = {
            .name = name,
            .base = (uint64_t)(uintptr_t)image.dli_fbase,
            .size = extent,
        };
        (void)pp_fault_report_note_image(&known);
    } else {
        (void)pp_log(PP_LOG_INFO, "The extent of the image of %s could not be read.", what);
    }
#endif
}

// Whether the file at path exists and is a regular file.
static bool is_regular_file(const char *path) {
    struct stat status;
    if (stat(path, &status) != 0) {
        return false;
    }
    return S_ISREG(status.st_mode) != 0;
}

// Writes "<first>/<second>" into out, which holds size bytes; false when it does not fit.
static bool join_paths(char *out, size_t size, const char *first, const char *second) {
    const int length = snprintf(out, size, "%s/%s", first, second);
    if (length <= 0) {
        return false;
    }
    return (size_t)length < size;
}

bool pp_wine_find_runtime(const char *runtime_folder, pp_wine_runtime_t *runtime) {
    memset(runtime, 0, sizeof *runtime);
    // The folder without trailing slashes, which a caller may leave on it.
    char folder[PATH_MAX];
    const int copied = snprintf(folder, sizeof folder, "%s", runtime_folder);
    if (copied <= 0 || (size_t)copied >= sizeof folder) {
        return false;
    }
    size_t length = (size_t)copied;
    while (length > 1U && folder[length - 1U] == '/') {
        length--;
    }
    folder[length] = '\0';

    // The framework layout: the runtime folder is the bundle's wine/, and the frameworks are in
    // the Frameworks/ beside it.
    const char *slash = strrchr(folder, '/');
    if (slash != NULL) {
        const int parent_length = (int)(slash - folder);
        const int written = snprintf(runtime->unix_folder, sizeof runtime->unix_folder, "%.*s/%s",
                                     parent_length, folder, PP_WINE_FRAMEWORKS_FOLDER);
        if (written > 0 && (size_t)written < sizeof runtime->unix_folder &&
            join_paths(runtime->library, sizeof runtime->library, runtime->unix_folder,
                       PP_WINE_FRAMEWORK_LIBRARY) &&
            is_regular_file(runtime->library)) {
            const int kept = snprintf(runtime->pe_folder, sizeof runtime->pe_folder, "%s", folder);
            if (kept <= 0 || (size_t)kept >= sizeof runtime->pe_folder ||
                !join_paths(runtime->nls_folder, sizeof runtime->nls_folder, folder, "nls")) {
                return false;
            }
            runtime->framework_layout = true;
            return true;
        }
    }

    // The install layout: the runtime folder is a Wine install.
    memset(runtime, 0, sizeof *runtime);
    if (!join_paths(runtime->library, sizeof runtime->library, folder,
                    PP_WINE_INSTALL_LIBRARY_PATH)) {
        return false;
    }
    return is_regular_file(runtime->library);
}

// The user name that the template prefix holds (docs/design/runtime-ios.md section 7): the Wine
// fork takes the name of the user's profile folder from USER (set_home_dir), and the device's own
// account would name a folder that the template does not have.
#define PP_DEFAULT_USER "USER=paneport"

// The variables of the graphics layer's shader cache, which the host decides for the session. A
// title's environment never sets them: the host drops the caller's entries of both names.
#define PP_SHADER_CACHE_ON "DXMT_SHADER_CACHE=1"
#define PP_SHADER_CACHE_OFF "DXMT_SHADER_CACHE=0"
#define PP_SHADER_CACHE_PATH_NAME "DXMT_SHADER_CACHE_PATH="

// The size of the buffer that build_environment fills: the caller's block, the added USER entry,
// the longest pair of shader cache entries, and the closing empty string.
#define PP_ENVIRONMENT_BUFFER                                                                      \
    (PP_ENVIRONMENT_MAX + sizeof PP_DEFAULT_USER + sizeof PP_SHADER_CACHE_ON +                     \
     sizeof PP_SHADER_CACHE_PATH_NAME + (size_t)PATH_MAX + 1U)

// Whether the entry is "<name>=..." for the name, which includes its equals sign when it ends one.
static bool entry_has_name(const char *entry, const char *name) {
    return strncmp(entry, name, strlen(name)) == 0;
}

// Appends the string, with its NUL, at out + *length.
static void append_entry(char *out, size_t *length, const char *text) {
    const size_t size = strlen(text) + 1U;
    memcpy(out + *length, text, size);
    *length += size;
}

// Copies the caller's environment block into out and adds USER=paneport to it, unless the caller
// names USER itself, and the shader cache's variables, which the caller's block never sets: they
// are dropped from the copy, and the host adds DXMT_SHADER_CACHE=1 with DXMT_SHADER_CACHE_PATH
// when a shader cache folder is given, else DXMT_SHADER_CACHE=0. The block and the folder were
// checked: the block ends with an empty string within PP_ENVIRONMENT_MAX bytes, the folder is
// shorter than PATH_MAX, and out holds PP_ENVIRONMENT_BUFFER bytes. HOME is left as it is: the
// fork keeps it for WINEHOMEDIR of the processes' environment and writes it into no file of the
// prefix, since the session runs no wineboot.
static void build_environment(const char *block, const char *shader_cache_folder, char *out) {
    size_t length = 0U;
    bool has_user = false;
    if (block != NULL) {
        for (const char *entry = block; *entry != '\0'; entry += strlen(entry) + 1U) {
            if (entry_has_name(entry, "USER=")) {
                has_user = true;
            }
            if (entry_has_name(entry, "DXMT_SHADER_CACHE=") ||
                entry_has_name(entry, PP_SHADER_CACHE_PATH_NAME)) {
                continue;
            }
            append_entry(out, &length, entry);
        }
    }
    if (!has_user) {
        append_entry(out, &length, PP_DEFAULT_USER);
    }
    if (shader_cache_folder != NULL) {
        append_entry(out, &length, PP_SHADER_CACHE_ON);
        const size_t name_length = strlen(PP_SHADER_CACHE_PATH_NAME);
        memcpy(out + length, PP_SHADER_CACHE_PATH_NAME, name_length);
        length += name_length;
        append_entry(out, &length, shader_cache_folder);
    } else {
        append_entry(out, &length, PP_SHADER_CACHE_OFF);
    }
    out[length] = '\0';
}

// The text of an appended member of the caller's configuration, given by its offset, or NULL when
// the caller's struct ends before the member's end.
static const char *appended_text(const pp_session_config_t *config, size_t offset) {
    const char *text = NULL;
    if (config->struct_size >= offset + sizeof text) {
        memcpy((void *)&text, (const char *)config + offset, sizeof text);
    }
    return text;
}

#define PP_APPENDED_TEXT(config, member)                                                           \
    appended_text((config), offsetof(pp_session_config_t, member))

// The same for an appended number, which counts as 0.
static uint32_t appended_number(const pp_session_config_t *config, size_t offset) {
    uint32_t number = 0U;
    if (config->struct_size >= offset + sizeof number) {
        memcpy(&number, (const char *)config + offset, sizeof number);
    }
    return number;
}

#define PP_APPENDED_NUMBER(config, member)                                                         \
    appended_number((config), offsetof(pp_session_config_t, member))

// Checks the shader cache folder: NULL, or an absolute path shorter than PATH_MAX. The host
// creates nothing, so the folder need not exist.
static pp_status_t check_shader_cache_folder(const char *path) {
    if (path == NULL) {
        return PP_OK;
    }
    if (path[0] != '/') {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_session_start needs an absolute path in shader_cache_folder.");
    }
    if (strnlen(path, PATH_MAX) >= PATH_MAX) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_session_start needs a shader_cache_folder shorter than %d bytes.",
                            PATH_MAX);
    }
    return PP_OK;
}

// Whether the path starts at the root of a drive, as "D:\" does.
static bool starts_at_a_drive(const char *path) {
    const char letter = path[0];
    if ((letter < 'A' || letter > 'Z') && (letter < 'a' || letter > 'z')) {
        return false;
    }
    return strncmp(path + 1, ":\\", 2U) == 0;
}

// Checks one of the two lists of programs, whose paths mean nothing without an install folder: a
// list that the session could not apply would let a blocked program run.
static pp_status_t check_programs(const char *member, const char *programs,
                                  const char *install_folder) {
    if (programs != NULL && programs[0] != '\0' && install_folder == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_session_start needs an install_folder for the paths in %s.",
                            member);
    }
    return check_block("pp_session_start", member, programs, PP_PROGRAM_LIST_MAX, false);
}

// Checks what the session is told about the programs that its programs start: the folder of the
// title's files, which only the runtime can look up, and the two lists.
static pp_status_t check_policy(const pp_session_config_t *config) {
    const char *const folder = PP_APPENDED_TEXT(config, install_folder);
    if (folder != NULL) {
        if (strnlen(folder, PATH_MAX) >= PATH_MAX) {
            return pp_error_set(PP_E_INVALID_ARGUMENT,
                                "pp_session_start needs an install_folder shorter than %d bytes.",
                                PATH_MAX);
        }
        if (!starts_at_a_drive(folder) || strchr(folder, '/') != NULL) {
            return pp_error_set(PP_E_INVALID_ARGUMENT,
                                "pp_session_start needs an absolute Windows path with backslashes "
                                "in install_folder.");
        }
    }
    const pp_status_t status =
        check_programs("blocked_programs", PP_APPENDED_TEXT(config, blocked_programs), folder);
    if (status != PP_OK) {
        return status;
    }
    return check_programs("helper_programs", PP_APPENDED_TEXT(config, helper_programs), folder);
}

// Checks the shares of the JIT pool, and the reserved member after them.
static pp_status_t check_shares(const pp_session_config_t *config) {
    const struct {
        const char *member;
        uint32_t share;
    } shares[] = {
        {"title_share", PP_APPENDED_NUMBER(config, title_share)},
        {"program_share", PP_APPENDED_NUMBER(config, program_share)},
        {"helper_share", PP_APPENDED_NUMBER(config, helper_share)},
    };
    for (size_t index = 0U; index < sizeof shares / sizeof shares[0]; index++) {
        if (shares[index].share > PP_CODE_SHARE_LARGE) {
            return pp_error_set(PP_E_INVALID_ARGUMENT,
                                "pp_session_start does not know the value %u in %s.",
                                (unsigned)shares[index].share, shares[index].member);
        }
    }
    if (PP_APPENDED_NUMBER(config, reserved) != 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_session_start needs 0 in reserved.");
    }
    return PP_OK;
}

// Checks every member of the configuration of pp_session_start.
static pp_status_t check_session_config(const pp_session_config_t *config) {
    if (config == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_session_start needs a configuration.");
    }
    if (config->struct_size < offsetof(pp_session_config_t, shader_cache_folder)) {
        return pp_error_set(
            PP_E_INVALID_ARGUMENT, "pp_session_start needs a struct_size of at least %zu, not %u.",
            offsetof(pp_session_config_t, shader_cache_folder), (unsigned)config->struct_size);
    }
    if (config->architecture != PP_ARCHITECTURE_X86_64 &&
        config->architecture != PP_ARCHITECTURE_I686) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_session_start does not know architecture %u.",
                            (unsigned)config->architecture);
    }
    pp_status_t status = check_folder("pp_session_start", "prefix_folder", config->prefix_folder);
    if (status == PP_OK) {
        status = check_folder("pp_session_start", "runtime_folder", config->runtime_folder);
    }
    if (status == PP_OK) {
        status = check_block("pp_session_start", "environment", config->environment,
                             PP_ENVIRONMENT_MAX, true);
    }
    if (status == PP_OK) {
        status = check_shader_cache_folder(PP_APPENDED_TEXT(config, shader_cache_folder));
    }
    if (status == PP_OK) {
        status = check_policy(config);
    }
    if (status == PP_OK) {
        status = check_shares(config);
    }
    return status;
}

// Starts the session of pp_session_start, which checked that the host runs and that this is the
// main thread.
static pp_status_t start_session(const pp_session_config_t *config) {
    (void)pthread_mutex_lock(&s_session.mutex);
    const int state = s_session.state;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (state != PP_SESSION_NONE) {
        return pp_error_set(PP_E_SESSION_EXISTS, "A session has already run in this launch; "
                                                 "another one needs a relaunch of the app.");
    }
#ifdef PANEPORT_TEST_BUILD
    // A diagnostic plan lays the pool out for the layout suite, whose regions the translator's
    // hand-off cannot list and whose pages the suite replaces (jit.md section 6). The plan that
    // keeps two image regions is the product's pool, for the cases whose images need them.
    if (pp_jit_plan_is_diagnostic(pp_jit_provider_plan())) {
        return pp_error_set(PP_E_JIT_STATE, "This launch's JIT pool was laid out for the layout "
                                            "suite; relaunch the app before a session.");
    }
#endif
    if (!pp_jit_state_is_ready()) {
        return pp_error_set(PP_E_JIT_NOT_READY, "pp_session_start needs the JIT state ready.");
    }
    pp_status_t status = check_session_config(config);
    if (status != PP_OK) {
        return status;
    }
    pp_wine_runtime_t runtime;
    if (!pp_wine_find_runtime(config->runtime_folder, &runtime)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_session_start needs a runtime folder that holds %s, or whose "
                            "neighbor folder %s holds %s.",
                            PP_WINE_INSTALL_LIBRARY_PATH, PP_WINE_FRAMEWORKS_FOLDER,
                            PP_WINE_FRAMEWORK_LIBRARY);
    }

    (void)pthread_mutex_lock(&s_session.mutex);
    if (s_session.state != PP_SESSION_NONE) {
        (void)pthread_mutex_unlock(&s_session.mutex);
        return pp_error_set(PP_E_SESSION_EXISTS, "A session has already run in this launch; "
                                                 "another one needs a relaunch of the app.");
    }
    // From here on the session counts as having run, whatever happens.
    s_session.state = PP_SESSION_STARTING;
    pp_steam_token_close();
    (void)pthread_mutex_unlock(&s_session.mutex);

    // What the session reports to Windows as physical memory follows the limit of this moment.
    pp_governor_fix_physical_memory();

#ifdef PANEPORT_STDERR_CAPTURE
    // Wine reads descriptor 2 once, when the runtime initialises, and prints the reasons for a
    // process's end to it alone: the framework captures it before the runtime loads. A failure
    // costs the diagnostics only. The device's test flavor takes every line, for a run with more
    // of Wine's debug channels, and what ships keeps the first and the last.
#ifdef PANEPORT_STDERR_UNBOUNDED
    (void)pp_stderr_capture_start(NULL);
#else
    static const pp_stderr_bound_t k_bound = {
        .first_lines = PP_STDERR_FIRST_LINES,
        .last_lines = PP_STDERR_LAST_LINES,
    };
    (void)pp_stderr_capture_start(&k_bound);
#endif
#endif

    // The runtime stays loaded until the process ends: its threads and state outlive the session.
    void *library = dlopen(runtime.library, RTLD_NOW | RTLD_LOCAL);
    if (library == NULL) {
        // dlerror names the path, which the host never logs.
        return fail_started_session(pp_error_set(PP_E_IO, "The Wine runtime could not be loaded."));
    }
    wine_paneport_session_start_t start = NULL;
    wine_paneport_session_stop_t stop = NULL;
    wine_paneport_process_launch_t launch = NULL;
    wine_paneport_process_terminate_t terminate = NULL;
    wine_paneport_process_query_t query = NULL;
    if (!find_entry(library, WINE_PANEPORT_SESSION_START, (void *)&start, sizeof start) ||
        !find_entry(library, WINE_PANEPORT_SESSION_STOP, (void *)&stop, sizeof stop) ||
        !find_entry(library, WINE_PANEPORT_PROCESS_LAUNCH, (void *)&launch, sizeof launch) ||
        !find_entry(library, WINE_PANEPORT_PROCESS_TERMINATE, (void *)&terminate,
                    sizeof terminate) ||
        !find_entry(library, WINE_PANEPORT_PROCESS_QUERY, (void *)&query, sizeof query) ||
        start == NULL) {
        return fail_started_session(PP_E_IO);
    }
    // Once per launch, since a launch runs one session: the host's image, found by its own
    // state, and the runtime's, by its start entry point.
#ifdef PANEPORT_FAULT_TRAIL
    pp_fault_report_session_started();
#endif
    log_image("the host", (const void *)&s_session);
    log_image("the Wine runtime", dlsym(library, WINE_PANEPORT_SESSION_START));
#ifdef PANEPORT_FAULT_TRAIL
    // The pool is ready before a session starts; its regions place the addresses of the lines of
    // guest faults, and of Wine's own stderr.
    pp_jit_pool_report();
#endif
    (void)pthread_mutex_lock(&s_session.mutex);
    s_session.library = library;
    s_session.stop = stop;
    s_session.launch = launch;
    s_session.terminate = terminate;
    s_session.query = query;
    (void)pthread_mutex_unlock(&s_session.mutex);

    // The range that pp_init reserved at the preferred base of an EXE goes to the fork, which
    // keeps it for the session's main image; a list without it is empty. The fork reads the
    // end of the address space from the system and takes its default budget for the
    // session's window of addresses, unless a test set them.
    struct wine_paneport_reservation reservations[2] = {{0U, 0U}, {0U, 0U}};
    (void)pp_address_space_reservation(&reservations[0].address, &reservations[0].size);
    uint64_t address_limit = 0U;
    uint64_t address_budget = 0U;
#ifdef PANEPORT_TEST_BUILD
    pp_address_space_session_limits(&address_limit, &address_budget);
#endif
    // The environment that the fork applies, valid until the call returns.
    static char environment[PP_ENVIRONMENT_BUFFER];
    build_environment(config->environment, PP_APPENDED_TEXT(config, shader_cache_folder),
                      environment);
    const struct wine_paneport_session session = {
        .struct_size = (uint32_t)sizeof(struct wine_paneport_session),
        .architecture = config->architecture == PP_ARCHITECTURE_I686 ? WINE_PANEPORT_ARCH_I386
                                                                     : WINE_PANEPORT_ARCH_X86_64,
        .prefix_folder = config->prefix_folder,
        .environment = environment,
        .address_limit = address_limit,
        .address_budget = address_budget,
        .reservations = reservations,
        .layout = runtime.framework_layout ? WINE_PANEPORT_LAYOUT_FRAMEWORKS
                                           : WINE_PANEPORT_LAYOUT_INSTALL,
        .pe_folder = runtime.framework_layout ? runtime.pe_folder : NULL,
        .unix_folder = runtime.framework_layout ? runtime.unix_folder : NULL,
        .nls_folder = runtime.framework_layout ? runtime.nls_folder : NULL,
        .install_folder = PP_APPENDED_TEXT(config, install_folder),
        .blocked_programs = PP_APPENDED_TEXT(config, blocked_programs),
        .helper_programs = PP_APPENDED_TEXT(config, helper_programs),
        .title_share = PP_APPENDED_NUMBER(config, title_share),
        .program_share = PP_APPENDED_NUMBER(config, program_share),
        .helper_share = PP_APPENDED_NUMBER(config, helper_share),
    };
    // The host's uncaught-exception handler is set again here if another replaced it since
    // pp_init, after the runtime's library and its initializers have loaded and before the fork
    // starts the threads that it marks (C-0005 section 4). It is the only repair.
    pp_uncaught_guard_refresh();
    const int32_t started = start(&k_bridge, &session);
    if (started != PP_WINE_OK) {
        return fail_started_session(pp_error_set(
            started < 0 ? started : PP_E_SYSTEM,
            "The Wine runtime refused to start the session (%d); its log says why.", started));
    }

#ifdef PANEPORT_TEST_BUILD
    (void)pthread_mutex_lock(&s_session.mutex);
    const pp_session_hook_t hook = s_started_hook;
    void *const hook_argument = s_started_hook_argument;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (hook != NULL) {
        hook(hook_argument);
    }
    // Test builds run the ownership check (C-0005 section 4): the runtime left the dispatcher's six
    // handlers in place, and the runtime's signals and exception ports as pp_init found them. The
    // check's message names the first comparison that failed.
    status = pp_signals_check_ownership(NULL);
    if (status != PP_OK) {
        (void)pp_log(PP_LOG_ERROR, "The Wine session failed its check of the signal dispatcher.");
        return fail_started_session(status);
    }
#endif

    (void)pthread_mutex_lock(&s_session.mutex);
    if (s_session.state == PP_SESSION_STARTING) {
        s_session.state = PP_SESSION_RUNNING;
    }
    (void)pthread_cond_broadcast(&s_session.changed);
    (void)pthread_mutex_unlock(&s_session.mutex);
    (void)pp_log(PP_LOG_INFO, "The Wine session started.");
    return PP_OK;
}

PP_EXPORT pp_status_t pp_session_start(const pp_session_config_t *config) {
    pp_error_clear();
    pp_status_t status = pp_host_check_main_call("pp_session_start");
    if (status == PP_OK) {
        status = start_session(config);
    }
    // Whatever the reason of a failure, no token waits for a session that did not come: a later
    // session of this process may be another game's. The app sets the token again when it tries
    // again. A session that has begun keeps its token when another start is refused, and
    // mark_session_ended has zeroed the token of one that began and failed.
    if (status != PP_OK) {
        pp_steam_token_start_failed();
    }
    return status;
}

bool pp_session_is_active(void) {
    (void)pthread_mutex_lock(&s_session.mutex);
    const int state = s_session.state;
    // A launch still inside the runtime posts the program's end and the session's once it
    // returns, also after the session's stop.
    const bool launching = s_session.launched.launching;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (launching) {
        return true;
    }
    switch (state) {
    case PP_SESSION_STARTING:
    case PP_SESSION_RUNNING:
    case PP_SESSION_ENDING:
    case PP_SESSION_STOPPING:
        return true;
    default:
        return false;
    }
}

// Returns whether the end of a session has nothing of the launched program to wait for any more:
// not the runtime's report of its end, not a launch still inside the runtime, which holds the
// program's process-exited event, and not the end of its output, which comes once the runtime
// closed its copies of the pipes' write ends, with the program. Once a program of the session has
// started another one, a copy can stay open for ever, so the output is not waited for. The caller
// holds the mutex.
static bool launched_program_is_done(void) {
    const launched_program_t *launched = &s_session.launched;
    if (launched->record == NULL) {
        return true;
    }
    if (launched->record->state != PP_PROCESS_EXITED || launched->launching) {
        return false;
    }
    if (launched->output == NULL || s_session.has_children) {
        return true;
    }
    return launched->output_done;
}

// Ends a session that its stop ended or that ended by itself: joins the threads that the host
// created for it, waits a while until the launched program is done, stops a reader whose pipes
// stay open, and reports the ends that were still to come. A launch that is still inside the
// runtime once the wait is over reports them when it returns. The main thread.
static void finish_session(void) {
    join_session_threads();

    (void)pthread_mutex_lock(&s_session.mutex);
    mark_session_ended();
    const struct timespec until = deadline_after(stop_wait_milliseconds());
    while (!launched_program_is_done()) {
        if (pthread_cond_timedwait(&s_session.changed, &s_session.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
    // The reader is this thread's from here on, which joins it.
    pp_guest_output_t *const output = s_session.launched.output;
    s_session.launched.output = NULL;
    bool reader_waits = false;
    if (output != NULL && !s_session.launched.output_done) {
        reader_waits = true;
    }
    const bool has_children = s_session.has_children;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (reader_waits) {
        // A copy of a write end stays open in the runtime: the reader takes what the pipes hold
        // and ends, so that the join below is bounded too.
        if (!has_children) {
            (void)pp_log(PP_LOG_WARNING, "The output of the Wine runtime's process did not end "
                                         "with the session, so its reader was stopped.");
        }
        pp_guest_output_wake(output);
    }
    pp_guest_output_join(output);
    end_stderr_capture();

    (void)pthread_mutex_lock(&s_session.mutex);
    // No reader queues a line any more, and the runtime reports no end any more: a process that it
    // never reported as ended counts as one that the stop terminated.
    s_session.launched.output_done = true;
    end_unreported_processes();
    report_when_ready();
    report_session_ended(PP_OK);
    (void)pthread_cond_broadcast(&s_session.changed);
    (void)pthread_mutex_unlock(&s_session.mutex);
}

// Has the runtime begin to end the session, which it does without waiting for anything. A second
// call changes nothing, and nor does one after the session's end. Called without the mutex.
static void stop_runtime(wine_paneport_session_stop_t stop) {
    if (stop != NULL && stop() != PP_WINE_OK) {
        (void)pp_log(PP_LOG_WARNING, "The Wine runtime reported a problem while it stopped.");
    }
}

PP_EXPORT pp_status_t pp_session_begin_stop(void) {
    pp_error_clear();
    (void)pthread_mutex_lock(&s_session.mutex);
    const int state = s_session.state;
    if (state == PP_SESSION_RUNNING) {
        s_session.state = PP_SESSION_ENDING;
    }
    const wine_paneport_session_stop_t stop = s_session.stop;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (state == PP_SESSION_NONE) {
        return pp_error_set(PP_E_NO_SESSION, "pp_session_begin_stop needs a session that started.");
    }
    if (state == PP_SESSION_STARTING) {
        return pp_error_set(PP_E_BUSY, "pp_session_begin_stop cannot end a session that is still "
                                       "starting; call it once pp_session_start returned.");
    }
    if (state == PP_SESSION_RUNNING) {
        (void)pp_log(PP_LOG_INFO, "The Wine session begins to end.");
        stop_runtime(stop);
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_session_stop(void) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_session_stop");
    if (status != PP_OK) {
        return status;
    }
    (void)pthread_mutex_lock(&s_session.mutex);
    const int state = s_session.state;
    bool stops = false;
    if (state == PP_SESSION_RUNNING || state == PP_SESSION_ENDING) {
        stops = true;
        s_session.state = PP_SESSION_STOPPING;
    }
    const wine_paneport_session_stop_t stop = s_session.stop;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (state == PP_SESSION_NONE) {
        return pp_error_set(PP_E_NO_SESSION, "pp_session_stop needs a session that started.");
    }

    if (stops) {
        // Also after pp_session_begin_stop, whose own call may still be on its way on another
        // thread: the wait below then depends on no thread but the runtime's.
        stop_runtime(stop);
    }
    finish_session();
    if (stops) {
        (void)pp_log(PP_LOG_INFO, "The Wine session stopped.");
    }
    return PP_OK;
}

void pp_session_collect(void) {
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool ended = s_session.state == PP_SESSION_ENDED;
    (void)pthread_mutex_unlock(&s_session.mutex);
    // After pp_session_stop, finish_session finds nothing left to do.
    if (ended) {
        finish_session();
    }
}

// --- The processes ----------------------------------------------------------------------------

// Opens a pipe whose ends do not reach a program that the host starts.
static bool open_pipe(int ends[2]) {
    if (pipe(ends) != 0) {
        return false;
    }
    if (fcntl(ends[0], F_SETFD, FD_CLOEXEC) != 0 || fcntl(ends[1], F_SETFD, FD_CLOEXEC) != 0) {
        (void)close(ends[0]);
        (void)close(ends[1]);
        return false;
    }
    return true;
}

static void close_if_open(int fd) {
    if (fd >= 0) {
        (void)close(fd);
    }
}

// Waits until the launched program left its start, or until the wait ends. The caller holds the
// mutex.
static void wait_for_start(void) {
    const struct timespec until = deadline_after(launch_wait_milliseconds());
    while (s_session.launched.record->state == PP_PROCESS_STARTING) {
        if (pthread_cond_timedwait(&s_session.changed, &s_session.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
}

// Marks the launched program as one that never started: the runtime refused it. without_reader
// says that no reader of its output runs, so the exit event need not wait for one.
static void refuse_process(uint64_t handle, bool without_reader) {
    if (without_reader) {
        (void)pthread_mutex_lock(&s_session.mutex);
        s_session.launched.output_done = true;
        // A session that ended meanwhile has counted the program as ended, and its events wait for
        // the output, which never comes.
        report_when_ready();
        (void)pthread_mutex_unlock(&s_session.mutex);
    }
    bridge_process_exited(handle, 1U);
}

// Opens the pipes of a launch that captures the program's output and starts their reader, which
// takes their read ends. On a failure it marks the process as refused and returns the error.
static pp_status_t start_capture(uint64_t handle, int output_pipe[2], int errors_pipe[2],
                                 pp_guest_output_t **output) {
    if (!open_pipe(output_pipe)) {
        refuse_process(handle, true);
        return pp_error_set(PP_E_SYSTEM, "The pipes for the program's output could not open.");
    }
    if (!open_pipe(errors_pipe)) {
        close_if_open(output_pipe[0]);
        close_if_open(output_pipe[1]);
        refuse_process(handle, true);
        return pp_error_set(PP_E_SYSTEM, "The pipes for the program's output could not open.");
    }
    static const pp_guest_output_reports_t k_reports = {
        .on_drained = output_drained,
        .on_end = output_ended,
    };
    const pp_status_t status =
        pp_guest_output_start(output_pipe[0], errors_pipe[0], handle, &k_reports, output);
    if (status != PP_OK) {
        close_if_open(output_pipe[1]);
        close_if_open(errors_pipe[1]);
        refuse_process(handle, true);
        return pp_error_set(status, "The reader of the program's output could not start.");
    }
    return PP_OK;
}

// Runs the launch hook of the test builds. Nothing in the shipped builds.
static void run_launch_hook(void) {
#ifdef PANEPORT_TEST_BUILD
    (void)pthread_mutex_lock(&s_session.mutex);
    const pp_session_hook_t hook = s_launch_hook;
    void *const hook_argument = s_launch_hook_argument;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (hook != NULL) {
        hook(hook_argument);
    }
#endif
}

// Hands the launch's reader, or none, to the session while it still runs, and
// returns whether it does. The stop may have begun while the pipes and the reader were set up,
// and then it took no reader: the launch ends its process itself, before the runtime hears of it,
// so that no reader outlives the stop and no program starts in a session that stopped.
static bool keep_reader(pp_guest_output_t *output) {
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool running = s_session.state == PP_SESSION_RUNNING;
    if (running) {
        s_session.launched.output = output;
    }
    (void)pthread_mutex_unlock(&s_session.mutex);
    return running;
}

// What the launched program is to the session, a title's program when the caller's struct ends
// before the member.
static uint32_t kind_of(const pp_process_config_t *config) {
    if (config->struct_size < offsetof(pp_process_config_t, kind) + sizeof config->kind) {
        return PP_PROGRAM_TITLE;
    }
    return config->kind;
}

// The working folder of the caller's configuration, NULL when the caller's struct is too small to
// hold the member.
static const char *working_folder_of(const pp_process_config_t *config) {
    const size_t end =
        offsetof(pp_process_config_t, working_folder) + sizeof config->working_folder;
    return config->struct_size >= end ? config->working_folder : NULL;
}

// Checks the length of the folder that holds the program, in which it starts without a
// working_folder.
static pp_status_t check_own_folder(const pp_process_config_t *config) {
    size_t folder = 0U;
    for (size_t index = 0U; config->program[index] != '\0'; index++) {
        if (config->program[index] == '/' || config->program[index] == '\\') {
            folder = index;
        }
    }
    // Without a program_folder the program names its drive itself, as in "C:\".
    const size_t drive = config->program_folder == NULL ? 3U : 0U;
    if (utf16_length(config->program, folder) > PP_WORKING_FOLDER_MAX + drive) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a program in a folder with a shorter path.");
    }
    return PP_OK;
}

// Checks the folders of a launch: that of the program's files and the one that it starts in.
static pp_status_t check_launch_folders(const pp_process_config_t *config) {
    if (config->program_folder != NULL) {
        const pp_status_t status =
            check_folder("pp_process_launch", "program_folder", config->program_folder);
        if (status != PP_OK) {
            return status;
        }
    }
    const char *const working_folder = working_folder_of(config);
    return working_folder == NULL ? check_own_folder(config)
                                  : check_working_folder(config->program_folder, working_folder);
}

// Checks every member of the configuration of pp_process_launch.
static pp_status_t check_process_config(const pp_process_config_t *config) {
    if (config->struct_size < offsetof(pp_process_config_t, working_folder)) {
        return pp_error_set(
            PP_E_INVALID_ARGUMENT, "pp_process_launch needs a struct_size of at least %zu, not %u.",
            offsetof(pp_process_config_t, working_folder), (unsigned)config->struct_size);
    }
    if (config->capture_output > 1U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_process_launch needs 0 or 1 in "
                                                   "capture_output.");
    }
    if (kind_of(config) != PP_PROGRAM_TITLE && kind_of(config) != PP_PROGRAM_DOCK_HOST) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs PP_PROGRAM_TITLE or PP_PROGRAM_DOCK_HOST in "
                            "kind, not %u.",
                            (unsigned)kind_of(config));
    }
    if (config->struct_size >= offsetof(pp_process_config_t, reserved) + sizeof config->reserved &&
        config->reserved != 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_process_launch needs 0 in reserved.");
    }
    if (config->program == NULL || config->program[0] == '\0' ||
        strnlen(config->program, PATH_MAX) >= PATH_MAX) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a program shorter than %d bytes.", PATH_MAX);
    }
    const pp_status_t status = check_launch_folders(config);
    if (status != PP_OK) {
        return status;
    }
    return check_block("pp_process_launch", "arguments", config->arguments, PP_ARGUMENTS_MAX,
                       false);
}

// Fails a launch whose process's start failed the ownership check of the test builds, which found
// it when the runtime reported the start and failed the session then: the process ends with exit
// code 1, unless it had already ended with its own.
static pp_status_t fail_start_check(uint64_t handle, int32_t replaced) {
    (void)pp_log(PP_LOG_ERROR, "The Windows process failed the check of the signal dispatcher.");
    // A process that has already ended is not terminated again (pp_process_terminate).
    (void)pp_process_terminate(handle, 1U);
    return pp_error_set(PP_E_SYSTEM,
                        "The process's start failed the ownership check of the signal dispatcher "
                        "at: %s. The session fails; the process ends with exit code 1, unless it "
                        "had already ended with its own.",
                        pp_signals_comparison_name(replaced));
}

PP_EXPORT pp_status_t pp_process_launch(const pp_process_config_t *config, uint64_t *process) {
    pp_error_clear();
    if (config == NULL || process == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_launch needs a configuration and an output.");
    }
    pp_status_t status = check_process_config(config);
    if (status != PP_OK) {
        return status;
    }

    (void)pthread_mutex_lock(&s_session.mutex);
    if (s_session.state != PP_SESSION_RUNNING) {
        (void)pthread_mutex_unlock(&s_session.mutex);
        return pp_error_set(PP_E_NO_SESSION, "pp_process_launch needs a running session.");
    }
    if (s_session.launched.record != NULL) {
        (void)pthread_mutex_unlock(&s_session.mutex);
        return pp_error_set(PP_E_UNSUPPORTED,
                            "The host launches one program in a session, and this one has had it.");
    }
    // The session's first process, for which the empty table has room, gets handle 1.
    pp_process_record_t *const record =
        pp_process_table_add(&s_session.processes, 0U, kind_of(config));
    const uint64_t handle = record->handle;
    s_session.launched = (launched_program_t){
        .record = record,
        // Without a reader there is no output to wait for before the exit event.
        .output_done = config->capture_output == 0U,
    };
    const wine_paneport_process_launch_t launch = s_session.launch;
    (void)pthread_mutex_unlock(&s_session.mutex);
    *process = handle;

    int output_pipe[2] = {-1, -1};
    int errors_pipe[2] = {-1, -1};
    pp_guest_output_t *output = NULL;
    if (config->capture_output == 1U) {
        status = start_capture(handle, output_pipe, errors_pipe, &output);
        if (status != PP_OK) {
            return status;
        }
    }
    run_launch_hook();
    if (!keep_reader(output)) {
        close_if_open(output_pipe[1]);
        close_if_open(errors_pipe[1]);
        // The reader sees the end of both pipes at once, since nothing else holds their ends.
        pp_guest_output_join(output);
        refuse_process(handle, false);
        return pp_error_set(PP_E_NO_SESSION,
                            "The session stopped while pp_process_launch started the program.");
    }

    const struct wine_paneport_launch request = {
        .struct_size = (uint32_t)sizeof(struct wine_paneport_launch),
        .stdin_fd = -1,
        .stdout_fd = output_pipe[1],
        .stderr_fd = errors_pipe[1],
        .process = handle,
        .program_folder = config->program_folder,
        .program = config->program,
        .arguments = config->arguments,
        .working_folder = working_folder_of(config),
        .kind = kind_of(config),
    };
    // The exit event waits while the runtime's launch runs. A runtime that refuses the launch may
    // report an end of the process first, with an exit code of its own, as the fork's server does
    // when the process's first thread could not be created; the refused process counts as ended
    // with exit code 1 whatever it reported (paneport/session.h). From here until its wait for the
    // start ends, the launch fails for a start that fails the check.
    (void)pthread_mutex_lock(&s_session.mutex);
    s_session.launched.launching = true;
    s_session.launched.start_awaited = true;
    (void)pthread_mutex_unlock(&s_session.mutex);
    const int32_t launched = launch(&request);
    // The runtime duplicated what it keeps; the reader sees the end once the process closes them.
    close_if_open(output_pipe[1]);
    close_if_open(errors_pipe[1]);
    (void)pthread_mutex_lock(&s_session.mutex);
    s_session.launched.launching = false;
    if (launched != PP_WINE_OK) {
        s_session.launched.start_awaited = false;
        record->state = PP_PROCESS_EXITED;
        record->exit_code = 1U;
    }
    report_when_ready();
    (void)pthread_cond_broadcast(&s_session.changed);
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (launched != PP_WINE_OK) {
        // The reader, if any, sees the end of both pipes now and ends by itself.
        return pp_error_set(launched < 0 ? launched : PP_E_SYSTEM,
                            "The Wine runtime refused to launch the program (%d); its log says "
                            "why.",
                            launched);
    }

    (void)pthread_mutex_lock(&s_session.mutex);
    wait_for_start();
    // A start reported from now on ends its process itself when it fails the check.
    s_session.launched.start_awaited = false;
    const uint64_t waited = launch_wait_milliseconds();
    const uint32_t state = record->state;
    const bool started = record->started;
    const uint32_t exit_code = record->exit_code;
    const bool start_check_failed = s_session.launched.start_check_failed;
    const int32_t replaced = s_session.launched.replaced_signal;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (state == PP_PROCESS_STARTING) {
        return pp_error_set(PP_E_SYSTEM, "The program did not finish its start within %llu ms.",
                            (unsigned long long)waited);
    }
    // A program that started may have ended already; only one that never started failed.
    if (!started) {
        return pp_error_set(PP_E_SYSTEM,
                            "The program ended before it finished its start, with exit code "
                            "0x%x.",
                            (unsigned)exit_code);
    }
    if (start_check_failed) {
        return fail_start_check(handle, replaced);
    }
    return PP_OK;
}

// Copies the record of the process that the handle names, and returns whether there is one. The
// caller holds the mutex.
static bool read_record(uint64_t process, pp_process_record_t *copy) {
    const pp_process_record_t *record = pp_process_table_find(&s_session.processes, process);
    if (record == NULL) {
        return false;
    }
    *copy = *record;
    return true;
}

static pp_status_t refuse_handle(void) {
    return pp_error_set(PP_E_INVALID_ARGUMENT, "The handle names no process of this launch, or "
                                               "one that ended too long ago.");
}

PP_EXPORT pp_status_t pp_process_get_state(uint64_t process, pp_process_state_t *state) {
    pp_error_clear();
    if (state == NULL || state->struct_size < 2U * sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_process_get_state needs a state with a struct_size of at least 8.");
    }
    pp_process_record_t record;
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool known = read_record(process, &record);
    const wine_paneport_process_query_t query = s_session.query;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (!known) {
        return refuse_handle();
    }
    uint32_t current = record.state;
    uint32_t exit_code = record.exit_code;
    // Until the host recorded the process's end, the runtime may know more, such as an end whose
    // report is still on its way; once the host recorded it, the record answers.
    if (current != PP_PROCESS_EXITED && query != NULL) {
        struct wine_paneport_process_state reported = {
            .struct_size = (uint32_t)sizeof(struct wine_paneport_process_state),
        };
        // The runtime answers only for a process that its server knows.
        if (query(process, &reported) == PP_WINE_OK && reported.state >= PP_PROCESS_STARTING &&
            reported.state <= PP_PROCESS_EXITED) {
            current = reported.state;
            exit_code = current == PP_PROCESS_EXITED ? reported.exit_code : 0U;
        }
    }
    state->state = current;
    if (state->struct_size >= offsetof(pp_process_state_t, exit_code) + sizeof state->exit_code) {
        state->exit_code = exit_code;
    }
    return PP_OK;
}

// Whether the host's record says that a process has ended. One that is gone belonged to a process
// that ended too.
static bool has_ended(uint64_t process) {
    pp_process_record_t record;
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool known = read_record(process, &record);
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (!known) {
        return true;
    }
    return record.state == PP_PROCESS_EXITED;
}

// Asks the runtime to end a process, and for a moment again while the runtime does not know it:
// the host makes a process's record before the runtime has the handle. Called without the mutex,
// because the runtime's terminate may wait for a lock of its own.
static int32_t ask_for_end(wine_paneport_process_terminate_t terminate, uint64_t process,
                           uint32_t exit_code) {
    const struct timespec pause = {.tv_sec = 0, .tv_nsec = 1000000L};
    int32_t status = terminate(process, exit_code);
    for (uint32_t tries = 1U; tries < PP_TERMINATE_TRIES; tries++) {
        if (status != PP_WINE_E_INVALID_ARGUMENT || has_ended(process)) {
            break;
        }
        (void)nanosleep(&pause, NULL);
        status = terminate(process, exit_code);
    }
    return status;
}

PP_EXPORT pp_status_t pp_process_terminate(uint64_t process, uint32_t exit_code) {
    pp_error_clear();
    pp_process_record_t record;
    (void)pthread_mutex_lock(&s_session.mutex);
    const bool known = read_record(process, &record);
    const wine_paneport_process_terminate_t terminate = s_session.terminate;
    (void)pthread_mutex_unlock(&s_session.mutex);
    if (!known) {
        return refuse_handle();
    }
    if (record.state == PP_PROCESS_EXITED || terminate == NULL) {
        return PP_OK;
    }
    const int32_t status = ask_for_end(terminate, process, exit_code);
    // The runtime also refuses a process that has ended since the look at its record above.
    if (status != PP_WINE_OK && !has_ended(process)) {
        return pp_error_set(PP_E_SYSTEM, "The Wine runtime refused to terminate the process (%d).",
                            status);
    }
    return PP_OK;
}
