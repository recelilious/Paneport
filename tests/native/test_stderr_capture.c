// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The capture of descriptor 2 (stderr_capture.h). Each case runs the capture in a
// forked child, because the capture replaces descriptor 2 for the rest of the process's life,
// which would swallow the test runner's own messages. The child hosts the log callback, writes
// to its descriptor 2 as Wine does, and reports every log line that the callback got through a
// pipe of its own; the parent checks the lines. The cases of the stop (pp_stderr_capture_stop)
// give the child a descriptor 2 of their own before the capture, a temporary file or none, so that
// they can see what the stop gives back and what reaches it afterwards.

#include <errno.h>
#include <fcntl.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/wait.h>
#include <unistd.h>

#include "guest_output.h"
#include "paneport/host.h"
#include "pp_check.h"
#include "stderr_capture.h"
#include "test_support.h"

enum { MAX_LINES = 64, MAX_TEXT = 700 };

typedef struct report_line_t {
    char kind;
    int level;
    char text[MAX_TEXT];
} report_line_t;

typedef struct report_t {
    report_line_t lines[MAX_LINES];
    size_t count;
} report_t;

// What the child's descriptor 2 is when the capture starts: the runner's own, a temporary file that
// the child makes, or closed.
typedef enum original_t {
    ORIGINAL_RUNNERS,
    ORIGINAL_FILE,
    ORIGINAL_CLOSED,
} original_t;

// The child's side: where the callback reports, the descriptor of the temporary file that is
// descriptor 2 before the capture in the cases that want one, and how many runtime lines it saw.
static int s_report_fd = -1;
static int s_original_fd = -1;
static _Atomic(uint64_t) s_runtime_lines;
// Set before the capture starts, by a case whose lines are too many to report; with it set, even
// the host's own line about descriptor 2 is not reported.
static _Atomic(bool) s_quiet;

static void report_line(const pp_log_line_t *line, void *user_data) {
    (void)user_data;
    if (line->source == PP_LOG_SOURCE_RUNTIME) {
        (void)atomic_fetch_add(&s_runtime_lines, 1U);
    }
    if (atomic_load(&s_quiet)) {
        return;
    }
    char text[MAX_TEXT + 32];
    const int length =
        snprintf(text, sizeof text, "%c %d %s\n", line->source == PP_LOG_SOURCE_RUNTIME ? 'R' : 'H',
                 (int)line->level, line->text);
    PP_CHECK(length > 0);
    PP_CHECK_EQUAL(write(s_report_fd, text, (size_t)length), length);
}

static void wait_for_runtime_lines(uint64_t expected) {
    for (int round = 0; round < 20000 && atomic_load(&s_runtime_lines) < expected; round++) {
        pp_sleep_milliseconds(1);
    }
    PP_CHECK(atomic_load(&s_runtime_lines) >= expected);
}

// Writes the whole text to descriptor 2, which is the capture's pipe by now.
static void write_stderr(const char *text, size_t length) {
    PP_CHECK_EQUAL(write(STDERR_FILENO, text, length), (ssize_t)length);
}

// Forks a child that starts the host, sets the callback and calls the capture with the bound, or
// without one for NULL, then runs body,
// which writes to descriptor 2 and waits for the lines it expects; the parent collects what the
// callback reported. A failed check in the child aborts it, which fails the case here.
static void run_child(void (*body)(void), report_t *report, bool quiet, original_t original,
                      const pp_stderr_bound_t *bound) {
    int results[2];
    PP_CHECK_EQUAL(pipe(results), 0);
    const pid_t child = fork();
    PP_CHECK(child >= 0);
    if (child == 0) {
        (void)close(results[0]);
        s_report_fd = results[1];
        (void)alarm(120U);
        atomic_store(&s_quiet, quiet);
        if (original == ORIGINAL_FILE) {
            FILE *const file = tmpfile();
            PP_CHECK(file != NULL);
            s_original_fd = fileno(file);
            PP_CHECK_EQUAL(dup2(s_original_fd, STDERR_FILENO), STDERR_FILENO);
        } else if (original == ORIGINAL_CLOSED) {
            PP_CHECK_EQUAL(close(STDERR_FILENO), 0);
        }
        pp_start_host(NULL);
        PP_CHECK_EQUAL(pp_set_log_callback(report_line, NULL), PP_OK);
        PP_CHECK_EQUAL(pp_stderr_capture_start(bound), PP_OK);
        body();
        _exit(0);
    }
    (void)close(results[1]);
    static char buffer[64 * 1024];
    size_t used = 0U;
    for (;;) {
        const ssize_t count = read(results[0], buffer + used, sizeof buffer - 1U - used);
        if (count <= 0) {
            break;
        }
        used += (size_t)count;
    }
    buffer[used] = '\0';
    (void)close(results[0]);
    int status = 0;
    PP_CHECK_EQUAL(waitpid(child, &status, 0), child);
    PP_CHECK(WIFEXITED(status));
    PP_CHECK_EQUAL(WEXITSTATUS(status), 0);
    report->count = 0U;
    char *save = NULL;
    for (char *text = strtok_r(buffer, "\n", &save); text != NULL;
         text = strtok_r(NULL, "\n", &save)) {
        PP_CHECK(report->count < (size_t)MAX_LINES);
        report_line_t *line = &report->lines[report->count];
        PP_CHECK(text[0] != '\0' && text[1] == ' ');
        line->kind = text[0];
        char *level_end = NULL;
        line->level = (int)strtol(text + 2, &level_end, 10);
        const char *start = level_end;
        PP_CHECK(start != text + 2 && *start == ' ');
        PP_CHECK(strlen(start + 1) < (size_t)MAX_TEXT);
        (void)snprintf(line->text, sizeof line->text, "%s", start + 1);
        report->count++;
    }
}

// The runtime lines of a report, in order.
static size_t runtime_lines(const report_t *report, const report_line_t *lines[MAX_LINES]) {
    size_t count = 0U;
    for (size_t index = 0U; index < report->count; index++) {
        if (report->lines[index].kind == 'R') {
            lines[count++] = &report->lines[index];
        }
    }
    return count;
}

static void lines_body(void) {
    static const char k_first[] = "err:module:load_dll one\r\nsecond\npart";
    write_stderr(k_first, sizeof k_first - 1U);
    write_stderr("ial", 3U);
    write_stderr(" tail\n", 6U);
    wait_for_runtime_lines(3U);
}

// Lines of descriptor 2 arrive as runtime lines at warning level with the prefix, split at line
// feeds, a carriage return before one removed, and a line that is written in two parts joined;
// and the host says what descriptor 2 was.
static void lines_become_runtime_warnings(void) {
    report_t report;
    run_child(lines_body, &report, false, ORIGINAL_RUNNERS, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 3U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: err:module:load_dll one");
    PP_CHECK_TEXT(lines[1]->text, "stderr: second");
    PP_CHECK_TEXT(lines[2]->text, "stderr: partial tail");
    for (size_t index = 0U; index < 3U; index++) {
        PP_CHECK_EQUAL(lines[index]->level, PP_LOG_WARNING);
    }
    bool described = false;
    for (size_t index = 0U; index < report.count; index++) {
        if (report.lines[index].kind == 'H' &&
            strncmp(report.lines[index].text, "Descriptor 2 was ", 17U) == 0) {
            described = true;
        }
    }
    PP_CHECK(described);
}

static void twice_body(void) {
    struct stat before;
    struct stat after;
    PP_CHECK_EQUAL(fstat(STDERR_FILENO, &before), 0);
    PP_CHECK_EQUAL(pp_stderr_capture_start(NULL), PP_OK);
    PP_CHECK_EQUAL(fstat(STDERR_FILENO, &after), 0);
    PP_CHECK(before.st_ino == after.st_ino && before.st_dev == after.st_dev);
    write_stderr("once\n", 5U);
    wait_for_runtime_lines(1U);
    pp_sleep_milliseconds(200);
    PP_CHECK_EQUAL(atomic_load(&s_runtime_lines), 1U);
}

// A second call changes nothing: the descriptor is the same pipe and the line comes once.
static void a_second_start_changes_nothing(void) {
    report_t report;
    run_child(twice_body, &report, false, ORIGINAL_RUNNERS, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 1U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: once");
}

static void flood_body(void) {
    // A write to descriptor 2 never waits for the reader.
    const int flags = fcntl(STDERR_FILENO, F_GETFL);
    PP_CHECK(flags >= 0 && ((unsigned)flags & (unsigned)O_NONBLOCK) != 0U);
    char block[1024];
    memset(block, 'x', sizeof block);
    block[sizeof block - 1U] = '\n';
    (void)alarm(60U);
    for (int index = 0; index < 8192; index++) {
        // A full pipe refuses the write, and the bytes are lost; the loop does not wait.
        (void)write(STDERR_FILENO, block, sizeof block);
    }
    // Once the reader is done, the descriptor still works.
    uint64_t seen = 0U;
    do {
        seen = atomic_load(&s_runtime_lines);
        pp_sleep_milliseconds(300);
    } while (atomic_load(&s_runtime_lines) != seen);
    write_stderr("end\n", 4U);
    wait_for_runtime_lines(seen + 1U);
}

static void a_flood_never_blocks_the_writer(void) {
    report_t report;
    run_child(flood_body, &report, true, ORIGINAL_RUNNERS, NULL);
    PP_CHECK_EQUAL(report.count, 0U);
}

static void long_body(void) {
    // Three pieces of the splitter, of which the second and the third begin inside a path.
    char text[1201];
    memset(text, 'a', sizeof text);
    static const char k_path[] = " /games/orchard/";
    memcpy(text + 400, k_path, sizeof k_path - 1U);
    text[sizeof text - 1U] = '\n';
    write_stderr(text, sizeof text);
    write_stderr("a\0b\n", 4U);
    wait_for_runtime_lines(2U);
    pp_sleep_milliseconds(200);
}

// A line over the log line's size is one line that ends with "...": what follows of it is left out,
// since the redaction of an export could not tell the rest of a path that begins in the line
// before. A NUL byte becomes a question mark.
static void long_lines_and_nul_bytes(void) {
    report_t report;
    run_child(long_body, &report, false, ORIGINAL_RUNNERS, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 2U);
    PP_CHECK_EQUAL(strlen(lines[0]->text), PP_GUEST_LINE_MAX);
    PP_CHECK(strncmp(lines[0]->text, "stderr: aaa", 11U) == 0);
    PP_CHECK_TEXT(lines[0]->text + PP_GUEST_LINE_MAX - 3U, "...");
    PP_CHECK_TEXT(lines[1]->text, "stderr: a?b");
}

// How many host lines of a report begin with the text.
static size_t count_host_lines(const report_t *report, const char *begin) {
    size_t count = 0U;
    for (size_t index = 0U; index < report->count; index++) {
        if (report->lines[index].kind == 'H' &&
            strncmp(report->lines[index].text, begin, strlen(begin)) == 0) {
            count++;
        }
    }
    return count;
}

// Whether a report holds a host line that begins with the text.
static bool has_host_line(const report_t *report, const char *begin) {
    return count_host_lines(report, begin) > 0U;
}

// Reads what the temporary file holds from its start, as text.
static void read_original(char *out, size_t size) {
    const ssize_t count = pread(s_original_fd, out, size - 1U, 0);
    PP_CHECK(count >= 0);
    out[count] = '\0';
}

// Whether descriptor 2 is open on the same file as the temporary file, with the flags of its
// own: a regular file, not the capture's non-blocking pipe.
static bool is_the_original(void) {
    struct stat now;
    struct stat original;
    if (fstat(STDERR_FILENO, &now) != 0 || fstat(s_original_fd, &original) != 0) {
        return false;
    }
    const int flags = fcntl(STDERR_FILENO, F_GETFL);
    return S_ISREG(now.st_mode) && now.st_ino == original.st_ino && now.st_dev == original.st_dev &&
           flags >= 0 && ((unsigned)flags & (unsigned)O_NONBLOCK) == 0U;
}

// A line as NSLog writes it, with the device's local time and zone, the process name and the ids.
static const char k_after[] = "2026-12-18 17:45:12.345678+1100 Paneport[612:34567] after\n";

static void stop_body(void) {
    PP_CHECK(!is_the_original());
    write_stderr("during\n", 7U);
    pp_stderr_capture_stop();
    PP_CHECK(is_the_original());
    // What was written before the stop arrives; what is written after goes to the original file
    // and to no line.
    wait_for_runtime_lines(1U);
    write_stderr(k_after, sizeof k_after - 1U);
    pp_sleep_milliseconds(200);
    PP_CHECK_EQUAL(atomic_load(&s_runtime_lines), 1U);
    char content[128];
    read_original(content, sizeof content);
    PP_CHECK_TEXT(content, k_after);
    // A second stop changes nothing.
    pp_stderr_capture_stop();
    PP_CHECK(is_the_original());
}

// The stop gives descriptor 2 back as the launch had it, and what it receives afterwards, such as
// a line of NSLog, is no line of the runtime; the lines from before the stop still arrive, and the
// host says that the capture ended.
static void the_stop_gives_descriptor_2_back(void) {
    report_t report;
    run_child(stop_body, &report, false, ORIGINAL_FILE, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 1U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: during");
    PP_CHECK(has_host_line(&report, "Descriptor 2 is a file again;"));
}

static void stray_body(void) {
    (void)signal(SIGPIPE, SIG_IGN);
    // Another copy of the pipe's write end, as code that duplicated descriptor 2 would hold.
    const int stray = dup(STDERR_FILENO);
    PP_CHECK(stray > STDERR_FILENO);
    PP_CHECK_EQUAL(write(stray, "inside\n", 7U), (ssize_t)7);
    pp_stderr_capture_stop();
    wait_for_runtime_lines(1U);
    // The reader has ended with the stop, so a write to the stray copy is read by no one.
    PP_CHECK(write(stray, "late\n", 5U) < 0);
    pp_sleep_milliseconds(200);
    PP_CHECK_EQUAL(atomic_load(&s_runtime_lines), 1U);
    char content[16];
    read_original(content, sizeof content);
    PP_CHECK_TEXT(content, "");
}

// A copy of the pipe's write end that stays open after the stop does not keep the reader going or
// make lines of what is written to it, and the bytes that the pipe held at the stop still arrive.
static void a_stray_copy_is_not_read_after_the_stop(void) {
    report_t report;
    run_child(stray_body, &report, false, ORIGINAL_FILE, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 1U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: inside");
}

static void closed_body(void) {
    PP_CHECK(fcntl(STDERR_FILENO, F_GETFD) >= 0);
    write_stderr("during\n", 7U);
    pp_stderr_capture_stop();
    errno = 0;
    PP_CHECK(fcntl(STDERR_FILENO, F_GETFD) < 0);
    PP_CHECK_EQUAL(errno, EBADF);
    wait_for_runtime_lines(1U);
    // The host's line about the stop comes after the runtime's.
    pp_sleep_milliseconds(200);
}

// A launch that had no descriptor 2 gets none back.
static void a_closed_descriptor_2_is_closed_again(void) {
    report_t report;
    run_child(closed_body, &report, false, ORIGINAL_CLOSED, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 1U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: during");
    PP_CHECK(has_host_line(&report, "Descriptor 2 is closed again;"));
}

// Calls the stop once the flag turns true, as the fork's last thread does while the main thread's
// pp_session_stop does too.
static void *stop_when_told(void *argument) {
    _Atomic(bool) *go = argument;
    while (!atomic_load(go)) {
        pp_sleep_milliseconds(0);
    }
    pp_stderr_capture_stop();
    return NULL;
}

static void concurrent_stops_body(void) {
    write_stderr("during\n", 7U);
    _Atomic(bool) go;
    atomic_init(&go, false);
    const pthread_t first = pp_start_thread(stop_when_told, &go);
    const pthread_t second = pp_start_thread(stop_when_told, &go);
    atomic_store(&go, true);
    pp_stderr_capture_stop();
    pp_join_thread(first);
    pp_join_thread(second);
    PP_CHECK(is_the_original());
    wait_for_runtime_lines(1U);
    // The host's lines about the stop come after the runtime's.
    pp_sleep_milliseconds(200);
}

// Three callers of the stop at once, as the fork's last thread and the main thread's
// pp_session_stop are, give descriptor 2 back once, deliver the line from before, and the host
// says once that the capture ended.
static void stops_from_many_threads_end_the_capture_once(void) {
    report_t report;
    run_child(concurrent_stops_body, &report, false, ORIGINAL_FILE, NULL);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 1U);
    PP_CHECK_TEXT(lines[0]->text, "stderr: during");
    PP_CHECK_EQUAL(count_host_lines(&report, "Descriptor 2 is a file again;"), 1U);
}

// Writes the lines "line 1" to "line <count>".
static void write_numbered_lines(int count) {
    for (int number = 1; number <= count; number++) {
        char text[32];
        const int length = snprintf(text, sizeof text, "line %d\n", number);
        PP_CHECK(length > 0);
        write_stderr(text, (size_t)length);
    }
}

static const pp_stderr_bound_t k_small_bound = {.first_lines = 3U, .last_lines = 2U};

static void bounded_body(void) {
    write_numbered_lines(10);
    wait_for_runtime_lines(3U);
    pp_sleep_milliseconds(200);
    PP_CHECK_EQUAL(atomic_load(&s_runtime_lines), 3U);
    pp_stderr_capture_stop();
    PP_CHECK(is_the_original());
    wait_for_runtime_lines(6U);
    pp_sleep_milliseconds(200);
}

// The form that ships: the first lines come at once, the newest of the later ones when the capture
// ends, and one line between them counts those that were left out.
static void a_bound_keeps_the_first_and_the_last_lines(void) {
    report_t report;
    run_child(bounded_body, &report, false, ORIGINAL_FILE, &k_small_bound);
    static const char *const k_expected[] = {
        "stderr: line 1",           "stderr: line 2", "stderr: line 3",
        "stderr: 5 lines left out", "stderr: line 9", "stderr: line 10",
    };
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 6U);
    for (size_t index = 0U; index < 6U; index++) {
        PP_CHECK_TEXT(lines[index]->text, k_expected[index]);
        PP_CHECK_EQUAL(lines[index]->level, PP_LOG_WARNING);
    }
}

static void within_the_bound_body(void) {
    write_numbered_lines(4);
    // The last line has no line feed yet when the capture ends.
    write_stderr("line 5", 6U);
    pp_stderr_capture_stop();
    wait_for_runtime_lines(5U);
    pp_sleep_milliseconds(200);
}

// As many lines as a bound allows all arrive, in order, and nothing counts a gap.
static void a_bound_leaves_nothing_out_below_it(void) {
    report_t report;
    run_child(within_the_bound_body, &report, false, ORIGINAL_FILE, &k_small_bound);
    const report_line_t *lines[MAX_LINES];
    PP_CHECK_EQUAL(runtime_lines(&report, lines), 5U);
    PP_CHECK_TEXT(lines[2]->text, "stderr: line 3");
    PP_CHECK_TEXT(lines[3]->text, "stderr: line 4");
    PP_CHECK_TEXT(lines[4]->text, "stderr: line 5");
}

int main(int argc, char **argv) {
    static const pp_test_case_t k_cases[] = {
        {"lines_become_runtime_warnings", lines_become_runtime_warnings},
        {"a_second_start_changes_nothing", a_second_start_changes_nothing},
        {"a_flood_never_blocks_the_writer", a_flood_never_blocks_the_writer},
        {"long_lines_and_nul_bytes", long_lines_and_nul_bytes},
        {"the_stop_gives_descriptor_2_back", the_stop_gives_descriptor_2_back},
        {"a_stray_copy_is_not_read_after_the_stop", a_stray_copy_is_not_read_after_the_stop},
        {"a_closed_descriptor_2_is_closed_again", a_closed_descriptor_2_is_closed_again},
        {
            "stops_from_many_threads_end_the_capture_once",
            stops_from_many_threads_end_the_capture_once,
        },
        {
            "a_bound_keeps_the_first_and_the_last_lines",
            a_bound_keeps_the_first_and_the_last_lines,
        },
        {"a_bound_leaves_nothing_out_below_it", a_bound_leaves_nothing_out_below_it},
    };
    return pp_run_case(argc, argv, k_cases, PP_CASE_COUNT(k_cases));
}
