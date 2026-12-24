// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A fake of the Wine fork's Unix library for the session tests (test_session.c): a module that
// exports the five entry points of the fork's header include/wine/paneport.h and plays a
// session through the bridge as the fork does, with a "wineserver" thread that the host creates
// and a process thread that writes scripted output in odd chunks. Its query reports what it
// recorded of its process, as the fork's does. FAKE_FORK_MODE in the session's environment
// chooses what it does:
//
//   normal         the process starts, writes its output and ends with exit code 3, and the
//                  server thread ends after it, which ends the session
//   wait           the process starts and waits until it is terminated or the session stops
//   refuse         the session start fails, and prints FAKE_FORK_REFUSAL_LINE to descriptor 2
//   crashed        as normal, but the process prints FAKE_FORK_CRASH_LINE to descriptor 2 before
//                  its end and ends with exit code FAKE_FORK_CRASH_EXIT_CODE, as Wine ends a
//                  process whose exception nothing handled
//   sigsegv        the session start installs a SIGSEGV handler of its own
//   sigusr1        the session start installs a SIGUSR1 handler of its own, which only the
//                  ownership check of section 4 of C-0005 sees
//   launch_sigusr1 as launch_sigsegv, but the process's start installs a SIGUSR1 handler
//   launch_refuse  the launch fails
//   fail_start     the process ends before it finishes its start
//   query_exited   as wait, but the query reports the process as ended, with exit code
//                  FAKE_FORK_QUERY_EXIT_CODE, which the bridge never reports
//   silent_exit    as wait, but the process ends without reporting its end through the bridge
//   launch_sigsegv as wait, but the process's start installs a SIGSEGV handler of its own, as
//                  Wine's signal_init_process does upstream
//   launch_refuse_keep
//                  the launch keeps copies of the pipes' write ends and fails, so that the
//                  host's reader of the output never sees their end
//   launch_refuse_reported
//                  the launch reports the end of the process with exit code 0 and then fails, as
//                  the fork's server may report the end of a process whose first thread could not
//                  be created before the launch returns
//   quick          as normal, but the launch returns only once the process started and ended
//   quick_sigsegv  as quick, but the process's start installs a SIGSEGV handler of its own, as in
//                  launch_sigsegv
//   flood          as normal, but the process writes FAKE_FORK_FLOOD_LINES lines and the runtime
//                  logs as many, faster than the host's log callback takes them
//   late_output    the process reports its end, then writes FAKE_FORK_LATE_LINE and closes its
//                  handles, as a process that the fork's server terminates may
//   kept_output    as normal, but a copy of the output's write end stays open after the process
//                  ended, so that the host's reader of the output never sees its end
//   five_threads   the session start has the host create four threads, and a fifth refused
//   late_thread    the session's stop asks the bridge for one more thread, as a fork might while
//                  the host stops its session
//   never_started  the process never reports its start, and waits until it is terminated or the
//                  session stops
//   launch_hold_reported
//                  as launch_refuse_reported, but the launch returns only once the test opened
//                  the fake's gate, as a launch thread that the system deschedules after the
//                  server's report would
//   late_sigsegv   the process reports its start only once the test opened the fake's gate, and
//                  then as in launch_sigsegv: its start installs a SIGSEGV handler of its own, and
//                  it waits until it is terminated or the session stops
//   launcher       as wait, but the session goes on when the launched process has ended, as it does
//                  after a launcher that started another program (S8.1.4). The test registers,
//                  starts and ends the other processes through the functions below, and the
//                  session ends with its stop or fake_fork_end_session. The server then reports
//                  the end of the processes that still run, and which were left behind. A copy of
//                  the output's write end stays open until fake_fork_close_output, as one does that
//                  another process inherited
//   launcher_silent
//                  as launcher, but only the query knows of the other processes' ends, which the
//                  bridge never reports
//   late_process   as launcher, but the session's stop asks the bridge for one more process, as a
//                  program might start one while the host stops its session
//   dock_host      as launcher, but the launched process asked for the time to sign off: when the
//                  session begins to end, the server ends the other processes first, and the
//                  launched one ends by itself, with exit code FAKE_FORK_SIGN_OFF_EXIT_CODE, once
//                  the test opened the fake's gate
//
// fake_fork_bridge_ok reports whether the bridge it received is complete,
// fake_fork_server_stack_kib the stack of the server's thread, fake_fork_server_qos and
// fake_fork_guest_qos the classes of service that the system reports for the server's thread and
// for the process's first thread, which marked itself (S6.6.4), fake_fork_launches how often the
// host called its launch and fake_fork_stops how often its stop, fake_fork_other_process plays a
// second process, which the host did not launch (S8.1.2), and fake_fork_late_thread_status what the
// bridge's start_thread returned during the stop of the mode late_thread, 1 until then.
// fake_fork_reached_gate waits up to a minute until the fake waits at its gate, and
// fake_fork_open_gate opens the gate. Its terminate refuses a process that is not running.
// fake_fork_pool_copy gives the pool regions that the bridge listed at the session's start, and
// fake_fork_pool_argument_checks reports whether get_jit_pool checks its arguments.
// fake_fork_session_report tells which layout, architecture and folders the session named, and
// fake_fork_launch_report which folder the last launch named for the program's start.
// fake_fork_display_register sets the fake's display handler, fake_fork_display_report tells what
// the handler heard, and fake_fork_display_read reads the display through the bridge.
// fake_fork_audio_register sets the fake's audio handler, a fake output that stops and starts,
// and fake_fork_audio_report tells what it did.
// fake_fork_input_register sets the fake's input handler, and fake_fork_input_drain and
// fake_fork_input_gamepad call the bridge's drain_input and get_gamepad (M6.1).
// fake_fork_take_steam_token calls the bridge's take_steam_token (S8.2.4).
// fake_fork_register_process, _start_process, _end_process and _leave_process do what the fork does
// when a program starts another one, fake_fork_write_output and _close_output what a program does
// that inherited the output, and fake_fork_late_process_status says what register_process returned
// during the stop of the mode late_process, 1 until then. fake_fork_policy_report and
// fake_fork_launch_kind tell what the session and the launch said of the programs (S8.1.4).

#include <limits.h>
#include <pthread.h>
#include <pthread/qos.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#include "fake_wine_fork.h"
#include "fake_wine_fork_exports.h"
#include "paneport/wine_bridge.h"
#include "wine/paneport.h"

#define FAKE_EXPORT __attribute__((visibility("default")))

// How many processes besides the launched one, and how many that were left behind, the fake keeps
// at most, ended ones too.
enum { FAKE_PROCESSES = 512, FAKE_LEFT_BEHIND = 16 };

// A process that the bridge registered: its handle, and what the query reports of it.
typedef struct fake_process_t {
    uint64_t handle;
    uint32_t state;
    uint32_t exit_code;
} fake_process_t;

// The state of the fake: one session with one launched process at most, and in the modes of a
// launcher the other processes.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t changed;
    const pp_wine_bridge_t *bridge;
    // What the bridge's get_jit_pool returned at the session's start: its status, the regions and
    // their number as the bridge reported it.
    int32_t pool_status;
    pp_wine_jit_region_t pool[FAKE_FORK_POOL_CAPACITY];
    uint32_t pool_count;
    char mode[32];
    // What the session named of the runtime's folders, as fake_fork_session_report says.
    char folders[2048];
    // The working folder of the last launch, as fake_fork_launch_report says.
    char working_folder[PATH_MAX];
    // What the session's environment said of USER, as fake_fork_user_report says.
    char user[128];
    // What the session's environment said of the shader cache's two variables, as
    // fake_fork_shader_report says.
    char shader[PATH_MAX + 128];
    bool stop_server;
    bool process_running;
    bool terminate;
    uint32_t exit_code;
    uint64_t process;
    int output_fd;
    int errors_fd;
    // The copy of the output's write end that the mode kept_output never closes, and those of a
    // launcher until fake_fork_close_output.
    int kept_fd;
    // What the query reports: 0 before a launch, then a WINE_PANEPORT_PROCESS_ state, and the
    // exit code that the bridge reported.
    uint32_t query_state;
    uint32_t query_exit_code;
    int launches;
    int stops;
    // The stack size of the server's thread, as the thread itself reads it.
    size_t server_stack;
    // The class of service that the server's thread and the process's first thread read from the
    // system for themselves, as qos_class_t values; 0, QOS_CLASS_UNSPECIFIED, until a thread has
    // read it. The process's thread reads it after it marked itself, as the fork's threads do.
    unsigned server_qos;
    unsigned guest_qos;
    // What start_thread returned during the stop in the mode late_thread, 1 until then.
    int32_t late_thread_status;
    // The gate of the modes launch_hold_reported and late_sigsegv: whether the fake waits at it,
    // and whether the test opened it.
    bool at_gate;
    bool gate_open;
    // What the display handler heard, one entry for each call, as fake_fork_display_report says.
    char display_report[1024];
    // What the audio handler heard and read, one entry for each call, as fake_fork_audio_report
    // says.
    char audio_report[256];
    // The processes that the bridge registered, in that order, the handles that the server reports
    // as left behind at the session's end, and what register_process returned during the stop in
    // the mode late_process, 1 until then.
    fake_process_t processes[FAKE_PROCESSES];
    uint32_t process_count;
    uint64_t left_behind[FAKE_LEFT_BEHIND];
    uint32_t left_behind_count;
    int32_t late_process_status;
    // What the session said of the title's programs, as fake_fork_policy_report says, and what the
    // launch said of its own.
    char policy[2048];
    uint32_t launch_kind;
    // How many calls of process_terminate the fake still answers as fake_fork_refuse_ends has it,
    // and whether the process of the next one ends by itself first.
    uint32_t refused_ends;
    bool ends_first;
} s_fake = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .changed = PTHREAD_COND_INITIALIZER,
    .output_fd = -1,
    .errors_fd = -1,
    .kept_fd = -1,
    .late_thread_status = 1,
    .late_process_status = 1,
};

static void read_mode(const char *environment) {
    (void)snprintf(s_fake.mode, sizeof s_fake.mode, "%s", "normal");
    (void)snprintf(s_fake.user, sizeof s_fake.user, "count=0 value=-");
    (void)snprintf(s_fake.shader, sizeof s_fake.shader, "cache=0:- path=0:-");
    if (environment == NULL) {
        return;
    }
    // USER, which the fork's set_home_dir reads for the name of the user's profile folder.
    unsigned users = 0U;
    const char *user_value = "-";
    for (const char *entry = environment; *entry != '\0'; entry += strlen(entry) + 1U) {
        if (strncmp(entry, "USER=", 5U) == 0) {
            users++;
            user_value = entry + 5U;
        }
    }
    (void)snprintf(s_fake.user, sizeof s_fake.user, "count=%u value=%s", users, user_value);
    // DXMT_SHADER_CACHE and DXMT_SHADER_CACHE_PATH: how many entries of each, and the last value.
    unsigned caches = 0U;
    unsigned paths = 0U;
    const char *cache_value = "-";
    const char *path_value = "-";
    for (const char *entry = environment; *entry != '\0'; entry += strlen(entry) + 1U) {
        if (strncmp(entry, "DXMT_SHADER_CACHE=", 18U) == 0) {
            caches++;
            cache_value = entry + 18U;
        } else if (strncmp(entry, "DXMT_SHADER_CACHE_PATH=", 23U) == 0) {
            paths++;
            path_value = entry + 23U;
        }
    }
    (void)snprintf(s_fake.shader, sizeof s_fake.shader, "cache=%u:%s path=%u:%s", caches,
                   cache_value, paths, path_value);
    static const char k_name[] = "FAKE_FORK_MODE=";
    for (const char *entry = environment; *entry != '\0'; entry += strlen(entry) + 1U) {
        if (strncmp(entry, k_name, sizeof k_name - 1U) == 0) {
            const char *value = entry + sizeof k_name - 1U;
            if (strlen(value) < sizeof s_fake.mode) {
                (void)snprintf(s_fake.mode, sizeof s_fake.mode, "%s", value);
            }
        }
    }
}

// Appends the text to what the fake keeps of the session's policy, as far as there is room.
static void append_policy(const char *text) {
    const size_t length = strlen(s_fake.policy);
    (void)snprintf(s_fake.policy + length, sizeof s_fake.policy - length, "%s", text);
}

// Appends the name and the list's paths, each followed by a semicolon, or "-" for no list.
static void append_programs(const char *name, const char *programs) {
    append_policy(name);
    if (programs == NULL) {
        append_policy("-");
        return;
    }
    for (const char *program = programs; *program != '\0'; program += strlen(program) + 1U) {
        append_policy(program);
        append_policy(";");
    }
}

static bool mode_is(const char *mode) { return strcmp(s_fake.mode, mode) == 0; }

// Whether the session goes on after the launched process ended.
static bool is_launcher(void) {
    if (mode_is("launcher") || mode_is("launcher_silent") || mode_is("dock_host")) {
        return true;
    }
    return mode_is("late_process");
}

// Whether the process waits until it is terminated or the session stops.
static bool process_waits(void) {
    if (mode_is("wait") || mode_is("silent_exit") || mode_is("launch_sigsegv") ||
        mode_is("launch_sigusr1") || mode_is("late_sigsegv") || is_launcher()) {
        return true;
    }
    return mode_is("query_exited");
}

// Returns what the fake keeps of a process that the bridge registered, or NULL. The caller holds
// the mutex.
static fake_process_t *find_process(uint64_t handle) {
    for (uint32_t index = 0U; index < s_fake.process_count; index++) {
        if (s_fake.processes[index].handle == handle) {
            return &s_fake.processes[index];
        }
    }
    return NULL;
}

// Ends a process that the bridge registered, unless it ended already, and returns whether it did.
// The bridge hears of it except in the mode launcher_silent.
static bool end_process(uint64_t handle, uint32_t exit_code) {
    bool ends = false;
    (void)pthread_mutex_lock(&s_fake.mutex);
    fake_process_t *process = find_process(handle);
    if (process != NULL && process->state != WINE_PANEPORT_PROCESS_EXITED) {
        process->state = WINE_PANEPORT_PROCESS_EXITED;
        process->exit_code = exit_code;
        ends = true;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    if (ends && !mode_is("launcher_silent")) {
        s_fake.bridge->process_exited(handle, exit_code);
    }
    return ends;
}

// Records what the query reports, before the bridge hears of it, as the fork records it.
static void record_state(uint32_t state, uint32_t exit_code) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.query_state = state;
    s_fake.query_exit_code = exit_code;
    (void)pthread_mutex_unlock(&s_fake.mutex);
}

static void on_signal(int signal) { (void)signal; }

static void install_handler(int signal_number) {
    struct sigaction action;
    memset(&action, 0, sizeof action);
    action.sa_handler = on_signal;
    (void)sigemptyset(&action.sa_mask);
    (void)sigaction(signal_number, &action, NULL);
}

static void wait_for_stop(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (!s_fake.stop_server) {
        (void)pthread_cond_wait(&s_fake.changed, &s_fake.mutex);
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
}

// Waits at the gate until the test opens it, for up to a minute.
static void wait_at_gate(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.at_gate = true;
    (void)pthread_cond_broadcast(&s_fake.changed);
    while (!s_fake.gate_open) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
}

// Reads the calling thread's class of service from the system, as a qos_class_t value; always at
// least 1, so that a reading is told from none.
static unsigned read_own_qos(void) {
    qos_class_t system_class = QOS_CLASS_UNSPECIFIED;
    int relative_priority = 0;
    if (pthread_get_qos_class_np(pthread_self(), &system_class, &relative_priority) != 0) {
        return 1U;
    }
    return system_class == QOS_CLASS_UNSPECIFIED ? 1U : (unsigned)system_class;
}

// Ends the processes that the bridge registered and that still run.
static void end_other_processes(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const uint32_t count = s_fake.process_count;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    for (uint32_t index = 0U; index < count; index++) {
        (void)end_process(s_fake.processes[index].handle, FAKE_FORK_STOPPED_EXIT_CODE);
    }
}

// Ends a session of the modes of a launcher, as the fork's server and its reaper do: once the
// launched process has reported its own end, the server ends the processes that still run, and then
// the bridge hears which were left behind. A Dock host that signs off ends after the others.
static void end_launcher_session(void) {
    if (mode_is("dock_host")) {
        end_other_processes();
    }
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (s_fake.process_running) {
        (void)pthread_cond_wait(&s_fake.changed, &s_fake.mutex);
    }
    const uint32_t left_count = s_fake.left_behind_count;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    end_other_processes();
    for (uint32_t index = 0U; index < left_count; index++) {
        s_fake.bridge->process_left(s_fake.left_behind[index]);
    }
}

// The "wineserver": it records the stack and the class of service that the host gave its thread
// and waits for the stop.
static void run_server(void *argument) {
    (void)argument;
    const size_t stack = pthread_get_stacksize_np(pthread_self());
    const unsigned qos = read_own_qos();
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.server_stack = stack;
    s_fake.server_qos = qos;
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    wait_for_stop();
    if (is_launcher()) {
        end_launcher_session();
    }
}

// A further thread of the mode five_threads, which waits for the stop.
static void run_helper(void *argument) {
    (void)argument;
    wait_for_stop();
}

// Writes text in chunks of 1, 2, 3, 5, 8 and 13 bytes, over and over, so that lines, carriage
// returns and characters of several bytes are cut at every kind of place.
static void write_chunked(int fd, const char *text) {
    static const size_t k_sizes[] = {1U, 2U, 3U, 5U, 8U, 13U};
    size_t left = strlen(text);
    size_t round = 0U;
    while (left > 0U) {
        size_t size = k_sizes[round % (sizeof k_sizes / sizeof k_sizes[0])];
        if (size > left) {
            size = left;
        }
        const ssize_t written = write(fd, text, size);
        if (written <= 0) {
            return;
        }
        text += written;
        left -= (size_t)written;
        round++;
    }
}

// Writes the scripted output, or in the mode flood FAKE_FORK_FLOOD_LINES lines of output and as
// many lines of the runtime, as fast as the host takes them; in the mode late_output nothing yet.
static void write_output(const pp_wine_bridge_t *bridge) {
    if (mode_is("flood")) {
        for (uint32_t index = 0U; index < FAKE_FORK_FLOOD_LINES; index++) {
            if (s_fake.output_fd >= 0) {
                write_chunked(s_fake.output_fd, FAKE_FORK_FLOOD_TEXT "\n");
            }
            bridge->log(PP_WINE_LOG_INFO, FAKE_FORK_FLOOD_TEXT);
        }
        return;
    }
    if (mode_is("late_output")) {
        return;
    }
    if (s_fake.output_fd >= 0) {
        write_chunked(s_fake.output_fd, FAKE_FORK_OUTPUT);
    }
    if (s_fake.errors_fd >= 0) {
        write_chunked(s_fake.errors_fd, FAKE_FORK_ERRORS);
    }
}

// Prints to descriptor 2, as Wine's debug channels do.
static void print_line(const char *text) { (void)write(STDERR_FILENO, text, strlen(text)); }

static void close_handles(void) {
    if (s_fake.output_fd >= 0) {
        (void)close(s_fake.output_fd);
    }
    if (s_fake.errors_fd >= 0) {
        (void)close(s_fake.errors_fd);
    }
}

// Waits until the process is terminated or the session stops, and returns the exit code that the
// process then gets.
static uint32_t wait_until_ended(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (!s_fake.terminate && !s_fake.stop_server) {
        (void)pthread_cond_wait(&s_fake.changed, &s_fake.mutex);
    }
    const bool terminated = s_fake.terminate;
    const uint32_t exit_code = terminated ? s_fake.exit_code : FAKE_FORK_STOPPED_EXIT_CODE;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    if (!terminated && mode_is("dock_host")) {
        wait_at_gate();
        return FAKE_FORK_SIGN_OFF_EXIT_CODE;
    }
    return exit_code;
}

static void *run_process(void *argument) {
    (void)argument;
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    (void)bridge->mark_thread(PP_THREAD_MARK_GUEST);
    const unsigned qos = read_own_qos();
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.guest_qos = qos;
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    uint32_t exit_code = FAKE_FORK_EXIT_CODE;
    if (mode_is("fail_start")) {
        exit_code = FAKE_FORK_START_FAILURE;
    } else if (mode_is("never_started")) {
        // The start never ends, and the process is never reported as started.
        exit_code = wait_until_ended();
    } else {
        if (mode_is("late_sigsegv")) {
            // The start takes until the test opens the gate.
            wait_at_gate();
        }
        bridge->log(PP_WINE_LOG_INFO, "fake runtime: process started\nsecond runtime line");
        if (mode_is("launch_sigsegv") || mode_is("quick_sigsegv") || mode_is("late_sigsegv")) {
            install_handler(SIGSEGV);
        }
        if (mode_is("launch_sigusr1")) {
            install_handler(SIGUSR1);
        }
        record_state(WINE_PANEPORT_PROCESS_RUNNING, 0U);
        bridge->process_started(s_fake.process);
        if (process_waits()) {
            exit_code = wait_until_ended();
        } else {
            write_output(bridge);
        }
        if (mode_is("crashed")) {
            print_line(FAKE_FORK_CRASH_LINE "\n");
            exit_code = FAKE_FORK_CRASH_EXIT_CODE;
        }
    }
    if (mode_is("kept_output") && s_fake.output_fd >= 0) {
        // The copy stays open for the rest of the process.
        s_fake.kept_fd = dup(s_fake.output_fd);
    }
    // The process's handles go before it reports its end, as the fork closes them, except in the
    // mode late_output: the fork's server reports the end of a process that it terminates before
    // the process's threads closed theirs.
    if (!mode_is("late_output")) {
        close_handles();
    }
    (void)bridge->unmark_thread();
    if (!mode_is("silent_exit")) {
        record_state(WINE_PANEPORT_PROCESS_EXITED, exit_code);
        bridge->process_exited(s_fake.process, exit_code);
    }
    if (mode_is("late_output")) {
        if (s_fake.output_fd >= 0) {
            write_chunked(s_fake.output_fd, FAKE_FORK_LATE_LINE "\n");
        }
        close_handles();
    }
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.process_running = false;
    // The session's last process ended, so the server ends after it, as the fork's does. A
    // launcher's session goes on.
    if (!is_launcher()) {
        s_fake.stop_server = true;
    }
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return NULL;
}

FAKE_EXPORT int32_t __wine_paneport_session_start(const pp_wine_bridge_t *bridge,
                                                  const struct wine_paneport_session *session) {
    if (bridge == NULL || session == NULL || bridge->version < PP_WINE_BRIDGE_VERSION ||
        session->struct_size < sizeof(struct wine_paneport_session) ||
        (session->architecture != WINE_PANEPORT_ARCH_X86_64 &&
         session->architecture != WINE_PANEPORT_ARCH_I386)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    s_fake.bridge = bridge;
    read_mode(session->environment);
    (void)snprintf(s_fake.folders, sizeof s_fake.folders, "layout=%u arch=%u pe=%s unix=%s nls=%s",
                   (unsigned)session->layout, (unsigned)session->architecture,
                   session->pe_folder != NULL ? session->pe_folder : "-",
                   session->unix_folder != NULL ? session->unix_folder : "-",
                   session->nls_folder != NULL ? session->nls_folder : "-");
    append_policy("install=");
    append_policy(session->install_folder != NULL ? session->install_folder : "-");
    append_programs(" blocked=", session->blocked_programs);
    append_programs(" helpers=", session->helper_programs);
    char shares[64];
    (void)snprintf(shares, sizeof shares, " shares=%u/%u/%u", (unsigned)session->title_share,
                   (unsigned)session->program_share, (unsigned)session->helper_share);
    append_policy(shares);
    // The fork reads the pool once, at the session's start; the fake keeps what it got for the
    // test.
    s_fake.pool_status =
        bridge->get_jit_pool(s_fake.pool, FAKE_FORK_POOL_CAPACITY, &s_fake.pool_count);
    if (mode_is("refuse")) {
        bridge->log(PP_WINE_LOG_ERROR, "fake runtime: refusing the session");
        print_line(FAKE_FORK_REFUSAL_LINE "\n");
        return PP_WINE_E_SYSTEM;
    }
    if (mode_is("sigsegv")) {
        install_handler(SIGSEGV);
    } else if (mode_is("sigusr1")) {
        install_handler(SIGUSR1);
    }
    const int32_t status = bridge->start_thread("fake.wineserver", run_server, NULL);
    if (status != PP_WINE_OK || !mode_is("five_threads")) {
        return status;
    }
    // The host keeps four threads for a session: three more start, and it refuses a fifth.
    for (int index = 0; index < 3; index++) {
        const int32_t started = bridge->start_thread("fake.helper", run_helper, NULL);
        if (started != PP_WINE_OK) {
            return started;
        }
    }
    if (bridge->start_thread("fake.fifth", run_helper, NULL) != PP_WINE_E_BUSY) {
        return PP_WINE_E_UNSUPPORTED;
    }
    return PP_WINE_OK;
}

FAKE_EXPORT int32_t __wine_paneport_session_stop(void) {
    if (mode_is("late_thread")) {
        // The host has begun to stop the session, which takes no more threads.
        const int32_t status = s_fake.bridge->start_thread("fake.late", run_helper, NULL);
        (void)pthread_mutex_lock(&s_fake.mutex);
        s_fake.late_thread_status = status;
        (void)pthread_mutex_unlock(&s_fake.mutex);
    }
    if (mode_is("late_process")) {
        // Nor any more processes.
        uint64_t process = 0U;
        const int32_t status =
            s_fake.bridge->register_process(s_fake.process, PP_WINE_ROLE_TITLE, &process);
        (void)pthread_mutex_lock(&s_fake.mutex);
        s_fake.late_process_status = status;
        (void)pthread_mutex_unlock(&s_fake.mutex);
    }
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.stops++;
    s_fake.stop_server = true;
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return PP_WINE_OK;
}

FAKE_EXPORT int32_t __wine_paneport_process_launch(const struct wine_paneport_launch *launch) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.launches++;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    if (launch == NULL || launch->struct_size < sizeof(struct wine_paneport_launch) ||
        launch->program == NULL) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    (void)snprintf(s_fake.working_folder, sizeof s_fake.working_folder, "%s",
                   launch->working_folder != NULL ? launch->working_folder : "-");
    if (mode_is("launch_refuse")) {
        return PP_WINE_E_SYSTEM;
    }
    if (mode_is("launch_refuse_keep")) {
        // The copies stay open for the rest of the process.
        s_fake.output_fd = launch->stdout_fd >= 0 ? dup(launch->stdout_fd) : -1;
        s_fake.errors_fd = launch->stderr_fd >= 0 ? dup(launch->stderr_fd) : -1;
        return PP_WINE_E_SYSTEM;
    }
    if (mode_is("launch_refuse_reported")) {
        // The server knew the process and reports its end, with an exit code of its own, before
        // the launch returns, as the fork's server may on its own thread.
        (void)pthread_mutex_lock(&s_fake.mutex);
        s_fake.process = launch->process;
        (void)pthread_mutex_unlock(&s_fake.mutex);
        record_state(WINE_PANEPORT_PROCESS_EXITED, 0U);
        s_fake.bridge->process_exited(launch->process, 0U);
        return PP_WINE_E_SYSTEM;
    }
    if (mode_is("launch_hold_reported")) {
        // As launch_refuse_reported, once the test opened the gate.
        (void)pthread_mutex_lock(&s_fake.mutex);
        s_fake.process = launch->process;
        (void)pthread_mutex_unlock(&s_fake.mutex);
        record_state(WINE_PANEPORT_PROCESS_EXITED, 0U);
        s_fake.bridge->process_exited(launch->process, 0U);
        wait_at_gate();
        return PP_WINE_E_SYSTEM;
    }
    // The host closes its copies of the descriptors once the launch returns.
    s_fake.output_fd = launch->stdout_fd >= 0 ? dup(launch->stdout_fd) : -1;
    s_fake.errors_fd = launch->stderr_fd >= 0 ? dup(launch->stderr_fd) : -1;
    if (is_launcher() && s_fake.output_fd >= 0) {
        s_fake.kept_fd = dup(s_fake.output_fd);
    }
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.launch_kind = launch->kind;
    s_fake.process = launch->process;
    s_fake.process_running = true;
    s_fake.query_state = WINE_PANEPORT_PROCESS_STARTING;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    pthread_t thread;
    if (pthread_create(&thread, NULL, run_process, NULL) != 0) {
        return PP_WINE_E_SYSTEM;
    }
    if (mode_is("quick") || mode_is("quick_sigsegv")) {
        // The process starts and ends before the host looks at it.
        (void)pthread_join(thread, NULL);
        return PP_WINE_OK;
    }
    (void)pthread_detach(thread);
    return PP_WINE_OK;
}

// Whether the fake answers a call of process_terminate as if it did not know the process.
static bool refuses_end(uint64_t process) {
    bool ends = false;
    (void)pthread_mutex_lock(&s_fake.mutex);
    const bool refuses = s_fake.refused_ends > 0U;
    if (refuses) {
        ends = s_fake.ends_first;
        s_fake.refused_ends--;
        s_fake.ends_first = false;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    if (ends) {
        (void)end_process(process, FAKE_FORK_OWN_EXIT_CODE);
    }
    return refuses;
}

// Terminates the running process; a process that ended is no longer the server's to terminate.
FAKE_EXPORT int32_t __wine_paneport_process_terminate(uint64_t process, uint32_t exit_code) {
    int32_t status = PP_WINE_E_INVALID_ARGUMENT;
    if (refuses_end(process)) {
        return status;
    }
    (void)pthread_mutex_lock(&s_fake.mutex);
    if (process == s_fake.process && s_fake.process_running) {
        s_fake.terminate = true;
        s_fake.exit_code = exit_code;
        (void)pthread_cond_broadcast(&s_fake.changed);
        status = PP_WINE_OK;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    if (status != PP_WINE_OK && end_process(process, exit_code)) {
        status = PP_WINE_OK;
    }
    return status;
}

FAKE_EXPORT int32_t __wine_paneport_process_query(uint64_t process,
                                                  struct wine_paneport_process_state *state) {
    if (state == NULL || state->struct_size < sizeof(struct wine_paneport_process_state)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    int32_t status = PP_WINE_E_INVALID_ARGUMENT;
    (void)pthread_mutex_lock(&s_fake.mutex);
    // Only a launched process is known, as the fork's server knows only the processes it took.
    if (process != 0U && process == s_fake.process && s_fake.query_state != 0U) {
        state->state = s_fake.query_state;
        state->exit_code =
            s_fake.query_state == WINE_PANEPORT_PROCESS_EXITED ? s_fake.query_exit_code : 0U;
        if (mode_is("query_exited")) {
            state->state = WINE_PANEPORT_PROCESS_EXITED;
            state->exit_code = FAKE_FORK_QUERY_EXIT_CODE;
        }
        status = PP_WINE_OK;
    }
    const fake_process_t *other = find_process(process);
    if (other != NULL) {
        state->state = other->state;
        state->exit_code = other->exit_code;
        status = PP_WINE_OK;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return status;
}

// Waits up to a minute for the server's thread to record its stack, which it does when it starts.
FAKE_EXPORT int fake_fork_server_stack_kib(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (s_fake.server_stack == 0U) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    const size_t stack = s_fake.server_stack;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)(stack / 1024U);
}

// Waits up to a minute until the server's thread, or the process's first thread, has read its
// class of service, and returns it as a qos_class_t value, 0 when none read it.
FAKE_EXPORT int fake_fork_server_qos(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (s_fake.server_qos == 0U) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    const unsigned qos = s_fake.server_qos;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)qos;
}

FAKE_EXPORT int fake_fork_guest_qos(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (s_fake.guest_qos == 0U) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    const unsigned qos = s_fake.guest_qos;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)qos;
}

FAKE_EXPORT int fake_fork_launches(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const int launches = s_fake.launches;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return launches;
}

FAKE_EXPORT int fake_fork_stops(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const int stops = s_fake.stops;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return stops;
}

// The process that the host did not launch: it changes nothing of the fake's own process, whose
// state the query reports. argument is a bool that receives whether the report of its start left
// SIGUSR2 as it was.
static void *run_other_process(void *argument) {
    bool *unblocked = argument;
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    (void)bridge->mark_thread(PP_THREAD_MARK_GUEST);
    bridge->process_started(FAKE_FORK_OTHER_PROCESS);
    sigset_t blocked;
    (void)pthread_sigmask(SIG_SETMASK, NULL, &blocked);
    *unblocked = sigismember(&blocked, SIGUSR2) == 0;
    (void)bridge->unmark_thread();
    bridge->process_exited(FAKE_FORK_OTHER_PROCESS, FAKE_FORK_OTHER_EXIT_CODE);
    return NULL;
}

FAKE_EXPORT int fake_fork_other_process(void) {
    pthread_t thread;
    bool unblocked = false;
    if (pthread_create(&thread, NULL, run_other_process, &unblocked) != 0) {
        return 0;
    }
    (void)pthread_join(thread, NULL);
    return unblocked ? 1 : 0;
}

FAKE_EXPORT int fake_fork_late_thread_status(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const int32_t status = s_fake.late_thread_status;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)status;
}

FAKE_EXPORT int fake_fork_reached_gate(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (!s_fake.at_gate) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    int reached = 0;
    if (s_fake.at_gate) {
        reached = 1;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return reached;
}

FAKE_EXPORT int fake_fork_open_gate(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.gate_open = true;
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return 1;
}

FAKE_EXPORT int fake_fork_bridge_ok(void) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    if (bridge == NULL || bridge->struct_size != sizeof(pp_wine_bridge_t) ||
        bridge->version != PP_WINE_BRIDGE_VERSION) {
        return 0;
    }
    const void *const members[] = {
        (const void *)bridge->log,
        (const void *)bridge->start_thread,
        (const void *)bridge->mark_thread,
        (const void *)bridge->unmark_thread,
        (const void *)bridge->add_reservation,
        (const void *)bridge->remove_reservation,
        (const void *)bridge->set_guest_fault_handler,
        (const void *)bridge->process_started,
        (const void *)bridge->process_exited,
        (const void *)bridge->get_jit_pool,
        (const void *)bridge->get_display,
        (const void *)bridge->set_display_handler,
        (const void *)bridge->get_memory,
        (const void *)bridge->tier_map,
        (const void *)bridge->tier_unmap,
        (const void *)bridge->report_present,
        (const void *)bridge->get_audio_active,
        (const void *)bridge->set_audio_handler,
        (const void *)bridge->set_input_handler,
        (const void *)bridge->drain_input,
        (const void *)bridge->get_gamepad,
        (const void *)bridge->take_steam_token,
        (const void *)bridge->wait_for_present,
        (const void *)bridge->register_process,
        (const void *)bridge->process_left,
    };
    for (size_t index = 0U; index < sizeof members / sizeof members[0]; index++) {
        if (members[index] == NULL) {
            return 0;
        }
    }
    return 1;
}

FAKE_EXPORT int fake_fork_pool_copy(pp_wine_jit_region_t *regions, uint32_t capacity) {
    if (s_fake.pool_status != PP_WINE_OK) {
        return -1;
    }
    for (uint32_t index = 0U;
         index < s_fake.pool_count && index < capacity && index < FAKE_FORK_POOL_CAPACITY;
         index++) {
        regions[index] = s_fake.pool[index];
    }
    return (int)s_fake.pool_count;
}

FAKE_EXPORT const char *fake_fork_session_report(void) { return s_fake.folders; }

FAKE_EXPORT const char *fake_fork_launch_report(void) { return s_fake.working_folder; }

FAKE_EXPORT const char *fake_fork_user_report(void) { return s_fake.user; }

FAKE_EXPORT const char *fake_fork_shader_report(void) { return s_fake.shader; }

FAKE_EXPORT int fake_fork_pool_argument_checks(void) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    pp_wine_jit_region_t one;
    uint32_t count = UINT32_MAX;
    if (bridge == NULL || bridge->get_jit_pool(&one, 1U, NULL) != PP_WINE_E_INVALID_ARGUMENT ||
        bridge->get_jit_pool(NULL, 1U, &count) != PP_WINE_E_INVALID_ARGUMENT) {
        return 0;
    }
    // An array that is too small still learns how many regions the pool has.
    if (bridge->get_jit_pool(NULL, 0U, &count) != PP_WINE_OK || count != s_fake.pool_count) {
        return 0;
    }
    return 1;
}

FAKE_EXPORT int fake_fork_read_memory(pp_wine_memory_t *memory) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    if (bridge == NULL) {
        return PP_WINE_E_SYSTEM;
    }
    return bridge->get_memory(memory);
}

FAKE_EXPORT int fake_fork_take_steam_token(char *buffer, uint32_t capacity, uint32_t *size) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    if (bridge == NULL) {
        return PP_WINE_E_SYSTEM;
    }
    return bridge->take_steam_token(buffer, capacity, size);
}

FAKE_EXPORT int fake_fork_register_process(uint64_t parent, uint32_t role, uint64_t *process) {
    const int32_t status = s_fake.bridge->register_process(parent, role, process);
    if (status == PP_WINE_OK) {
        (void)pthread_mutex_lock(&s_fake.mutex);
        if (s_fake.process_count < (uint32_t)FAKE_PROCESSES) {
            s_fake.processes[s_fake.process_count] = (fake_process_t){
                .handle = *process,
                .state = WINE_PANEPORT_PROCESS_STARTING,
            };
            s_fake.process_count++;
        }
        (void)pthread_mutex_unlock(&s_fake.mutex);
    }
    return status;
}

FAKE_EXPORT int fake_fork_start_process(uint64_t process) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    fake_process_t *known = find_process(process);
    if (known != NULL) {
        known->state = WINE_PANEPORT_PROCESS_RUNNING;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    s_fake.bridge->process_started(process);
    return known != NULL ? 1 : 0;
}

FAKE_EXPORT int fake_fork_end_process(uint64_t process, uint32_t exit_code) {
    if (end_process(process, exit_code)) {
        return 1;
    }
    // A report that the fork never makes.
    s_fake.bridge->process_exited(process, exit_code);
    return 0;
}

FAKE_EXPORT int fake_fork_refuse_ends(uint32_t calls, int ended) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.refused_ends = calls;
    s_fake.ends_first = ended != 0;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return 1;
}

FAKE_EXPORT int fake_fork_leave_process(uint64_t process) {
    int kept = 0;
    (void)pthread_mutex_lock(&s_fake.mutex);
    if (s_fake.left_behind_count < (uint32_t)FAKE_LEFT_BEHIND) {
        s_fake.left_behind[s_fake.left_behind_count] = process;
        s_fake.left_behind_count++;
        kept = 1;
    }
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return kept;
}

FAKE_EXPORT int fake_fork_launched_ended(void) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_fake.mutex);
    while (s_fake.process_running) {
        if (pthread_cond_timedwait(&s_fake.changed, &s_fake.mutex, &until) != 0) {
            break;
        }
    }
    const int ended = s_fake.process_running ? 0 : 1;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return ended;
}

FAKE_EXPORT int fake_fork_end_session(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    s_fake.stop_server = true;
    (void)pthread_cond_broadcast(&s_fake.changed);
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return 1;
}

FAKE_EXPORT int fake_fork_write_output(const char *text) {
    const size_t length = strlen(text);
    return s_fake.kept_fd >= 0 && write(s_fake.kept_fd, text, length) == (ssize_t)length ? 1 : 0;
}

FAKE_EXPORT int fake_fork_close_output(void) {
    const int fd = s_fake.kept_fd;
    s_fake.kept_fd = -1;
    return fd >= 0 && close(fd) == 0 ? 1 : 0;
}

FAKE_EXPORT int fake_fork_late_process_status(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const int32_t status = s_fake.late_process_status;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)status;
}

FAKE_EXPORT const char *fake_fork_policy_report(void) { return s_fake.policy; }

FAKE_EXPORT int fake_fork_launch_kind(void) {
    (void)pthread_mutex_lock(&s_fake.mutex);
    const uint32_t kind = s_fake.launch_kind;
    (void)pthread_mutex_unlock(&s_fake.mutex);
    return (int)kind;
}

FAKE_EXPORT int fake_fork_report_presents(int count) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    if (bridge == NULL) {
        return 0;
    }
    for (int index = 0; index < count; index++) {
        bridge->wait_for_present();
        bridge->report_present();
    }
    return 1;
}

FAKE_EXPORT int fake_fork_memory_argument_checks(void) {
    const pp_wine_bridge_t *bridge = s_fake.bridge;
    pp_wine_memory_t memory = {.struct_size = (uint32_t)sizeof(pp_wine_memory_t) - 1U};
    if (bridge == NULL || bridge->get_memory(NULL) != PP_WINE_E_INVALID_ARGUMENT ||
        bridge->get_memory(&memory) != PP_WINE_E_INVALID_ARGUMENT) {
        return 0;
    }
    // With the tier off, a commit stays ordinary memory, and giving pages back does nothing.
    if (bridge->tier_map(UINT64_C(1) << 36U, PP_WINE_TIER_MIN_COMMIT_BYTES) !=
            PP_WINE_E_UNSUPPORTED ||
        bridge->tier_unmap(UINT64_C(1) << 36U, PP_WINE_TIER_MIN_COMMIT_BYTES) != PP_WINE_OK) {
        return 0;
    }
    return 1;
}

// The fork's display handler: it records what it was given and what get_display says inside it,
// as the fork's would read the layer, and calls nothing else of the bridge, as the header allows.
static void record_display(const pp_wine_display_t *display, void *user_data) {
    (void)user_data;
    pp_wine_display_t inside = {.struct_size = (uint32_t)sizeof inside};
    const int32_t status = s_fake.bridge->get_display(&inside);
    const int same = status == PP_WINE_OK && inside.serial == display->serial &&
                     inside.attached == display->attached && inside.layer == display->layer;
    (void)pthread_mutex_lock(&s_fake.mutex);
    const size_t length = strlen(s_fake.display_report);
    (void)snprintf(s_fake.display_report + length, sizeof s_fake.display_report - length,
                   "attached=%u size=%ux%u scale=%g rate=%g layer=%p serial=%llu same=%d;",
                   (unsigned)display->attached, (unsigned)display->width, (unsigned)display->height,
                   display->scale, display->refresh_rate, display->layer,
                   (unsigned long long)display->serial, same);
    (void)pthread_mutex_unlock(&s_fake.mutex);
}

FAKE_EXPORT int fake_fork_display_register(void) {
    return s_fake.bridge->set_display_handler(record_display, NULL);
}

FAKE_EXPORT const char *fake_fork_display_report(void) { return s_fake.display_report; }

FAKE_EXPORT int fake_fork_display_read(pp_wine_display_t *display) {
    display->struct_size = (uint32_t)sizeof *display;
    return s_fake.bridge->get_display(display);
}

// The fork's audio handler: a fake output that stops when audio pauses and starts when it
// resumes, and records what get_audio_active says inside it.
static void record_audio(uint32_t active, void *user_data) {
    (void)user_data;
    const uint32_t read = s_fake.bridge->get_audio_active();
    (void)pthread_mutex_lock(&s_fake.mutex);
    const size_t length = strlen(s_fake.audio_report);
    (void)snprintf(s_fake.audio_report + length, sizeof s_fake.audio_report - length, "%s read=%u;",
                   active != 0U ? "start" : "stop", (unsigned)read);
    (void)pthread_mutex_unlock(&s_fake.mutex);
}

FAKE_EXPORT int fake_fork_audio_register(void) {
    return s_fake.bridge->set_audio_handler(record_audio, NULL);
}

FAKE_EXPORT const char *fake_fork_audio_report(void) { return s_fake.audio_report; }

// The fork's input handler: counts its calls and records what set_input_handler answers when the
// driver calls it from inside the handler. The input members below pass a call on to the bridge,
// so that a test can make it as the driver does and see the answer (M6.1).
static atomic_uint s_input_wakes;
static atomic_int s_input_inside = INT32_MIN;

static void record_input_wake(void *user_data) {
    (void)user_data;
    atomic_fetch_add(&s_input_wakes, 1U);
    atomic_store(&s_input_inside, s_fake.bridge->set_input_handler(NULL, NULL));
}

FAKE_EXPORT int fake_fork_input_register(void) {
    return s_fake.bridge->set_input_handler(record_input_wake, NULL);
}

FAKE_EXPORT int fake_fork_input_unregister(void) {
    return s_fake.bridge->set_input_handler(NULL, NULL);
}

FAKE_EXPORT unsigned fake_fork_input_wakes(void) { return atomic_load(&s_input_wakes); }

FAKE_EXPORT int fake_fork_input_inside_status(void) { return atomic_load(&s_input_inside); }

FAKE_EXPORT int fake_fork_input_drain(pp_wine_input_event_t *events, uint32_t capacity,
                                      uint32_t *count, uint32_t *lost) {
    return s_fake.bridge->drain_input(events, capacity, count, lost);
}

FAKE_EXPORT int fake_fork_input_gamepad(uint32_t slot, pp_wine_gamepad_t *gamepad) {
    return s_fake.bridge->get_gamepad(slot, gamepad);
}
