// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The crash record's writer and the paths it writes to. Everything in this file may run in a
// signal handler, so it calls only async-signal-safe functions: open, write, fsync, close,
// rename, unlink and clock_gettime, and the host's own pp_utf8_cut; test builds also call the
// write hook that a test sets. A CTest test lists the undefined symbols of this file's object
// and fails on any other call
// (tests/native/check_signal_safe_calls.cmake). pp_crash_record_prepare, which is not
// async-signal-safe, lives in crash_record.c.

#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdio.h> // rename
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#include "crash_record.h"
#include "log.h"

// The two paths that pp_init prepares, and the writer's lock: a process-wide singleton
// (C-0010 section 3). The paths are written before ready turns true, and only then read. busy
// is true while a thread writes; a fault that finds it so may wait until it turns false.
static struct {
    char record_path[PP_CRASH_RECORD_PATH_SIZE];
    char temporary_path[PP_CRASH_RECORD_PATH_SIZE];
    _Atomic(bool) ready;
    _Atomic(bool) busy;
#ifdef PANEPORT_TEST_BUILD
    _Atomic(pp_crash_record_hook_t) test_hook;
#endif
} s_crash;

static void copy_path(char *target, const char *source) {
    size_t index = 0U;
    while (index + 1U < PP_CRASH_RECORD_PATH_SIZE && source[index] != '\0') {
        target[index] = source[index];
        index++;
    }
    target[index] = '\0';
}

void pp_crash_record_set_paths(const char *record_path, const char *temporary_path) {
    atomic_store_explicit(&s_crash.ready, false, memory_order_release);
    copy_path(s_crash.record_path, record_path);
    copy_path(s_crash.temporary_path, temporary_path);
    atomic_store_explicit(&s_crash.ready, true, memory_order_release);
}

void pp_crash_record_reset(void) {
    atomic_store_explicit(&s_crash.ready, false, memory_order_release);
}

// The record is little-endian whatever the machine, so each value is stored byte by byte.
static void put_u16(unsigned char *at, uint16_t value) {
    at[0] = (unsigned char)(value & 0xFFU);
    at[1] = (unsigned char)(value >> 8U);
}

static void put_u32(unsigned char *at, uint32_t value) {
    for (unsigned shift = 0U; shift < 32U; shift += 8U) {
        at[shift / 8U] = (unsigned char)((value >> shift) & 0xFFU);
    }
}

static void put_u64(unsigned char *at, uint64_t value) {
    for (unsigned shift = 0U; shift < 64U; shift += 8U) {
        at[shift / 8U] = (unsigned char)((value >> shift) & 0xFFU);
    }
}

void pp_crash_record_encode(const pp_crash_info_t *info, int64_t seconds, int32_t nanoseconds,
                            unsigned char *record) {
    for (size_t index = 0U; index < PP_CRASH_RECORD_SIZE; index++) {
        record[index] = 0U;
    }

    put_u32(record + 0U, PP_CRASH_RECORD_MAGIC);
    put_u16(record + 4U, (uint16_t)PP_CRASH_RECORD_VERSION);
    put_u16(record + 6U, (uint16_t)PP_CRASH_RECORD_SIZE);
    put_u64(record + 8U, (uint64_t)seconds);
    put_u32(record + 16U, (uint32_t)nanoseconds);
    put_u32(record + 20U, (uint32_t)info->signal);
    put_u32(record + 24U, (uint32_t)info->code);
    put_u32(record + 28U, info->thread_role);
    put_u64(record + 32U, info->fault_address);
    put_u64(record + 40U, info->program_counter);
    record[48] = info->is_test != 0U ? (unsigned char)PP_CRASH_RECORD_FLAG_TEST : 0U;
    // Bytes 49 to 63 are reserved and stay zero.
    put_u64(record + PP_CRASH_RECORD_LINK_REGISTER_OFFSET, info->link_register);
    put_u32(record + PP_CRASH_RECORD_FIRST_FAULT_OFFSET, (uint32_t)info->first_signal);
    put_u32(record + PP_CRASH_RECORD_FIRST_FAULT_OFFSET + 4U, (uint32_t)info->first_code);
    put_u64(record + PP_CRASH_RECORD_FIRST_FAULT_OFFSET + 8U, info->first_fault_address);
    put_u64(record + PP_CRASH_RECORD_FIRST_FAULT_OFFSET + 16U, info->first_program_counter);

    if (info->message == NULL) {
        return;
    }
    size_t length = 0U;
    while (length < PP_CRASH_RECORD_MESSAGE_SIZE - 1U && info->message[length] != '\0') {
        length++;
    }
    length = pp_utf8_cut(info->message, length);
    for (size_t index = 0U; index < length; index++) {
        record[PP_CRASH_RECORD_MESSAGE_OFFSET + index] = (unsigned char)info->message[index];
    }
}

static pp_status_t write_file(const unsigned char *record) {
    const int file =
        open(s_crash.temporary_path, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, S_IRUSR | S_IWUSR);
    if (file < 0) {
        return PP_E_IO;
    }

    size_t written = 0U;
    bool failed = false;
    while (written < PP_CRASH_RECORD_SIZE && !failed) {
        const ssize_t result = write(file, record + written, PP_CRASH_RECORD_SIZE - written);
        if (result > 0) {
            written += (size_t)result;
        } else if (result == 0 || errno != EINTR) {
            failed = true;
        }
    }
    if (!failed && fsync(file) != 0) {
        failed = true;
    }
    if (close(file) != 0) {
        failed = true;
    }
#ifdef PANEPORT_TEST_BUILD
    const pp_crash_record_hook_t hook =
        atomic_load_explicit(&s_crash.test_hook, memory_order_acquire);
    if (hook != NULL) {
        hook();
    }
#endif
    if (!failed && rename(s_crash.temporary_path, s_crash.record_path) != 0) {
        failed = true;
    }
    if (failed) {
        (void)unlink(s_crash.temporary_path);
        return PP_E_IO;
    }
    return PP_OK;
}

pp_status_t pp_crash_record_write(const pp_crash_info_t *info) {
    if (!atomic_load_explicit(&s_crash.ready, memory_order_acquire)) {
        return PP_E_NOT_INITIALIZED;
    }
    bool expected = false;
    if (!atomic_compare_exchange_strong_explicit(&s_crash.busy, &expected, true,
                                                 memory_order_acquire, memory_order_relaxed)) {
        return PP_E_BUSY;
    }

    const int saved_errno = errno;
    struct timespec now = {0};
    (void)clock_gettime(CLOCK_REALTIME, &now);

    unsigned char record[PP_CRASH_RECORD_SIZE];
    pp_crash_record_encode(info, (int64_t)now.tv_sec, (int32_t)now.tv_nsec, record);
    const pp_status_t status = write_file(record);

    errno = saved_errno;
    atomic_store_explicit(&s_crash.busy, false, memory_order_release);
    return status;
}

bool pp_crash_record_writer_idle(void) {
    if (atomic_load_explicit(&s_crash.busy, memory_order_acquire)) {
        return false;
    }
    return true;
}

#ifdef PANEPORT_TEST_BUILD
void pp_crash_record_test_set_write_hook(pp_crash_record_hook_t hook) {
    atomic_store_explicit(&s_crash.test_hook, hook, memory_order_release);
}
#endif
