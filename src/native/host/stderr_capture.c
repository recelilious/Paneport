// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "stderr_capture.h"

#include <errno.h>
#include <fcntl.h>
#include <poll.h>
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

// How long the stop waits for the reader to deliver what the pipe held, in pauses of 10 ms.
#define PP_STDERR_STOP_PAUSES 50U

static pthread_mutex_t s_mutex = PTHREAD_MUTEX_INITIALIZER;
static pthread_cond_t s_changed = PTHREAD_COND_INITIALIZER;
static bool s_attempted;
static pp_status_t s_result = PP_OK;
// The capture that runs, until the stop: the copy of the descriptor 2 that the launch had, or -1
// when it had none, and the write end of the pipe that wakes the reader. Guarded by s_mutex.
static bool s_active;
static int s_saved_fd = -1;
static int s_wake_fd = -1;
// Whether the reader of the running or last capture has ended. Guarded by s_mutex.
static bool s_reader_done;

typedef struct capture_t {
    int read_fd;
    int wake_fd;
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

// Reads the pipe until it ends. The stop gives descriptor 2 back and closes the write end of the
// wake pipe: the reader then reads, without waiting, until it finds the pipe empty, and ends, even
// when a copy of the pipe's write end that some code made stays open. What descriptor 2 receives
// after the stop never reaches the pipe; a copy that keeps writing can still add lines until the
// reader finds the pipe empty, and the stop gives up waiting for the reader after half a second.
static void *read_stderr(void *argument) {
    capture_t *capture = argument;
    pp_platform_name_thread("paneport.stderr");
    char buffer[4096];
    bool stopping = false;
    for (;;) {
        struct pollfd watched[2] = {
            {.fd = capture->read_fd, .events = POLLIN, .revents = 0},
            {.fd = capture->wake_fd, .events = POLLIN, .revents = 0},
        };
        // Without a wait once the stop came, for what the pipe still holds.
        int wait = -1;
        if (stopping) {
            wait = 0;
        }
        const int ready = poll(watched, 2U, wait);
        if (ready < 0) {
            if (errno == EINTR) {
                continue;
            }
            break;
        }
        if (watched[0].revents == 0) {
            if (stopping || watched[1].revents == 0) {
                break;
            }
            // The stop: look again, without waiting, for what is still in the pipe.
            stopping = true;
            continue;
        }
        const ssize_t count = read(capture->read_fd, buffer, sizeof buffer);
        if (count > 0) {
            pp_line_splitter_feed(&capture->splitter, buffer, (size_t)count, post_line, capture);
        } else if (count == 0 || errno != EINTR) {
            break;
        }
        if (watched[1].revents != 0) {
            stopping = true;
        }
    }
    // Descriptor 2 was closed by someone, or the stop came: the last bytes and the last report
    // still go out.
    pp_line_splitter_finish(&capture->splitter, post_line, capture);
    (void)report_gap(capture);
    (void)close(capture->read_fd);
    (void)close(capture->wake_fd);
    free(capture);
    (void)pthread_mutex_lock(&s_mutex);
    s_reader_done = true;
    (void)pthread_cond_broadcast(&s_changed);
    (void)pthread_mutex_unlock(&s_mutex);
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

// The descriptors that a capture makes: the copy of descriptor 2 as the launch had it, the pipe
// of the captured bytes, and the pipe that wakes the reader for the stop. -1 is none.
typedef struct descriptors_t {
    int saved;
    int ends[2];
    int wake[2];
} descriptors_t;

static void close_descriptor(int *fd) {
    if (*fd >= 0) {
        (void)close(*fd);
        *fd = -1;
    }
}

static void close_descriptors(descriptors_t *descriptors) {
    close_descriptor(&descriptors->saved);
    close_descriptor(&descriptors->ends[0]);
    close_descriptor(&descriptors->ends[1]);
    close_descriptor(&descriptors->wake[0]);
    close_descriptor(&descriptors->wake[1]);
}

// Opens a pipe whose ends are above the standard descriptors, reach no program that the host
// starts, and are in ends.
static bool open_lifted_pipe(int ends[2]) {
    int made[2];
    if (pipe(made) != 0) {
        return false;
    }
    ends[0] = made[0];
    ends[1] = made[1];
    if (!lift_descriptor(&ends[0]) || !lift_descriptor(&ends[1])) {
        return false;
    }
    if (fcntl(ends[0], F_SETFD, FD_CLOEXEC) != 0) {
        return false;
    }
    return fcntl(ends[1], F_SETFD, FD_CLOEXEC) == 0;
}

// Opens the descriptors. The pipe of the captured bytes has a read end that reaches no program
// that the host starts, and a write end that, once it is descriptor 2, does, as descriptor 2
// does, and never waits for the reader.
static bool open_descriptors(descriptors_t *descriptors) {
    if (fcntl(STDERR_FILENO, F_GETFD) >= 0) {
        descriptors->saved = fcntl(STDERR_FILENO, F_DUPFD_CLOEXEC, STDERR_FILENO + 1);
        if (descriptors->saved < 0) {
            return false;
        }
    }
    if (!open_lifted_pipe(descriptors->ends) || !open_lifted_pipe(descriptors->wake)) {
        return false;
    }
    const int flags = fcntl(descriptors->ends[1], F_GETFL);
    if (flags < 0) {
        return false;
    }
    return fcntl(descriptors->ends[1], F_SETFL, (int)((unsigned)flags | (unsigned)O_NONBLOCK)) == 0;
}

static pp_status_t capture_descriptor_2(void) {
    descriptors_t descriptors = {.saved = -1, .ends = {-1, -1}, .wake = {-1, -1}};
    capture_t *capture = calloc(1U, sizeof *capture);
    if (capture == NULL || !open_descriptors(&descriptors)) {
        close_descriptors(&descriptors);
        free(capture);
        return PP_E_SYSTEM;
    }
    capture->read_fd = descriptors.ends[0];
    capture->wake_fd = descriptors.wake[0];
    pp_line_splitter_init(&capture->splitter);
    s_reader_done = false;
    pthread_t thread;
    if (pthread_create(&thread, NULL, read_stderr, capture) != 0) {
        close_descriptors(&descriptors);
        free(capture);
        return PP_E_SYSTEM;
    }
    (void)pthread_detach(thread);
    // From here the reader owns capture and the read ends. If the redirection fails, closing the
    // write ends ends it.
    descriptors.ends[0] = -1;
    descriptors.wake[0] = -1;
    if (dup2(descriptors.ends[1], STDERR_FILENO) != STDERR_FILENO) {
        close_descriptors(&descriptors);
        return PP_E_SYSTEM;
    }
    close_descriptor(&descriptors.ends[1]);
    s_saved_fd = descriptors.saved;
    s_wake_fd = descriptors.wake[1];
    s_active = true;
    return PP_OK;
}

// Puts the copy of descriptor 2 back in its place, or closes descriptor 2 when the launch had
// none, and returns whether that worked. The copy is closed.
static bool restore_descriptor_2(int *saved) {
    bool restored = false;
    if (*saved < 0) {
        restored = close(STDERR_FILENO) == 0;
    } else {
        int result = dup2(*saved, STDERR_FILENO);
        while (result < 0 && errno == EINTR) {
            result = dup2(*saved, STDERR_FILENO);
        }
        restored = result == STDERR_FILENO;
        if (restored) {
            (void)close(*saved);
        }
    }
    if (restored) {
        *saved = -1;
    }
    return restored;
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

void pp_stderr_capture_stop(void) {
    (void)pthread_mutex_lock(&s_mutex);
    if (!s_active) {
        (void)pthread_mutex_unlock(&s_mutex);
        return;
    }
    // Descriptor 2 first, so that nothing is written to the pipe from here on; a refusal, which no
    // system gives for a valid descriptor, leaves the capture running.
    if (!restore_descriptor_2(&s_saved_fd)) {
        (void)pp_log(PP_LOG_WARNING, "Descriptor 2 could not be given back; this test build keeps "
                                     "capturing it.");
        (void)pthread_mutex_unlock(&s_mutex);
        return;
    }
    s_active = false;
    // The reader takes what the pipe holds, queues it and ends.
    close_descriptor(&s_wake_fd);
    for (uint32_t pause = 0U; !s_reader_done && pause < PP_STDERR_STOP_PAUSES; pause++) {
        pp_platform_wait_relative(&s_changed, &s_mutex, 10U);
    }
    (void)pp_log(PP_LOG_INFO,
                 "Descriptor 2 is %s again; this test build's capture of it ended with the "
                 "session.",
                 describe_descriptor_2());
    (void)pthread_mutex_unlock(&s_mutex);
}
