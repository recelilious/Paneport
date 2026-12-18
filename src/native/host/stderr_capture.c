// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "stderr_capture.h"

#include <errno.h>
#include <fcntl.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#include "event_thread.h"
#include "guest_output.h"
#include "log.h"
#include "paneport/host.h"
#include "platform.h"

// How long the reader waits for room in the log queue before it drops a line, in pauses of 1 ms.
#define PP_STDERR_WAIT_MILLISECONDS 20U

static pthread_mutex_t s_mutex = PTHREAD_MUTEX_INITIALIZER;
static bool s_attempted;
static pp_status_t s_result = PP_OK;

typedef struct capture_t {
    int read_fd;
    pp_line_splitter_t splitter;
    uint64_t dropped;
} capture_t;

// Queues one entry, waiting a short while for room. Returns whether it was queued, or the
// host stopped and nothing is owed any more.
static bool post_entry(const pp_log_entry_t *entry) {
    const struct timespec pause = {.tv_sec = 0, .tv_nsec = 1000000L};
    pp_status_t status = pp_event_thread_post_log(entry);
    for (uint32_t waited = 0U; status == PP_E_BUSY && waited < PP_STDERR_WAIT_MILLISECONDS;
         waited++) {
        (void)nanosleep(&pause, NULL);
        status = pp_event_thread_post_log(entry);
    }
    return status != PP_E_BUSY;
}

// Delivers the report of the dropped lines, if any, and says whether nothing is owed.
static bool report_gap(capture_t *capture) {
    if (capture->dropped == 0U) {
        return true;
    }
    char text[64];
    const int written = snprintf(text, sizeof text, PP_STDERR_PREFIX "%llu lines dropped",
                                 (unsigned long long)capture->dropped);
    pp_log_entry_t entry;
    pp_log_text(&entry, PP_LOG_WARNING, PP_LOG_SOURCE_RUNTIME, 0U, text,
                written > 0 ? (size_t)written : 0U);
    entry.flags = 0U;
    if (!post_entry(&entry)) {
        return false;
    }
    capture->dropped = 0U;
    return true;
}

// Queues one line of descriptor 2, behind the report of an earlier gap, with the prefix; a line
// that the prefix makes too long is cut with "...", and each NUL byte becomes '?', since a log
// line ends at its first NUL.
static void post_line(const char *line, size_t length, bool continuation, void *context) {
    capture_t *capture = context;
    (void)continuation;
    if (!report_gap(capture)) {
        capture->dropped++;
        return;
    }
    const size_t prefix = sizeof PP_STDERR_PREFIX - 1U;
    char text[sizeof PP_STDERR_PREFIX - 1U + PP_GUEST_LINE_MAX];
    memcpy(text, PP_STDERR_PREFIX, prefix);
    if (length > PP_GUEST_LINE_MAX) {
        length = PP_GUEST_LINE_MAX;
    }
    for (size_t index = 0U; index < length; index++) {
        text[prefix + index] = line[index] == '\0' ? '?' : line[index];
    }
    pp_log_entry_t entry;
    pp_log_text(&entry, PP_LOG_WARNING, PP_LOG_SOURCE_RUNTIME, 0U, text, prefix + length);
    entry.flags = 0U;
    if (!post_entry(&entry)) {
        capture->dropped++;
    }
}

static void *read_stderr(void *argument) {
    capture_t *capture = argument;
    pp_platform_name_thread("paneport.stderr");
    char buffer[4096];
    for (;;) {
        const ssize_t count = read(capture->read_fd, buffer, sizeof buffer);
        if (count > 0) {
            pp_line_splitter_feed(&capture->splitter, buffer, (size_t)count, post_line, capture);
        } else if (count == 0 || errno != EINTR) {
            break;
        }
    }
    // Descriptor 2 was closed by someone: the last bytes and the last report still go out.
    pp_line_splitter_finish(&capture->splitter, post_line, capture);
    (void)report_gap(capture);
    (void)close(capture->read_fd);
    free(capture);
    return NULL;
}

// Names what descriptor 2 is, as Wine's own check sees it: /dev/null is the case that turns its
// default err output off.
static const char *describe_descriptor_2(void) {
    struct stat error_stat;
    if (fstat(STDERR_FILENO, &error_stat) != 0) {
        return "closed";
    }
    struct stat null_stat;
    if (S_ISCHR(error_stat.st_mode) && stat("/dev/null", &null_stat) == 0 &&
        error_stat.st_rdev == null_stat.st_rdev) {
        return "/dev/null";
    }
    if (S_ISCHR(error_stat.st_mode)) {
        return isatty(STDERR_FILENO) != 0 ? "a terminal" : "a character device";
    }
    if (S_ISFIFO(error_stat.st_mode)) {
        return "a pipe";
    }
    if (S_ISSOCK(error_stat.st_mode)) {
        return "a socket";
    }
    return S_ISREG(error_stat.st_mode) ? "a file" : "something else";
}

// Moves a descriptor above the standard three, so that the pipe's ends cannot be descriptor 2
// when a launch started without the standard descriptors.
static bool lift_descriptor(int *fd) {
    if (*fd > STDERR_FILENO) {
        return true;
    }
    const int lifted = fcntl(*fd, F_DUPFD_CLOEXEC, STDERR_FILENO + 1);
    if (lifted < 0) {
        return false;
    }
    (void)close(*fd);
    *fd = lifted;
    return true;
}

// Moves both ends of the pipe above the standard descriptors and sets their flags. The read end
// reaches no program that the host starts; the write end, once it is descriptor 2, does, as
// descriptor 2 does, and never waits for the reader.
static bool prepare_ends(int ends[2]) {
    if (!lift_descriptor(&ends[0]) || !lift_descriptor(&ends[1])) {
        return false;
    }
    if (fcntl(ends[0], F_SETFD, FD_CLOEXEC) != 0) {
        return false;
    }
    const int flags = fcntl(ends[1], F_GETFL);
    if (flags < 0) {
        return false;
    }
    return fcntl(ends[1], F_SETFL, (int)((unsigned)flags | (unsigned)O_NONBLOCK)) == 0;
}

static pp_status_t capture_descriptor_2(void) {
    int ends[2];
    if (pipe(ends) != 0) {
        return PP_E_SYSTEM;
    }
    capture_t *capture = calloc(1U, sizeof *capture);
    if (capture == NULL || !prepare_ends(ends)) {
        (void)close(ends[0]);
        (void)close(ends[1]);
        free(capture);
        return PP_E_SYSTEM;
    }
    capture->read_fd = ends[0];
    pp_line_splitter_init(&capture->splitter);
    pthread_t thread;
    if (pthread_create(&thread, NULL, read_stderr, capture) != 0) {
        (void)close(ends[0]);
        (void)close(ends[1]);
        free(capture);
        return PP_E_SYSTEM;
    }
    (void)pthread_detach(thread);
    // From here the reader owns capture and the read end. If the redirection fails, closing
    // the write end ends it.
    if (dup2(ends[1], STDERR_FILENO) != STDERR_FILENO) {
        (void)close(ends[1]);
        return PP_E_SYSTEM;
    }
    (void)close(ends[1]);
    return PP_OK;
}

pp_status_t pp_stderr_capture_start(void) {
    (void)pthread_mutex_lock(&s_mutex);
    if (!s_attempted) {
        s_attempted = true;
        const char *before = describe_descriptor_2();
        s_result = capture_descriptor_2();
        if (s_result == PP_OK) {
            (void)pp_log(PP_LOG_WARNING,
                         "Descriptor 2 was %s; this test build captures it as runtime lines "
                         "with the prefix \"" PP_STDERR_PREFIX "\".",
                         before);
        } else {
            (void)pp_log(PP_LOG_WARNING,
                         "Descriptor 2 was %s; this test build could not capture it.", before);
        }
    }
    const pp_status_t result = s_result;
    (void)pthread_mutex_unlock(&s_mutex);
    return result;
}
