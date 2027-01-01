// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "speed_check.h"

#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_SPEED_PASSES 5U
#define PP_SPEED_OPERATIONS 2000000U
#define PP_SPEED_THREADS 4U
#define PP_SPEED_NODES 256U // of 64 bytes for 64-bit programs, so that they fit the first cache
#define PP_SPEED_WORDS 1024U
#define PP_SPEED_WAIT_MS 30000U

// The calls that ask the wineserver.
#define PP_SPEED_ROUND_TRIPS 2000U
#define PP_SPEED_CALLS 5000U
#define PP_SPEED_SLEEPS 50U
// A program that paces itself sleeps for most of a frame, so these are the waits that it makes.
#define PP_SPEED_LONG_SLEEPS 30U
#define PP_SPEED_TIMER_MS 8

// The calls that Wine answers with a line of its debug log and nothing else.
#define PP_SPEED_LOGGED_CALLS 2000U

// The members are volatile, so that the compiler keeps each access and its order, and leaves the
// loops scalar.
struct speed_node {
    struct speed_node *volatile next;
    volatile size_t values[7];
};

struct speed_state {
    struct speed_node nodes[PP_SPEED_NODES];
    volatile size_t source[PP_SPEED_WORDS];
    volatile size_t target[PP_SPEED_WORDS];
    volatile double levels[PP_SPEED_WORDS];
    volatile LONG counter;
    volatile LONG ready;
    volatile LONG go;
    volatile size_t result; // keeps what a loop computed alive
    HANDLE ping;
    HANDLE pong;
    volatile LONG refused; // calls that did not end as they must
};

typedef void (*speed_body)(struct speed_state *state);

// EventWriteString of advapi32.dll.
typedef ULONG(WINAPI *write_string_function)(ULONGLONG provider, UCHAR level, ULONGLONG keyword,
                                             PCWSTR text);

// Links the nodes into one ring that visits them out of order: 97 has no factor in common with
// their number, so that every node is reached.
static void prepare(struct speed_state *state) {
    for (size_t index = 0; index < PP_SPEED_NODES; index++) {
        state->nodes[index].next = &state->nodes[(index + 97U) % PP_SPEED_NODES];
        for (size_t value = 0; value < 7U; value++) {
            state->nodes[index].values[value] = index + value;
        }
    }
    for (size_t index = 0; index < PP_SPEED_WORDS; index++) {
        state->source[index] = index;
        state->levels[index] = (double)((index * 97U) % PP_SPEED_WORDS);
    }
}

// The address of each load is what the load before it gave.
static void chained_loads(struct speed_state *state) {
    const struct speed_node *node = state->nodes;
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done++) {
        node = node->next;
    }
    state->result = (size_t)node->values[0];
}

// Three loads at an offset from a loaded address, and the load of the next one.
static void offset_loads(struct speed_state *state) {
    const struct speed_node *node = state->nodes;
    size_t sum = 0;
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done += 4U) {
        sum += node->values[1] + node->values[3] + node->values[6];
        node = node->next;
    }
    state->result = sum;
}

// Each node is loaded, changed and stored before the next one is looked up.
static void chained_updates(struct speed_state *state) {
    struct speed_node *node = state->nodes;
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done++) {
        node->values[2] = node->values[2] + 1U;
        node = node->next;
    }
}

static void copies(struct speed_state *state) {
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done++) {
        state->target[done % PP_SPEED_WORDS] = state->source[done % PP_SPEED_WORDS];
    }
}

// A 256-bit addition in four steps, each with the carry of the one before.
static void carried_additions(struct speed_state *state) {
    unsigned long long sum[4] = {state->source[1], state->source[2], state->source[3], 0U};
    const unsigned long long step[4] = {
        ~(unsigned long long)state->source[4],
        state->source[5],
        ~(unsigned long long)state->source[6],
        state->source[7],
    };
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done++) {
        unsigned long long carry = 0;
        for (size_t limb = 0; limb < 4U; limb++) {
            sum[limb] = __builtin_addcll(sum[limb], step[limb], carry, &carry);
        }
    }
    state->result = (size_t)(sum[0] ^ sum[1] ^ sum[2] ^ sum[3]);
}

static void double_comparisons(struct speed_state *state) {
    double limit = state->levels[PP_SPEED_WORDS / 2U];
    size_t above = 0;
    for (unsigned done = 0; done < PP_SPEED_OPERATIONS; done++) {
        if (state->levels[done % PP_SPEED_WORDS] > limit) {
            above++;
        }
    }
    state->result = above;
}

static void add_locked(struct speed_state *state, unsigned operations) {
    ULONG seen = 0;
    for (unsigned done = 0; done < operations; done++) {
        seen ^= (ULONG)InterlockedExchangeAdd(&state->counter, 1);
    }
    // Written only by a value that no run of additions gives, so that the threads do not share
    // one more store.
    if (seen == ULONG_MAX) {
        state->result = 1U;
    }
}

static void exchange_locked(struct speed_state *state, unsigned operations) {
    LONG value = state->counter;
    for (unsigned done = 0; done < operations;) {
        LONG seen = InterlockedCompareExchange(&state->counter, value + 1, value);
        if (seen == value) {
            done++;
            value++;
        } else {
            value = seen;
        }
    }
}

static void additions(struct speed_state *state) { add_locked(state, PP_SPEED_OPERATIONS); }

static void exchanges(struct speed_state *state) { exchange_locked(state, PP_SPEED_OPERATIONS); }

static void wait_for_start(struct speed_state *state) {
    InterlockedIncrement(&state->ready);
    while (state->go == 0) {
        YieldProcessor();
    }
}

static DWORD WINAPI addition_worker(void *parameter) {
    struct speed_state *state = parameter;
    wait_for_start(state);
    add_locked(state, PP_SPEED_OPERATIONS / PP_SPEED_THREADS);
    return 0;
}

static DWORD WINAPI exchange_worker(void *parameter) {
    struct speed_state *state = parameter;
    wait_for_start(state);
    exchange_locked(state, PP_SPEED_OPERATIONS / PP_SPEED_THREADS);
    return 0;
}

static LONGLONG read_ticks(void) {
    LARGE_INTEGER now;
    QueryPerformanceCounter(&now);
    return now.QuadPart;
}

static double nanoseconds(LONGLONG ticks, unsigned operations) {
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return ((double)ticks * 1e9) / ((double)frequency.QuadPart * (double)operations);
}

static LONGLONG time_fastest(struct speed_state *state, speed_body body) {
    LONGLONG fastest = 0;
    for (unsigned pass = 0; pass < PP_SPEED_PASSES; pass++) {
        LONGLONG start = read_ticks();
        body(state);
        LONGLONG ticks = read_ticks() - start;
        if (pass == 0U || ticks < fastest) {
            fastest = ticks;
        }
    }
    return fastest;
}

// Runs the worker on several threads at once, from the moment they all run to the end of the last
// one. Returns false when a thread could not be made or did not end.
static bool time_threads(struct speed_state *state, LPTHREAD_START_ROUTINE worker,
                         LONGLONG *ticks) {
    HANDLE threads[PP_SPEED_THREADS];
    LONG made = 0;
    state->ready = 0;
    state->go = 0;
    for (size_t index = 0; index < PP_SPEED_THREADS; index++) {
        threads[index] = CreateThread(NULL, 0, worker, state, 0, NULL);
        if (threads[index] == NULL) {
            break;
        }
        made++;
    }
    while (state->ready < made) {
        YieldProcessor();
    }
    LONGLONG start = read_ticks();
    InterlockedExchange(&state->go, 1);
    bool ended = made == (LONG)PP_SPEED_THREADS;
    for (LONG index = 0; index < made; index++) {
        if (WaitForSingleObject(threads[index], PP_SPEED_WAIT_MS) != WAIT_OBJECT_0) {
            ended = false;
        }
        CloseHandle(threads[index]);
    }
    *ticks = read_ticks() - start;
    return ended;
}

static bool time_fastest_threads(struct speed_state *state, LPTHREAD_START_ROUTINE worker,
                                 LONGLONG *fastest) {
    bool ended = true;
    for (unsigned pass = 0; pass < PP_SPEED_PASSES && ended; pass++) {
        LONGLONG ticks = 0;
        ended = time_threads(state, worker, &ticks);
        if (pass == 0U || ticks < *fastest) {
            *fastest = ticks;
        }
    }
    return ended;
}

static void report_processor(struct pp_test_run *run, const char *area, struct speed_state *state) {
    static const struct {
        const char *name;
        speed_body body;
    } k_bodies[] = {
        {"load whose address the load before gave", chained_loads},
        {"load at an offset", offset_loads},
        {"load, load and store along a chain", chained_updates},
        {"load and store of a copy", copies},
        {"addition of 256 bits with carries", carried_additions},
        {"comparison of two doubles", double_comparisons},
        {"locked addition", additions},
        {"locked compare and exchange", exchanges},
    };
    static const struct {
        const char *name;
        LPTHREAD_START_ROUTINE worker;
    } k_workers[] = {
        {"locked addition, four threads", addition_worker},
        {"locked compare and exchange, four threads", exchange_worker},
    };
    for (size_t index = 0; index < sizeof k_bodies / sizeof k_bodies[0]; index++) {
        LONGLONG ticks = time_fastest(state, k_bodies[index].body);
        pp_test_line(run, "%s: %s: %.2f ns", area, k_bodies[index].name,
                     nanoseconds(ticks, PP_SPEED_OPERATIONS));
    }
    for (size_t index = 0; index < sizeof k_workers / sizeof k_workers[0]; index++) {
        LONGLONG ticks = 0;
        bool ended = time_fastest_threads(state, k_workers[index].worker, &ticks);
        pp_test_check(run, ended, "four threads are made and end");
        pp_test_line(run, "%s: %s: %.2f ns", area, k_workers[index].name,
                     nanoseconds(ticks, PP_SPEED_OPERATIONS));
    }
    // Two kinds of locked instruction, each alone and on four threads, in every pass.
    LONG expected = (LONG)(4U * PP_SPEED_PASSES * PP_SPEED_OPERATIONS);
    bool counted = pp_test_check(run, state->counter == expected, "no locked operation is lost");
    pp_test_line(run, "%s: every locked operation is counted: %s", area, pp_test_verdict(counted));
}

static void expect(struct speed_state *state, bool as_it_must) {
    if (!as_it_must) {
        InterlockedIncrement(&state->refused);
    }
}

static DWORD WINAPI answer_worker(void *parameter) {
    struct speed_state *state = parameter;
    for (unsigned round = 0; round < PP_SPEED_ROUND_TRIPS; round++) {
        if (WaitForSingleObject(state->ping, PP_SPEED_WAIT_MS) != WAIT_OBJECT_0 ||
            SetEvent(state->pong) == FALSE) {
            InterlockedIncrement(&state->refused);
            return 1;
        }
    }
    return 0;
}

static LONGLONG time_round_trips(struct speed_state *state) {
    HANDLE thread = CreateThread(NULL, 0, answer_worker, state, 0, NULL);
    expect(state, thread != NULL);
    if (thread == NULL) {
        return 0;
    }
    LONGLONG start = read_ticks();
    for (unsigned round = 0; round < PP_SPEED_ROUND_TRIPS; round++) {
        if (SetEvent(state->ping) == FALSE ||
            WaitForSingleObject(state->pong, PP_SPEED_WAIT_MS) != WAIT_OBJECT_0) {
            InterlockedIncrement(&state->refused);
            break;
        }
    }
    LONGLONG ticks = read_ticks() - start;
    expect(state, WaitForSingleObject(thread, PP_SPEED_WAIT_MS) == WAIT_OBJECT_0);
    CloseHandle(thread);
    return ticks;
}

static LONGLONG time_sets(struct speed_state *state, HANDLE event) {
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < PP_SPEED_CALLS; call++) {
        expect(state, SetEvent(event) != FALSE);
    }
    return read_ticks() - start;
}

static LONGLONG time_semaphore(struct speed_state *state, HANDLE semaphore) {
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < PP_SPEED_CALLS; call++) {
        expect(state, ReleaseSemaphore(semaphore, 1, NULL) != FALSE);
        expect(state, WaitForSingleObject(semaphore, PP_SPEED_WAIT_MS) == WAIT_OBJECT_0);
    }
    return read_ticks() - start;
}

static LONGLONG time_polls(struct speed_state *state, HANDLE event) {
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < PP_SPEED_CALLS; call++) {
        expect(state, WaitForSingleObject(event, 0) == WAIT_TIMEOUT);
    }
    return read_ticks() - start;
}

static LONGLONG time_sleeps(DWORD milliseconds, unsigned calls) {
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < calls; call++) {
        Sleep(milliseconds);
    }
    return read_ticks() - start;
}

static LONGLONG time_timers(struct speed_state *state, HANDLE timer) {
    LARGE_INTEGER due = {.QuadPart = -10000LL * PP_SPEED_TIMER_MS};
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < PP_SPEED_LONG_SLEEPS; call++) {
        expect(state, (SetWaitableTimer(timer, &due, 0, NULL, NULL, FALSE) &&
                       WaitForSingleObject(timer, PP_SPEED_WAIT_MS) == WAIT_OBJECT_0) != 0);
    }
    return read_ticks() - start;
}

// Finds the function at run time and imports nothing. Every test program links this file, so an
// import would load advapi32.dll and what it needs into each of them, and their native code would
// take the room in the JIT pool that pool_images counts on.
static write_string_function find_write_string(void) {
    HMODULE library = LoadLibraryW(L"advapi32.dll");
    if (library == NULL) {
        return NULL;
    }
    return (write_string_function)(void (*)(void))GetProcAddress(library, "EventWriteString");
}

// A provider handle of 0 is one that Windows refuses or ignores, and Wine prints one line for each
// call that it does not implement, in its class fixme, which the app keeps. So this row is the
// price of such a line, and that of the call alone where the class is off. What the call returns is
// not judged: the two systems answer differently, and the figure does not depend on it.
static LONGLONG time_logged_calls(write_string_function write_string) {
    LONGLONG start = read_ticks();
    for (unsigned call = 0; call < PP_SPEED_LOGGED_CALLS; call++) {
        (void)write_string(0, 0, 0, L"paneport");
    }
    return read_ticks() - start;
}

static void report_server_line(struct pp_test_run *run, const char *area, const char *name,
                               LONGLONG ticks, unsigned operations) {
    pp_test_line(run, "%s: %s: %.2f us", area, name, nanoseconds(ticks, operations) / 1000.0);
}

static void report_server(struct pp_test_run *run, const char *area, struct speed_state *state) {
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    HANDLE semaphore = CreateSemaphoreW(NULL, 0, 1, NULL);
    HANDLE timer = CreateWaitableTimerW(NULL, FALSE, NULL);
    state->ping = CreateEventW(NULL, FALSE, FALSE, NULL);
    state->pong = CreateEventW(NULL, FALSE, FALSE, NULL);
    bool made = (event != NULL && semaphore != NULL && timer != NULL && state->ping != NULL &&
                 state->pong != NULL) != 0;
    if (pp_test_check(run, made, "three events, a semaphore and a timer are made")) {
        report_server_line(run, area, "round trip of two events between two threads",
                           time_round_trips(state), PP_SPEED_ROUND_TRIPS);
        report_server_line(run, area, "wait of 0 ms for an event that is not set",
                           time_polls(state, event), PP_SPEED_CALLS);
        report_server_line(run, area, "SetEvent without a waiter", time_sets(state, event),
                           PP_SPEED_CALLS);
        report_server_line(run, area, "semaphore released and taken",
                           time_semaphore(state, semaphore), PP_SPEED_CALLS);
        report_server_line(run, area, "Sleep(1)", time_sleeps(1, PP_SPEED_SLEEPS), PP_SPEED_SLEEPS);
        report_server_line(run, area, "Sleep(8)", time_sleeps(8, PP_SPEED_LONG_SLEEPS),
                           PP_SPEED_LONG_SLEEPS);
        report_server_line(run, area, "Sleep(16)", time_sleeps(16, PP_SPEED_LONG_SLEEPS),
                           PP_SPEED_LONG_SLEEPS);
        report_server_line(run, area, "a timer of 8 ms", time_timers(state, timer),
                           PP_SPEED_LONG_SLEEPS);
        write_string_function write_string = find_write_string();
        pp_test_check(run, write_string != NULL, "advapi32.dll has EventWriteString");
        if (write_string != NULL) {
            report_server_line(run, area, "a call that Wine only logs",
                               time_logged_calls(write_string), PP_SPEED_LOGGED_CALLS);
        }
    }
    bool ended = pp_test_check(run, state->refused == 0, "every call ends as it must");
    pp_test_line(run, "%s: every call ends as it must: %s", area, pp_test_verdict(ended));
    HANDLE handles[] = {event, semaphore, timer, state->ping, state->pong};
    for (size_t index = 0; index < sizeof handles / sizeof handles[0]; index++) {
        if (handles[index] != NULL) {
            CloseHandle(handles[index]);
        }
    }
}

bool pp_speed_report(struct pp_test_run *run, const char *area) {
    unsigned failures = run->failures;
    struct speed_state *state =
        VirtualAlloc(NULL, sizeof *state, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (state == NULL) {
        pp_test_check(run, false, "VirtualAlloc gives the memory of the speed checks");
        return false;
    }
    prepare(state);
    report_processor(run, area, state);
    report_server(run, area, state);
    bool passed = run->failures == failures;
    if (passed) {
        // After a wait that ran out, a thread may still use the memory, so it stays.
        VirtualFree(state, 0, MEM_RELEASE);
    }
    return passed;
}
