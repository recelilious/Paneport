// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "threads_check.h"

#include <inttypes.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
// QueryUnbiasedInterruptTime.
#include <realtimeapiset.h>

#define PP_THREADS_WORKERS 4U
#define PP_THREADS_ITERATIONS 100000U
#define PP_THREADS_ROUND_TRIPS 1000U
#define PP_THREADS_WAIT_MS 30000U
#define PP_THREADS_REDIRECT_EXIT_CODE 42U

// The thread that loops on a syscall: how often it is suspended, has its context read and is
// resumed, how many calls it makes first, so that FEX has translated its loop, the code it ends
// with, and how long the check spins for its next call before it sleeps.
#define PP_THREADS_SYSCALL_ROUNDS 1000U
#define PP_THREADS_SYSCALL_WARM_UP 1000
#define PP_THREADS_SYSCALL_EXIT_CODE 43U
#define PP_THREADS_SYSCALL_SPINS 100000U

// The stress form of the syscall loop: how often its thread is suspended.
#define PP_THREADS_STRESS_ROUNDS 10000U

// The clocks are written by one thread of the runtime, the wineserver's loop, at least every
// 16 ms, and a loaded machine can hold that thread back for longer than a sleep lasts. So the
// check judges the clocks against the performance counter, read around each of its readings,
// and gives a late writer time to catch up (up to PP_THREADS_WAIT_MS) instead of judging a
// fixed window. Sleep(100) separates the readings. The interrupt time counts in units of
// 100 ns, and the performance counter in units of its frequency; both convert to milliseconds
// by integer arithmetic.
#define PP_THREADS_CLOCK_SLEEP_MS 100U
// One writer period of the wineserver, 16 ms: the time that can pass between the moment it
// samples its counter and the moment it stores the value, which includes its once-per-second
// time-zone block, so a stored value can be that much older than its store.
#define PP_THREADS_CLOCK_STORE_MS 16U
// The tick counts truncate to whole milliseconds, which lets the difference of two readings
// come out 1 ms short or long.
#define PP_THREADS_CLOCK_ROUNDING_MS 1U
#define PP_THREADS_INTERRUPT_UNITS_PER_MS 10000U
#define PP_THREADS_INTERRUPT_UNITS_PER_SECOND 10000000U
#define PP_THREADS_MS_PER_SECOND 1000U

// The misaligned access: its rounds, and its place in a 16-byte-aligned buffer, so that it
// crosses 16 bytes, with 8 bytes on x86-64 and 4 on i686.
#define PP_THREADS_UNALIGNED_ROUNDS 1000U
#ifdef __x86_64__
#define PP_THREADS_UNALIGNED_OFFSET 12U
#define PP_THREADS_UNALIGNED_MOVE "movq"
#define PP_THREADS_UNALIGNED_XADD "xaddq"
#else
#define PP_THREADS_UNALIGNED_OFFSET 14U
#define PP_THREADS_UNALIGNED_MOVE "movl"
#define PP_THREADS_UNALIGNED_XADD "xaddl"
#endif

// The value that the suspended worker receives in its second register argument once its
// context is changed. On x86-64 it fills the whole register, so that a truncated context shows.
#ifdef __x86_64__
#define PP_THREADS_MARKER UINT64_C(0x50414e45504f5254)
#define PP_THREADS_CONVENTION
#else
#define PP_THREADS_MARKER ((ULONG_PTR)0x50504f52U)
// fastcall passes the first two arguments in ECX and EDX, as x86-64 passes them in RCX and
// RDX, so the redirected worker needs nothing written to its stack.
#define PP_THREADS_CONVENTION __attribute__((fastcall))
#endif

struct counters {
    volatile LONG increments;
    volatile LONG64 sum;
    CRITICAL_SECTION lock;
    unsigned long guarded;
};

struct ping_pong {
    HANDLE ping;
    HANDLE pong;
    unsigned answered;
    bool waits_ok;
};

struct suspend_state {
    volatile LONG running;
    volatile LONG spins;
    volatile LONG redirected;
    volatile ULONG_PTR marker;
};

// The thread that loops on a syscall: whether it runs and should stop, how many calls it made,
// and how many of them gave a wrong result. In the stress form, the thread and a second one, the
// adder, each add 1 to a misaligned counter of their own with a locked instruction, and each
// counts its additions; otherwise both counters are NULL. The counters never share an 8-byte word:
// FEX emulates a locked access across 16 bytes, by default, as two compare-and-swaps of its two
// words, and drops the addition when another thread changed one of the words in between (its
// option StrictInProcessSplitLocks, off by default, would serialise them). A shared counter
// therefore lost additions without any suspension. With a counter of its own, a loss in the
// looping thread's points at its suspensions.
struct syscall_loop_state {
    volatile LONG running;
    volatile LONG stop;
    volatile LONG calls;
    volatile LONG wrong;
    unsigned char *looper_counter;
    unsigned char *adder_counter;
    volatile LONG looper_additions;
    volatile LONG adder_additions;
};

// The buffer of the misaligned accesses, and how many of them read back another value.
struct unaligned_state {
    _Alignas(16) unsigned char bytes[32];
    unsigned mismatches;
};

static DWORD WINAPI interlocked_worker(void *parameter) {
    struct counters *counters = parameter;
    for (ULONG index = 0; index < PP_THREADS_ITERATIONS; index++) {
        InterlockedIncrement(&counters->increments);
        InterlockedExchangeAdd64(&counters->sum, (LONG64)index);
    }
    return 0;
}

static DWORD WINAPI locked_worker(void *parameter) {
    struct counters *counters = parameter;
    for (ULONG index = 0; index < PP_THREADS_ITERATIONS; index++) {
        EnterCriticalSection(&counters->lock);
        counters->guarded++;
        LeaveCriticalSection(&counters->lock);
    }
    return 0;
}

static DWORD WINAPI pong_worker(void *parameter) {
    struct ping_pong *game = parameter;
    for (unsigned round = 0; round < PP_THREADS_ROUND_TRIPS; round++) {
        if (WaitForSingleObject(game->ping, PP_THREADS_WAIT_MS) != WAIT_OBJECT_0) {
            game->waits_ok = false;
            return 1;
        }
        game->answered++;
        if (SetEvent(game->pong) == FALSE) {
            game->waits_ok = false;
            return 1;
        }
    }
    return 0;
}

// Stores a value where it crosses 16 bytes and loads it back, through RCX (ECX on i686), not
// RSP. Under FEX both accesses get TSO's ordering, the host faults on them, and FEX's handler
// for misaligned accesses rewrites the two instructions in its code buffer, which must then
// still store and load the value.
static DWORD WINAPI unaligned_worker(void *parameter) {
    struct unaligned_state *state = parameter;
    unsigned char *at = state->bytes + PP_THREADS_UNALIGNED_OFFSET;
    for (ULONG_PTR index = 0; index < PP_THREADS_UNALIGNED_ROUNDS; index++) {
        ULONG_PTR value = PP_THREADS_MARKER ^ index;
        ULONG_PTR back = 0;
        // NOLINTNEXTLINE(portability-no-assembler): the test needs these two accesses as written.
        __asm__ volatile(PP_THREADS_UNALIGNED_MOVE " %1, (%2)\n\t" PP_THREADS_UNALIGNED_MOVE
                                                   " (%2), %0"
                         : "=&d"(back)
                         : "a"(value), "c"(at)
                         : "memory");
        if (back != value) {
            state->mismatches++;
        }
    }
    return 0;
}

static DWORD WINAPI spinner(void *parameter) {
    struct suspend_state *state = parameter;
    InterlockedExchange(&state->running, 1);
    for (;;) {
        state->spins++;
    }
}

// Adds 1 to the counter at `at`, which crosses 16 bytes, with a locked instruction through RCX
// (ECX on i686). The host's atomic instructions cannot cross 16 bytes, so under FEX the host
// faults on it, and FEX's handler of the fault, which the host's signal dispatcher calls, makes
// the addition. The pointer is not const, although only the assembly writes through it.
// NOLINTNEXTLINE(readability-non-const-parameter): the locked addition writes to the counter.
static void add_misaligned(unsigned char *at) {
    ULONG_PTR one = 1;
    // NOLINTNEXTLINE(portability-no-assembler): the test needs this locked access as written.
    __asm__ volatile("lock " PP_THREADS_UNALIGNED_XADD " %0, (%1)"
                     : "+a"(one)
                     : "c"(at)
                     : "memory");
}

// Calls QueryPerformanceCounter until told to stop. Under Wine it is a short syscall,
// NtQueryPerformanceCounter, so a suspension often finds the thread entering or leaving Wine's
// syscall dispatcher, where Wine builds the syscall frame from the signal context. Each counter
// must be written and must not go back. In the stress form the thread also adds to its
// misaligned counter after each call, so that a suspension may meet it in FEX's fault handler.
static DWORD WINAPI syscall_looper(void *parameter) {
    struct syscall_loop_state *state = parameter;
    LONGLONG last = 0;
    InterlockedExchange(&state->running, 1);
    while (state->stop == 0) {
        LARGE_INTEGER counter;
        counter.QuadPart = -1;
        if (QueryPerformanceCounter(&counter) == FALSE || counter.QuadPart < last) {
            InterlockedIncrement(&state->wrong);
        }
        last = counter.QuadPart;
        if (state->looper_counter != NULL) {
            add_misaligned(state->looper_counter);
            state->looper_additions++;
        }
        InterlockedIncrement(&state->calls);
    }
    return PP_THREADS_SYSCALL_EXIT_CODE;
}

// The adder of the stress form: adds to its own misaligned counter until told to stop, so that
// the host's signal dispatcher handles its faults while the looping thread is suspended and
// resumed.
static DWORD WINAPI misaligned_adder(void *parameter) {
    struct syscall_loop_state *state = parameter;
    while (state->stop == 0) {
        add_misaligned(state->adder_counter);
        state->adder_additions++;
    }
    return 0;
}

// Where the suspended worker continues once its context is changed. It never returns: no
// caller pushed a return address for it.
__attribute__((noinline, noreturn)) static void PP_THREADS_CONVENTION
redirect_target(struct suspend_state *state, ULONG_PTR marker) {
    state->marker = marker;
    InterlockedExchange(&state->redirected, 1);
    ExitThread(PP_THREADS_REDIRECT_EXIT_CODE);
}

// Starts count threads on one function and waits for all of them.
static bool run_workers(LPTHREAD_START_ROUTINE function, void *parameter, unsigned count) {
    HANDLE threads[PP_THREADS_WORKERS];
    unsigned started = 0;
    for (; started < count; started++) {
        threads[started] = CreateThread(NULL, 0, function, parameter, 0, NULL);
        if (threads[started] == NULL) {
            break;
        }
    }
    bool passed = started == count;
    if (started > 0U && WaitForMultipleObjects(started, threads, TRUE, PP_THREADS_WAIT_MS) >=
                            WAIT_OBJECT_0 + started) {
        passed = false;
    }
    for (unsigned index = 0; index < started; index++) {
        CloseHandle(threads[index]);
    }
    return passed;
}

static bool check_interlocked(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct counters counters;
    memset(&counters, 0, sizeof counters);
    pp_test_check(run, run_workers(interlocked_worker, &counters, PP_THREADS_WORKERS),
                  "four threads update counters with interlocked functions");
    LONG64 expected_sum = (LONG64)PP_THREADS_WORKERS *
                          (((LONG64)PP_THREADS_ITERATIONS * (PP_THREADS_ITERATIONS - 1U)) / 2);
    pp_test_check(run, counters.increments == (LONG)(PP_THREADS_WORKERS * PP_THREADS_ITERATIONS),
                  "no interlocked increment is lost");
    pp_test_check(run, counters.sum == expected_sum, "no interlocked addition is lost");
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: interlocked: %ld increments and a sum of %" PRId64 ": %s", area,
                     (long)counters.increments, (int64_t)counters.sum, pp_test_verdict(passed));
    }
    return passed;
}

static bool check_critical_section(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct counters counters;
    memset(&counters, 0, sizeof counters);
    InitializeCriticalSection(&counters.lock);
    pp_test_check(run, run_workers(locked_worker, &counters, PP_THREADS_WORKERS),
                  "four threads take turns in a critical section");
    DeleteCriticalSection(&counters.lock);
    pp_test_check(run, counters.guarded == PP_THREADS_WORKERS * PP_THREADS_ITERATIONS,
                  "the critical section loses no update");
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: critical section: %lu increments: %s", area, counters.guarded,
                     pp_test_verdict(passed));
    }
    return passed;
}

static void check_manual_reset_event(struct pp_test_run *run) {
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, event != NULL, "CreateEvent makes a manual-reset event")) {
        return;
    }
    pp_test_check(run, WaitForSingleObject(event, 0) == WAIT_TIMEOUT,
                  "a new manual-reset event is not set");
    pp_test_check(run, SetEvent(event) != FALSE, "SetEvent sets the manual-reset event");
    pp_test_check(run, WaitForSingleObject(event, 0) == WAIT_OBJECT_0,
                  "a wait sees the manual-reset event set");
    pp_test_check(run, WaitForSingleObject(event, 0) == WAIT_OBJECT_0,
                  "the manual-reset event stays set after a wait");
    pp_test_check(run, ResetEvent(event) != FALSE, "ResetEvent resets the manual-reset event");
    pp_test_check(run, WaitForSingleObject(event, 0) == WAIT_TIMEOUT,
                  "a wait sees the manual-reset event reset");
    CloseHandle(event);
}

// Two threads pass two auto-reset events back and forth, and return how many round trips the
// main thread completed.
static unsigned play_ping_pong(struct pp_test_run *run, struct ping_pong *game) {
    HANDLE thread = CreateThread(NULL, 0, pong_worker, game, 0, NULL);
    if (!pp_test_check(run, thread != NULL, "CreateThread starts the answering thread")) {
        return 0;
    }
    unsigned round_trips = 0;
    for (unsigned round = 0; round < PP_THREADS_ROUND_TRIPS; round++) {
        if (SetEvent(game->ping) == FALSE ||
            WaitForSingleObject(game->pong, PP_THREADS_WAIT_MS) != WAIT_OBJECT_0) {
            break;
        }
        round_trips++;
    }
    pp_test_check(run, WaitForSingleObject(thread, PP_THREADS_WAIT_MS) == WAIT_OBJECT_0,
                  "the answering thread ends");
    CloseHandle(thread);
    return round_trips;
}

static bool check_events(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct ping_pong game;
    memset(&game, 0, sizeof game);
    game.waits_ok = true;
    game.ping = CreateEventW(NULL, FALSE, FALSE, NULL);
    game.pong = CreateEventW(NULL, FALSE, FALSE, NULL);
    unsigned round_trips = 0;
    if (pp_test_check(run, game.ping != NULL, "CreateEvent makes the first auto-reset event") &&
        pp_test_check(run, game.pong != NULL, "CreateEvent makes the second auto-reset event")) {
        round_trips = play_ping_pong(run, &game);
        pp_test_check(run, game.waits_ok, "the answering thread's waits succeed");
        pp_test_check(run, round_trips == PP_THREADS_ROUND_TRIPS,
                      "every round trip of the auto-reset events completes");
        pp_test_check(run, game.answered == PP_THREADS_ROUND_TRIPS,
                      "the answering thread answers every round");
    }
    if (game.ping != NULL) {
        CloseHandle(game.ping);
    }
    if (game.pong != NULL) {
        CloseHandle(game.pong);
    }
    check_manual_reset_event(run);
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: events: %u round trips and a manual-reset event: %s", area,
                     round_trips, pp_test_verdict(passed));
    }
    return passed;
}

enum clock_index { CLOCK_TICK, CLOCK_TICK64, CLOCK_UNBIASED, CLOCK_COUNT };

// The three clocks, read between two readings of the performance counter, in its counts.
struct clock_reading {
    ULONGLONG before;
    ULONGLONG after;
    ULONGLONG unbiased;
    ULONGLONG tick64;
    DWORD tick;
};

// What the check found out about one clock, in milliseconds: its advance since the start
// reading, the reference's advance at the reading that decided, the bound that makes, and
// whether the clock reached the target at all.
struct clock_verdict {
    const char *name;
    ULONGLONG advance;
    ULONGLONG reference;
    ULONGLONG bound;
    ULONGLONG floor;
    bool caught_up;
};

// A series of readings: the one before the start, the start, the one after the sleep and the
// last one. The start is the first reading in which each clock differs from the previous one,
// so that the writer wrote each of them after the previous reading. The clocks must then
// advance by the target, which the reference gives for the sleep, and at most by the bound,
// which the reference gives from the previous to the deciding reading.
struct clock_series {
    ULONGLONG frequency;
    struct clock_reading previous;
    struct clock_reading start;
    struct clock_reading resumed;
    struct clock_reading last;
    ULONGLONG target;
    ULONGLONG slept;
    bool started;
    bool counter_ok;
    bool unbiased_ok;
    struct clock_verdict verdicts[CLOCK_COUNT];
};

// Converts counts of the performance counter to a unit that is `units` per second, without
// overflowing for a counter that has run for days.
static ULONGLONG counts_to_units(const struct clock_series *series, ULONGLONG counts,
                                 ULONGLONG units) {
    return ((counts / series->frequency) * units) +
           (((counts % series->frequency) * units) / series->frequency);
}

// The milliseconds from one reading of the performance counter to another.
static ULONGLONG counter_span_ms(const struct clock_series *series, ULONGLONG from, ULONGLONG to) {
    if (to <= from) {
        return 0;
    }
    return counts_to_units(series, to - from, PP_THREADS_MS_PER_SECOND);
}

// The longest the check waits for something that must happen, in counts.
static ULONGLONG wait_counts(const struct clock_series *series) {
    return series->frequency / PP_THREADS_MS_PER_SECOND * PP_THREADS_WAIT_MS;
}

static ULONGLONG clock_ms(const struct clock_reading *reading, size_t index) {
    switch (index) {
    case CLOCK_TICK:
        return reading->tick;
    case CLOCK_TICK64:
        return reading->tick64;
    default:
        return reading->unbiased / PP_THREADS_INTERRUPT_UNITS_PER_MS;
    }
}

// How far a clock advanced; GetTickCount wraps at 32 bits.
static ULONGLONG clock_advance(size_t index, ULONGLONG now, ULONGLONG then) {
    ULONGLONG difference = now - then;
    if (index == CLOCK_TICK) {
        return (DWORD)difference;
    }
    return difference;
}

// Reads the performance counter, the three clocks and the counter again, and notes in the
// series which call failed.
static bool read_clocks(struct clock_series *series, struct clock_reading *reading) {
    LARGE_INTEGER before;
    LARGE_INTEGER after;
    before.QuadPart = 0;
    after.QuadPart = 0;
    if (QueryPerformanceCounter(&before) == FALSE) {
        series->counter_ok = false;
        return false;
    }
    reading->tick = GetTickCount();
    reading->tick64 = GetTickCount64();
    if (QueryUnbiasedInterruptTime(&reading->unbiased) == FALSE) {
        series->unbiased_ok = false;
        return false;
    }
    if (QueryPerformanceCounter(&after) == FALSE) {
        series->counter_ok = false;
        return false;
    }
    reading->before = (ULONGLONG)before.QuadPart;
    reading->after = (ULONGLONG)after.QuadPart;
    return true;
}

static bool clocks_changed(const struct clock_reading *older, const struct clock_reading *newer) {
    for (size_t index = 0; index < CLOCK_COUNT; index++) {
        if (clock_ms(older, index) == clock_ms(newer, index)) {
            return false;
        }
    }
    return true;
}

// Reads until each clock differs from the previous reading, for at most the wait limit.
static bool wait_for_start(struct clock_series *series) {
    ULONGLONG limit = series->previous.after + wait_counts(series);
    while (read_clocks(series, &series->start)) {
        if (clocks_changed(&series->previous, &series->start)) {
            return true;
        }
        if (series->start.after > limit) {
            return false;
        }
        Sleep(1);
    }
    return false;
}

// Holds the reading against each clock that has not reached the target yet. `prior` is the
// reading before it, or NULL for the first one after the sleep. A clock that crossed the target
// between the two changed after the prior reading began, so its value was sampled at most one
// writer period before then; a clock that runs slow or counts in the wrong unit falls short of
// the floor that gives, however long the wait went on.
static void judge_reading(struct clock_series *series, const struct clock_reading *reading,
                          const struct clock_reading *prior) {
    ULONGLONG reference = counter_span_ms(series, series->previous.before, reading->after);
    ULONGLONG floor = 0;
    if (prior != NULL) {
        ULONGLONG waited = counter_span_ms(series, series->start.after, prior->before);
        ULONGLONG slack = PP_THREADS_CLOCK_ROUNDING_MS + PP_THREADS_CLOCK_STORE_MS;
        if (waited > slack) {
            floor = waited - slack;
        }
    }
    for (size_t index = 0; index < CLOCK_COUNT; index++) {
        struct clock_verdict *verdict = &series->verdicts[index];
        if (verdict->caught_up) {
            continue;
        }
        verdict->advance =
            clock_advance(index, clock_ms(reading, index), clock_ms(&series->start, index));
        verdict->reference = reference;
        verdict->bound = reference + PP_THREADS_CLOCK_ROUNDING_MS + PP_THREADS_CLOCK_STORE_MS;
        verdict->floor = floor;
        verdict->caught_up = verdict->advance >= series->target;
    }
}

// Whether a clock reached its target and stayed between the floor and the bound.
static bool verdict_passes(const struct clock_verdict *verdict) {
    if (!verdict->caught_up) {
        return false;
    }
    if (verdict->advance > verdict->bound) {
        return false;
    }
    return verdict->advance >= verdict->floor;
}

static bool all_caught_up(const struct clock_series *series) {
    for (size_t index = 0; index < CLOCK_COUNT; index++) {
        if (!series->verdicts[index].caught_up) {
            return false;
        }
    }
    return true;
}

// Reads on after the sleep until each clock has advanced as far as the reference did between
// the start and the first reading after the sleep, which a correct clock does at the writer's
// next write after that reading, however late that is; for at most the wait limit.
static void catch_up(struct clock_series *series) {
    ULONGLONG slept = counter_span_ms(series, series->start.after, series->resumed.before);
    series->target =
        slept > PP_THREADS_CLOCK_ROUNDING_MS ? slept - PP_THREADS_CLOCK_ROUNDING_MS : 0;
    ULONGLONG limit = series->resumed.before + wait_counts(series);
    series->last = series->resumed;
    judge_reading(series, &series->last, NULL);
    while (!all_caught_up(series) && series->last.after <= limit) {
        struct clock_reading prior = series->last;
        Sleep(1);
        if (!read_clocks(series, &series->last)) {
            return;
        }
        judge_reading(series, &series->last, &prior);
    }
}

// When a clock never changed within the wait limit, holds the last reading against the
// previous one: the clocks that changed pass, and the others show their advance of 0.
static void judge_unchanged(struct clock_series *series) {
    struct clock_reading seen = series->start;
    series->start = series->previous;
    series->target = 1;
    judge_reading(series, &seen, NULL);
    series->start = seen;
    series->last = seen;
}

static void run_series(struct clock_series *series) {
    if (!read_clocks(series, &series->previous)) {
        return;
    }
    if (!wait_for_start(series)) {
        if (series->counter_ok && series->unbiased_ok) {
            judge_unchanged(series);
        }
        return;
    }
    series->started = true;
    Sleep(PP_THREADS_CLOCK_SLEEP_MS);
    if (read_clocks(series, &series->resumed)) {
        catch_up(series);
    }
}

// How far the interrupt time lags behind the performance counter at a reading, in units of
// 100 ns. Only the runtime's own pair of clocks share a base, so this is a diagnostic.
static long long interrupt_lag(const struct clock_series *series,
                               const struct clock_reading *reading) {
    ULONGLONG counter =
        counts_to_units(series, reading->before, PP_THREADS_INTERRUPT_UNITS_PER_SECOND);
    return (long long)(counter - reading->unbiased);
}

static const char *yes_no(bool value) {
    if (value) {
        return "yes";
    }
    return "no";
}

// What the series measured, one line for the counter and one for each clock, since a check
// prints only its name.
static void report_clocks(struct pp_test_run *run, const char *area,
                          const struct clock_series *series) {
    // The wait began at the reading after the sleep, or at the previous one if the clocks never
    // changed.
    const struct clock_reading *since = &series->previous;
    if (series->started) {
        since = &series->resumed;
    }
    pp_test_line(
        run,
        "%s: clocks: counter frequency %llu Hz, counts: previous from %llu, start to %llu, "
        "after the sleep from %llu, last to %llu; started: %s; waited %llu ms for the "
        "clocks; interrupt time lag in 100 ns: start %lld, after the sleep %lld, last %lld",
        area, (unsigned long long)series->frequency, (unsigned long long)series->previous.before,
        (unsigned long long)series->start.after, (unsigned long long)series->resumed.before,
        (unsigned long long)series->last.after, yes_no(series->started),
        (unsigned long long)counter_span_ms(series, since->before, series->last.after),
        interrupt_lag(series, &series->start), interrupt_lag(series, &series->resumed),
        interrupt_lag(series, &series->last));
    for (size_t index = 0; index < CLOCK_COUNT; index++) {
        const struct clock_verdict *verdict = &series->verdicts[index];
        pp_test_line(run,
                     "%s: clocks: %s: advance %llu ms, to be at least %llu (the target), at least "
                     "%llu (the floor since the reading before) and at most %llu; the counter "
                     "advanced %llu ms from the previous reading; reached: %s",
                     area, verdict->name, (unsigned long long)verdict->advance,
                     (unsigned long long)series->target, (unsigned long long)verdict->floor,
                     (unsigned long long)verdict->bound, (unsigned long long)verdict->reference,
                     yes_no(verdict->caught_up));
    }
}

// GetTickCount, GetTickCount64 and QueryUnbiasedInterruptTime read the shared user data in
// kernel32 and ntdll. Wine on Apple silicon places that data where macOS chooses, since its
// fixed address lies in the page zero, so these clocks show whether the ARM64EC side follows it.
// The wineserver's loop writes that data, at least every 16 ms, and on a loaded machine it can
// come late, so the check waits for it and judges the clocks only by bounds that the
// performance counter measured in the same run.
static bool check_clocks(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    LARGE_INTEGER frequency;
    frequency.QuadPart = 0;
    bool usable = false;
    if (QueryPerformanceFrequency(&frequency) != FALSE) {
        usable = frequency.QuadPart > 0;
    }
    if (!pp_test_check(run, usable, "QueryPerformanceFrequency gives the counter's frequency")) {
        return false;
    }
    struct clock_series series;
    memset(&series, 0, sizeof series);
    series.frequency = (ULONGLONG)frequency.QuadPart;
    series.counter_ok = true;
    series.unbiased_ok = true;
    series.verdicts[CLOCK_TICK].name = "GetTickCount advances by about the time slept";
    series.verdicts[CLOCK_TICK64].name = "GetTickCount64 advances by about the time slept";
    series.verdicts[CLOCK_UNBIASED].name =
        "QueryUnbiasedInterruptTime advances by about the time slept";
    run_series(&series);
    pp_test_check(run, series.counter_ok, "QueryPerformanceCounter reads the counter");
    pp_test_check(run, series.unbiased_ok, "QueryUnbiasedInterruptTime reads the interrupt time");
    for (size_t index = 0; index < CLOCK_COUNT; index++) {
        const struct clock_verdict *verdict = &series.verdicts[index];
        pp_test_check(run, verdict_passes(verdict), verdict->name);
    }
    pp_test_check(run, series.last.unbiased >= series.start.unbiased,
                  "QueryUnbiasedInterruptTime does not go back");
    bool passed = run->failures == failures;
    if (!passed) {
        report_clocks(run, area, &series);
    }
    if (detailed) {
        pp_test_line(run,
                     "%s: clocks: GetTickCount, GetTickCount64 and QueryUnbiasedInterruptTime "
                     "advance across a sleep: %s",
                     area, pp_test_verdict(passed));
    }
    return passed;
}

static bool check_unaligned(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct unaligned_state state;
    memset(&state, 0, sizeof state);
    pp_test_check(run, run_workers(unaligned_worker, &state, 1U),
                  "a second thread makes misaligned accesses");
    pp_test_check(run, state.mismatches == 0U,
                  "each misaligned access reads back the value it stored");
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: unaligned access: %u stores and loads across 16 bytes: %s", area,
                     PP_THREADS_UNALIGNED_ROUNDS, pp_test_verdict(passed));
    }
    return passed;
}

// Points the context of a suspended thread at redirect_target, with the state and the marker as
// its two arguments, on a stack below the one the thread was using, aligned as at a function's
// entry: 16 bytes, less the return address that a call would have pushed.
static void redirect_context(CONTEXT *context, struct suspend_state *state) {
#ifdef __x86_64__
    context->Rsp = ((context->Rsp - 256U) & ~(DWORD64)15U) - 8U;
    context->Rip = (ULONG_PTR)redirect_target;
    context->Rcx = (ULONG_PTR)state;
    context->Rdx = PP_THREADS_MARKER;
#else
    context->Esp = ((context->Esp - 256U) & ~(DWORD)15U) - 4U;
    context->Eip = (ULONG_PTR)redirect_target;
    context->Ecx = (ULONG_PTR)state;
    context->Edx = PP_THREADS_MARKER;
#endif
}

static bool wait_for(const volatile LONG *value, LONG at_least) {
    for (unsigned waited = 0; waited < PP_THREADS_WAIT_MS; waited++) {
        if (*value >= at_least) {
            return true;
        }
        Sleep(1);
    }
    return false;
}

// Suspends the spinning thread, checks that it stays still, and changes its context; returns
// whether the context was changed, so that the thread will end by itself.
static bool suspend_and_redirect(struct pp_test_run *run, HANDLE thread,
                                 struct suspend_state *state) {
    if (!pp_test_check(run, SuspendThread(thread) == 0U, "SuspendThread suspends the thread")) {
        return false;
    }
    CONTEXT context;
    memset(&context, 0, sizeof context);
    // CONTEXT_FULL holds the control and integer registers that the change needs.
    context.ContextFlags = CONTEXT_FULL;
    bool changed = false;
    if (pp_test_check(run, GetThreadContext(thread, &context) != FALSE,
                      "GetThreadContext reads the suspended thread")) {
        LONG before = state->spins;
        Sleep(50);
        if (pp_test_check(run, state->spins == before, "the suspended thread stays still")) {
            redirect_context(&context, state);
            changed = pp_test_check(run, SetThreadContext(thread, &context) != FALSE,
                                    "SetThreadContext changes the suspended thread");
        }
    }
    pp_test_check(run, ResumeThread(thread) == 1U, "ResumeThread resumes the thread");
    return changed;
}

static bool check_suspend_and_context(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct suspend_state state;
    memset((void *)&state, 0, sizeof state);
    HANDLE thread = CreateThread(NULL, 0, spinner, &state, 0, NULL);
    if (!pp_test_check(run, thread != NULL, "CreateThread starts the spinning thread")) {
        return false;
    }
    bool redirected = false;
    if (pp_test_check(run, wait_for(&state.running, 1), "the spinning thread starts") &&
        pp_test_check(run, wait_for(&state.spins, 1), "the spinning thread spins")) {
        redirected = suspend_and_redirect(run, thread, &state);
    }
    if (redirected) {
        DWORD exit_code = 0;
        bool ended = WaitForSingleObject(thread, PP_THREADS_WAIT_MS) == WAIT_OBJECT_0;
        pp_test_check(run, ended, "the resumed thread ends");
        if (ended) {
            pp_test_check(run, GetExitCodeThread(thread, &exit_code) != FALSE,
                          "GetExitCodeThread reads the thread's exit code");
            pp_test_check(run, exit_code == PP_THREADS_REDIRECT_EXIT_CODE,
                          "the resumed thread runs where its new context points");
            pp_test_check(run, state.redirected == 1, "the resumed thread reaches the new code");
            pp_test_check(run, state.marker == PP_THREADS_MARKER,
                          "the resumed thread receives its new register arguments");
        } else {
            TerminateThread(thread, 1);
        }
    } else {
        TerminateThread(thread, 1);
    }
    CloseHandle(thread);
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: suspend, context change and resume: %s", area,
                     pp_test_verdict(passed));
    }
    return passed;
}

// Waits for the looping thread's next call: by spinning first, since the thread runs on another
// CPU, and then by sleeping, as wait_for does.
static bool wait_for_call(const struct syscall_loop_state *state, LONG at_least) {
    for (unsigned spin = 0; spin < PP_THREADS_SYSCALL_SPINS; spin++) {
        if (state->calls >= at_least) {
            return true;
        }
        YieldProcessor();
    }
    return wait_for(&state->calls, at_least);
}

// One round: suspends the looping thread, reads its context and resumes it. Returns whether every
// step succeeded. Under Wine the suspension itself has the thread build its syscall frame from
// the signal context when it is inside a dispatcher, and the thread applies its context again on
// resume, so a frame built wrongly breaks it although the check sets nothing. Setting the context
// back as well crashed in M4.2, and once more in M4.3's single mode after the FEX fork's change
// (run 45787039425), so the check only reads it: M4.4 takes the set-back up, together with the
// race in section 11 of docs/design/runtime-macos-harness.md.
static bool suspend_in_syscall_loop(HANDLE thread) {
    if (SuspendThread(thread) != 0U) {
        return false;
    }
    CONTEXT context;
    memset(&context, 0, sizeof context);
    context.ContextFlags = CONTEXT_FULL;
    bool passed = GetThreadContext(thread, &context) != FALSE;
    if (ResumeThread(thread) != 1U) {
        passed = false;
    }
    return passed;
}

// Suspends a thread that loops on a syscall rounds times, reading its context each time, and
// checks that the thread lives on, keeps its results right and ends. The stop flag in state also
// ends the stress form's adder, which the caller waits for.
static void run_syscall_loop(struct pp_test_run *run, struct syscall_loop_state *state,
                             unsigned rounds) {
    HANDLE thread = CreateThread(NULL, 0, syscall_looper, state, 0, NULL);
    if (!pp_test_check(run, thread != NULL,
                       "CreateThread starts the thread that loops on a syscall")) {
        InterlockedExchange(&state->stop, 1);
        return;
    }
    if (pp_test_check(run, wait_for(&state->running, 1),
                      "the thread that loops on a syscall starts") &&
        pp_test_check(run, wait_for_call(state, PP_THREADS_SYSCALL_WARM_UP),
                      "the thread that loops on a syscall makes its first calls")) {
        bool steps_ok = true;
        bool calls_go_on = true;
        for (unsigned round = 0; round < rounds && steps_ok && calls_go_on; round++) {
            calls_go_on = wait_for_call(state, state->calls + 1);
            if (calls_go_on) {
                steps_ok = suspend_in_syscall_loop(thread);
            }
        }
        pp_test_check(run, steps_ok,
                      "SuspendThread, GetThreadContext and ResumeThread succeed on the thread in "
                      "its syscall loop");
        pp_test_check(run, calls_go_on, "the thread goes on calling after each resume");
    }
    InterlockedExchange(&state->stop, 1);
    bool ended = WaitForSingleObject(thread, PP_THREADS_WAIT_MS) == WAIT_OBJECT_0;
    pp_test_check(run, ended, "the thread that loops on a syscall ends");
    DWORD exit_code = 0;
    if (ended) {
        pp_test_check(run, GetExitCodeThread(thread, &exit_code) != FALSE,
                      "GetExitCodeThread reads the looping thread's exit code");
        pp_test_check(run, exit_code == PP_THREADS_SYSCALL_EXIT_CODE,
                      "the looping thread returns from its function");
    } else {
        TerminateThread(thread, 1);
    }
    CloseHandle(thread);
    pp_test_check(run, state->wrong == 0,
                  "each QueryPerformanceCounter call of the thread is right");
}

static bool check_syscall_loop(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    struct syscall_loop_state state;
    memset((void *)&state, 0, sizeof state);
    run_syscall_loop(run, &state, PP_THREADS_SYSCALL_ROUNDS);
    bool passed = run->failures == failures;
    if (detailed) {
        pp_test_line(run, "%s: syscall loop: %u suspensions with the context read: %s", area,
                     PP_THREADS_SYSCALL_ROUNDS, pp_test_verdict(passed));
    }
    return passed;
}

// Checks that a thread's misaligned counter holds each of its additions, and prints both
// numbers when it does not, so that the log shows how many were lost.
static void check_counter(struct pp_test_run *run, const char *area, const char *thread,
                          const unsigned char *counter, LONG additions, const char *what) {
    ULONG_PTR total = 0;
    memcpy(&total, counter, sizeof total);
    if (!pp_test_check(run, total == (ULONG_PTR)additions, what)) {
        pp_test_line(run, "%s: the %s thread's counter holds %llu of its %llu additions", area,
                     thread, (unsigned long long)total, (unsigned long long)additions);
    }
}

bool pp_threads_stress(struct pp_test_run *run, const char *area) {
    unsigned failures = run->failures;
    struct syscall_loop_state state;
    // Each thread's counter in a buffer of its own, so that they share no word (see
    // syscall_loop_state).
    struct unaligned_state looper_buffer;
    struct unaligned_state adder_buffer;
    memset((void *)&state, 0, sizeof state);
    memset(&looper_buffer, 0, sizeof looper_buffer);
    memset(&adder_buffer, 0, sizeof adder_buffer);
    state.looper_counter = looper_buffer.bytes + PP_THREADS_UNALIGNED_OFFSET;
    state.adder_counter = adder_buffer.bytes + PP_THREADS_UNALIGNED_OFFSET;
    HANDLE adder = CreateThread(NULL, 0, misaligned_adder, &state, 0, NULL);
    if (pp_test_check(run, adder != NULL, "CreateThread starts the thread that adds")) {
        run_syscall_loop(run, &state, PP_THREADS_STRESS_ROUNDS);
        bool ended = WaitForSingleObject(adder, PP_THREADS_WAIT_MS) == WAIT_OBJECT_0;
        if (pp_test_check(run, ended, "the thread that adds ends")) {
            // A thread that Wine ended after a fault it could not dispatch ends with another
            // code, and the stress would have been weaker than it seemed.
            DWORD exit_code = 1;
            pp_test_check(run, GetExitCodeThread(adder, &exit_code) != FALSE,
                          "GetExitCodeThread reads the adding thread's exit code");
            pp_test_check(run, exit_code == 0U, "the thread that adds returns from its function");
            pp_test_check(run, state.adder_additions > 0, "the thread that adds adds");
            check_counter(run, area, "looping", state.looper_counter, state.looper_additions,
                          "no misaligned locked addition of the looping thread is lost");
            check_counter(run, area, "adding", state.adder_counter, state.adder_additions,
                          "no misaligned locked addition of the adding thread is lost");
        } else {
            TerminateThread(adder, 1);
        }
        CloseHandle(adder);
    }
    bool passed = run->failures == failures;
    pp_test_line(run,
                 "%s: syscall loop under misaligned locked additions: %u suspensions with the "
                 "context read: %s",
                 area, PP_THREADS_STRESS_ROUNDS, pp_test_verdict(passed));
    return passed;
}

bool pp_threads_report(struct pp_test_run *run, const char *area, bool detailed) {
    unsigned failures = run->failures;
    check_interlocked(run, area, detailed);
    check_critical_section(run, area, detailed);
    check_events(run, area, detailed);
    check_clocks(run, area, detailed);
    check_unaligned(run, area, detailed);
    check_suspend_and_context(run, area, detailed);
    check_syscall_loop(run, area, detailed);
    bool passed = run->failures == failures;
    if (!detailed) {
        pp_test_line(run,
                     "%s: interlocked, critical section, events, clocks, unaligned access, "
                     "suspend with context and suspend in a syscall loop: %s",
                     area, pp_test_verdict(passed));
    }
    return passed;
}
