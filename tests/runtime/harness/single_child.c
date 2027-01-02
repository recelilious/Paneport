// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "single_child.h"

#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <inttypes.h>
#include <limits.h>
#include <math.h>
#include <pthread.h>
#include <signal.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#include <sys/resource.h>
#include <sys/stat.h>

#include <mach-o/dyld.h>
#include <mach-o/loader.h>

#include "address_map.h"
#include "address_space.h"
#include "audio_capture.h"
#include "case_file.h"
#include "code_shares.h"
#include "dxmt_log.h"
#include "event_log.h"
#include "expected.h"
#include "input_script.h"
#include "layer_host.h"
#include "main_loop.h"
#include "paneport/audio.h"
#include "paneport/display.h"
#include "paneport/frames.h"
#include "paneport/host.h"
#include "paneport/input.h"
#include "paneport/jit.h"
#include "paneport/session.h"
#include "paneport/steam.h"
#include "paneport/testing.h"
#include "paneport/threads.h"
#include "port_names.h"
#include "run_result.h"
#include "second_process.h"
#include "trap.h"
#include "wine_session.h"

// How long the cases with audio wait between two readings of the capture file, or of what the
// driver said, in nanoseconds: 100 ms.
#define PP_CHILD_CAPTURE_STEP_NANOSECONDS 100000000L

// How a line of the runtime's log starts that says that an audio output did not start
// (docs/design/audio.md section 4).
#define PP_CHILD_OUTPUT_FAILED_PREFIX "audio: the output could not be started"

// The lowest descriptor that the copy of a device-like child's error pipe may take, out of the way
// of the ones that the runtime opens first.
#define PP_CHILD_KEPT_DESCRIPTOR 10

// How long a case with dead_names_max counts the dead names again, in seconds, and how long it
// waits between two counts, in nanoseconds: 50 ms.
#define PP_CHILD_DEAD_NAMES_SECONDS 5
#define PP_CHILD_DEAD_NAMES_STEP_NANOSECONDS 50000000L

// The longest line that the child writes for a log line, with its prefix and its line feed.
#define PP_CHILD_LINE_SIZE 1024U

// How a program's last line starts (tests/win32/checks/test_output.h).
#define PP_CHILD_RESULT_PREFIX "result: "

// How many threads of the child are looked through for the wineserver's.
#define PP_CHILD_THREADS_MAX 512U

// How long a wait for something that the host's event thread notes runs the main loop between two
// looks at it, in nanoseconds: 10 ms. The main thread looks at what arrived, at the deadline and at
// the parent between its runs of the main run loop (run_main_loop), which serve the display
// driver's jobs meanwhile, instead of sleeping on a condition variable.
#define PP_CHILD_WAIT_STEP_NANOSECONDS 10000000L

// One millisecond, in nanoseconds.
#define PP_CHILD_MILLISECOND 1000000L

// How long the main loop runs between two moves of the case "kill_in_input_drain", in nanoseconds:
// a fifth of a millisecond, so that a child that is ended has often just begun to take one.
#define PP_CHILD_MOVE_PAUSE 200000L

// How long a wait for a JIT state waits between two readings, in nanoseconds: 10 ms.
#define PP_CHILD_JIT_STEP_NANOSECONDS 10000000L

// The memory limit that pool mode plants, in bytes: one eighth of 8 GiB leaves room for the
// largest pool (C-0006 section 4).
#define PP_CHILD_MEMORY_LIMIT (UINT64_C(8192) * 1024U * 1024U)

// How a line of the runtime's log starts that holds the counters of the JIT code pool, which
// the Wine fork logs when the program ends (docs/design/runtime-ios.md section 4). The fork also
// logs a line with that start when it takes the pool over, and the last one that is not the
// instruction cache's is the counters. The counters of the instruction cache flushes follow in a
// line of their own, since the host cuts a line at 511 bytes and the line of the pool's counters
// has no room left for them; it starts with the name of the first of them.
#define PP_CHILD_POOL_PREFIX "jit pool: "
#define PP_CHILD_ICACHE_PREFIX "icache_flushes "

// How a line of the runtime's log starts that the Wine fork writes each time the pool hands out a
// range for generated code. It starts otherwise than the counters, which are the last line of
// their start.
#define PP_CHILD_RANGE_PREFIX "jit code: "

// The size of a region of the pool, the host's PP_JIT_REGION_MIB: the room that one image
// region holds for the spans of images.
#define PP_CHILD_REGION_BYTES (UINT64_C(128) * 1024U * 1024U)

// How a line of the runtime's log starts that says what the session reserved of the address
// space, which the Wine fork logs when the session starts (docs/design/runtime-ios.md
// section 6).
#define PP_CHILD_WINDOW_PREFIX "address space: "

// How a line of a display case's program starts that says which image it painted: "window:
// painted <number> with <red> <green> <blue>".
#define PP_CHILD_PAINTED_PREFIX "window: painted "

// The lines of a display case's program that say it was told it has the focus, and that it lost it
// (WM_ACTIVATEAPP, tests/win32/programs/window.c).
#define PP_CHILD_ACTIVATED_LINE "window: app activated"
#define PP_CHILD_DEACTIVATED_LINE "window: app deactivated"

// How a line of a case's program starts that says it keeps its last frame in the layer until the
// file of PP_CHILD_READ_FILE is there (tests/win32/programs/d3d11_triangle.c).
#define PP_CHILD_HOLD_PREFIX "info: the last frame stays"

// How the line of a case's program starts that says how many frames it drew
// (tests/win32/programs/d3d11_triangle.c).
#define PP_CHILD_FRAMES_PREFIX "d3d11_triangle: frames = "

// The line of the runtime's log that says the session shows its windows with the driver.
#define PP_CHILD_DRIVER_LINE "display driver: wineios.drv"

// The line of the Wine fork that says it refused a program without relocations because its base was
// taken, the one address at which it runs.
#define PP_CHILD_BASE_TAKEN_LINE                                                                   \
    "main image: the program has no relocations, and its base 0x140000000 is taken"

// The lines of the host's own log that say the class of service of the wineserver's thread and of
// the guest threads (src/native/host/thread_qos.c, S6.6.4). The host writes one for each role, and
// a program's run starts both roles. The texts are the table's, written out here so that a change
// of a class has to change them too.
#define PP_CHILD_WINESERVER_CLASS_LINE "The thread class of the wineserver is user-interactive."
#define PP_CHILD_GUEST_CLASS_LINE "The thread class of the guest threads is user-initiated."

// How the host's line ends that says it made up the end of a process, with exit code 1, because the
// runtime stopped without a report of it (end_unreported_processes of src/native/host/session.c).
#define PP_CHILD_UNREPORTED_TEXT "the Wine runtime stopped without reporting its end."

// The most that pp_session_stop may take while processes run (stop_at). The fork gives up on the
// threads that do not leave after 2 s and on the Dock host after 5 s, and the host stops waiting
// for the fork only after 30 s, a stop that no case may need.
#define PP_CHILD_STOP_MS 15000.0

// The check of a case with frame_rate_cap (S6.6.3, S8.4.2). It leaves out the first presents, for
// the shader compiles and the first frames, and needs at least this many presents in all; the
// program of the case draws more, as its arguments say. DXMT passes the cap to Metal as the least
// time between two presents, which the runner's layer does not honor: before the host paced the
// presents itself, they came every 13.64 ms in single mode and every 12.32 ms in pool mode,
// against the cap's 33.33 ms. The host holds each present until its time and keeps the beat, so
// only what the first present that counts was late makes the span of the rest shorter: less than
// one interval before it asked for its turn, and what its thread woke late or waited for the
// layer's drawable after its turn, which the second interval here allows for.
//
// The other bound is on the median interval: one of more than this many times the cap's is a fault
// of the pacing, such as a cap that halves the rate, whose median is twice the cap's. The mean does
// not tell that from the runner's load: a few stalls of about 200 ms brought the mean of 78
// intervals to 54 to 68 ms in six runs of 2026-12-23. The program's median frame took 25 to 34 ms
// in the four of them that were read for it, and the case with a cap of 10 held its 100 ms. The
// report says how many intervals were longer than the bound.
#define PP_CHILD_CAP_SKIP 10U
#define PP_CHILD_CAP_MIN_PRESENTS 40U
#define PP_CHILD_CAP_LATE_INTERVALS 2.0
#define PP_CHILD_CAP_SLOW_FACTOR 1.4

// How long a display case waits for an image to arrive, in seconds, and how long it waits between
// two readings, in nanoseconds: 20 ms.
#define PP_CHILD_IMAGE_SECONDS 10
#define PP_CHILD_IMAGE_STEP_NANOSECONDS 20000000L

// How far the place of the box of small_window.exe may be from the wanted one, as a share of the
// layer: about two pixels of a layer that is 1024 pixels wide.
#define PP_CHILD_BOX_TOLERANCE 0.002

// The step between two counts of the presents while they settle, in nanoseconds: 50 ms.
#define PP_CHILD_SETTLE_NANOSECONDS 50000000L

// How many frames more than presents a case with present_count allows. A swapchain's frames get no
// drawable until the main thread has given the layer the swapchain's properties, in a job that the
// driver posts to the main dispatch queue, and DXMT presents nothing for such a frame, which the
// program counts as drawn and the host does not count (docs/design/display-driver.md section 6).
// Each costs the program 16 ms, so the number follows how long the main thread took to run the
// job: about one frame while the child waits in the main loop, more when the swapchain starts while
// the main thread is inside a call into the host.
#define PP_CHILD_SKIPPED_FRAMES 30U

// How many presents the layer must have got before the harness ends a program that paints without a
// pause. The window's creation and its first image make fewer.
#define PP_CHILD_REPAINTS 10U

// How long pp_display_detach may take, in seconds, after the program that painted has ended.
#define PP_CHILD_DETACH_SECONDS 5

// A program with a frame rate cap that the harness ends (S8.4.2): it ends the program this many
// presents after it began to look, in the middle of the cap's period, when the program's thread
// waits for its turn. The detach may then take this many milliseconds: the driver waits at most
// half a second for the GPU once the threads that took the drawables have ended, and two seconds
// when it does not learn of their end (display-driver.md section 6).
#define PP_CHILD_CAPPED_PRESENTS 45U
#define PP_CHILD_CAPPED_DETACH_MS 1500.0

// The file that a display case makes once it detached the display, at the program's drive C:
// (tests/win32/programs/window.c). The program polls for it.
#define PP_CHILD_DETACHED_FILE "drive_c/paneport-tests/detached"

// The file that a case with an image makes once it read the layer, for which the program of
// PP_CHILD_HOLD_PREFIX polls.
#define PP_CHILD_READ_FILE "drive_c/paneport-tests/read"

// How the lines of the tier allocation program start that say that its blocks are committed and
// written, that the blocks of its reservation are decommitted, and that all are freed
// (tests/win32/programs/tier.c).
#define PP_CHILD_TIER_COMMITTED_PREFIX "tier: committed 256 MiB"
#define PP_CHILD_TIER_DECOMMITTED_PREFIX "tier: decommitted 128 MiB"
#define PP_CHILD_TIER_FREED_PREFIX "tier: freed 256 MiB"

// What the tier allocation program commits, and what it decommits in its reservation, in bytes.
#define PP_CHILD_TIER_BYTES (UINT64_C(256) * 1024U * 1024U)
#define PP_CHILD_TIER_DECOMMITTED_BYTES (UINT64_C(128) * 1024U * 1024U)

// The file that a case with memory_tier makes once it read the tier's counters at one of the
// program's three lines, for which the program polls when it has --handshake. The program deletes
// it before it goes on.
#define PP_CHILD_TIER_FILE "drive_c/paneport-tests/tier-checked"

// One MiB, the unit of a case's memory stub.
#define PP_CHILD_MIB (UINT64_C(1024) * 1024U)

// What the host's event thread hands to the child's main thread, which looks at it between its runs
// of the main run loop: the events so far, and the counters of the JIT code pool once the runtime
// logged them.
typedef struct child_t {
    pthread_mutex_t mutex;
    pp_event_log_t events;
    bool pool_seen;
    char pool[PP_RESULT_TEXT_SIZE];
    bool icache_seen;
    char icache[PP_RESULT_TEXT_SIZE];
    // How many ranges for generated code the runtime said that the pool handed out, and whether
    // each of those lines had the number after the line before it.
    uint64_t code_ranges;
    bool code_ranges_unordered;
    bool window_seen;
    char window[PP_RESULT_TEXT_SIZE];
    // The shares of the pool that the runtime's lines said the processes got (code_shares.h).
    pp_code_shares_t shares;
    // The last image that a display case's program painted, by its number, and whether the
    // runtime said which driver shows it.
    uint32_t painted;
    pp_layer_color_t painted_color;
    // Whether the program said that it keeps its last frame.
    bool holding;
    // How often the program was told that it has the focus, and that it lost it.
    uint32_t activations;
    uint32_t deactivations;
    bool driver_seen;
    // Whether the runtime said PP_CHILD_BASE_TAKEN_LINE.
    bool base_taken_seen;
    // Whether the host said the class of service of the wineserver's thread and of the guest
    // threads.
    bool wineserver_class_seen;
    bool guest_class_seen;
    // The processor time of the wineserver's thread before the launch, and when a program last
    // printed its result; 0 where the thread did not run.
    uint64_t wineserver_start_ns;
    uint64_t wineserver_result_ns;
    // How many processes counted as ended although the runtime never reported their end.
    uint32_t unreported;
    // The case's log folder, for the list of images, and whether the list was written again
    // once the program printed its first line. Only the host's event thread reads the flag.
    const char *logs;
    bool images_after_output;
    // The file that a case with memory_tier makes, empty for another case; set before the session
    // starts. Then the tier's counters as they were when the program said that its blocks were
    // committed, that the reservation's blocks were decommitted and that all were freed, and
    // whether the file could not be made.
    char tier_mark[PATH_MAX];
    bool tier_committed_seen;
    uint64_t tier_committed_mapped;
    uint32_t tier_committed_refused;
    bool tier_mark_failed;
    bool tier_decommitted_seen;
    uint64_t tier_decommitted_mapped;
    bool tier_freed_seen;
    uint64_t tier_freed_mapped;
    uint32_t tier_freed_refused;
    uint32_t tier_freed_punch_failures;
    // How many frames the program said that it drew, once it did.
    bool frames_seen;
    uint64_t frames_drawn;
    // The line of a case with stop_at, or NULL, set before the session starts; and whether the
    // program printed it.
    const char *stop_line;
    bool stop_seen;
    // Whether the runtime said that an audio output did not start.
    bool output_failed_seen;
    // The program's lines for a case with input, kept from the start of the session, and
    // whether the case wants them (set before the callbacks, never changed). The case "smoke" and
    // those of Windows.Gaming.Input and DirectInput want only the lines that start with
    // PP_INPUT_TRANSCRIPT_PREFIX, since their programs print other lines before the ready line and
    // after the last step.
    bool input_wanted;
    bool input_transcript_only;
    // The cases that play into gamecheck.exe as it ships collect its own lines, without the sums,
    // whose rates differ from run to run.
    bool input_check_program;
    pp_input_log_t input_log;
} child_t;

// What one run works with: its paths, its case, the session's block of variables, its deadline on
// the monotonic clock, the harness's parent, the events and the result that it builds.
typedef struct run_t {
    const pp_single_child_t *paths;
    const pp_case_t *test;
    const char *environment;
    struct timespec deadline;
    pid_t parent;
    child_t *child;
    pp_run_result_t *result;
    // The handle of the launched program, 0 before its launch. The processes that it starts have
    // events of the same kinds, so the waits for its end name it.
    uint64_t process;
    // The bytes that the small address map made inaccessible, 0 for the process's own map.
    uint64_t blocked;
    // The capture file of a case with audio.
    char capture[PATH_MAX];
    // The harness's layer while a display case has it, whose sentinel the waits mark, or NULL.
    pp_layer_host_t *layer;
    // The runtime's entry points for the second process of a case, once the child found them.
    bool has_second_calls;
    pp_second_calls_t second_calls;
    // Whether the second process of a case ran as often as its launches say, and passed.
    bool second_passed;
} run_t;

// Where the child's own lines go: its standard error, unless a device-like case with "dev_null"
// moved that onto /dev/null, and then a copy of the pipe that the harness reads. Set once, by the
// main thread, before the host starts.
static int s_diagnostics = STDERR_FILENO;

static void write_all(int descriptor, const char *data, size_t length) {
    while (length > 0U) {
        const ssize_t written = write(descriptor, data, length);
        if (written < 0 && errno == EINTR) {
            continue;
        }
        if (written <= 0) {
            return;
        }
        data += written;
        length -= (size_t)written;
    }
}

// Writes prefix, text and a line feed with one write, so that lines from different threads stay
// whole; a text that does not fit is cut.
static void write_line(int descriptor, const char *prefix, const char *text) {
    char line[PP_CHILD_LINE_SIZE];
    size_t used = 0U;
    for (const char *part = prefix; *part != '\0' && used + 1U < sizeof line; part++) {
        line[used] = *part;
        used++;
    }
    for (const char *part = text; *part != '\0' && used + 1U < sizeof line; part++) {
        line[used] = *part;
        used++;
    }
    line[used] = '\n';
    used++;
    write_all(descriptor, line, used);
}

// The size of an image's __TEXT segment, from its load commands, or 0.
static uint64_t text_size(const struct mach_header *header) {
    if (header->magic != MH_MAGIC_64) {
        return 0U;
    }
    // A 64-bit image's header is a mach_header_64, and its load commands follow it.
    const struct mach_header_64 *header64 = (const struct mach_header_64 *)header;
    const unsigned char *at = (const unsigned char *)(header64 + 1);
    for (uint32_t index = 0U; index < header64->ncmds; index++) {
        struct load_command command;
        memcpy(&command, at, sizeof command);
        if (command.cmd == LC_SEGMENT_64) {
            struct segment_command_64 segment;
            memcpy(&segment, at, sizeof segment);
            if (strncmp(segment.segname, SEG_TEXT, sizeof segment.segname) == 0) {
                return segment.vmsize;
            }
        }
        at += command.cmdsize;
    }
    return 0U;
}

// Writes the images of the child's process to images.txt in the case's log folder, replacing
// what is there, one line each: the start and the end of its __TEXT segment and its name. The
// runner places the program counters of a crash record with it (eng/mac/run-harness.sh). A
// system image keeps its path, which atos needs; any other image keeps its file name alone, so
// that no path of the checkout or of the home folder reaches the logs.
static void write_images(const char *logs) {
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/images.txt", logs);
    if (length <= 0 || (size_t)length >= sizeof path) {
        return;
    }
    const int descriptor = open(path, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0644);
    if (descriptor < 0) {
        return;
    }
    const uint32_t count = _dyld_image_count();
    for (uint32_t index = 0U; index < count; index++) {
        const struct mach_header *header = _dyld_get_image_header(index);
        const char *name = _dyld_get_image_name(index);
        if (header == NULL || name == NULL) {
            continue;
        }
        if (strncmp(name, "/usr/lib/", 9U) != 0 && strncmp(name, "/System/", 8U) != 0) {
            const char *slash = strrchr(name, '/');
            name = slash == NULL ? name : slash + 1;
        }
        const uintptr_t start = (uintptr_t)header;
        char line[PATH_MAX + 64U];
        const int used = snprintf(line, sizeof line, "0x%016" PRIxPTR " 0x%016" PRIx64 " %s\n",
                                  start, (uint64_t)start + text_size(header), name);
        if (used > 0 && (size_t)used < sizeof line) {
            write_all(descriptor, line, (size_t)used);
        }
    }
    (void)close(descriptor);
}

static void fail(run_t *run, const char *format, ...) __attribute__((format(printf, 2, 3)));

// Adds a failure to the run's result, and writes it to standard error at once, where it lands
// among the runtime's lines.
static void fail(run_t *run, const char *format, ...) {
    char text[PP_RESULT_TEXT_SIZE];
    va_list list;
    va_start(list, format);
    (void)vsnprintf(text, sizeof text, format, list);
    va_end(list);
    pp_run_result_add_failure(run->result, "%s", text);
    write_line(s_diagnostics, "paneport_harness: ", text);
}

static const char *status_name(pp_status_t status) {
    switch (status) {
    case PP_OK:
        return "PP_OK";
    case PP_E_INVALID_ARGUMENT:
        return "PP_E_INVALID_ARGUMENT";
    case PP_E_WRONG_THREAD:
        return "PP_E_WRONG_THREAD";
    case PP_E_NOT_INITIALIZED:
        return "PP_E_NOT_INITIALIZED";
    case PP_E_ALREADY_INITIALIZED:
        return "PP_E_ALREADY_INITIALIZED";
    case PP_E_OUT_OF_MEMORY:
        return "PP_E_OUT_OF_MEMORY";
    case PP_E_IO:
        return "PP_E_IO";
    case PP_E_UNSUPPORTED:
        return "PP_E_UNSUPPORTED";
    case PP_E_BUSY:
        return "PP_E_BUSY";
    case PP_E_SYSTEM:
        return "PP_E_SYSTEM";
    case PP_E_JIT_NOT_READY:
        return "PP_E_JIT_NOT_READY";
    case PP_E_SESSION_EXISTS:
        return "PP_E_SESSION_EXISTS";
    case PP_E_NO_SESSION:
        return "PP_E_NO_SESSION";
    case PP_E_NO_DISPLAY:
        return "PP_E_NO_DISPLAY";
    default:
        return "an unknown status";
    }
}

// Checks the status that a call into the host returned against the one that the run expects,
// and fails the run otherwise, with the host's message. The caller calls it right after the
// call, before the thread's next call into the host replaces the message.
static bool expect(run_t *run, const char *call, pp_status_t status, pp_status_t expected) {
    if (status == expected) {
        return true;
    }
    const char *message = status == PP_OK ? "" : pp_last_error();
    fail(run, "%s returned %s, not %s%s%s", call, status_name(status), status_name(expected),
         message[0] == '\0' ? "" : ": ", message);
    return false;
}

// --- Events and lines from the host event thread ---------------------------------------------

static void on_event(const pp_event_t *event, void *user_data) {
    child_t *child = user_data;
    (void)pthread_mutex_lock(&child->mutex);
    pp_event_log_add(&child->events, event);
    (void)pthread_mutex_unlock(&child->mutex);
}

// Takes the number and the color of an image from a line of the program, when it names one.
static void note_painted(child_t *child, const char *text) {
    const size_t prefix = sizeof PP_CHILD_PAINTED_PREFIX - 1U;
    if (strncmp(text, PP_CHILD_PAINTED_PREFIX, prefix) != 0) {
        return;
    }
    // The number, then the word "with", then the color's three channels.
    const char *next = text + prefix;
    unsigned long values[4] = {0UL, 0UL, 0UL, 0UL};
    for (size_t index = 0U; index < 4U; index++) {
        char *end = NULL;
        values[index] = strtoul(next, &end, 10);
        if (end == next || values[index] > UINT8_MAX) {
            return;
        }
        next = end;
        if (index == 0U && strncmp(next, " with", 5U) == 0) {
            next += 5;
        }
    }
    (void)pthread_mutex_lock(&child->mutex);
    child->painted = (uint32_t)values[0];
    child->painted_color =
        (pp_layer_color_t){(uint8_t)values[1], (uint8_t)values[2], (uint8_t)values[3], 255U};
    (void)pthread_mutex_unlock(&child->mutex);
}

// Counts the program's lines that say it was told it has the focus and that it lost it.
static void note_activation(child_t *child, const char *text) {
    const bool activated = strcmp(text, PP_CHILD_ACTIVATED_LINE) == 0;
    const bool deactivated = strcmp(text, PP_CHILD_DEACTIVATED_LINE) == 0;
    if (!activated && !deactivated) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    if (activated) {
        child->activations++;
    } else {
        child->deactivations++;
    }
    (void)pthread_mutex_unlock(&child->mutex);
}

// Notes the program's line that says it keeps its last frame.
static void note_holding(child_t *child, const char *text) {
    if (strncmp(text, PP_CHILD_HOLD_PREFIX, sizeof PP_CHILD_HOLD_PREFIX - 1U) != 0) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    child->holding = true;
    (void)pthread_mutex_unlock(&child->mutex);
}

// Counts a line about a range that the pool handed out for generated code, from its first name on,
// and checks that its number follows the line before it.
static void note_code_range(child_t *child, const char *line) {
    uint64_t number = 0U;
    const bool numbered = pp_pool_counter(line, "range", &number);
    (void)pthread_mutex_lock(&child->mutex);
    child->code_ranges++;
    if (!numbered || number != child->code_ranges) {
        child->code_ranges_unordered = true;
    }
    (void)pthread_mutex_unlock(&child->mutex);
}

// Notes the host's line that says the class of service of the wineserver's thread or of the guest
// threads.
static void note_thread_class(child_t *child, const char *text) {
    const bool wineserver = strcmp(text, PP_CHILD_WINESERVER_CLASS_LINE) == 0;
    const bool guest = strcmp(text, PP_CHILD_GUEST_CLASS_LINE) == 0;
    if (!wineserver && !guest) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    if (wineserver) {
        child->wineserver_class_seen = true;
    } else {
        child->guest_class_seen = true;
    }
    (void)pthread_mutex_unlock(&child->mutex);
}

// Counts the host's lines about a process whose end the runtime did not report.
static void note_unreported(child_t *child, const char *text) {
    if (strstr(text, PP_CHILD_UNREPORTED_TEXT) == NULL) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    child->unreported++;
    (void)pthread_mutex_unlock(&child->mutex);
}

// Takes the number of frames from the program's line that says how many it drew.
static void note_frames(child_t *child, const char *text) {
    const size_t prefix = sizeof PP_CHILD_FRAMES_PREFIX - 1U;
    if (strncmp(text, PP_CHILD_FRAMES_PREFIX, prefix) != 0) {
        return;
    }
    char *end = NULL;
    const unsigned long long frames = strtoull(text + prefix, &end, 10);
    if (end == text + prefix) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    child->frames_drawn = (uint64_t)frames;
    child->frames_seen = true;
    (void)pthread_mutex_unlock(&child->mutex);
}

// Notes the program's line at which a case with stop_at stops the session.
static void note_stop_line(child_t *child, const char *text) {
    if (child->stop_line == NULL || strcmp(text, child->stop_line) != 0) {
        return;
    }
    (void)pthread_mutex_lock(&child->mutex);
    child->stop_seen = true;
    (void)pthread_mutex_unlock(&child->mutex);
}

// Reads the tier's counters at the tier allocation program's three lines, and then makes the file
// of PP_CHILD_TIER_FILE, for which the program waits before it goes on.
static void note_tier(child_t *child, const char *text) {
    if (child->tier_mark[0] == '\0') {
        return;
    }
    const bool committed = strncmp(text, PP_CHILD_TIER_COMMITTED_PREFIX,
                                   sizeof PP_CHILD_TIER_COMMITTED_PREFIX - 1U) == 0;
    const bool decommitted = strncmp(text, PP_CHILD_TIER_DECOMMITTED_PREFIX,
                                     sizeof PP_CHILD_TIER_DECOMMITTED_PREFIX - 1U) == 0;
    const bool freed =
        strncmp(text, PP_CHILD_TIER_FREED_PREFIX, sizeof PP_CHILD_TIER_FREED_PREFIX - 1U) == 0;
    if (!committed && !decommitted && !freed) {
        return;
    }
    uint64_t mapped = 0U;
    uint32_t refused = 0U;
    uint32_t punch_failures = 0U;
    (void)pp_test_memory_tier_read(&mapped, NULL, &refused, &punch_failures);
    bool mark_failed = false;
    FILE *file = fopen(child->tier_mark, "wb");
    if (file == NULL || fclose(file) != 0) {
        mark_failed = true;
    }
    (void)pthread_mutex_lock(&child->mutex);
    if (mark_failed) {
        child->tier_mark_failed = true;
    }
    if (committed) {
        child->tier_committed_seen = true;
        child->tier_committed_mapped = mapped;
        child->tier_committed_refused = refused;
    } else if (decommitted) {
        child->tier_decommitted_seen = true;
        child->tier_decommitted_mapped = mapped;
    } else {
        child->tier_freed_seen = true;
        child->tier_freed_mapped = mapped;
        child->tier_freed_refused = refused;
        child->tier_freed_punch_failures = punch_failures;
    }
    (void)pthread_mutex_unlock(&child->mutex);
}

// Keeps what the checks of a run read in the runtime's own lines: the pool's counters and those of
// the instruction cache, the ranges of generated code, the processes' shares of the pool, the
// session's window, that the display driver loaded, and that an audio output did not start.
static void note_runtime_line(child_t *child, const char *text) {
    const size_t prefix = sizeof PP_CHILD_POOL_PREFIX - 1U;
    const size_t window = sizeof PP_CHILD_WINDOW_PREFIX - 1U;
    // Every line, since one of the shares' lines starts as the counters do.
    (void)pthread_mutex_lock(&child->mutex);
    pp_code_shares_note(&child->shares, text);
    (void)pthread_mutex_unlock(&child->mutex);
    if (strncmp(text, PP_CHILD_POOL_PREFIX, prefix) == 0) {
        (void)pthread_mutex_lock(&child->mutex);
        if (strncmp(text + prefix, PP_CHILD_ICACHE_PREFIX, sizeof PP_CHILD_ICACHE_PREFIX - 1U) ==
            0) {
            (void)snprintf(child->icache, sizeof child->icache, "%s", text + prefix);
            child->icache_seen = true;
        } else {
            (void)snprintf(child->pool, sizeof child->pool, "%s", text + prefix);
            child->pool_seen = true;
        }
        (void)pthread_mutex_unlock(&child->mutex);
    } else if (strncmp(text, PP_CHILD_RANGE_PREFIX, sizeof PP_CHILD_RANGE_PREFIX - 1U) == 0) {
        note_code_range(child, text + sizeof PP_CHILD_RANGE_PREFIX - 1U);
    } else if (strncmp(text, PP_CHILD_WINDOW_PREFIX, window) == 0) {
        (void)pthread_mutex_lock(&child->mutex);
        (void)snprintf(child->window, sizeof child->window, "%s", text + window);
        child->window_seen = true;
        (void)pthread_mutex_unlock(&child->mutex);
    } else if (strcmp(text, PP_CHILD_DRIVER_LINE) == 0) {
        (void)pthread_mutex_lock(&child->mutex);
        child->driver_seen = true;
        (void)pthread_mutex_unlock(&child->mutex);
    } else if (strcmp(text, PP_CHILD_BASE_TAKEN_LINE) == 0) {
        (void)pthread_mutex_lock(&child->mutex);
        child->base_taken_seen = true;
        (void)pthread_mutex_unlock(&child->mutex);
    } else if (strncmp(text, PP_CHILD_OUTPUT_FAILED_PREFIX,
                       sizeof PP_CHILD_OUTPUT_FAILED_PREFIX - 1U) == 0) {
        (void)pthread_mutex_lock(&child->mutex);
        child->output_failed_seen = true;
        (void)pthread_mutex_unlock(&child->mutex);
    }
}

// The processor time of the wineserver's thread, or 0 when the host does not find it.
static uint64_t read_wineserver_time(void) {
    pp_thread_time_t *threads = calloc(PP_CHILD_THREADS_MAX, sizeof *threads);
    if (threads == NULL) {
        return 0U;
    }
    threads[0].struct_size = (uint32_t)sizeof threads[0];
    uint32_t count = 0U;
    if (pp_threads_read_times(threads, PP_CHILD_THREADS_MAX, &count) != PP_OK) {
        count = 0U;
    }
    uint64_t time = 0U;
    for (uint32_t i = 0U; i < count && i < PP_CHILD_THREADS_MAX; i++) {
        if (threads[i].group == PP_THREAD_GROUP_WINESERVER) {
            time = threads[i].cpu_ns;
        }
    }
    free(threads);
    return time;
}

// Reads the wineserver's time when a program prints its result, which is its last line. At the
// program's end it would be too late: the server ends right after its last process, and its
// thread's time goes with it.
static void note_result(child_t *child, const char *text) {
    if (strncmp(text, PP_CHILD_RESULT_PREFIX, sizeof PP_CHILD_RESULT_PREFIX - 1U) != 0) {
        return;
    }
    const uint64_t time = read_wineserver_time();
    (void)pthread_mutex_lock(&child->mutex);
    child->wineserver_result_ns = time;
    (void)pthread_mutex_unlock(&child->mutex);
}

// Whether a line of the program belongs in the log that the steps of its input wait on.
static bool is_for_input_log(const child_t *child, const char *text) {
    if (child->input_check_program) {
        return (strncmp(text, PP_INPUT_CHECK_PREFIX, sizeof PP_INPUT_CHECK_PREFIX - 1U) == 0 &&
                strncmp(text, PP_INPUT_CHECK_SUMS, sizeof PP_INPUT_CHECK_SUMS - 1U) != 0) != 0;
    }
    return (!child->input_transcript_only ||
            strncmp(text, PP_INPUT_TRANSCRIPT_PREFIX, sizeof PP_INPUT_TRANSCRIPT_PREFIX - 1U) ==
                0) != 0;
}

// The program's output goes to standard output, which the parent compares; everything else goes
// to standard error, the run's error output, where the host's own lines are marked.
static void on_log(const pp_log_line_t *line, void *user_data) {
    child_t *child = user_data;
    const char *text = line->text == NULL ? "" : line->text;
    const size_t source_end = offsetof(pp_log_line_t, source) + sizeof line->source;
    const uint32_t source = line->struct_size >= source_end ? line->source : PP_LOG_SOURCE_HOST;
    if (source == PP_LOG_SOURCE_GUEST_OUTPUT) {
        write_line(STDOUT_FILENO, "", text);
        (void)pthread_mutex_lock(&child->mutex);
        pp_event_log_note_line(&child->events);
        (void)pthread_mutex_unlock(&child->mutex);
        // By the first line the program's process has loaded the rest of the runtime's images.
        if (!child->images_after_output) {
            child->images_after_output = true;
            write_images(child->logs);
        }
        note_painted(child, text);
        note_holding(child, text);
        note_activation(child, text);
        note_tier(child, text);
        note_frames(child, text);
        note_stop_line(child, text);
        note_result(child, text);
        if (child->input_wanted && is_for_input_log(child, text)) {
            pp_input_log_add(&child->input_log, text);
        }
    } else if (source == PP_LOG_SOURCE_HOST) {
        write_line(s_diagnostics, "paneport host: ", text);
        note_thread_class(child, text);
        note_unreported(child, text);
    } else {
        write_line(s_diagnostics, "", text);
        if (source == PP_LOG_SOURCE_RUNTIME) {
            note_runtime_line(child, text);
        }
    }
}

static bool past(const struct timespec *deadline) {
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    if (now.tv_sec != deadline->tv_sec) {
        return now.tv_sec > deadline->tv_sec;
    }
    return now.tv_nsec >= deadline->tv_nsec;
}

// Waits on the main thread by running the main run loop for nanoseconds (main_loop.h), so that the
// display driver's jobs on the main dispatch queue run meanwhile, as the app's main thread runs
// them, then marks the sentinel of a display case's layer again (layer_host.h). Every wait of the
// main thread from the host's start to its shutdown goes through it, except the join of a
// device-like launch, whose case has no display, and the calls into the host, inside which the
// main thread runs nothing else, as in the app: pp_session_stop and pp_display_detach among them,
// which the driver must allow for.
static void run_main_loop(const run_t *run, long nanoseconds) {
    pp_main_loop_wait(nanoseconds);
    if (run->layer != NULL) {
        pp_layer_host_mark(run->layer);
    }
}

// Looks among the events so far for one of the kind about the launched program, or about the
// session for its end. The caller holds the mutex.
static bool find_event(const run_t *run, uint32_t kind, pp_event_t *found) {
    const uint64_t process = kind == PP_EVENT_SESSION_ENDED ? 0U : run->process;
    return pp_event_log_find(&run->child->events, kind, process, found);
}

// Waits for an event of the kind, as find_event looks for it, until the run's deadline, or until
// the harness's parent has gone, so that an orphaned child ends by itself; fails the run when the
// event did not arrive.
static bool wait_for_event(run_t *run, uint32_t kind, const char *name, pp_event_t *found) {
    child_t *child = run->child;
    bool arrived = false;
    bool orphaned = false;
    for (;;) {
        (void)pthread_mutex_lock(&child->mutex);
        arrived = find_event(run, kind, found);
        (void)pthread_mutex_unlock(&child->mutex);
        orphaned = getppid() != run->parent;
        if (arrived || orphaned || past(&run->deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    }
    if (arrived) {
        return true;
    }
    if (orphaned) {
        fail(run, "the harness's parent went away before the %s event arrived", name);
    } else {
        fail(run, "the %s event did not arrive within %u s", name, run->test->timeout_seconds);
    }
    return false;
}

// Waits for the session's end, which must come with code.
static void expect_session_end(run_t *run, int64_t code) {
    pp_event_t event;
    if (wait_for_event(run, PP_EVENT_SESSION_ENDED, "session-ended", &event) &&
        event.code != code) {
        fail(run, "the session ended with %lld, not %lld", (long long)event.code, (long long)code);
    }
}

// --- The kinds of run ------------------------------------------------------------------------

// Joins strings into a block of NUL-terminated strings that ends with an empty one, as
// pp_session_start and pp_process_launch take them. Returns NULL for no strings, with *failed
// false, and NULL with *failed true when memory ran out.
static char *make_block(char *const strings[], size_t count, bool *failed) {
    *failed = false;
    if (count == 0U) {
        return NULL;
    }
    size_t size = 1U;
    for (size_t index = 0; index < count; index++) {
        size += strlen(strings[index]) + 1U;
    }
    char *block = malloc(size);
    if (block == NULL) {
        *failed = true;
        return NULL;
    }
    size_t used = 0U;
    for (size_t index = 0; index < count; index++) {
        const size_t length = strlen(strings[index]) + 1U;
        memcpy(block + used, strings[index], length);
        used += length;
    }
    block[used] = '\0';
    return block;
}

static pp_status_t start_session(const run_t *run) {
    bool blocked_failed = false;
    bool helpers_failed = false;
    char *blocked =
        make_block(run->test->blocked_programs, run->test->blocked_program_count, &blocked_failed);
    char *helpers =
        make_block(run->test->helper_programs, run->test->helper_program_count, &helpers_failed);
    if (blocked_failed || helpers_failed) {
        free(blocked);
        free(helpers);
        return PP_E_OUT_OF_MEMORY;
    }
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture =
            run->test->architecture == PP_CASE_X86 ? PP_ARCHITECTURE_I686 : PP_ARCHITECTURE_X86_64,
        .prefix_folder = run->paths->prefix,
        .runtime_folder = run->paths->runtime,
        .environment = run->environment,
        .shader_cache_folder = run->paths->shader_cache,
        // The session maps the folder of a program with program_folder as D:.
        .install_folder = blocked == NULL && helpers == NULL ? NULL : "D:\\",
        .blocked_programs = blocked,
        .helper_programs = helpers,
    };
    const pp_status_t status = pp_session_start(&config);
    free(blocked);
    free(helpers);
    // The session loaded the Wine runtime: the list of images names it now.
    write_images(run->paths->logs);
    return status;
}

// Waits until the JIT state is wanted, reading it every 10 ms until the run's deadline; fails the
// run when the state becomes failed first, or does not come in time.
static bool wait_for_jit_state(run_t *run, pp_jit_state_t wanted, const char *name) {
    for (;;) {
        pp_jit_status_t status;
        memset(&status, 0, sizeof status);
        status.struct_size = (uint32_t)sizeof status;
        if (!expect(run, "pp_jit_get_state", pp_jit_get_state(&status), PP_OK)) {
            return false;
        }
        if (status.state == wanted) {
            return true;
        }
        if (status.state == PP_JIT_STATE_FAILED) {
            fail(run, "the JIT state became failed, with failure %d, before it became %s",
                 (int)status.failure, name);
            return false;
        }
        if (past(&run->deadline)) {
            fail(run, "the JIT state did not become %s within %u s", name,
                 run->test->timeout_seconds);
            return false;
        }
        run_main_loop(run, PP_CHILD_JIT_STEP_NANOSECONDS);
    }
}

// Makes the JIT state ready, the precondition of pp_session_start (C-0005 section 2). Single
// mode sets the answer of the test builds, because its FEX maps its code with MAP_JIT and no pool
// exists. Pool mode runs the sequence of C-0006 section 3 against the macOS backend's simulated
// broker (docs/design/jit.md sections 2, 6 and 11): it plants the memory limit, which the
// provider reads for the pool's size, opens the enabler, which makes the simulated broker attach,
// chooses the plan with two image regions for a case that asks for them, requests the pool once
// the state is debugger_attached, and waits for ready, after which the provider has mapped every
// region twice, verified it, and the debugger is gone.
static bool prepare_jit(run_t *run) {
    if (!run->paths->pool) {
        (void)pp_test_jit_set_ready(1U);
        return true;
    }
    const uint32_t pool_mib =
        run->test->pool_mib != 0U ? (uint32_t)run->test->pool_mib : PP_JIT_POOL_DEFAULT_MIB;
    pp_status_t status = pp_test_set_memory_stub(PP_CHILD_MEMORY_LIMIT, 0U);
    if (!expect(run, "pp_test_set_memory_stub", status, PP_OK)) {
        return false;
    }
    if (run->test->pool_image_regions > 1U) {
        status = pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_IMAGES2);
        if (!expect(run, "pp_test_jit_set_layout_plan", status, PP_OK)) {
            return false;
        }
    }
    status = pp_jit_set_enabler_opened(1U);
    if (!expect(run, "pp_jit_set_enabler_opened", status, PP_OK) ||
        !wait_for_jit_state(run, PP_JIT_STATE_DEBUGGER_ATTACHED, "debugger_attached")) {
        return false;
    }
    status = pp_jit_request_pool(pool_mib);
    if (!expect(run, "pp_jit_request_pool", status, PP_OK)) {
        return false;
    }
    return wait_for_jit_state(run, PP_JIT_STATE_READY, "ready");
}

// Reads a counter of the pool, and fails the run when the runtime's line has none of that name.
static bool pool_counter(run_t *run, const char *counters, const char *name, uint64_t *value) {
    if (pp_pool_counter(counters, name, value)) {
        return true;
    }
    fail(run, "the runtime's counters of the JIT code pool have no %s", name);
    return false;
}

// Whether the run used the JIT code pool, so that its counters say something: a program ran in pool
// mode. Wine refuses the program of a case with taken addresses, and one that may not start, before
// it maps an image with native code and before the translator starts, and that of a refused launch
// before it has a process, so there the pool stays unused. The walk of the address map
// (check_addresses) covers those cases like the others.
static bool used_pool(const run_t *run) {
    if (!run->paths->pool || pp_case_never_runs(run->test)) {
        return false;
    }
    return (run->test->kind == PP_CASE_PROGRAM && run->result->has_exit_code) != 0;
}

// Checks how many images found no room in the pool's image regions. The number is 0, unless the
// case's processes map more images than those regions hold, when at least one must be refused.
static void check_image_refusals(run_t *run, uint64_t refusals) {
    const bool wanted = run->test->pool_check == PP_POOL_CHECK_IMAGES;
    if (wanted && refusals == 0U) {
        fail(run, "the JIT code pool refused no image");
    }
    if (!wanted && refusals != 0U) {
        fail(run, "%llu images found no room in the image regions of the JIT code pool",
             (unsigned long long)refusals);
    }
}

// Checks what the runtime logged about the ranges for generated code that the pool handed out, and
// that the fork flushed the instruction cache for them. The host has stopped, so every line of the
// log has arrived.
static void check_generated_code(run_t *run, uint64_t allocations, uint64_t icache_flushes,
                                 uint64_t icache_flush_bytes) {
    (void)pthread_mutex_lock(&run->child->mutex);
    const uint64_t code_ranges = run->child->code_ranges;
    const bool code_ranges_unordered = run->child->code_ranges_unordered;
    (void)pthread_mutex_unlock(&run->child->mutex);
    // Each range has a line of its own in the log when it is handed out, which is all that the log
    // of a program holds that never got to its end. Another process of the session may get a range
    // after the one whose counters these are, so there may be more lines than the counters say.
    if (code_ranges < allocations || code_ranges_unordered) {
        fail(run,
             "the runtime logged %llu ranges for generated code%s, and the pool handed out %llu",
             (unsigned long long)code_ranges, code_ranges_unordered ? ", out of order" : "",
             (unsigned long long)allocations);
    }
    // Generated code is invalidated in the instruction cache by NtFlushInstructionCache, on its
    // execute addresses (docs/design/runtime-ios.md section 4.3): FEX calls it for its dispatcher
    // and for every block. A run in which the pool handed out ranges and the fork flushed nothing
    // is what the iOS build did until it flushed anything: the cache may have held the code in its
    // old form while it ran.
    if (allocations > 0U && icache_flushes == 0U) {
        fail(run,
             "the JIT code pool handed out %llu ranges and the fork flushed the instruction "
             "cache for none of them (icache_flushes 0)",
             (unsigned long long)allocations);
    }
    if (icache_flush_bytes < icache_flushes) {
        fail(run, "the fork counted %llu bytes in %llu flushes of the instruction cache",
             (unsigned long long)icache_flush_bytes, (unsigned long long)icache_flushes);
    }
}

// Judges the share of the pool that each process got against its role. The programs of a case
// with a second process are the harness's own launches, of which the host sends no events.
static void check_code_shares(run_t *run, const pp_code_shares_t *shares) {
    unsigned launches = 0U;
    if (run->test->has_second_process) {
        // The launches stop at one that fails, and the run failed for it already: how many shares
        // there should be is then not known.
        if (!run->second_passed) {
            return;
        }
        launches = run->test->second_process.launches;
    }
    char reason[PP_RESULT_TEXT_SIZE];
    if (!pp_code_shares_judge(shares, &run->child->events, run->process, launches, reason,
                              sizeof reason)) {
        fail(run, "%s", reason);
    }
}

// In pool mode, after a program ran and the host stopped, so that every log line has arrived:
// puts the pool's counters into the result and checks them. The translator's code came from the
// pool, at least its dispatcher and one code buffer, no host page outside the pool became
// executable besides the native PE images, which the fork counts apart until their code moves
// into the pool, the images' data pages were reprotected in place with their maxima lowered (the
// simulated regions have the maximum that lets the fork's in-place path run, as an image region's
// does on a device), no call on the pool's memory was refused, and the case's pool check holds.
static void check_pool(run_t *run) {
    if (!used_pool(run)) {
        return;
    }
    char counters[PP_RESULT_TEXT_SIZE];
    char icache[PP_RESULT_TEXT_SIZE];
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool seen = run->child->pool_seen;
    (void)snprintf(counters, sizeof counters, "%s", run->child->pool);
    const bool icache_seen = run->child->icache_seen;
    (void)snprintf(icache, sizeof icache, "%s", run->child->icache);
    const pp_code_shares_t shares = run->child->shares;
    (void)pthread_mutex_unlock(&run->child->mutex);
    if (!seen) {
        fail(run, "the runtime logged no counters of the JIT code pool");
        return;
    }
    pp_run_result_set_pool(run->result, counters);
    if (!icache_seen) {
        fail(run, "the runtime logged no counters of the instruction cache flushes");
        return;
    }
    pp_run_result_set_icache(run->result, icache);
    check_code_shares(run, &shares);
    uint64_t allocations = 0U;
    uint64_t frees = 0U;
    uint64_t refusals = 0U;
    uint64_t outside = 0U;
    uint64_t image_outside = 0U;
    uint64_t image_code = 0U;
    uint64_t image_bytes = 0U;
    uint64_t image_regions = 0U;
    uint64_t image_refusals = 0U;
    uint64_t data_pages = 0U;
    uint64_t maxima_lowered = 0U;
    uint64_t vm_calls = 0U;
    uint64_t vm_failures = 0U;
    uint64_t icache_flushes = 0U;
    uint64_t icache_flush_bytes = 0U;
    if (!pool_counter(run, counters, "allocations", &allocations) ||
        !pool_counter(run, counters, "frees", &frees) ||
        !pool_counter(run, counters, "refusals", &refusals) ||
        !pool_counter(run, counters, "exec_pages_outside_pool", &outside) ||
        !pool_counter(run, counters, "image_exec_pages_outside_pool", &image_outside) ||
        !pool_counter(run, counters, "pool_pe_code_bytes", &image_code) ||
        !pool_counter(run, counters, "pool_pe_bytes", &image_bytes) ||
        !pool_counter(run, counters, "pool_pe_regions", &image_regions) ||
        !pool_counter(run, counters, "pool_pe_refusals", &image_refusals) ||
        !pool_counter(run, counters, "pool_pe_data_pages", &data_pages) ||
        !pool_counter(run, counters, "pool_pe_maxima_lowered", &maxima_lowered) ||
        !pool_counter(run, counters, "pool_vm_calls", &vm_calls) ||
        !pool_counter(run, counters, "pool_vm_failures", &vm_failures) ||
        !pool_counter(run, icache, "icache_flushes", &icache_flushes) ||
        !pool_counter(run, icache, "icache_flush_bytes", &icache_flush_bytes)) {
        return;
    }
    if (image_outside != 0U) {
        fail(run, "%llu host pages of images outside the JIT code pool became executable",
             (unsigned long long)image_outside);
    }
    if (image_code == 0U) {
        fail(run, "the JIT code pool holds no native code of an image");
    }
    // Pool layout D2 (docs/design/runtime-ios.md section 5.5): the pages of an image's data stay
    // pool memory, which the fork reprotects in place and lowers the maximum of, so that it never
    // runs code again; an image lies in the image regions only, as many as the case asks for
    // (the fork reads that number from the maxima of the views that the host kept), and none was
    // refused for want of room, unless the case wants that; and the system refused no call on the
    // pool's memory, each of which the fork counts and logs.
    if (data_pages == 0U) {
        fail(run, "the JIT code pool reprotected no page of an image's data in place");
    }
    // The counter of lowered maxima holds the pages of native code too, so this is a lower bound
    // that catches a fork which lowers none; a call that the system refused is counted apart and
    // fails the case below.
    if (maxima_lowered < data_pages) {
        fail(run,
             "the JIT code pool lowered the maxima of %llu pages, fewer than the %llu pages of "
             "data",
             (unsigned long long)maxima_lowered, (unsigned long long)data_pages);
    }
    if (image_regions != run->test->pool_image_regions) {
        fail(run,
             "the fork kept %llu regions of the JIT code pool for images, and the case asks for %u",
             (unsigned long long)image_regions, run->test->pool_image_regions);
    }
    check_image_refusals(run, image_refusals);
    if (image_bytes > image_regions * PP_CHILD_REGION_BYTES) {
        fail(run, "the images' spans add up to %llu bytes, more than the %llu image regions hold",
             (unsigned long long)image_bytes, (unsigned long long)image_regions);
    }
    if (vm_calls == 0U) {
        fail(run, "the JIT code pool counted no call on its memory");
    }
    if (vm_failures != 0U) {
        fail(run, "the system refused %llu of %llu calls on the JIT code pool's memory",
             (unsigned long long)vm_failures, (unsigned long long)vm_calls);
    }
    if (allocations < 2U) {
        fail(run, "the JIT code pool handed out %llu ranges, fewer than the translator's two",
             (unsigned long long)allocations);
    }
    check_generated_code(run, allocations, icache_flushes, icache_flush_bytes);
    if (outside != 0U) {
        fail(run, "%llu host pages outside the JIT code pool became executable",
             (unsigned long long)outside);
    }
    if (run->test->pool_check == PP_POOL_CHECK_REFUSAL && refusals == 0U) {
        fail(run, "the JIT code pool refused no request");
    }
    if (run->test->pool_check == PP_POOL_CHECK_EVICT && (allocations < 4U || frees == 0U)) {
        fail(run,
             "the JIT code pool handed out %llu ranges and got %llu back, which is not what "
             "a code buffer that filled more than once leaves",
             (unsigned long long)allocations, (unsigned long long)frees);
    }
}

// In pool mode, once the session has ended and before the host stops, so that the pool's
// regions are still known: walks the address map with the host's test build, puts what it found
// and what the runtime logged of the session's window into the result, and checks it. No
// executable page lies outside the pool's execute views, the images that the system's loader
// mapped and the memory that the system shares between processes; this is the check that does
// not rely on the fork's own counters. No page is writable and executable at once by its current
// protection, the pool's views included (C-0006 section 3 step 4, C-0012 section 3). The maximum
// protection is no part of that rule, and the walk measures it: the executable pages of the
// views that keep the write bit in theirs may lie in the image regions only, the last views,
// which keep the debugger's maximum for the pages that no image has taken, and no page of those
// views that is not executable may have a maximum that allows it, which is the data of an image
// whose maximum the fork lowered. In the small and the phone's map, the session left the host its
// room below the limit.
static void check_addresses(run_t *run) {
    if (!run->paths->pool) {
        return;
    }
    const bool limited = run->paths->address_map != PP_ADDRESS_MAP_FULL;
    const uint64_t limit = limited ? PP_ADDRESS_MAP_SMALL_LIMIT : 0U;
    pp_address_map_t map;
    if (!pp_address_map_walk(limit, false, &map)) {
        fail(run, "the system refused the walk of the address map");
        return;
    }
    uint64_t reserved_address = 0U;
    uint64_t reserved_size = 0U;
    (void)pp_address_space_reservation(&reserved_address, &reserved_size);
    char window[PP_RESULT_TEXT_SIZE];
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool window_seen = run->child->window_seen;
    (void)snprintf(window, sizeof window, "%s", run->child->window);
    (void)pthread_mutex_unlock(&run->child->mutex);
    char numbers[PP_RESULT_TEXT_SIZE];
    (void)snprintf(
        numbers, sizeof numbers,
        "exec_pages_other %llu exec_pages_pool %llu exec_pages_images %llu "
        "exec_pages_shared %llu free_below_limit %llu largest_free %llu "
        "max_address %llu blocked %llu reserved_exe_bytes %llu wx_pages %llu "
        "pool_max_writable_pages %llu pool_kept_max_writable_pages %llu "
        "pool_kept_data_max_exec_pages %llu%s%s",
        (unsigned long long)map.exec_pages_other, (unsigned long long)map.exec_pages_pool,
        (unsigned long long)map.exec_pages_images, (unsigned long long)map.exec_pages_shared,
        (unsigned long long)map.free_below_limit, (unsigned long long)map.largest_free_below_limit,
        (unsigned long long)map.max_address, (unsigned long long)run->blocked,
        (unsigned long long)reserved_size, (unsigned long long)map.wx_pages,
        (unsigned long long)map.pool_max_writable_pages,
        (unsigned long long)map.pool_kept_max_writable_pages,
        (unsigned long long)map.pool_kept_data_max_exec_pages, window_seen ? " " : "", window);
    pp_run_result_set_address(run->result, numbers);
    if (map.wx_pages != 0U) {
        fail(run,
             "%llu host pages are writable and executable at once, the first in the region at "
             "%llx of %llu bytes",
             (unsigned long long)map.wx_pages, (unsigned long long)map.first_wx_address,
             (unsigned long long)map.first_wx_size);
    }
    // The views of the regions of generated code lose their maximum (the provider), and the
    // fork lowers that of every page that an image takes, so what keeps the write bit lies in
    // a view that keeps the debugger's maximum, an image region's, which the host's registry
    // marks and the walk counts apart. The executable pages of any other view that could be made
    // writable are a region of generated code that kept its maximum.
    if (map.pool_max_writable_pages != map.pool_kept_max_writable_pages) {
        fail(run,
             "%llu executable pages of the pool's views that lost their maximum protection could "
             "be made writable, because their maximum allows it",
             (unsigned long long)(map.pool_max_writable_pages - map.pool_kept_max_writable_pages));
    }
    // The pages of an image's data are read-write in place, and the fork lowers their maximum so
    // that they never run code again. A page of an image region that is not executable and
    // whose maximum allows it is one whose maximum was not lowered.
    if (map.pool_kept_data_max_exec_pages != 0U) {
        fail(run,
             "%llu pages of the image regions that are not executable could be made executable, "
             "because their maximum protection allows it",
             (unsigned long long)map.pool_kept_data_max_exec_pages);
    }
    if (map.exec_pages_other != 0U) {
        fail(run,
             "%llu executable host pages lie outside the JIT code pool and the system's images, "
             "the first in the region at %llx of %llu bytes",
             (unsigned long long)map.exec_pages_other, (unsigned long long)map.first_other_address,
             (unsigned long long)map.first_other_size);
    }
    // The walk's free count does not need the fork's line; the line itself is the fork's report
    // of the window, and a session of a limited map that logged none is not the session that
    // this case means to check.
    if (limited && !window_seen) {
        fail(run, "the runtime logged no line about the window of addresses that it reserved");
    }
    // The planted map's session does not start, so no walk judges it.
    const uint64_t min_free = run->paths->address_map == PP_ADDRESS_MAP_PHONE
                                  ? PP_ADDRESS_MAP_PHONE_MIN_FREE
                                  : PP_ADDRESS_MAP_MIN_FREE;
    if ((run->paths->address_map == PP_ADDRESS_MAP_SMALL ||
         run->paths->address_map == PP_ADDRESS_MAP_PHONE) &&
        map.free_below_limit < min_free) {
        fail(run, "the session left only %llu MiB of addresses free below the limit of the map",
             map.free_below_limit / (UINT64_C(1024) * 1024U));
    }
}

// For a limited address map, before the host starts: maps inaccessible memory over every free range
// from its limit up, and plants the limit for the session, with the budget of the map that the case
// runs in.
static bool prepare_address_map(run_t *run) {
    if (run->paths->address_map == PP_ADDRESS_MAP_FULL) {
        return true;
    }
    char error[PP_RESULT_TEXT_SIZE];
    if (!pp_address_map_block(PP_ADDRESS_MAP_SMALL_LIMIT, &run->blocked, error, sizeof error)) {
        fail(run, "the limited address map could not be made: %s", error);
        return false;
    }
    uint64_t budget = PP_ADDRESS_MAP_SMALL_BUDGET;
    if (run->paths->address_map == PP_ADDRESS_MAP_SMALL_UNBOUNDED) {
        budget = PP_ADDRESS_MAP_UNBOUNDED_BUDGET;
    } else if (run->paths->address_map == PP_ADDRESS_MAP_PHONE) {
        budget = PP_ADDRESS_MAP_PHONE_BUDGET;
    }
    pp_address_space_set_session_limits(PP_ADDRESS_MAP_SMALL_LIMIT, budget);
    return true;
}

// Takes the addresses that the case's program needs, before the host can reserve them.
static bool take_addresses(run_t *run) {
    char error[PP_RESULT_TEXT_SIZE];
    if (run->test->taken == PP_CASE_TAKEN_IMAGE_BASE) {
        bool was_taken = false;
        if (!pp_address_map_take_image_base(&was_taken, error, sizeof error)) {
            fail(run, "the image base could not be taken: %s", error);
            return false;
        }
        write_line(s_diagnostics, "paneport_harness: ",
                   was_taken ? "the image base was taken already" : "took the image base");
    }
    if (run->test->taken == PP_CASE_TAKEN_WINDOWS) {
        uint64_t pages = 0U;
        if (!pp_address_map_take_windows(&pages, error, sizeof error)) {
            fail(run, "the windows of 4 GiB could not be taken: %s", error);
            return false;
        }
        char line[PP_RESULT_TEXT_SIZE];
        (void)snprintf(line, sizeof line, "took a page in each of %llu ranges of 4 GiB",
                       (unsigned long long)pages);
        write_line(s_diagnostics, "paneport_harness: ", line);
    }
    return true;
}

// --- The display cases ------------------------------------------------------------------------

// The size of a display case's display, as the host's interface takes it.
static pp_display_size_t display_size(const pp_case_display_t *display) {
    return (pp_display_size_t){
        .struct_size = (uint32_t)sizeof(pp_display_size_t),
        .width = display->width,
        .height = display->height,
        .scale = display->scale,
        .refresh_rate = display->refresh_rate,
    };
}

// Makes the harness's layer and attaches it before the session starts, as the app attaches its
// game view's. Returns NULL after a failure.
static pp_layer_host_t *attach_display(run_t *run) {
    const pp_case_display_t *display = &run->test->display;
    char error[PP_RESULT_TEXT_SIZE];
    pp_layer_host_t *layer =
        pp_layer_host_create(display->width, display->height, display->scale, error, sizeof error);
    if (layer == NULL) {
        fail(run, "the harness's layer could not be made: %s", error);
        return NULL;
    }
    char line[PP_RESULT_TEXT_SIZE];
    (void)snprintf(line, sizeof line,
                   "the layer is %ux%u points at scale %u on the Metal device %s", display->width,
                   display->height, display->scale, pp_layer_host_device(layer));
    write_line(s_diagnostics, "paneport_harness: ", line);
    const pp_display_size_t size = display_size(display);
    if (!expect(run, "pp_display_attach", pp_display_attach(pp_layer_host_layer(layer), &size),
                PP_OK)) {
        pp_layer_host_free(layer);
        return NULL;
    }
    return layer;
}

// Waits for the program's line of an image and returns its color; fails the run when the process
// ended or the run's deadline passed without one.
static bool wait_for_painted(run_t *run, uint32_t number, pp_layer_color_t *color) {
    child_t *child = run->child;
    pp_event_t exited;
    bool arrived = false;
    for (;;) {
        (void)pthread_mutex_lock(&child->mutex);
        arrived = child->painted >= number;
        const bool ended = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
        *color = child->painted_color;
        (void)pthread_mutex_unlock(&child->mutex);
        if (arrived || ended || getppid() != run->parent || past(&run->deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    }
    if (!arrived) {
        fail(run, "the program painted no image %u", number);
    }
    return arrived;
}

// Waits until the program was told `count` times that it has the focus (active) or that it lost it;
// fails the run when the process ended or the run's deadline passed without that. A thread of the
// driver tells the program, so the harness waits for the lines. It calls this only after a step
// that went well, when the driver must have sent them, so a failed first half reaches no wait.
// When a line never comes, window.exe's own waits of 60 s each end (two of them when the first
// deactivation is missing) and the program exits, so the process's end bounds the wait before the
// case's deadline.
static bool wait_for_activation(run_t *run, bool active, uint32_t count) {
    child_t *child = run->child;
    pp_event_t exited;
    bool arrived = false;
    for (;;) {
        (void)pthread_mutex_lock(&child->mutex);
        arrived = (active ? child->activations : child->deactivations) >= count;
        const bool ended = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
        (void)pthread_mutex_unlock(&child->mutex);
        if (arrived || ended || getppid() != run->parent || past(&run->deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    }
    if (!arrived) {
        fail(run, active ? "the program was not told that it got the focus again"
                         : "the program was not told that it lost the focus");
    }
    return arrived;
}

static bool near(uint8_t left, uint8_t right) { return abs((int)left - (int)right) <= 2; }

// Whether an image has the size and, within 2 of 255 at every point, the color.
static bool shows(const pp_layer_image_t *image, uint32_t width, uint32_t height,
                  const pp_layer_color_t *color) {
    if (image->count == 0U || image->width != width || image->height != height) {
        return false;
    }
    for (size_t index = 0U; index < PP_LAYER_POINTS; index++) {
        if (!near(image->colors[index].red, color->red) ||
            !near(image->colors[index].green, color->green) ||
            !near(image->colors[index].blue, color->blue)) {
            return false;
        }
    }
    return true;
}

// Waits for the program's image of the given number and its arrival in the layer as a present after
// the given count of them, and fails the run with what the layer shows instead. After an attach or
// a resize the driver presents only once the main thread has given the layer the image's
// properties, in a job of the main dispatch queue, so the image comes after at least one run of
// the main loop, which these waits make.
static bool expect_image(run_t *run, pp_layer_host_t *layer, uint32_t number,
                         const pp_case_display_t *display, uint32_t after) {
    pp_layer_color_t color;
    if (!wait_for_painted(run, number, &color)) {
        return false;
    }
    const uint32_t width = (uint32_t)display->width * display->scale;
    const uint32_t height = (uint32_t)display->height * display->scale;
    struct timespec deadline;
    (void)clock_gettime(CLOCK_MONOTONIC, &deadline);
    deadline.tv_sec += PP_CHILD_IMAGE_SECONDS;
    pp_layer_image_t image;
    pp_layer_host_read(layer, &image);
    while ((image.count <= after || !shows(&image, width, height, &color)) && !past(&deadline)) {
        run_main_loop(run, PP_CHILD_IMAGE_STEP_NANOSECONDS);
        pp_layer_host_read(layer, &image);
    }
    const pp_layer_color_t *read = image.colors;
    char text[PP_RESULT_TEXT_SIZE];
    (void)snprintf(text, sizeof text,
                   "image %u: %u presents, %ux%u, presentedTime %.3f, read %u %u %u, %u %u %u, "
                   "%u %u %u, %u %u %u, %u %u %u, the program painted %u %u %u at %ux%u",
                   number, image.count, image.width, image.height, image.presented_time,
                   read[0].red, read[0].green, read[0].blue, read[1].red, read[1].green,
                   read[1].blue, read[2].red, read[2].green, read[2].blue, read[3].red,
                   read[3].green, read[3].blue, read[4].red, read[4].green, read[4].blue, color.red,
                   color.green, color.blue, width, height);
    write_line(s_diagnostics, "paneport_harness: ", text);
    if (image.count > after && shows(&image, width, height, &color)) {
        return true;
    }
    fail(run, "the layer does not show the image: %s", text);
    return false;
}

// Plants the case's memory stub, after the pool's in pool mode, so that the session derives the
// physical memory that Windows sees from it.
static bool plant_memory(run_t *run) {
    const pp_case_t *test = run->test;
    if (!test->has_memory) {
        return true;
    }
    const pp_status_t status =
        pp_test_set_memory_stub((uint64_t)test->memory_available_mib * PP_CHILD_MIB,
                                (uint64_t)test->memory_footprint_mib * PP_CHILD_MIB);
    return expect(run, "pp_test_set_memory_stub", status, PP_OK);
}

// Opens the memory tier of a case with memory_tier, with its file in the case's log folder: "on"
// keeps no free space in reserve, and "refuse" keeps more than any volume has.
static bool open_tier(run_t *run) {
    const pp_case_tier_t tier = run->test->memory_tier;
    child_t *child = run->child;
    if (tier == PP_CASE_TIER_OFF) {
        return true;
    }
    const int length = snprintf(child->tier_mark, sizeof child->tier_mark, "%s/%s",
                                run->paths->prefix, PP_CHILD_TIER_FILE);
    if (length <= 0 || (size_t)length >= sizeof child->tier_mark) {
        child->tier_mark[0] = '\0';
        fail(run, "the path of %s is too long", PP_CHILD_TIER_FILE);
        return false;
    }
    // A file of an earlier run would let the program go on before the counters are read.
    if (unlink(child->tier_mark) != 0 && errno != ENOENT) {
        fail(run, "cannot remove %s from an earlier run", PP_CHILD_TIER_FILE);
        return false;
    }
    const uint64_t reserve = tier == PP_CASE_TIER_ON ? 0U : UINT64_MAX;
    return expect(run, "pp_test_memory_tier_open", pp_test_memory_tier_open(child->logs, reserve),
                  PP_OK);
}

// Checks what the tier's counters said at the program's three lines: with the tier on, the
// program's 256 MiB were in the tier, the 128 MiB of its reservation came back when they were
// decommitted, and all came back once they were freed; with a tier that refuses, none was. Every
// line of the program has arrived once its process ended.
static void check_tier(run_t *run) {
    const pp_case_tier_t tier = run->test->memory_tier;
    if (tier == PP_CASE_TIER_OFF) {
        return;
    }
    child_t *child = run->child;
    (void)pthread_mutex_lock(&child->mutex);
    const bool committed_seen = child->tier_committed_seen;
    const bool decommitted_seen = child->tier_decommitted_seen;
    const bool freed_seen = child->tier_freed_seen;
    const bool mark_failed = child->tier_mark_failed;
    const uint64_t committed = child->tier_committed_mapped;
    const uint32_t committed_refused = child->tier_committed_refused;
    const uint64_t decommitted = child->tier_decommitted_mapped;
    const uint64_t freed = child->tier_freed_mapped;
    const uint32_t refused = child->tier_freed_refused;
    const uint32_t punch_failures = child->tier_freed_punch_failures;
    (void)pthread_mutex_unlock(&child->mutex);
    char line[PP_CHILD_LINE_SIZE];
    (void)snprintf(line, sizeof line,
                   "memory tier: mapped %" PRIu64 " with the blocks committed, %" PRIu64
                   " with the reservation's decommitted, %" PRIu64 " once freed; refused %" PRIu32
                   "; punch failures %" PRIu32,
                   committed, decommitted, freed, refused, punch_failures);
    write_line(s_diagnostics, "paneport_harness: ", line);
    if (!committed_seen || !decommitted_seen || !freed_seen) {
        fail(run, "the program did not say that its blocks were committed, decommitted and freed");
        return;
    }
    if (mark_failed) {
        fail(run, "cannot make the file %s for the program", PP_CHILD_TIER_FILE);
    }
    if (tier == PP_CASE_TIER_REFUSE) {
        if (committed != 0U || refused == 0U) {
            fail(run,
                 "the tier that refuses every commit backed %" PRIu64 " bytes and refused %" PRIu32
                 " commits",
                 committed, refused);
        }
        return;
    }
    if (committed < PP_CHILD_TIER_BYTES || committed - freed != PP_CHILD_TIER_BYTES) {
        fail(run,
             "the tier backed %" PRIu64 " bytes with the program's blocks committed and %" PRIu64
             " once they were freed, not their %" PRIu64 " more",
             committed, freed, PP_CHILD_TIER_BYTES);
    }
    if (committed - decommitted != PP_CHILD_TIER_DECOMMITTED_BYTES) {
        fail(run,
             "the tier backed %" PRIu64 " bytes once the reservation's blocks were decommitted, "
             "not %" PRIu64 " less than the %" PRIu64 " with the blocks committed",
             decommitted, PP_CHILD_TIER_DECOMMITTED_BYTES, committed);
    }
    if (committed_refused != 0U) {
        fail(run, "the tier refused %" PRIu32 " commits", committed_refused);
    }
    if (punch_failures != 0U) {
        fail(run, "the system did not free the blocks of %" PRIu32 " runs of the tier",
             punch_failures);
    }
}

// Closes the memory tier of a case with memory_tier, once nothing of the session runs.
static void close_tier(run_t *run) {
    if (run->test->memory_tier != PP_CASE_TIER_OFF) {
        (void)expect(run, "pp_test_memory_tier_close", pp_test_memory_tier_close(), PP_OK);
    }
}

// Makes an empty file in the prefix, for which the program polls: PP_CHILD_DETACHED_FILE once the
// display is detached, or PP_CHILD_READ_FILE once the layer is read.
static void make_mark(run_t *run, const char *name) {
    char path[PATH_MAX];
    (void)snprintf(path, sizeof path, "%s/%s", run->paths->prefix, name);
    FILE *file = fopen(path, "wb");
    if (file == NULL || fclose(file) != 0) {
        fail(run, "cannot make the file %s for the program", name);
    }
}

// Waits until no presented handler has added an image for a while, for five seconds at most, and
// returns how many images the layer got.
static uint32_t settled_count(const run_t *run, pp_layer_host_t *layer) {
    pp_layer_image_t image;
    pp_layer_host_read(layer, &image);
    uint32_t count = image.count;
    uint32_t same = 0U;
    for (uint32_t reads = 0U; reads < 100U && same < 10U; reads++) {
        run_main_loop(run, PP_CHILD_SETTLE_NANOSECONDS);
        pp_layer_host_read(layer, &image);
        same = image.count == count ? same + 1U : 0U;
        count = image.count;
    }
    return count;
}

// Detaches the display and attaches the same layer again while the program still shows its second
// image, as the app does when its scene deactivates and is active again (display-driver.md section
// 4): the driver must present the windows anew, without the program painting anything, and it
// tells the program that it lost the focus and got it back. The program was told once, at its
// start, that it has the focus, so the wait after the attach is for the second time. Returns true
// only when every step went well, so that the caller waits for nothing that cannot come.
static bool reattach_display(run_t *run, pp_layer_host_t *layer) {
    if (!expect(run, "pp_display_detach before another attach", pp_display_detach(), PP_OK)) {
        return false;
    }
    const uint32_t before = settled_count(run, layer);
    if (!wait_for_activation(run, false, 1U)) {
        return false;
    }
    const pp_display_size_t size = display_size(&run->test->resize);
    if (!expect(run, "pp_display_attach after a detach",
                pp_display_attach(pp_layer_host_layer(layer), &size), PP_OK) ||
        !expect_image(run, layer, 2U, &run->test->resize, before)) {
        return false;
    }
    return wait_for_activation(run, true, 2U);
}

// A case without a resize: the program paints without a pause, so that its thread nearly always
// holds the driver's lock, and the harness ends it there. The detach must return all the same.
static void end_painting(run_t *run, pp_layer_host_t *layer, uint64_t process) {
    (void)expect_image(run, layer, 1U, &run->test->display, PP_CHILD_REPAINTS);
    (void)expect(run, "pp_process_terminate", pp_process_terminate(process, run->test->exit_code),
                 PP_OK);
    pp_event_t exited;
    (void)wait_for_event(run, PP_EVENT_PROCESS_EXITED, "process-exited", &exited);
    struct timespec deadline;
    (void)clock_gettime(CLOCK_MONOTONIC, &deadline);
    deadline.tv_sec += PP_CHILD_DETACH_SECONDS;
    (void)expect(run, "pp_display_detach", pp_display_detach(), PP_OK);
    if (past(&deadline)) {
        fail(run, "pp_display_detach took more than %d seconds", PP_CHILD_DETACH_SECONDS);
    }
}

// How many presents the host has counted since the process started.
static uint64_t presents_counted(run_t *run) {
    uint32_t count = 0U;
    uint64_t first = 0U;
    uint64_t total = 0U;
    (void)expect(run, "pp_frames_read", pp_frames_read(0U, NULL, 0U, &count, &first, &total),
                 PP_OK);
    return total;
}

// Waits until the host has counted a present with this number, and fails the run when the process
// ended, or the run's deadline passed, before that. It looks every millisecond, so that it returns
// early in the period of the present's cap.
static void wait_for_present(run_t *run, uint64_t number) {
    child_t *child = run->child;
    while (presents_counted(run) < number) {
        pp_event_t exited;
        (void)pthread_mutex_lock(&child->mutex);
        const bool ended = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
        (void)pthread_mutex_unlock(&child->mutex);
        if (ended || getppid() != run->parent || past(&run->deadline)) {
            fail(run, "the program made too few presents before its end");
            return;
        }
        run_main_loop(run, PP_CHILD_MILLISECOND);
    }
}

// A case with a frame rate cap and without an image: the program presents until the harness ends
// it, half a period after a present, when the thread that presents waits for the next turn. The
// detach must not wait for a drawable of that thread. The time is that of the detach alone.
static void end_capped_program(run_t *run, uint64_t process) {
    wait_for_present(run, presents_counted(run) + PP_CHILD_CAPPED_PRESENTS);
    run_main_loop(run, 500L * PP_CHILD_MILLISECOND / (long)run->test->frame_rate_cap);
    // How far into the period the end comes, so that a slow detach can be judged: an end near the
    // next turn can meet the thread with a drawable.
    uint64_t last_ns = 0U;
    uint32_t count = 0U;
    uint64_t first = 0U;
    uint64_t total = 0U;
    (void)expect(run, "pp_frames_read",
                 pp_frames_read(presents_counted(run) - 1U, &last_ns, 1U, &count, &first, &total),
                 PP_OK);
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    const double into_ms =
        (((double)now.tv_sec * 1.0e9) + (double)now.tv_nsec - (double)last_ns) / 1.0e6;
    (void)expect(run, "pp_process_terminate",
                 pp_process_terminate(process, (uint32_t)run->test->exit_code), PP_OK);
    pp_event_t exited;
    (void)wait_for_event(run, PP_EVENT_PROCESS_EXITED, "process-exited", &exited);
    struct timespec before;
    struct timespec after;
    (void)clock_gettime(CLOCK_MONOTONIC, &before);
    (void)expect(run, "pp_display_detach", pp_display_detach(), PP_OK);
    (void)clock_gettime(CLOCK_MONOTONIC, &after);
    const double took_ms = ((double)(after.tv_sec - before.tv_sec) * 1.0e3) +
                           ((double)(after.tv_nsec - before.tv_nsec) / 1.0e6);
    char summary[PP_RESULT_TEXT_SIZE];
    (void)snprintf(summary, sizeof summary,
                   "the program with a cap was ended %.1f ms after a present, and the detach took "
                   "%.1f ms",
                   into_ms, took_ms);
    write_line(s_diagnostics, "paneport harness: ", summary);
    if (took_ms > PP_CHILD_CAPPED_DETACH_MS) {
        fail(run,
             "pp_display_detach took %.0f ms after the end of a program with a cap, not %.0f "
             "at most",
             took_ms, PP_CHILD_CAPPED_DETACH_MS);
    }
}

// The first point of the last image whose color is not within 2 of the case's, as the name of the
// point, or NULL when all are. A case's image says one color for the center and one for the
// four corners.
static const char *image_mismatch(const pp_layer_image_t *image, const pp_case_image_t *wanted,
                                  size_t *index, const unsigned **expected) {
    static const char *const k_names[PP_LAYER_IMAGE_POINTS] = {
        "center", "corner 1", "corner 2", "corner 3", "corner 4",
    };
    for (size_t point = 0U; point < PP_LAYER_IMAGE_POINTS; point++) {
        const unsigned *color = point == 0U ? wanted->center : wanted->corners;
        const pp_layer_color_t *read = &image->colors[point];
        if (abs((int)read->red - (int)color[0]) > 2 || abs((int)read->green - (int)color[1]) > 2 ||
            abs((int)read->blue - (int)color[2]) > 2) {
            *index = point;
            *expected = color;
            return k_names[point];
        }
    }
    return NULL;
}

// Whether an image has the size that the case's "drawable" asks for, if there is one.
static bool has_drawable_size(const pp_case_t *test, const pp_layer_image_t *image) {
    if (test->drawable_width == 0U) {
        return true;
    }
    return (image->width == test->drawable_width && image->height == test->drawable_height) != 0;
}

// Reads the last image that reached the layer and fails the run when one of its five points
// differs from the case's colors by more than 2, or when it is not of the size that the case asks
// for. The presents are asynchronous, so it waits for the images to stop coming, then reads for up
// to PP_CHILD_IMAGE_SECONDS until the image matches.
static void check_image(run_t *run, pp_layer_host_t *layer) {
    (void)settled_count(run, layer);
    struct timespec deadline;
    (void)clock_gettime(CLOCK_MONOTONIC, &deadline);
    deadline.tv_sec += PP_CHILD_IMAGE_SECONDS;
    pp_layer_image_t image;
    size_t point = 0U;
    const unsigned *expected = NULL;
    pp_layer_host_read(layer, &image);
    const char *wrong = image_mismatch(&image, &run->test->image, &point, &expected);
    while ((image.count == 0U || wrong != NULL || !has_drawable_size(run->test, &image)) &&
           !past(&deadline)) {
        run_main_loop(run, PP_CHILD_IMAGE_STEP_NANOSECONDS);
        pp_layer_host_read(layer, &image);
        wrong = image_mismatch(&image, &run->test->image, &point, &expected);
    }
    if (image.count == 0U) {
        fail(run, "the layer got no image");
    } else if (wrong != NULL) {
        const pp_layer_color_t *read = &image.colors[point];
        fail(run, "the image's %s is %u %u %u, not %u %u %u (%u presents, %ux%u)", wrong, read->red,
             read->green, read->blue, expected[0], expected[1], expected[2], image.count,
             image.width, image.height);
    } else if (!has_drawable_size(run->test, &image)) {
        fail(run, "the image has %ux%u pixels, not %ux%u (%u presents)", image.width, image.height,
             run->test->drawable_width, run->test->drawable_height, image.count);
    }
}

// Waits until the program keeps its last frame; fails the run when the process ended or the run's
// deadline passed without that. With children.outlives_program the launched program may end before
// a program that it started, which then keeps the frame, so only the session's end says that none
// will.
static bool wait_for_hold(run_t *run) {
    child_t *child = run->child;
    const uint32_t over =
        run->test->children.outlives_program ? PP_EVENT_SESSION_ENDED : PP_EVENT_PROCESS_EXITED;
    pp_event_t exited;
    bool holding = false;
    for (;;) {
        (void)pthread_mutex_lock(&child->mutex);
        holding = child->holding;
        const bool ended = find_event(run, over, &exited);
        (void)pthread_mutex_unlock(&child->mutex);
        if (holding || ended || getppid() != run->parent || past(&run->deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    }
    if (!holding) {
        fail(run, "the program did not keep its last frame");
    }
    return holding;
}

// A case with an image: the harness reads the layer while the program keeps its last frame, since
// the driver presents the windows again once the swapchain is released, and then lets the program
// end by itself.
static void check_held_image(run_t *run, pp_layer_host_t *layer) {
    if (!wait_for_hold(run)) {
        return;
    }
    check_image(run, layer);
    make_mark(run, PP_CHILD_READ_FILE);
}

// What the harness does while the program runs: it reads the program's first image, resizes the
// layer and the display, reads the second image, and detaches the display while the program still
// runs. The program ends by itself once PP_CHILD_DETACHED_FILE is there.
static void follow_display(run_t *run, pp_layer_host_t *layer) {
    const pp_case_display_t *resized = &run->test->resize;
    bool reattached = false;
    if (expect_image(run, layer, 1U, &run->test->display, 0U)) {
        pp_layer_host_resize(layer, resized->width, resized->height, resized->scale);
        const pp_display_size_t size = display_size(resized);
        if (expect(run, "pp_display_resize", pp_display_resize(&size), PP_OK) &&
            expect_image(run, layer, 2U, resized, 0U)) {
            reattached = reattach_display(run, layer);
        }
    }
    (void)expect(run, "pp_display_detach", pp_display_detach(), PP_OK);
    // The program is told again that it lost the focus. Only a first half that went well waits
    // for it, so that a case that failed there ends as fast as before.
    if (reattached) {
        (void)wait_for_activation(run, false, 2U);
    }
    // The program paints its third image without a display: none of it may reach the layer.
    const uint32_t detached = settled_count(run, layer);
    make_mark(run, PP_CHILD_DETACHED_FILE);
    pp_layer_color_t color;
    if (wait_for_painted(run, 3U, &color)) {
        const uint32_t after = settled_count(run, layer);
        if (after != detached) {
            fail(run, "the driver presented %u images after pp_display_detach", after - detached);
        }
    }
}

// The plural ending of a count.
static const char *plural(uint64_t count) { return count == 1U ? "" : "s"; }

// Writes the changes of the layer whose count is above 0 into text, as "setDevice: 2 times,
// setPixelFormat: 1 time", or "none", cut to size.
static void describe_changes(const uint64_t counts[PP_LAYER_CHANGES], char *text, size_t size) {
    size_t used = 0U;
    text[0] = '\0';
    for (uint32_t index = 0U; index < PP_LAYER_CHANGES && used < size; index++) {
        if (counts[index] == 0U) {
            continue;
        }
        const int written = snprintf(text + used, size - used, "%s%s %llu time%s",
                                     used == 0U ? "" : ", ", pp_layer_change_name(index),
                                     (unsigned long long)counts[index], plural(counts[index]));
        if (written < 0) {
            return;
        }
        used += (size_t)written;
    }
    if (used == 0U) {
        (void)snprintf(text, size, "none");
    }
}

// A display case, once its session has stopped: where the harness's layer was changed, gave out its
// drawables and laid out its sentinel (layer_host.h). The display driver changes the layer and
// commits its transactions only on the main thread, and takes drawables only on the threads that
// present (docs/design/display-driver.md section 6). So the case fails when a change ran on another
// thread, when nextDrawable ran on the main thread, and when the sentinel was laid out on another
// thread, which a commit there does. The sentinel judges only when the system lays it out at all:
// a count of 0 on the main thread, whose own commits find it marked, means that it does not, and
// the error output then says that the layout check judged nothing. The sums go into the run's
// result, and the changes on the main thread, which include the harness's own, to the error output.
static void check_layer_threads(run_t *run, const pp_layer_host_t *layer) {
    pp_layer_threads_t threads;
    pp_layer_host_threads(layer, &threads);
    uint64_t changes_main = 0U;
    uint64_t changes_other = 0U;
    for (uint32_t index = 0U; index < PP_LAYER_CHANGES; index++) {
        changes_main += threads.changes_main[index];
        changes_other += threads.changes_other[index];
    }
    char numbers[PP_RESULT_TEXT_SIZE];
    (void)snprintf(numbers, sizeof numbers,
                   "changes_main %llu changes_other %llu next_drawable_main %llu "
                   "next_drawable_other %llu layouts_main %llu layouts_other %llu",
                   (unsigned long long)changes_main, (unsigned long long)changes_other,
                   (unsigned long long)threads.next_drawable_main,
                   (unsigned long long)threads.next_drawable_other,
                   (unsigned long long)threads.layouts_main,
                   (unsigned long long)threads.layouts_other);
    pp_run_result_set_threads(run->result, numbers);
    write_line(s_diagnostics, "paneport_harness: layer threads: ", numbers);
    char changes[PP_RESULT_TEXT_SIZE];
    describe_changes(threads.changes_main, changes, sizeof changes);
    write_line(s_diagnostics, "paneport_harness: layer changes on the main thread: ", changes);
    if (threads.layouts_main == 0U) {
        write_line(s_diagnostics, "paneport_harness: layer threads: ",
                   "the sentinel was never laid out: the layout check judged nothing");
    }
    if (changes_other > 0U) {
        describe_changes(threads.changes_other, changes, sizeof changes);
        fail(run, "the layer was changed on a thread that is not the main thread: %s", changes);
    }
    if (threads.next_drawable_main > 0U) {
        fail(run, "nextDrawable ran %llu time%s on the main thread",
             (unsigned long long)threads.next_drawable_main, plural(threads.next_drawable_main));
    }
    if (threads.layouts_other > 0U) {
        fail(run,
             "the sentinel layer was laid out %llu time%s on a thread that is not the main thread",
             (unsigned long long)threads.layouts_other, plural(threads.layouts_other));
    }
}

// Whether a wait for the program's lines should end: it has exited, the harness's parent has gone
// or the run's deadline has passed.
static bool input_cancelled(void *context) {
    run_t *run = context;
    pp_event_t exited;
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool gone = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
    (void)pthread_mutex_unlock(&run->child->mutex);
    if (gone || getppid() != run->parent) {
        return true;
    }
    return past(&run->deadline);
}

// What a wait for the program's lines does between two looks at them: it runs the main loop.
static void input_idle(void *context, long nanoseconds) {
    const run_t *run = context;
    run_main_loop(run, nanoseconds);
}

// Writes the program's lines from line number first on to the error output, after the time in which
// late ones arrive, and returns how many lines there are in all.
static size_t show_input_lines(run_t *run, size_t first) {
    run_main_loop(run, (long)PP_INPUT_SETTLE_MILLISECONDS * PP_CHILD_MILLISECOND);
    pp_input_log_t *log = &run->child->input_log;
    const size_t count = pp_input_log_count(log);
    for (size_t index = first; index < count; index++) {
        char line[PP_INPUT_LOG_LINE_SIZE];
        pp_input_log_read(log, index, line, sizeof line);
        write_line(s_diagnostics, "paneport_harness: printed instead: ", line);
    }
    return count;
}

// The script that a case plays: the number of its steps, one of them, how long one step and all of
// them may take, in seconds, and the lines of the program that the first step waits for.
typedef struct script_t {
    size_t (*count)(void);
    const pp_input_step_t *(*step)(size_t index);
    unsigned step_seconds;
    unsigned sequence_seconds;
    const char *const *ready;
    size_t ready_count;
} script_t;

static const char *const k_ready_lines[] = {PP_INPUT_READY_LINE};

static script_t script_of(const pp_case_t *test) {
    script_t script = {
        .count = pp_input_script_count,
        .step = pp_input_script_step,
        .step_seconds = PP_INPUT_STEP_SECONDS,
        .sequence_seconds = PP_INPUT_SEQUENCE_SECONDS,
        .ready = k_ready_lines,
        .ready_count = 1U,
    };
    if (test->input == PP_CASE_INPUT_SMOKE) {
        script.count = pp_input_smoke_count;
        script.step = pp_input_smoke_step;
    } else if (test->input == PP_CASE_INPUT_GAMING) {
        script.count = pp_input_gaming_count;
        script.step = pp_input_gaming_step;
    } else if (test->input == PP_CASE_INPUT_DIRECT) {
        script.count = pp_input_direct_count;
        script.step = pp_input_direct_step;
        script.step_seconds = PP_INPUT_DIRECT_STEP_SECONDS;
        script.sequence_seconds = PP_INPUT_DIRECT_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_ONE_PAD) {
        script.count = pp_input_one_pad_count;
        script.step = pp_input_one_pad_step;
        script.step_seconds = PP_INPUT_DIRECT_STEP_SECONDS;
        script.sequence_seconds = PP_INPUT_DIRECT_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_JOYSTICKS) {
        script.count = pp_input_joysticks_count;
        script.step = pp_input_joysticks_step;
        script.step_seconds = PP_INPUT_DIRECT_STEP_SECONDS;
        script.sequence_seconds = PP_INPUT_DIRECT_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_DRAIN) {
        script.count = pp_input_drain_count;
        script.step = pp_input_drain_step;
        script.step_seconds = PP_INPUT_DRAIN_STEP_SECONDS;
        script.sequence_seconds = PP_INPUT_DRAIN_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_TEXT) {
        script.count = pp_input_text_count;
        script.step = pp_input_text_step;
    } else if (test->input == PP_CASE_INPUT_WINDOW) {
        script.count = pp_input_window_count;
        script.step = pp_input_window_step;
    } else if (test->input == PP_CASE_INPUT_SCREEN_SIZES) {
        // A row changes the mode, and some make a Direct3D or DirectDraw device.
        script.count = pp_input_screen_sizes_count;
        script.step = pp_input_screen_sizes_step;
        script.step_seconds = PP_INPUT_DIRECT_STEP_SECONDS;
        script.sequence_seconds = PP_INPUT_DIRECT_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_CLOSE) {
        script.count = pp_input_close_count;
        script.step = pp_input_close_step;
        script.step_seconds = PP_INPUT_CLOSE_STEP_SECONDS;
    } else if (test->input == PP_CASE_INPUT_GAMECHECK) {
        script.count = pp_input_gamecheck_count;
        script.step = pp_input_gamecheck_step;
        script.sequence_seconds = PP_INPUT_GAMECHECK_SEQUENCE_SECONDS;
    } else if (test->input == PP_CASE_INPUT_GAMECHECK_PRODUCT ||
               test->input == PP_CASE_INPUT_GAMECHECK_QUIT) {
        script.count = pp_input_quit_count;
        script.step = pp_input_quit_step;
        if (test->input == PP_CASE_INPUT_GAMECHECK_PRODUCT) {
            script.count = pp_input_product_count;
            script.step = pp_input_product_step;
        }
        script.ready = pp_input_check_ready;
        script.ready_count = PP_INPUT_CHECK_READY_LINES;
    }
    return script;
}

// Whether the case plays into the check program as it ships, which prints its own lines.
static bool is_for_shipped_check_program(pp_case_input_t input) {
    return (input == PP_CASE_INPUT_GAMECHECK_PRODUCT || input == PP_CASE_INPUT_GAMECHECK_QUIT) != 0;
}

// Whether the program of the case prints other lines than those of its script.
static bool is_transcript_only(pp_case_input_t input) {
    switch (input) {
    case PP_CASE_INPUT_SMOKE:
    case PP_CASE_INPUT_GAMING:
    case PP_CASE_INPUT_DIRECT:
    case PP_CASE_INPUT_ONE_PAD:
    case PP_CASE_INPUT_JOYSTICKS:
    case PP_CASE_INPUT_CLOSE:
    case PP_CASE_INPUT_GAMECHECK:
    case PP_CASE_INPUT_SCREEN_SIZES:
        return true;
    case PP_CASE_INPUT_NONE:
    case PP_CASE_INPUT_SEQUENCE:
    case PP_CASE_INPUT_PADS:
    case PP_CASE_INPUT_DRAIN:
    case PP_CASE_INPUT_TEXT:
    case PP_CASE_INPUT_WINDOW:
    case PP_CASE_INPUT_GAMECHECK_PRODUCT:
    case PP_CASE_INPUT_GAMECHECK_QUIT:
        break;
    }
    return false;
}

// How far a script has come.
typedef struct playing_t {
    run_t *run;
    // The layer for the steps that say what it shows, or NULL.
    pp_layer_host_t *layer;
    script_t script;
    // The number of the program's next line in the log, whose first line is the ready line.
    size_t next_line;
    // How many moves the steps of the kind PP_INPUT_STEP_MOVES have submitted, and whether the host
    // refused one, after which there are no more.
    size_t moves;
    bool moves_refused;
    pp_input_latency_t pads;
    pp_input_latency_t devices;
} playing_t;

// The color that a letter of a step's picture means (pp_input_picture_t).
static const uint8_t *picture_color(const pp_input_picture_t *picture, char letter) {
    static const uint8_t k_black[3] = {0U, 0U, 0U};
    if (letter == 'i') {
        return picture->inside;
    }
    if (letter == 'm') {
        return pp_input_window_box;
    }
    return letter == 'b' ? pp_input_window_border : k_black;
}

// Whether a pixel of the image has the color, and otherwise what it has.
static bool has_color(const pp_layer_color_t *read, const uint8_t *color, const char *name,
                      char *message, size_t size) {
    if (near(read->red, color[0]) && near(read->green, color[1]) && near(read->blue, color[2])) {
        return true;
    }
    (void)snprintf(message, size, "the image's %s is %u %u %u, not %u %u %u", name, read->red,
                   read->green, read->blue, color[0], color[1], color[2]);
    return false;
}

// Whether the last image is a step's picture, and otherwise what differs.
static bool shows_picture(const pp_input_picture_t *picture, uint32_t width, uint32_t height,
                          const pp_layer_image_t *image, char *message, size_t size) {
    static const char *const k_names[PP_LAYER_POINTS] = {
        "center",
        "top left corner",
        "top right corner",
        "bottom left corner",
        "bottom right corner",
        "left edge",
        "right edge",
        "top edge",
        "bottom edge",
    };
    if (image->count == 0U || image->width != width || image->height != height) {
        (void)snprintf(message, size, "the image has %ux%u pixels, not %ux%u", image->width,
                       image->height, width, height);
        return false;
    }
    for (size_t point = 0U; point < PP_LAYER_POINTS; point++) {
        if (picture->points[point] != '.' &&
            !has_color(&image->colors[point], picture_color(picture, picture->points[point]),
                       k_names[point], message, size)) {
            return false;
        }
    }
    static const char *const k_quarters[PP_LAYER_QUARTERS] = {
        "upper left quarter",
        "upper right quarter",
        "lower left quarter",
        "lower right quarter",
    };
    for (size_t point = 0U; picture->quarters != NULL && point < PP_LAYER_QUARTERS; point++) {
        if (!has_color(&image->quarters[point], picture->quarters[point], k_quarters[point],
                       message, size)) {
            return false;
        }
    }
    return true;
}

// Whether the layer of the windows above the swapchain's is as the step wants it, and otherwise
// what differs.
static bool shows_box(const double *place, const pp_layer_box_t *box, char *message, size_t size) {
    const bool wanted = place != NULL;
    if (box->shown != wanted) {
        (void)snprintf(message, size, wanted ? "the box is not shown" : "the box is still shown");
        return false;
    }
    if (!wanted) {
        return true;
    }
    if (fabs(box->left - place[0]) > PP_CHILD_BOX_TOLERANCE ||
        fabs(box->top - place[1]) > PP_CHILD_BOX_TOLERANCE ||
        fabs(box->width - place[2]) > PP_CHILD_BOX_TOLERANCE ||
        fabs(box->height - place[3]) > PP_CHILD_BOX_TOLERANCE) {
        (void)snprintf(message, size,
                       "the box is at %.4f, %.4f with %.4f by %.4f of the layer, not at %.4f, "
                       "%.4f with %.4f by %.4f",
                       box->left, box->top, box->width, box->height, place[0], place[1], place[2],
                       place[3]);
        return false;
    }
    const uint8_t *color = pp_input_window_box;
    if (!near(box->center.red, color[0]) || !near(box->center.green, color[1]) ||
        !near(box->center.blue, color[2])) {
        (void)snprintf(message, size, "the box is %u %u %u, not %u %u %u", box->center.red,
                       box->center.green, box->center.blue, color[0], color[1], color[2]);
        return false;
    }
    return true;
}

// Reads the layer until it shows the step's picture, for up to PP_CHILD_IMAGE_SECONDS, and fails
// the run with what it shows instead.
static void check_picture(run_t *run, pp_layer_host_t *layer, const pp_input_step_t *step) {
    const pp_input_picture_t *picture = step->picture;
    if (picture == NULL || layer == NULL) {
        return;
    }
    const bool named = run->test->drawable_width != 0U;
    const uint32_t width = named ? run->test->drawable_width : picture->width;
    const uint32_t height = named ? run->test->drawable_height : picture->height;
    struct timespec deadline;
    (void)clock_gettime(CLOCK_MONOTONIC, &deadline);
    deadline.tv_sec += PP_CHILD_IMAGE_SECONDS;
    char message[PP_RESULT_TEXT_SIZE] = "";
    for (;;) {
        pp_layer_image_t image;
        pp_layer_box_t box;
        pp_layer_host_read(layer, &image);
        pp_layer_host_read_box(layer, &box);
        if (shows_picture(picture, width, height, &image, message, sizeof message) &&
            shows_box(picture->box, &box, message, sizeof message)) {
            return;
        }
        if (past(&deadline) || input_cancelled(run)) {
            break;
        }
        run_main_loop(run, PP_CHILD_IMAGE_STEP_NANOSECONDS);
    }
    fail(run, "step \"%s\": %s", step->name, message);
}

// Submits a batch for pp_input_play_loss, whose context is the run. A status other than PP_OK fails
// the run here, where it has a name.
static bool submit_batch(void *context, const pp_input_event_t *events, uint32_t count,
                         uint32_t *dropped) {
    run_t *run = context;
    const pp_status_t status = pp_input_submit(events, count, dropped);
    if (status != PP_OK) {
        fail(run, "pp_input_submit returned %s", status_name(status));
        return false;
    }
    return true;
}

// Submits a step's events. The host must take every one, except in a loss, where the step says what
// it must drop. A step of moves has none, since they go out while the child waits for its lines.
// Returns false after a failure, which ends the script.
static bool submit_step(run_t *run, const pp_input_step_t *step) {
    if (step->kind == PP_INPUT_STEP_MOVES) {
        return true;
    }
    if (step->kind == PP_INPUT_STEP_LOSS) {
        char message[PP_RESULT_TEXT_SIZE];
        if (!pp_input_play_loss(step, submit_batch, run, message, sizeof message)) {
            fail(run, "step \"%s\": %s", step->name, message);
            return false;
        }
        return true;
    }
    uint32_t dropped = 0U;
    const pp_status_t status =
        pp_input_submit(step->events, (uint32_t)pp_input_step_event_count(step), &dropped);
    if (status != PP_OK || dropped != 0U) {
        fail(run, "step \"%s\": pp_input_submit returned %s and dropped %u", step->name,
             status_name(status), (unsigned)dropped);
        return false;
    }
    return true;
}

static bool moves_cancelled(void *context) {
    const playing_t *playing = context;
    return input_cancelled(playing->run);
}

// What the wait for the end of a child that takes moves does between two looks at the program's
// lines: it submits one move after another and runs the main loop in between.
static void moves_idle(void *context, long nanoseconds) {
    playing_t *playing = context;
    run_t *run = playing->run;
    for (long left = nanoseconds; left > 0; left -= PP_CHILD_MOVE_PAUSE) {
        if (!playing->moves_refused) {
            pp_input_event_t move;
            pp_input_drain_move(playing->moves++, &move);
            if (!submit_batch(run, &move, 1U, NULL)) {
                playing->moves_refused = true;
            }
        }
        run_main_loop(run, left < PP_CHILD_MOVE_PAUSE ? left : PP_CHILD_MOVE_PAUSE);
    }
}

// Waits for a step's lines. In a step of moves these go on until the first line, which says that
// the child is gone.
static pp_input_wait_t wait_for_step(playing_t *playing, const pp_input_step_t *step,
                                     uint64_t *arrival, char *message, size_t message_size) {
    run_t *run = playing->run;
    pp_input_log_t *log = &run->child->input_log;
    const unsigned limit = playing->script.step_seconds * 1000U;
    if (step->kind == PP_INPUT_STEP_MOVES) {
        const pp_input_wait_t moved =
            pp_input_log_wait(log, playing->next_line, step->lines, 1U, limit, moves_cancelled,
                              moves_idle, playing, NULL, message, message_size);
        if (moved != PP_INPUT_WAIT_OK) {
            return moved;
        }
    }
    return pp_input_log_wait(log, playing->next_line, step->lines, pp_input_step_line_count(step),
                             limit, input_cancelled, input_idle, run, arrival, message,
                             message_size);
}

// Submits a step and waits for its lines, after which the layer must show the picture of a step
// that has one. A step whose lines are wrong fails the case, and the script goes on from what the
// program has printed, so that one run names every wrong step. Returns false when it cannot go on.
static bool play_step(playing_t *playing, size_t index) {
    run_t *run = playing->run;
    const pp_input_step_t *step = playing->script.step(index);
    const uint64_t sent = pp_input_now_nanoseconds();
    if (!submit_step(run, step)) {
        return false;
    }
    uint64_t first = sent;
    char message[PP_RESULT_TEXT_SIZE];
    if (wait_for_step(playing, step, &first, message, sizeof message) == PP_INPUT_WAIT_OK) {
        playing->next_line += pp_input_step_line_count(step);
    } else {
        fail(run, "step \"%s\" (%zu of %zu): %s", step->name, index + 1U, playing->script.count(),
             message);
        if (input_cancelled(run)) {
            return false;
        }
        playing->next_line = show_input_lines(run, playing->next_line);
    }
    check_picture(run, playing->layer, step);
    const uint64_t delay = first > sent ? first - sent : 0U;
    if (step->kind == PP_INPUT_STEP_PAD) {
        pp_input_latency_add(&playing->pads, delay);
    } else if (step->kind == PP_INPUT_STEP_DEVICE) {
        pp_input_latency_add(&playing->devices, delay);
    }
    return true;
}

// Waits for the program's first lines, which say that it takes input.
static bool wait_until_ready(run_t *run, const script_t *script) {
    const unsigned limit = run->test->timeout_seconds * 1000U;
    char message[PP_RESULT_TEXT_SIZE];
    if (pp_input_log_wait(&run->child->input_log, 0U, script->ready, script->ready_count, limit,
                          input_cancelled, input_idle, run, NULL, message,
                          sizeof message) != PP_INPUT_WAIT_OK) {
        fail(run, "the program did not get ready: %s", message);
        return false;
    }
    return true;
}

// Plays the case's script of input_script.h, or its gamepad states alone: waits for the program's
// "ready", then submits each step and waits for its lines before the next (S6.1.3, S6.1.4), within
// the time that the script has. The delay from each lockstep submit to the program's first line is
// summarized on the error output and judges nothing.
static void play_script(run_t *run, pp_layer_host_t *layer) {
    const script_t script = script_of(run->test);
    if (!wait_until_ready(run, &script)) {
        return;
    }
    const uint64_t start = pp_input_now_nanoseconds();
    playing_t playing = {
        .run = run,
        .layer = layer,
        .script = script,
        .next_line = script.ready_count,
    };
    const bool pads_only = run->test->input == PP_CASE_INPUT_PADS;
    const uint64_t limit = (uint64_t)playing.script.sequence_seconds * UINT64_C(1000000000);
    const size_t count = playing.script.count();
    for (size_t index = 0U; index < count; index++) {
        if (pads_only && playing.script.step(index)->kind != PP_INPUT_STEP_PAD) {
            continue;
        }
        if (!play_step(&playing, index)) {
            return;
        }
        if (pp_input_now_nanoseconds() - start > limit) {
            fail(run, "the sequence took more than %u s", playing.script.sequence_seconds);
            break;
        }
    }
    // A line that no step expects would show up by now.
    const size_t printed = show_input_lines(run, playing.next_line);
    if (printed != playing.next_line) {
        fail(run, "the program printed %zu lines after the last step", printed - playing.next_line);
    }
    char summary[PP_RESULT_TEXT_SIZE];
    pp_input_latency_summary(&playing.pads, "input delay, gamepads", summary, sizeof summary);
    write_line(s_diagnostics, "paneport_harness: ", summary);
    pp_input_latency_summary(&playing.devices, "input delay, keys and mouse", summary,
                             sizeof summary);
    write_line(s_diagnostics, "paneport_harness: ", summary);
}

// Plays the script and then ends the program by making its file, also after a step that could not
// go on, so that a failed case does not wait for the program's own time to pass. closing.exe ends
// by itself and does not look for the file, which then only lies there.
static void play_input(run_t *run, pp_layer_host_t *layer) {
    play_script(run, layer);
    make_mark(run, PP_INPUT_DONE_FILE);
}

// What the harness does while the program runs, by the members of its case: it plays the input, or
// it works with the layer, which is NULL for a case without a display. A case has an image or a
// resize, not both. The case "smoke" does both, in this order: the input makes the done file that
// ends the program's loop, and the program then keeps its last frame for the image.
static void accompany_program(run_t *run, pp_layer_host_t *layer, uint64_t process) {
    if (run->test->input != PP_CASE_INPUT_NONE) {
        play_input(run, layer);
        if (run->test->input == PP_CASE_INPUT_SMOKE && run->test->has_image) {
            check_held_image(run, layer);
        }
        return;
    }
    // Without a display, and with a program that ends by itself, there is only the end to wait for.
    if (layer == NULL || run->test->ends_itself) {
        return;
    }
    if (run->test->has_resize) {
        follow_display(run, layer);
    } else if (run->test->has_image) {
        check_held_image(run, layer);
    } else if (run->test->frame_rate_cap != 0U) {
        end_capped_program(run, process);
    } else {
        end_painting(run, layer, process);
    }
}

// A case with present_count: the presents counted since before the launch are the frames that the
// program says it drew, at most 1 more, and at most PP_CHILD_SKIPPED_FRAMES fewer. The host
// delivers the program's lines before the event of its end, so after that event the line has
// arrived.
static void check_present_count(run_t *run, uint64_t before) {
    if (!run->test->present_count) {
        return;
    }
    const uint64_t counted = presents_counted(run) - before;
    child_t *child = run->child;
    (void)pthread_mutex_lock(&child->mutex);
    const bool seen = child->frames_seen;
    const uint64_t drawn = child->frames_drawn;
    (void)pthread_mutex_unlock(&child->mutex);
    if (!seen) {
        fail(run, "the program did not say how many frames it drew");
        return;
    }
    char summary[PP_RESULT_TEXT_SIZE];
    (void)snprintf(summary, sizeof summary, "presents counted %llu, frames drawn %llu",
                   (unsigned long long)counted, (unsigned long long)drawn);
    write_line(s_diagnostics, "paneport harness: ", summary);
    if (counted > drawn + 1U || drawn > counted + PP_CHILD_SKIPPED_FRAMES) {
        fail(run, "the host counted %llu presents for %llu frames", (unsigned long long)counted,
             (unsigned long long)drawn);
    }
}

// Reads the time of one present from the host's ring, in nanoseconds of the host's monotonic
// clock. Returns false when the call fails or the ring no longer holds that present.
static bool present_time(run_t *run, uint64_t sequence, uint64_t *time_ns) {
    uint64_t time = 0U;
    uint32_t count = 0U;
    uint64_t first = 0U;
    uint64_t total = 0U;
    if (!expect(run, "pp_frames_read", pp_frames_read(sequence, &time, 1U, &count, &first, &total),
                PP_OK)) {
        return false;
    }
    if (count != 1U || first != sequence) {
        return false;
    }
    *time_ns = time;
    return true;
}

static int compare_intervals(const void *left, const void *right) {
    const double a = *(const double *)left;
    const double b = *(const double *)right;
    return (a > b) - (a < b);
}

// The median of the intervals between the presents from first to last, in milliseconds, and how
// many of them are longer than slow_ms. Returns false when the host does not hold a time.
static bool median_interval(run_t *run, uint64_t first, uint64_t last, double slow_ms,
                            double *median_ms, size_t *slow) {
    const size_t count = (size_t)(last - first);
    double *intervals = calloc(count, sizeof *intervals);
    uint64_t earlier = 0U;
    bool read = (intervals != NULL && present_time(run, first, &earlier)) != 0;
    *slow = 0U;
    for (size_t index = 0U; read && index < count; index++) {
        uint64_t later = 0U;
        read = (present_time(run, first + index + 1U, &later) && later >= earlier) != 0;
        if (read) {
            intervals[index] = (double)(later - earlier) / 1.0e6;
            *slow += intervals[index] > slow_ms ? 1U : 0U;
            earlier = later;
        }
    }
    if (read) {
        qsort(intervals, count, sizeof *intervals, compare_intervals);
        *median_ms = intervals[count / 2U];
    }
    free(intervals);
    return read;
}

// A case with frame_rate_cap: says, in the run's error output, how fast the presents counted since
// before the launch came, next to the interval that the cap asks for. It leaves out the
// first few presents, and judges no single interval, because the queue of drawables lets a few
// presents through together. The case fails when the host does not hold the presents or their
// times, which is a fault of the harness, and when the presents span fewer intervals of the cap
// than there are, less PP_CHILD_CAP_LATE_INTERVALS, or when their median interval is longer than
// PP_CHILD_CAP_SLOW_FACTOR times the cap's, which is a fault of the pacing.
static void check_frame_rate_cap(run_t *run, uint64_t before) {
    const unsigned cap = run->test->frame_rate_cap;
    if (cap == 0U) {
        return;
    }
    const uint64_t total = presents_counted(run);
    const uint64_t counted = total - before;
    if (counted < PP_CHILD_CAP_MIN_PRESENTS) {
        fail(run, "the host counted %llu presents, and the report of the cap needs %u",
             (unsigned long long)counted, PP_CHILD_CAP_MIN_PRESENTS);
        return;
    }
    const uint64_t first_sequence = before + PP_CHILD_CAP_SKIP;
    const uint64_t last_sequence = total - 1U;
    uint64_t start_ns = 0U;
    uint64_t end_ns = 0U;
    if (!present_time(run, first_sequence, &start_ns) ||
        !present_time(run, last_sequence, &end_ns) || end_ns <= start_ns) {
        fail(run, "the host does not hold the times of the presents of the run");
        return;
    }
    const double intervals = (double)(last_sequence - first_sequence);
    const double mean_ms = (double)(end_ns - start_ns) / intervals / 1.0e6;
    const double cap_ms = 1000.0 / (double)cap;
    const double slow_ms = cap_ms * PP_CHILD_CAP_SLOW_FACTOR;
    double median_ms = 0.0;
    size_t slow = 0U;
    if (!median_interval(run, first_sequence, last_sequence, slow_ms, &median_ms, &slow)) {
        fail(run, "the host does not hold the times of the presents of the run");
        return;
    }
    char summary[PP_RESULT_TEXT_SIZE];
    (void)snprintf(summary, sizeof summary,
                   "cap of %u frames per second: %llu presents, the mean interval of the last %.0f "
                   "is %.2f ms, the median %.2f ms, the cap's is %.2f ms, %zu were longer than "
                   "%.2f ms",
                   cap, (unsigned long long)counted, intervals, mean_ms, median_ms, cap_ms, slow,
                   slow_ms);
    write_line(s_diagnostics, "paneport harness: ", summary);
    if (mean_ms * intervals < cap_ms * (intervals - PP_CHILD_CAP_LATE_INTERVALS)) {
        fail(run, "the presents came every %.2f ms, faster than the cap's %.2f ms", mean_ms,
             cap_ms);
    }
    if (median_ms > slow_ms) {
        fail(run,
             "half of the presents came %.2f ms apart or more, over %.1f times the cap's "
             "%.2f ms",
             median_ms, PP_CHILD_CAP_SLOW_FACTOR, cap_ms);
    }
}

// Whether the harness reads DXMT's log after the run: for the line of the cap or of the scaler.
static bool reads_dxmt_log(const pp_case_t *test) {
    return (test->frame_rate_cap != 0U || test->drawable_width != 0U) != 0;
}

// Makes the folder that DXMT_LOG_PATH names in the run's prefix, where DXMT writes its log
// (dxmt_log.h), for a case that reads it. The prefix is a fresh copy for each run.
static bool prepare_dxmt_log(run_t *run) {
    if (!reads_dxmt_log(run->test)) {
        return true;
    }
    char error[256];
    if (!pp_dxmt_log_prepare(run->paths->prefix, error, sizeof error)) {
        fail(run, "%s", error);
        return false;
    }
    return true;
}

// A case with drawable: once the session has stopped, says what DXMT's log says of its scaler, so
// that the run shows whether MetalFX made the image or the stretch that stands in for it.
static void report_scaler(run_t *run) {
    if (run->test->drawable_width == 0U) {
        return;
    }
    char message[PP_RESULT_TEXT_SIZE];
    if (!pp_dxmt_log_scaler(run->paths->prefix, run->test->program, message, sizeof message)) {
        fail(run, "%s", message);
        return;
    }
    write_line(s_diagnostics, "paneport harness: DXMT's upscaling: ", message);
}

// A case with frame_rate_cap: once the program has ended and the session has stopped, checks that
// DXMT's log holds the line that it writes when it reads DXMT_CONFIG, which shows that the setting
// reached it. DXMT's logger does not flush its file, so the line is in the file only when the
// program's d3d11 module has been unloaded and the file closed; the check therefore waits for the
// session's end, and that the file is complete by then is shown only by the runtime job. The
// message names the file below the prefix and the line and holds none of the log's content, which
// can name the graphics device and paths, and which no log of the case receives.
//
// DXMT flushes the file only when the program ends by itself, so a program that the harness ended
// has no line to look for.
static void check_dxmt_log(run_t *run) {
    const unsigned cap = run->test->frame_rate_cap;
    if (cap == 0U || (!run->test->has_image && !run->test->has_resize)) {
        return;
    }
    char message[PP_RESULT_TEXT_SIZE];
    if (!pp_dxmt_log_check(run->paths->prefix, run->test->program, cap, message, sizeof message)) {
        fail(run, "%s", message);
        return;
    }
    write_line(s_diagnostics, "paneport_harness: ", "the log of DXMT holds the cap's line");
}

// The capture file that the audio driver's capture back end writes for a case with audio, which
// the harness named to this process in its environment (main.c). A file of an earlier run goes
// first, since the driver appends.
static bool prepare_capture(run_t *run) {
    if (run->test->audio == PP_CASE_AUDIO_NONE) {
        return true;
    }
    // The capture file of the late and the never case lies in a folder that is not there.
    const bool late =
        (run->test->audio == PP_CASE_AUDIO_LATE || run->test->audio == PP_CASE_AUDIO_NEVER) != 0;
    const int length = snprintf(run->capture, sizeof run->capture, "%s/%s%s", run->paths->logs,
                                late ? PP_AUDIO_LATE_FOLDER "/" : "", PP_AUDIO_CAPTURE_FILE);
    if (length <= 0 || (size_t)length >= sizeof run->capture ||
        (unlink(run->capture) != 0 && errno != ENOENT)) {
        fail(run, "cannot prepare the capture file of the audio driver");
        return false;
    }
    if (late) {
        char folder[PATH_MAX];
        (void)snprintf(folder, sizeof folder, "%s/%s", run->paths->logs, PP_AUDIO_LATE_FOLDER);
        if (rmdir(folder) != 0 && errno != ENOENT) {
            fail(run, "cannot remove the folder of the capture file");
            return false;
        }
    }
    return true;
}

// The late case: once the driver said that its output did not start, the harness makes the folder
// of the capture file, so that a later try of the driver succeeds.
static void allow_late_output(run_t *run) {
    if (run->test->audio != PP_CASE_AUDIO_LATE) {
        return;
    }
    for (;;) {
        pp_event_t exited;
        (void)pthread_mutex_lock(&run->child->mutex);
        const bool seen = run->child->output_failed_seen;
        const bool ended = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
        (void)pthread_mutex_unlock(&run->child->mutex);
        if (seen) {
            break;
        }
        if (ended || past(&run->deadline) || getppid() != run->parent) {
            fail(run, "the driver never said that its output did not start");
            return;
        }
        run_main_loop(run, PP_CHILD_CAPTURE_STEP_NANOSECONDS);
    }
    char folder[PATH_MAX];
    (void)snprintf(folder, sizeof folder, "%s/%s", run->paths->logs, PP_AUDIO_LATE_FOLDER);
    if (mkdir(folder, S_IRWXU) != 0) {
        fail(run, "cannot make the folder of the capture file");
    }
}

// Reads the signal of the capture file. With partial, the program may still be playing: a file
// that is not there yet or holds no sound yet is no failure, and nothing is written into error.
static bool read_capture(const run_t *run, bool partial, pp_audio_signal_t *signal, char *error,
                         size_t error_size) {
    size_t length = 0U;
    char *data = pp_read_file(run->capture, PP_AUDIO_CAPTURE_LIMIT, &length, error, error_size);
    if (data == NULL) {
        return false;
    }
    const bool read = pp_audio_signal_read(data, length, partial, signal, error, error_size);
    free(data);
    return read;
}

// Waits until the capture holds half a second of sound. Fails the run when the program ends or
// the deadline passes first.
static bool wait_for_sound(run_t *run) {
    for (;;) {
        pp_audio_signal_t signal;
        char error[PP_RESULT_TEXT_SIZE] = "";
        if (read_capture(run, true, &signal, error, sizeof error)) {
            const bool enough = signal.last_sound - signal.first_sound >= signal.rate / 2U;
            pp_audio_signal_free(&signal);
            if (enough) {
                return true;
            }
        }
        pp_event_t exited;
        (void)pthread_mutex_lock(&run->child->mutex);
        const bool ended = find_event(run, PP_EVENT_PROCESS_EXITED, &exited);
        (void)pthread_mutex_unlock(&run->child->mutex);
        if (ended || past(&run->deadline) || getppid() != run->parent) {
            fail(run, "the capture never held half a second of sound: %s", error);
            return false;
        }
        run_main_loop(run, PP_CHILD_CAPTURE_STEP_NANOSECONDS);
    }
}

// The interrupted case: while the program plays, the harness does what the app does at an
// interruption. It reports audio inactive, and active again a second later.
static void interrupt_audio(run_t *run) {
    if (run->test->audio != PP_CASE_AUDIO_INTERRUPTED || !wait_for_sound(run)) {
        return;
    }
    (void)expect(run, "pp_audio_set_active(0)", pp_audio_set_active(0U), PP_OK);
    run_main_loop(run, (long)PP_AUDIO_INTERRUPTION_MS * PP_CHILD_MILLISECOND);
    (void)expect(run, "pp_audio_set_active(1)", pp_audio_set_active(1U), PP_OK);
}

// How many pulls the capture holds after the harness waited, or 0 with the run failed.
static size_t pulls_after_wait(run_t *run) {
    run_main_loop(run, (long)PP_AUDIO_LEFT_WAIT_MS * PP_CHILD_MILLISECOND);
    pp_audio_signal_t signal;
    char error[PP_RESULT_TEXT_SIZE] = "";
    if (!read_capture(run, true, &signal, error, sizeof error)) {
        fail(run, "the capture: %s", error);
        return 0U;
    }
    const size_t pulls = signal.pull_count;
    pp_audio_signal_free(&signal);
    return pulls;
}

// The left case, once the program and the session have ended: the stream that the program left
// ended with its process, so it is not pulled any more (docs/design/audio.md section 4). As in the
// other cases, a capture that passes is deleted.
static void check_left(run_t *run) {
    // A count is 0 only when the capture could not be read, which fails the run.
    const size_t first = pulls_after_wait(run);
    const size_t second = pulls_after_wait(run);
    if (second > first) {
        fail(run, "%zu pulls of the stream that the program left came after the session",
             second - first);
    }
    char summary[PP_RESULT_TEXT_SIZE];
    (void)snprintf(summary, sizeof summary, "pulls after the session %zu then %zu", first, second);
    write_line(s_diagnostics, "paneport harness: audio: ", summary);
    if (first != 0U && second == first) {
        (void)unlink(run->capture);
    }
}

// The never case, once the session has ended: there is no capture, and the driver must have said
// that its output did not start, or the program had a working output and the case proved nothing.
static void check_never(run_t *run) {
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool seen = run->child->output_failed_seen;
    (void)pthread_mutex_unlock(&run->child->mutex);
    if (!seen) {
        fail(run, "the driver never said that its output did not start");
    }
}

// What a case with audio checks of the capture once the session has ended. A capture that passes
// is deleted; one that fails stays with the case's logs.
static void check_audio(run_t *run) {
    const pp_case_audio_t audio = run->test->audio;
    if (audio == PP_CASE_AUDIO_NONE) {
        return;
    }
    if (audio == PP_CASE_AUDIO_LEFT) {
        check_left(run);
        return;
    }
    if (audio == PP_CASE_AUDIO_NEVER) {
        check_never(run);
        return;
    }
    if (audio == PP_CASE_AUDIO_UNCHECKED) {
        (void)unlink(run->capture);
        return;
    }
    pp_audio_signal_t signal;
    char error[PP_RESULT_TEXT_SIZE] = "";
    if (!read_capture(run, false, &signal, error, sizeof error)) {
        fail(run, "the capture: %s", error);
        return;
    }
    char summary[PP_RESULT_TEXT_SIZE] = "";
    bool passed = false;
    if (audio == PP_CASE_AUDIO_PATTERN) {
        passed = pp_audio_check_pattern(&signal, error, sizeof error);
    } else {
        passed = pp_audio_check_tone(&signal, summary, sizeof summary, error, sizeof error);
        write_line(s_diagnostics, "paneport harness: audio: ", summary);
        char gaps[PP_RESULT_TEXT_SIZE] = "";
        pp_audio_describe_gaps(&signal, gaps, sizeof gaps);
        write_line(s_diagnostics, "paneport harness: audio: ", gaps);
        if (passed && audio == PP_CASE_AUDIO_INTERRUPTED) {
            passed = pp_audio_check_pause(&signal, error, sizeof error);
        } else if (passed && audio == PP_CASE_AUDIO_CHILDREN) {
            passed = pp_audio_check_children(&signal, run->test->children.ended, summary,
                                             sizeof summary, error, sizeof error);
            write_line(s_diagnostics, "paneport harness: audio: ", summary);
        }
    }
    pp_audio_signal_free(&signal);
    if (!passed) {
        fail(run, "the capture: %s", error);
        return;
    }
    (void)unlink(run->capture);
}

// Whether the display is still attached when the program of a display case has ended: the cases of
// the display's own detach it while the program runs.
static bool is_attached_at_the_end(const pp_case_t *test) {
    if (test->has_image || test->ends_itself) {
        return true;
    }
    // The harness leaves the display attached while the programs of these inputs run: they keep
    // their window until the harness ends them, and closing.exe until it was asked to close.
    return (test->input == PP_CASE_INPUT_SEQUENCE || test->input == PP_CASE_INPUT_SMOKE ||
            test->input == PP_CASE_INPUT_DRAIN || test->input == PP_CASE_INPUT_TEXT ||
            test->input == PP_CASE_INPUT_WINDOW || test->input == PP_CASE_INPUT_SCREEN_SIZES ||
            test->input == PP_CASE_INPUT_CLOSE || test->input == PP_CASE_INPUT_GAMECHECK ||
            test->input == PP_CASE_INPUT_GAMECHECK_PRODUCT ||
            test->input == PP_CASE_INPUT_GAMECHECK_QUIT) != 0;
}

// What a launch from a thread of its own works with.
typedef struct launch_t {
    const pp_process_config_t *config;
    uint64_t process;
    pp_status_t status;
} launch_t;

static void *launch_on_thread(void *argument) {
    launch_t *launch = argument;
    launch->status = pp_process_launch(launch->config, &launch->process);
    return NULL;
}

// Calls pp_process_launch. A device-like case calls it from a secondary thread, as the app does
// from a thread of the .NET thread pool, and waits for it; the other cases call it on the main
// thread.
static pp_status_t launch_program(run_t *run, const pp_process_config_t *config,
                                  uint64_t *process) {
    if (run->test->device_like == PP_CASE_DEVICE_OFF) {
        return pp_process_launch(config, process);
    }
    launch_t launch = {config, 0U, PP_E_SYSTEM};
    pthread_t thread;
    if (pthread_create(&thread, NULL, launch_on_thread, &launch) != 0) {
        fail(run, "cannot start the thread that launches the program");
        return PP_E_SYSTEM;
    }
    (void)pthread_join(thread, NULL);
    *process = launch.process;
    return launch.status;
}

// Copies an entry point of the Wine runtime into *entry, a function pointer of size bytes, as the
// host does for its own calls (session.c).
static bool find_entry(run_t *run, void *library, const char *name, void *entry, size_t size) {
    void *symbol = dlsym(library, name);
    if (symbol == NULL) {
        fail(run, "the Wine runtime has no entry point %s", name);
        return false;
    }
    memcpy(entry, (const void *)&symbol, size);
    return true;
}

// One step of the wait for the second process (pp_second_calls_t). The main run loop runs
// meanwhile, as in the child's other waits.
static const char *wait_for_second(void *context) {
    const run_t *run = context;
    if (getppid() != run->parent) {
        return "the harness's parent went away";
    }
    if (past(&run->deadline)) {
        return "the case's time was over";
    }
    run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    return NULL;
}

// Finds the entry points for a second process in the runtime that the session loaded. The host
// keeps it loaded until the process ends.
static bool find_second_calls(run_t *run) {
    pp_second_calls_t *calls = &run->second_calls;
    pp_wine_runtime_t runtime;
    void *library = NULL;
    if (pp_wine_find_runtime(run->paths->runtime, &runtime)) {
        library = dlopen(runtime.library, RTLD_NOW | RTLD_NOLOAD);
    }
    if (library == NULL) {
        fail(run, "the session did not load the Wine runtime of the runtime folder");
        return false;
    }
    calls->wait = wait_for_second;
    calls->context = run;
    if (find_entry(run, library, WINE_PANEPORT_PROCESS_LAUNCH, (void *)&calls->launch,
                   sizeof calls->launch)) {
        run->has_second_calls = find_entry(run, library, WINE_PANEPORT_PROCESS_QUERY,
                                           (void *)&calls->query, sizeof calls->query);
    }
    (void)dlclose(library);
    return run->has_second_calls;
}

// Runs the second process of a case with "second_process" as often as the case says, while the
// case's program runs, and judges each of them. launched is what the launch of the program
// returned: one that failed is the run's failure already, and leaves nothing to run beside.
static void run_second_process(run_t *run, pp_status_t launched) {
    const pp_case_second_t *second = &run->test->second_process;
    if (!run->test->has_second_process || launched != PP_OK || !find_second_calls(run)) {
        return;
    }
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    char expected_path[PATH_MAX];
    (void)snprintf(expected_path, sizeof expected_path, "%s/%s",
                   run->paths->expected == NULL ? "" : run->paths->expected, second->expected);
    pp_expected_t expected;
    if (!pp_expected_read(expected_path, &expected, error, sizeof error)) {
        fail(run, "the expected output of the second process: %s", error);
        return;
    }
    bool failed = false;
    char *arguments = make_block(second->arguments, second->argument_count, &failed);
    if (failed) {
        fail(run, "out of memory");
        pp_expected_free(&expected);
        return;
    }
    char program[PATH_MAX];
    (void)snprintf(program, sizeof program, "C:\\paneport-tests\\%s",
                   second->program == NULL ? pp_case_launch_name(run->test) : second->program);
    char output_path[PATH_MAX];
    (void)snprintf(output_path, sizeof output_path, "%s/%s", run->paths->logs,
                   PP_SECOND_PROCESS_OUTPUT);
    const pp_second_process_t process = {
        .program = program,
        .arguments = arguments,
        .output_path = output_path,
        .error_output = s_diagnostics,
        .exit_code = second->exit_code,
        .expected = &expected,
        .launches = second->launches,
    };
    run->second_passed = pp_second_process_run(&process, &run->second_calls, error, sizeof error);
    if (!run->second_passed) {
        fail(run, "%s", error);
    }
    free(arguments);
    pp_expected_free(&expected);
}

// Checks, for a case with a second process, that the runtime's query says of the case's program
// what the runtime reported to the host: that it has ended, and its exit code.
static void check_program_query(run_t *run, uint64_t process, uint32_t exit_code) {
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    if (run->has_second_calls &&
        !pp_second_process_check_end(&run->second_calls, process, exit_code, error, sizeof error)) {
        fail(run, "%s", error);
    }
}

// The synthetic payload of a case with steam_token, a name and a token in the form of
// docs/design/dock-host.md section 5: two lengths of 4 bytes, and each text with a zero after it.
// Its texts are letters that repeat, by their place in the payload. steam_token.exe
// (tests/win32/programs/steam_token.c) computes the same bytes, and the Dock host's test build
// (tests/win32/dockhost/stub_scenario.h) looks for the same two texts.
enum {
    PP_CHILD_NAME_LENGTH = 24,
    PP_CHILD_TOKEN_LENGTH = 1200,
    PP_CHILD_TOKEN_HEADER = 8,
    PP_CHILD_TOKEN_SIZE = PP_CHILD_TOKEN_HEADER + PP_CHILD_NAME_LENGTH + PP_CHILD_TOKEN_LENGTH + 2,
    PP_CHILD_TOKEN_LETTERS = 26,
    PP_CHILD_TOKEN_STEP = 7,
};

// Gives the host the synthetic token before the session, as the app gives it the saved one.
static bool set_steam_token(run_t *run) {
    if (!run->test->steam_token) {
        return true;
    }
    uint8_t token[PP_CHILD_TOKEN_SIZE];
    for (size_t index = 0U; index < sizeof token; index++) {
        token[index] = (uint8_t)('A' + ((index * PP_CHILD_TOKEN_STEP) % PP_CHILD_TOKEN_LETTERS));
    }
    memset(token, 0, PP_CHILD_TOKEN_HEADER);
    token[0] = (uint8_t)PP_CHILD_NAME_LENGTH;
    token[4] = (uint8_t)((uint32_t)PP_CHILD_TOKEN_LENGTH & 0xFFU);
    token[5] = (uint8_t)((uint32_t)PP_CHILD_TOKEN_LENGTH >> 8U);
    token[PP_CHILD_TOKEN_HEADER + PP_CHILD_NAME_LENGTH] = 0U;
    token[PP_CHILD_TOKEN_SIZE - 1] = 0U;
    return expect(run, "pp_steam_set_token", pp_steam_set_token(token, (uint32_t)sizeof token),
                  PP_OK);
}

// Makes the block of the program's arguments, NULL for a case without any. Returns false, with the
// run's failure, for an argument that the block cannot hold and when memory ran out.
static bool make_arguments(run_t *run, char **arguments) {
    const pp_case_t *test = run->test;
    for (size_t index = 0; index < test->argument_count; index++) {
        if (test->arguments[index][0] == '\0') {
            fail(run, "argument %zu is empty, which the block of pp_process_launch cannot hold",
                 index + 1U);
            return false;
        }
    }
    bool failed = false;
    *arguments = make_block(test->arguments, test->argument_count, &failed);
    if (failed) {
        fail(run, "out of memory");
        return false;
    }
    return true;
}

// Names the program as the launch does, and the host folder that the session maps as D:, or an
// empty text for none. The program is on drive C: of the prefix; a case with program_folder names
// the host folder that holds it instead, as the app does for a game. One with a working_folder
// names the folder above, so that the program lies in a folder of D:.
static void name_program(const run_t *run, char *program, size_t program_size, char *folder,
                         size_t folder_size) {
    const pp_case_t *test = run->test;
    const char *name = pp_case_launch_name(test);
    folder[0] = '\0';
    if (test->working_folder != NULL) {
        (void)snprintf(folder, folder_size, "%s/drive_c", run->paths->prefix);
        (void)snprintf(program, program_size, "paneport-tests/%s", name);
    } else if (test->program_folder) {
        (void)snprintf(folder, folder_size, "%s/drive_c/paneport-tests", run->paths->prefix);
        (void)snprintf(program, program_size, "%s", name);
    } else {
        (void)snprintf(program, program_size, "C:\\paneport-tests\\%s", name);
    }
}

// Launches the case's program with its output captured, and checks what the launch returns. Its
// handle goes into run->process: a launch that Wine or the session refuses has one too.
static pp_status_t launch_case(run_t *run, const char *arguments) {
    char program[PATH_MAX];
    char folder[PATH_MAX];
    name_program(run, program, sizeof program, folder, sizeof folder);
    const pp_process_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_process_config_t),
        .capture_output = 1U,
        .program_folder = folder[0] != '\0' ? folder : NULL,
        .program = program,
        .arguments = arguments,
        .working_folder = run->test->working_folder,
        .kind = run->test->dock_host ? (uint32_t)PP_PROGRAM_DOCK_HOST : (uint32_t)PP_PROGRAM_TITLE,
    };
    pp_status_t wanted = PP_OK;
    if (run->test->launch_refused == PP_CASE_REFUSED_LAUNCH) {
        wanted = PP_E_UNSUPPORTED;
    } else if (pp_case_never_runs(run->test)) {
        // A program whose addresses are taken, or which may not start, ends before it runs, and the
        // host says so.
        wanted = PP_E_SYSTEM;
    }
    const pp_status_t status = launch_program(run, &config, &run->process);
    (void)expect(run, "pp_process_launch", status, wanted);
    return status;
}

// A case whose launch the session refuses, by the name of the program's file. The host reports the
// end of the program, which never had a process, and the session goes on without a program until it
// is stopped.
static void run_refused_launch(run_t *run) {
    char *arguments = NULL;
    if (!make_arguments(run, &arguments)) {
        return;
    }
    if (!prepare_jit(run) || !expect(run, "pp_session_start", start_session(run), PP_OK)) {
        free(arguments);
        return;
    }
    (void)launch_case(run, arguments);
    free(arguments);
    pp_event_t exited;
    if (run->process != 0U &&
        wait_for_event(run, PP_EVENT_PROCESS_EXITED, "process-exited", &exited)) {
        run->result->has_exit_code = true;
        run->result->exit_code = (uint32_t)exited.code;
    }
    (void)expect(run, "pp_session_stop", pp_session_stop(), PP_OK);
    expect_session_end(run, PP_OK);
}

// Stops the session of a case with stop_at once the program has printed the line, while its
// processes run. Fails the run when the program ends before, and when the line does not come in
// time.
static void stop_at_line(run_t *run) {
    child_t *child = run->child;
    if (child->stop_line == NULL) {
        return;
    }
    bool seen = false;
    bool ended = false;
    for (;;) {
        pp_event_t event;
        (void)pthread_mutex_lock(&child->mutex);
        seen = child->stop_seen;
        ended = find_event(run, PP_EVENT_PROCESS_EXITED, &event);
        (void)pthread_mutex_unlock(&child->mutex);
        if (seen || ended || getppid() != run->parent || past(&run->deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_WAIT_STEP_NANOSECONDS);
    }
    if (ended) {
        fail(run, "the program ended before the harness could stop the session at its line");
    } else if (!seen) {
        fail(run, "the line of \"stop_at\" did not arrive within %u s", run->test->timeout_seconds);
    }
    struct timespec before;
    struct timespec after;
    (void)clock_gettime(CLOCK_MONOTONIC, &before);
    (void)expect(run, "pp_session_stop", pp_session_stop(), PP_OK);
    (void)clock_gettime(CLOCK_MONOTONIC, &after);
    const double took_ms = ((double)(after.tv_sec - before.tv_sec) * 1.0e3) +
                           ((double)(after.tv_nsec - before.tv_nsec) / 1.0e6);
    char summary[PP_RESULT_TEXT_SIZE];
    (void)snprintf(summary, sizeof summary, "the stop at the program's line took %.0f ms", took_ms);
    write_line(s_diagnostics, "paneport harness: ", summary);
    if (took_ms > PP_CHILD_STOP_MS) {
        fail(run, "pp_session_stop took %.0f ms while the program ran, not %.0f or less", took_ms,
             PP_CHILD_STOP_MS);
    }
}

// What the child has used of the processor so far, of all its threads, and when that was read.
typedef struct cost_t {
    struct rusage used;
    struct timespec at;
} cost_t;

static cost_t read_cost(void) {
    cost_t cost;
    memset(&cost, 0, sizeof cost);
    (void)getrusage(RUSAGE_SELF, &cost.used);
    (void)clock_gettime(CLOCK_MONOTONIC, &cost.at);
    return cost;
}

static double seconds_between(const struct timeval *before, const struct timeval *after) {
    return (double)(after->tv_sec - before->tv_sec) +
           ((double)(after->tv_usec - before->tv_usec) / 1.0e6);
}

// Says what a program case cost, from before the launch to the program's end, with the presents
// that the host counted in that time, and judges nothing. The processor time is that of every
// thread of the harness's child: the program's, the translator's, the wineserver's, the graphics
// layer's and the harness's own. A case without a display says it too, so that one with sound,
// input or timers shows whether it stands idle. The wineserver's part has a line of its own: its
// thread serves every call that a program makes of it, so a program's cost is not in its own
// threads alone. The line is missing after a program that printed no result.
static void report_cost(run_t *run, const cost_t *before, uint64_t presents_before) {
    const cost_t after = read_cost();
    const double wall_seconds = (double)(after.at.tv_sec - before->at.tv_sec) +
                                ((double)(after.at.tv_nsec - before->at.tv_nsec) / 1.0e9);
    char summary[PP_RESULT_TEXT_SIZE];
    pp_processor_time_summary(seconds_between(&before->used.ru_utime, &after.used.ru_utime),
                              seconds_between(&before->used.ru_stime, &after.used.ru_stime),
                              wall_seconds, presents_counted(run) - presents_before, summary,
                              sizeof summary);
    write_line(s_diagnostics, "paneport harness: ", summary);
    (void)pthread_mutex_lock(&run->child->mutex);
    const uint64_t start_ns = run->child->wineserver_start_ns;
    const uint64_t result_ns = run->child->wineserver_result_ns;
    (void)pthread_mutex_unlock(&run->child->mutex);
    if (result_ns > start_ns) {
        (void)snprintf(summary, sizeof summary,
                       "processor time of the wineserver's thread in it %.2f s, up to the result",
                       (double)(result_ns - start_ns) / 1.0e9);
        write_line(s_diagnostics, "paneport harness: ", summary);
    }
}

// A program case: the session starts, the program runs in it with its output captured, and the
// session ends after the end of the program and of a second process, or when the harness stops it.
static void run_program(run_t *run) {
    const pp_case_t *test = run->test;
    char *arguments = NULL;
    if (!make_arguments(run, &arguments)) {
        return;
    }
    if (!prepare_jit(run) || !plant_memory(run) || !open_tier(run) || !prepare_dxmt_log(run) ||
        !set_steam_token(run)) {
        free(arguments);
        close_tier(run);
        return;
    }
    pp_layer_host_t *layer = NULL;
    if (test->has_display) {
        layer = attach_display(run);
        if (layer == NULL) {
            free(arguments);
            close_tier(run);
            return;
        }
        run->layer = layer;
    }
    pp_status_t status = start_session(run);
    if (!expect(run, "pp_session_start", status, PP_OK)) {
        free(arguments);
        if (layer != NULL) {
            (void)pp_display_detach();
            run->layer = NULL;
            pp_layer_host_free(layer);
        }
        close_tier(run);
        return;
    }
    const uint64_t presents_before = presents_counted(run);
    (void)expect(run, "pp_frames_set_cap", pp_frames_set_cap(test->frame_rate_cap), PP_OK);
    const uint64_t wineserver_start_ns = read_wineserver_time();
    (void)pthread_mutex_lock(&run->child->mutex);
    run->child->wineserver_start_ns = wineserver_start_ns;
    (void)pthread_mutex_unlock(&run->child->mutex);
    const cost_t cost_before = read_cost();
    status = launch_case(run, arguments);
    const uint64_t process = run->process;
    free(arguments);
    bool ended = false;
    // A process that got its handle reports its end, also after a launch that failed. Its start
    // may come before the program fails to load its DLLs, and its exit code then says why, which
    // the comparison of exit codes names; the order of the two events says nothing about the run.
    if (process != 0U) {
        run_second_process(run, status);
        accompany_program(run, layer, process);
        allow_late_output(run);
        interrupt_audio(run);
        stop_at_line(run);
        pp_event_t exited;
        if (wait_for_event(run, PP_EVENT_PROCESS_EXITED, "process-exited", &exited)) {
            report_cost(run, &cost_before, presents_before);
            ended = true;
            run->result->has_exit_code = true;
            run->result->exit_code = (uint32_t)exited.code;
            check_tier(run);
            check_present_count(run, presents_before);
            check_frame_rate_cap(run, presents_before);
            check_program_query(run, process, run->result->exit_code);
        }
        // A program that the launched one started may still draw after its end, so the display then
        // stays attached until the session has ended.
        if (test->children.outlives_program) {
            expect_session_end(run, PP_OK);
        }
        if (is_attached_at_the_end(test)) {
            (void)expect(run, "pp_display_detach", pp_display_detach(), PP_OK);
        }
        if (!test->children.outlives_program) {
            expect_session_end(run, PP_OK);
        }
    }
    status = pp_session_stop();
    (void)expect(run, "pp_session_stop", status, PP_OK);
    check_audio(run);
    if (ended) {
        check_dxmt_log(run);
        report_scaler(run);
    }
    close_tier(run);
    if (layer != NULL) {
        if (process == 0U) {
            (void)pp_display_detach();
        }
        check_layer_threads(run, layer);
        run->layer = NULL;
        pp_layer_host_free(layer);
    }
}

// start_stop: a session with no program starts, stops and ends with 0 (S4.3.2).
static void run_start_stop(run_t *run) {
    if (!prepare_jit(run)) {
        return;
    }
    pp_status_t status = start_session(run);
    if (!expect(run, "pp_session_start", status, PP_OK)) {
        return;
    }
    status = pp_session_stop();
    (void)expect(run, "pp_session_stop", status, PP_OK);
    expect_session_end(run, PP_OK);
}

// second_start: a launch runs one session, while it runs and after it stopped (C-0004 section 1).
static void run_second_start(run_t *run) {
    if (!prepare_jit(run)) {
        return;
    }
    pp_status_t status = start_session(run);
    if (!expect(run, "pp_session_start", status, PP_OK)) {
        return;
    }
    status = start_session(run);
    (void)expect(run, "a second pp_session_start while the session runs", status,
                 PP_E_SESSION_EXISTS);
    status = pp_session_stop();
    (void)expect(run, "pp_session_stop", status, PP_OK);
    expect_session_end(run, PP_OK);
    status = start_session(run);
    (void)expect(run, "a second pp_session_start after the session stopped", status,
                 PP_E_SESSION_EXISTS);
}

// jit_not_ready: the session needs the JIT state ready (C-0005 section 2).
static void run_jit_not_ready(run_t *run) {
    (void)pp_test_jit_set_ready(0U);
    pp_status_t status = start_session(run);
    (void)expect(run, "pp_session_start with the JIT test hook off", status, PP_E_JIT_NOT_READY);
    status = pp_session_stop();
    (void)expect(run, "pp_session_stop after the refused start", status, PP_E_NO_SESSION);
}

// The dispatcher's action for SIGSEGV while the dispatcher check's case replaces it: a
// process-wide singleton of the child (C-0010 section 3), saved before the replacement is
// installed and read only by the replacement, which hands every fault on to it, so that a fault
// in the short time until the session fails still reaches the dispatcher.
static struct sigaction s_dispatcher_segv;

static void forward_segv(int signal_number, siginfo_t *info, void *context) {
    s_dispatcher_segv.sa_sigaction(signal_number, info, context);
}

// The started hook of the host's test builds (wine_session.h): it replaces the dispatcher's
// SIGSEGV handler after the fork started the session and before the host checks the dispatcher.
static void plant_segv_handler(void *argument) {
    bool *planted = argument;
    if (sigaction(SIGSEGV, NULL, &s_dispatcher_segv) != 0 ||
        ((unsigned)s_dispatcher_segv.sa_flags & (unsigned)SA_SIGINFO) == 0U) {
        return;
    }
    struct sigaction replacement = s_dispatcher_segv;
    replacement.sa_sigaction = forward_segv;
    *planted = sigaction(SIGSEGV, &replacement, NULL) == 0;
}

// dispatcher_check: a SIGSEGV handler planted after the session's start fails the start with
// PP_E_SYSTEM and a message that names SIGSEGV, and the failed session counts as run (S4.3.4).
// The dispatcher's handler comes back afterwards, for the child's own check.
static void run_dispatcher_check(run_t *run) {
    if (!prepare_jit(run)) {
        return;
    }
    bool planted = false;
    pp_session_set_started_hook(plant_segv_handler, &planted);
    const pp_status_t status = start_session(run);
    char message[PP_RESULT_TEXT_SIZE];
    (void)snprintf(message, sizeof message, "%s", pp_last_error());
    pp_session_set_started_hook(NULL, NULL);
    if (planted) {
        (void)sigaction(SIGSEGV, &s_dispatcher_segv, NULL);
    } else {
        fail(run, "the started hook could not replace the dispatcher's SIGSEGV handler");
    }
    if (status == PP_OK) {
        fail(run, "pp_session_start returned PP_OK although a SIGSEGV handler was planted after "
                  "the start");
        const pp_status_t stopped = pp_session_stop();
        (void)expect(run, "pp_session_stop", stopped, PP_OK);
        expect_session_end(run, PP_OK);
    } else if (status != PP_E_SYSTEM) {
        fail(run, "pp_session_start returned %s, not PP_E_SYSTEM: %s", status_name(status),
             message);
    } else {
        if (strstr(message, "SIGSEGV") == NULL) {
            fail(run, "pp_session_start failed, but its message does not name SIGSEGV: %s",
                 message);
        }
        expect_session_end(run, PP_E_SYSTEM);
    }
    const pp_status_t again = start_session(run);
    (void)expect(run, "pp_session_start after the failed session", again, PP_E_SESSION_EXISTS);
}

static void *idle(void *argument) { return argument; }

// After the session and the host's shutdown, the harness keeps running and checks itself: the
// dispatcher, which pp_shutdown leaves in place, still holds its six signals, and the process can
// still start and join a thread (S4.3.6).
static void check_self(run_t *run) {
    const pp_status_t status = pp_test_signals_check_installed(NULL);
    if (status != PP_OK) {
        fail(run, "after the session, the check of the signal dispatcher failed: %s",
             pp_last_error());
    }
    pthread_t thread;
    if (pthread_create(&thread, NULL, idle, NULL) != 0 || pthread_join(thread, NULL) != 0) {
        fail(run, "after the session, the harness could not start and join a thread");
    }
}

static void run_kind(run_t *run) {
    switch (run->test->kind) {
    case PP_CASE_START_STOP:
        run_start_stop(run);
        break;
    case PP_CASE_SECOND_START:
        run_second_start(run);
        break;
    case PP_CASE_JIT_NOT_READY:
        run_jit_not_ready(run);
        break;
    case PP_CASE_DISPATCHER_CHECK:
        run_dispatcher_check(run);
        break;
    case PP_CASE_PROGRAM:
    default:
        if (run->test->launch_refused == PP_CASE_REFUSED_LAUNCH) {
            run_refused_launch(run);
        } else {
            run_program(run);
        }
        break;
    }
}

// Gives a device-like case's child what the app's process has and the harness's child has not: the
// descriptor 2 of the iOS app is probably /dev/null, where Wine turns its error and fixme output
// off when the runtime starts (dlls/ntdll/unix/debug.c), and Mono ignores SIGPIPE. The harness
// keeps its own lines on a copy of the pipe that it reads. A child that starts with the pipe on
// descriptor 2 is the case "captured"; the case "dev_null" changes it here, before the host starts.
static bool prepare_device_like(run_t *run) {
    const pp_case_device_t kind = run->test->device_like;
    if (kind == PP_CASE_DEVICE_OFF) {
        return true;
    }
    if (signal(SIGPIPE, SIG_IGN) == SIG_ERR) {
        fail(run, "cannot ignore SIGPIPE");
        return false;
    }
    if (kind == PP_CASE_DEVICE_DEV_NULL) {
        const int kept = fcntl(STDERR_FILENO, F_DUPFD_CLOEXEC, PP_CHILD_KEPT_DESCRIPTOR);
        const int null = open("/dev/null", O_WRONLY | O_CLOEXEC);
        bool moved = false;
        if (kept >= 0 && null >= 0) {
            moved = dup2(null, STDERR_FILENO) >= 0;
        }
        if (null >= 0) {
            (void)close(null);
        }
        if (!moved) {
            fail(run, "cannot put /dev/null on descriptor 2");
            return false;
        }
        s_diagnostics = kept;
    }
    return true;
}

// Counts the names of the child's Mach port space before the session, for a case with
// dead_names_max. Returns whether to check after the session.
static bool count_names_before(run_t *run, uint32_t *names, uint32_t *dead) {
    if (!run->test->has_dead_names_max) {
        return false;
    }
    if (!pp_port_names_count(names, dead)) {
        fail(run, "cannot count the process's Mach port names before the session");
        return false;
    }
    return true;
}

// The case member dead_names_max: a send right to a guest thread's port that the fork does not
// give back is left as a dead name once the thread's port dies. What is still ending after the
// session can still go, so a count above the bound is taken again for a while before it fails.
static void check_dead_names(run_t *run, uint32_t names_before, uint32_t dead_before) {
    const unsigned allowed = run->test->dead_names_max;
    struct timespec deadline;
    (void)clock_gettime(CLOCK_MONOTONIC, &deadline);
    deadline.tv_sec += PP_CHILD_DEAD_NAMES_SECONDS;
    uint32_t names = 0U;
    uint32_t dead = 0U;
    uint32_t grown = 0U;
    for (;;) {
        if (!pp_port_names_count(&names, &dead)) {
            fail(run, "cannot count the process's Mach port names after the session");
            return;
        }
        grown = dead > dead_before ? dead - dead_before : 0U;
        if (grown <= allowed || past(&deadline)) {
            break;
        }
        run_main_loop(run, PP_CHILD_DEAD_NAMES_STEP_NANOSECONDS);
    }
    char counts[PP_CHILD_LINE_SIZE];
    (void)snprintf(counts, sizeof counts,
                   "Mach names: %u dead of %u before the session, %u dead of %u after it",
                   dead_before, names_before, dead, names);
    write_line(s_diagnostics, "paneport_harness: ", counts);
    if (grown > allowed) {
        fail(run,
             "dead Mach names grew by %u, more than the case's dead_names_max of %u (%u before, "
             "%u after)",
             grown, allowed, dead_before, dead);
    }
}

// Makes the checks of the process after the session, those of the Mach names, for a case that has
// one and was counted, and of the harness itself. Returns whether they held; past
// PP_RESULT_ITEMS failures the count no longer tells, and then they did not.
static bool check_after_session(run_t *run, bool counted, uint32_t names_before,
                                uint32_t dead_before) {
    const size_t failures = run->result->failure_count;
    if (counted) {
        check_dead_names(run, names_before, dead_before);
    }
    check_self(run);
    if (run->result->failures_cut) {
        return false;
    }
    return run->result->failure_count == failures;
}

// Tells the parent that the runtime refused the program because its base was taken, when the host
// could not reserve it: the system had put something there before the host started, and the parent
// may start the run again. A base that is taken although the host holds the range is a fault of our
// own, and nothing is recorded. A refused start fails checks of the program by itself, but the
// host's shutdown, the reports of the processes' ends and the checks after the session hold without
// a program too: where one of them did not, nothing is recorded either, so that no second start
// hides it. A case that takes the base itself must see the line, which shows in every run that the
// harness still knows the fork's words.
static void judge_taken_base(run_t *run, bool stopped, uint32_t unreported, bool held) {
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool seen = run->child->base_taken_seen;
    (void)pthread_mutex_unlock(&run->child->mutex);
    uint64_t address = 0U;
    uint64_t size = 0U;
    if (seen && stopped && unreported == 0U && held &&
        !pp_address_space_reservation(&address, &size)) {
        run->result->base_taken = true;
    }
    if (!seen && run->test->taken == PP_CASE_TAKEN_IMAGE_BASE) {
        fail(run, "the runtime did not say that the program's base is taken");
    }
}

// Runs the host and the session for a case that was read, stops the host, then makes the child's
// own check.
static void run_case(run_t *run) {
    if (!prepare_address_map(run) || !take_addresses(run) || !prepare_capture(run) ||
        !prepare_device_like(run)) {
        return;
    }
    uint32_t names_before = 0U;
    uint32_t dead_before = 0U;
    const bool counted = count_names_before(run, &names_before, &dead_before);
    const pp_init_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_init_config_t),
        .crash_record_folder = run->paths->logs,
    };
    pp_status_t status = pp_init(&config);
    if (!expect(run, "pp_init", status, PP_OK)) {
        return;
    }
    // The host and the system's images, for a crash before the session starts.
    write_images(run->paths->logs);
    status = pp_set_event_callback(on_event, run->child);
    bool callbacks = expect(run, "pp_set_event_callback", status, PP_OK);
    if (callbacks) {
        status = pp_set_log_callback(on_log, run->child);
        callbacks = expect(run, "pp_set_log_callback", status, PP_OK);
    }
    if (callbacks) {
        // From here on nothing in the process may fork, exec or spawn, or send SIGUSR1 or
        // SIGQUIT.
        pp_trap_arm();
        run_kind(run);
        check_addresses(run);
    }
    status = pp_shutdown();
    const bool stopped = expect(run, "pp_shutdown", status, PP_OK);
    check_pool(run);
    (void)pthread_mutex_lock(&run->child->mutex);
    const bool driver_seen = run->child->driver_seen;
    const bool wineserver_class_seen = run->child->wineserver_class_seen;
    const bool guest_class_seen = run->child->guest_class_seen;
    const uint32_t unreported = run->child->unreported;
    (void)pthread_mutex_unlock(&run->child->mutex);
    // Every line has arrived by now. A case without a display must run without the driver.
    if (run->test->has_display != driver_seen) {
        fail(run, driver_seen ? "the runtime loaded the display driver without a display"
                              : "the runtime did not load the display driver");
    }
    // A program's run starts the wineserver's thread and, unless the launch was refused, at least
    // one guest thread, and the host says which class of service each of the two roles got
    // (S6.6.4).
    if (run->test->kind == PP_CASE_PROGRAM) {
        if (!wineserver_class_seen) {
            fail(run, "the host did not say that the wineserver's thread got its class of service");
        }
        if (!guest_class_seen && run->test->launch_refused != PP_CASE_REFUSED_LAUNCH) {
            fail(run, "the host did not say that a guest thread got its class of service");
        }
    }
    // The host makes up an end that the runtime does not report, so its events look right.
    if (unreported != 0U) {
        fail(run, "the runtime did not report the end of %u processes", (unsigned)unreported);
    }
    char reason[PP_RESULT_TEXT_SIZE];
    if (!pp_event_log_judge(&run->child->events, run->process, run->test, reason, sizeof reason)) {
        fail(run, "%s", reason);
    }
    const bool held = check_after_session(run, counted, names_before, dead_before);
    judge_taken_base(run, stopped, unreported, held);
}

int pp_single_child_run(const pp_single_child_t *paths) {
    pp_run_result_t result;
    pp_run_result_init(&result);
    child_t child;
    memset(&child, 0, sizeof child);
    child.logs = paths->logs;
    run_t run = {
        .paths = paths,
        .test = NULL,
        .environment = NULL,
        .parent = getppid(),
        .child = &child,
        .result = &result,
        .blocked = 0U,
        .layer = NULL,
        .has_second_calls = false,
    };
    char result_path[PATH_MAX];
    const int length =
        snprintf(result_path, sizeof result_path, "%s/%s", paths->logs, PP_RESULT_FILE);
    if (length <= 0 || (size_t)length >= sizeof result_path) {
        write_line(s_diagnostics, "paneport_harness: ", "the path of the run's result is too long");
        return 1;
    }
    pp_case_t test;
    char error[512];
    if (pp_case_read(paths->case_path, &test, error, sizeof error)) {
        run.test = &test;
        bool failed = false;
        // A case that reads DXMT's log also gets DXMT_LOG_PATH, which names the log's folder.
        char *variables[PP_CASE_MAX_VARIABLES + 1U];
        size_t variable_count = test.variable_count;
        char log_entry[sizeof PP_DXMT_LOG_VARIABLE + sizeof PP_DXMT_LOG_WINDOWS_FOLDER];
        for (size_t index = 0; index < variable_count; index++) {
            variables[index] = test.variables[index];
        }
        if (reads_dxmt_log(&test) && pp_dxmt_log_entry(log_entry, sizeof log_entry)) {
            variables[variable_count++] = log_entry;
        }
        char *environment = make_block(variables, variable_count, &failed);
        run.environment = environment;
        (void)clock_gettime(CLOCK_MONOTONIC, &run.deadline);
        run.deadline.tv_sec += (time_t)test.timeout_seconds;
        if (failed || !pp_event_log_init(&child.events, pp_case_most_children(&test))) {
            fail(&run, "out of memory");
        } else if (pthread_mutex_init(&child.mutex, NULL) != 0) {
            fail(&run, "cannot make the lock of the run's events");
        } else {
            child.stop_line = test.stop_at;
            child.input_wanted = test.input != PP_CASE_INPUT_NONE;
            child.input_transcript_only = is_transcript_only(test.input);
            child.input_check_program = is_for_shipped_check_program(test.input);
            if (pp_input_log_init(&child.input_log)) {
                run_case(&run);
                pp_input_log_destroy(&child.input_log);
            } else {
                fail(&run, "cannot make the lock of the program's lines");
            }
            (void)pthread_mutex_destroy(&child.mutex);
        }
        pp_event_log_free(&child.events);
        free(environment);
        pp_case_free(&test);
    } else {
        fail(&run, "cannot read the case: %s", error);
    }
    result.trap_count = pp_trap_count();
    for (uint32_t index = 0U; index < result.trap_count && index < PP_TRAP_REPORTS; index++) {
        char report[PP_TRAP_REPORT_SIZE];
        if (pp_trap_report(index, report, sizeof report)) {
            pp_run_result_add_trap(&result, report);
        }
    }
    if (!pp_run_result_write(&result, result_path)) {
        write_line(s_diagnostics, "paneport_harness: ", "cannot write the run's result");
        return 1;
    }
    return result.failure_count == 0U && result.trap_count == 0U ? 0 : 1;
}
