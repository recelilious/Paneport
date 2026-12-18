// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The native hooks of the interplay suite (S10.1.4, docs/design/coreclr-signals.md section 15,
// scenarios 2, 5 and 8), and their exports of paneport/testing.h. CMake compiles this file into
// test builds only. The thread control loop starts worker threads, marked as guest threads,
// and a thread that suspends, reads, writes and resumes each of them in turn with the Mach
// calls of thread_control.h, as the guest work of later stages will; the fault hook plants a
// fault on the calling thread, which the suite calls from a managed thread.

#include <pthread.h>
#include <sched.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <sys/mman.h>
#include <time.h>
#include <unistd.h>

#include "error.h"
#include "paneport/testing.h"
#include "signal_harness.h"
#include "signals/signal_context.h"
#include "signals/signals.h"
#include "signals/thread_control.h"

#define PP_INTERPLAY_MAX_WORKERS 16U
#define PP_INTERPLAY_MAX_PAUSE_MICROSECONDS 1000000U

// How long the start waits for its workers to reach their loops, in steps of one millisecond.
#define PP_INTERPLAY_READY_STEPS 5000U

// The loop: a process-wide singleton (C-0010 section 3), because the interplay suite and the
// device test start and stop one run at a time. The mutex serializes start and stop; the
// threads share only the atomics.
static struct {
    pthread_mutex_t mutex;
    bool running;
    // The stop ends the suspender first and the workers after it, so that no visit finds a
    // worker that has ended: the suspend of an ended thread fails, and the loop counts it.
    _Atomic(bool) suspender_stopping;
    _Atomic(bool) workers_stopping;
    pthread_t workers[PP_INTERPLAY_MAX_WORKERS];
    uint32_t numbers[PP_INTERPLAY_MAX_WORKERS]; // Each worker's argument.
    uint32_t ports[PP_INTERPLAY_MAX_WORKERS];   // The workers' Mach thread names.
    uint32_t worker_count;
    uint32_t port_count;
    pthread_t suspender;
    bool suspender_started;
    uint32_t pause_microseconds;
    _Atomic(uint32_t) ready;
    _Atomic(uint64_t) rounds;
    _Atomic(uint64_t) failures;
    _Atomic(uint64_t) progress[PP_INTERPLAY_MAX_WORKERS];
    // A worker whose resume failed stays suspended.
    _Atomic(bool) stuck[PP_INTERPLAY_MAX_WORKERS];
} s_loop = {.mutex = PTHREAD_MUTEX_INITIALIZER};

static void sleep_microseconds(uint32_t microseconds) {
    if (microseconds == 0U) {
        sched_yield();
        return;
    }
    const struct timespec duration = {
        .tv_sec = (time_t)(microseconds / 1000000U),
        .tv_nsec = (long)(microseconds % 1000000U) * 1000L,
    };
    (void)nanosleep(&duration, NULL);
}

// A guest thread of the loop: it marks itself, then counts in user code only, with no system
// call, so that a suspension never finds it inside one (thread_control.h, set_state).
static void *run_worker(void *argument) {
    _Atomic(uint64_t) *progress = &s_loop.progress[*(const uint32_t *)argument];
    if (pp_signals_mark_thread(PP_THREAD_MARK_GUEST) != PP_OK) {
        (void)atomic_fetch_add_explicit(&s_loop.failures, 1U, memory_order_relaxed);
    }
    (void)atomic_fetch_add_explicit(&s_loop.ready, 1U, memory_order_release);
    while (!atomic_load_explicit(&s_loop.workers_stopping, memory_order_acquire)) {
        atomic_store_explicit(progress, atomic_load_explicit(progress, memory_order_relaxed) + 1U,
                              memory_order_relaxed);
    }
    (void)pp_signals_unmark_thread();
    return NULL;
}

// One worker's turn: suspend, read its registers, write them back and read them again, resume.
// The thread always resumes, so that the loop's end finds no thread stopped; if the resume fails,
// the worker is marked stuck, and the stop detaches it and skips its join, which would wait for
// ever. Returns whether every call succeeded and the second read agrees with the first.
static bool visit_worker(uint32_t index) {
    const uint32_t port = s_loop.ports[index];
    pp_thread_state_t before = {.struct_size = (uint32_t)sizeof before};
    pp_thread_state_t after = {.struct_size = (uint32_t)sizeof after};
    if (pp_thread_control_suspend(port) != PP_OK) {
        return false;
    }
    bool ok = false;
    if (pp_thread_control_get_state(port, &before) == PP_OK &&
        pp_thread_control_set_state(port, &before) == PP_OK &&
        pp_thread_control_get_state(port, &after) == PP_OK) {
        ok = true;
        if (before.pc != after.pc || before.sp != after.sp || before.cpsr != after.cpsr) {
            ok = false;
        }
    }
    if (pp_thread_control_resume(port) != PP_OK) {
        ok = false;
        atomic_store_explicit(&s_loop.stuck[index], true, memory_order_release);
    }
    return ok;
}

static void *run_suspender(void *argument) {
    (void)argument;
    while (!atomic_load_explicit(&s_loop.suspender_stopping, memory_order_acquire)) {
        for (uint32_t index = 0U; index < s_loop.port_count; index++) {
            if (!visit_worker(index)) {
                (void)atomic_fetch_add_explicit(&s_loop.failures, 1U, memory_order_relaxed);
            }
        }
        (void)atomic_fetch_add_explicit(&s_loop.rounds, 1U, memory_order_relaxed);
        sleep_microseconds(s_loop.pause_microseconds);
    }
    return NULL;
}

// Ends the threads and gives the ports back. Called with the mutex held. The suspender ends
// before the workers are told to stop, so that its last round finds every worker still running.
static void stop_locked(void) {
    atomic_store_explicit(&s_loop.suspender_stopping, true, memory_order_release);
    if (s_loop.suspender_started) {
        (void)pthread_join(s_loop.suspender, NULL);
        s_loop.suspender_started = false;
    }
    atomic_store_explicit(&s_loop.workers_stopping, true, memory_order_release);
    for (uint32_t index = 0U; index < s_loop.worker_count; index++) {
        if (atomic_load_explicit(&s_loop.stuck[index], memory_order_acquire)) {
            (void)pthread_detach(s_loop.workers[index]);
            continue;
        }
        (void)pthread_join(s_loop.workers[index], NULL);
    }
    for (uint32_t index = 0U; index < s_loop.port_count; index++) {
        (void)pp_thread_control_close(s_loop.ports[index]);
    }
    s_loop.worker_count = 0U;
    s_loop.port_count = 0U;
    s_loop.running = false;
}

static pp_status_t start_workers(uint32_t workers) {
    for (uint32_t index = 0U; index < workers; index++) {
        s_loop.numbers[index] = index;
        if (pthread_create(&s_loop.workers[index], NULL, run_worker, &s_loop.numbers[index]) != 0) {
            return pp_error_set(PP_E_SYSTEM, "A thread of the loop could not start.");
        }
        s_loop.worker_count++;
    }
    for (uint32_t index = 0U; index < workers; index++) {
        const pp_status_t status =
            pp_thread_control_open(s_loop.workers[index], &s_loop.ports[index]);
        if (status != PP_OK) {
            return status;
        }
        s_loop.port_count++;
    }
    // The suspender starts when every worker is in its loop and not in a system call.
    for (uint32_t step = 0U; step < PP_INTERPLAY_READY_STEPS; step++) {
        if (atomic_load_explicit(&s_loop.ready, memory_order_acquire) == workers) {
            return PP_OK;
        }
        sleep_microseconds(1000U);
    }
    return pp_error_set(PP_E_SYSTEM, "The threads of the loop did not reach their loops.");
}

PP_EXPORT pp_status_t pp_test_thread_control_loop_start(uint32_t workers,
                                                        uint32_t pause_microseconds) {
    pp_error_clear();
    if (workers == 0U || workers > PP_INTERPLAY_MAX_WORKERS ||
        pause_microseconds > PP_INTERPLAY_MAX_PAUSE_MICROSECONDS) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "The loop needs 1 to %u threads and a pause of at most one second.",
                            PP_INTERPLAY_MAX_WORKERS);
    }
    if (pp_signals_check_installed(NULL) == PP_E_NOT_INITIALIZED) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "The loop needs the signal dispatcher: call pp_init first.");
    }

    (void)pthread_mutex_lock(&s_loop.mutex);
    if (s_loop.running) {
        (void)pthread_mutex_unlock(&s_loop.mutex);
        return pp_error_set(PP_E_BUSY, "The thread control loop is running already.");
    }
    s_loop.running = true;
    s_loop.pause_microseconds = pause_microseconds;
    atomic_store_explicit(&s_loop.suspender_stopping, false, memory_order_release);
    atomic_store_explicit(&s_loop.workers_stopping, false, memory_order_release);
    atomic_store_explicit(&s_loop.ready, 0U, memory_order_relaxed);
    atomic_store_explicit(&s_loop.rounds, 0U, memory_order_relaxed);
    atomic_store_explicit(&s_loop.failures, 0U, memory_order_relaxed);
    for (uint32_t index = 0U; index < PP_INTERPLAY_MAX_WORKERS; index++) {
        atomic_store_explicit(&s_loop.progress[index], 0U, memory_order_relaxed);
        atomic_store_explicit(&s_loop.stuck[index], false, memory_order_relaxed);
    }
    pp_status_t status = start_workers(workers);
    if (status == PP_OK) {
        if (pthread_create(&s_loop.suspender, NULL, run_suspender, NULL) == 0) {
            s_loop.suspender_started = true;
        } else {
            status = pp_error_set(PP_E_SYSTEM, "The suspending thread could not start.");
        }
    }
    if (status != PP_OK) {
        stop_locked();
    }
    (void)pthread_mutex_unlock(&s_loop.mutex);
    return status;
}

PP_EXPORT pp_status_t pp_test_thread_control_loop_stop(void) {
    pp_error_clear();
    (void)pthread_mutex_lock(&s_loop.mutex);
    if (s_loop.running) {
        stop_locked();
    }
    (void)pthread_mutex_unlock(&s_loop.mutex);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_thread_control_loop_read(uint64_t *rounds, uint64_t *failures,
                                                       uint64_t *progress) {
    pp_error_clear();
    if (rounds == NULL || failures == NULL || progress == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_thread_control_loop_read needs three outputs.");
    }
    *rounds = atomic_load_explicit(&s_loop.rounds, memory_order_relaxed);
    *failures = atomic_load_explicit(&s_loop.failures, memory_order_relaxed);
    uint64_t sum = 0U;
    for (uint32_t index = 0U; index < PP_INTERPLAY_MAX_WORKERS; index++) {
        sum += atomic_load_explicit(&s_loop.progress[index], memory_order_relaxed);
    }
    *progress = sum;
    return PP_OK;
}

// A fault in the reservation reads the harness's pages, which the harness's stop unmaps: the caller
// stops its fault threads before it stops the harness, as InterplayTests does.
PP_EXPORT pp_status_t pp_test_signals_fault(uint32_t kind) {
    pp_error_clear();
    if (kind == PP_TEST_FAULT_IN_RESERVATION) {
        const volatile unsigned char *address = pp_harness_reservation();
        if (address == NULL) {
            return pp_error_set(PP_E_NOT_INITIALIZED,
                                "A fault in the reservation needs the stress harness to run.");
        }
        pp_signal_plant_read(address);
        return PP_OK;
    }
    if (kind == PP_TEST_FAULT_UNREGISTERED) {
        // A page that nothing registered and that cannot be read: no route takes the fault.
        const long page = sysconf(_SC_PAGESIZE);
        void *hole = page > 0 ? mmap(NULL, (size_t)page, PROT_NONE, MAP_PRIVATE | MAP_ANON, -1, 0)
                              : MAP_FAILED;
        if (hole == MAP_FAILED) {
            return pp_error_set(PP_E_OUT_OF_MEMORY, "The page for the fault could not be mapped.");
        }
        pp_signal_plant_read(hole);
        return pp_error_set(PP_E_SYSTEM, "The fault on an unregistered page did not end the app.");
    }
    if (kind == PP_TEST_FAULT_ABORT) {
        abort();
    }
    return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_signals_fault knows the kinds 1 to 3.");
}
