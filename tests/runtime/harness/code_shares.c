// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "code_shares.h"

#include "paneport/session.h"
#include "run_result.h"

#include <stdio.h>
#include <string.h>

#define PP_MEMORY_PREFIX "process memory: "
#define PP_LESSENED_PREFIX "jit pool: a new process gets room for "
#define PP_LESSENED_MIDDLE " MiB of generated code instead of "

#define PP_BYTES_PER_MIB (UINT64_C(1024) * 1024U)

// Room for the number of one share in a reason, or for its least and most.
#define PP_NUMBERS_SIZE 32U

// The size of each share in MiB.
static const uint64_t k_mib[PP_CODE_SHARES_COUNT] = {100U, 52U, 16U, 4U};

// How many processes the roles call for with each share: those that started, and with them those
// that ended without a start, which may have no line.
typedef struct wanted_t {
    unsigned certain[PP_CODE_SHARES_COUNT];
    unsigned possible[PP_CODE_SHARES_COUNT];
} wanted_t;

// The share of this many MiB, or PP_CODE_SHARES_COUNT.
static pp_code_share_t share_of(uint64_t mib) {
    pp_code_share_t share = PP_CODE_SHARES_LARGE;
    while (share < PP_CODE_SHARES_COUNT && k_mib[share] != mib) {
        share++;
    }
    return share;
}

static void note_memory(pp_code_shares_t *shares, const char *counters) {
    uint64_t bytes = 0U;
    if (!pp_pool_counter(counters, "code_budget", &bytes)) {
        (void)snprintf(shares->fault, sizeof shares->fault,
                       "a \"process memory:\" line of the runtime has no code_budget");
        return;
    }
    const pp_code_share_t share =
        bytes % PP_BYTES_PER_MIB == 0U ? share_of(bytes / PP_BYTES_PER_MIB) : PP_CODE_SHARES_COUNT;
    if (share == PP_CODE_SHARES_COUNT) {
        (void)snprintf(shares->fault, sizeof shares->fault,
                       "a \"process memory:\" line has a code_budget of %llu bytes, which is no "
                       "share",
                       (unsigned long long)bytes);
        return;
    }
    shares->lines[share]++;
}

// Reads the number at *text and moves past it. Returns 0, which is no share's size, when there is
// none.
static uint64_t read_number(const char **text) {
    uint64_t number = 0U;
    while (**text >= '0' && **text <= '9') {
        number = (number * 10U) + (uint64_t)(**text - '0');
        (*text)++;
    }
    return number;
}

// Notes what follows PP_LESSENED_PREFIX in a line.
static void note_lessened(pp_code_shares_t *shares, const char *rest) {
    const char *next = rest;
    const pp_code_share_t got = share_of(read_number(&next));
    pp_code_share_t wanted = PP_CODE_SHARES_COUNT;
    if (strncmp(next, PP_LESSENED_MIDDLE, sizeof PP_LESSENED_MIDDLE - 1U) == 0) {
        next += sizeof PP_LESSENED_MIDDLE - 1U;
        wanted = share_of(read_number(&next));
    }
    if (got == PP_CODE_SHARES_COUNT || wanted == PP_CODE_SHARES_COUNT || *next != '\0') {
        (void)snprintf(shares->fault, sizeof shares->fault,
                       "the runtime's line of a smaller share does not name two shares: \"%.100s\"",
                       rest);
        return;
    }
    shares->lessened_from[wanted]++;
    shares->lessened_to[got]++;
}

void pp_code_shares_note(pp_code_shares_t *shares, const char *line) {
    // The first fault stays, and counts no longer matter after it.
    if (shares->fault[0] != '\0') {
        return;
    }
    if (strncmp(line, PP_MEMORY_PREFIX, sizeof PP_MEMORY_PREFIX - 1U) == 0) {
        note_memory(shares, line + sizeof PP_MEMORY_PREFIX - 1U);
    } else if (strncmp(line, PP_LESSENED_PREFIX, sizeof PP_LESSENED_PREFIX - 1U) == 0) {
        note_lessened(shares, line + sizeof PP_LESSENED_PREFIX - 1U);
    }
}

// Whether the process is the program that counts as the first one of its parent, a Dock host: the
// first one that started, or the first one that ended when none started. A Dock host that creates
// two programs at once is judged wrongly when the first one fails after the second one got its
// share: then no program has the large one. No case has a Dock host that does that.
static bool is_first_of_dock_host(const pp_event_log_t *events, const pp_event_t *process) {
    pp_event_t parent;
    if (!pp_event_log_find(events, PP_EVENT_PROCESS_EXITED, process->parent, &parent) ||
        parent.role != PP_PROGRAM_DOCK_HOST) {
        return false;
    }
    const pp_event_t *first = NULL;
    for (size_t index = 0U; index < events->count; index++) {
        const pp_event_t *event = &events->events[index];
        if (event->parent != process->parent || event->role != PP_PROGRAM_TITLE) {
            continue;
        }
        if (event->kind == PP_EVENT_PROCESS_STARTED) {
            return event->handle == process->handle;
        }
        if (event->kind == PP_EVENT_PROCESS_EXITED && first == NULL) {
            first = event;
        }
    }
    return (first != NULL && first->handle == process->handle) != 0;
}

// The share that the process of an exited event is to have.
static pp_code_share_t share_by_role(const pp_event_log_t *events, const pp_event_t *process,
                                     uint64_t program) {
    if (process->role == PP_PROGRAM_HELPER) {
        return PP_CODE_SHARES_SMALL;
    }
    if (process->role == PP_PROGRAM_TITLE &&
        (process->handle == program || is_first_of_dock_host(events, process))) {
        return PP_CODE_SHARES_LARGE;
    }
    return PP_CODE_SHARES_MEDIUM;
}

static wanted_t count_wanted(const pp_event_log_t *events, uint64_t program, unsigned launches) {
    wanted_t wanted = {0};
    wanted.certain[PP_CODE_SHARES_LARGE] = launches;
    wanted.possible[PP_CODE_SHARES_LARGE] = launches;
    for (size_t index = 0U; index < events->count; index++) {
        const pp_event_t *event = &events->events[index];
        if (event->kind != PP_EVENT_PROCESS_EXITED) {
            continue;
        }
        const pp_code_share_t share = share_by_role(events, event, program);
        pp_event_t start;
        if (pp_event_log_find(events, PP_EVENT_PROCESS_STARTED, event->handle, &start)) {
            wanted.certain[share]++;
        }
        wanted.possible[share]++;
    }
    return wanted;
}

// Whether the lines fit what the roles call for, with the smaller shares that the pool handed out.
static bool lines_fit(const pp_code_shares_t *shares, const wanted_t *wanted) {
    unsigned lines = 0U;
    unsigned certain = 0U;
    unsigned possible = 0U;
    for (size_t share = 0U; share < PP_CODE_SHARES_COUNT; share++) {
        const unsigned from = shares->lessened_from[share];
        const unsigned least = wanted->certain[share] > from ? wanted->certain[share] - from : 0U;
        const unsigned most = wanted->possible[share] + shares->lessened_to[share];
        if (shares->lines[share] < least || shares->lines[share] > most) {
            return false;
        }
        lines += shares->lines[share];
        certain += wanted->certain[share];
        possible += wanted->possible[share];
    }
    return (lines >= certain && lines <= possible) != 0;
}

static void write_numbers(char *text, size_t size, unsigned certain, unsigned possible) {
    if (certain == possible) {
        (void)snprintf(text, size, "%u", certain);
    } else {
        (void)snprintf(text, size, "%u to %u", certain, possible);
    }
}

bool pp_code_shares_judge(const pp_code_shares_t *shares, const pp_event_log_t *events,
                          uint64_t program, unsigned launches, char *reason, size_t reason_size) {
    pp_event_t end;
    if (pp_event_log_find(events, PP_EVENT_SESSION_ENDED, 0U, &end) && end.left_behind != 0U) {
        return true;
    }
    if (shares->fault[0] != '\0') {
        (void)snprintf(reason, reason_size, "%s", shares->fault);
        return false;
    }
    const wanted_t wanted = count_wanted(events, program, launches);
    if (lines_fit(shares, &wanted)) {
        return true;
    }
    char numbers[PP_CODE_SHARES_COUNT][PP_NUMBERS_SIZE];
    for (size_t share = 0U; share < PP_CODE_SHARES_COUNT; share++) {
        write_numbers(numbers[share], sizeof numbers[share], wanted.certain[share],
                      wanted.possible[share]);
    }
    (void)snprintf(reason, reason_size,
                   "the runtime logged %u large, %u medium, %u small and %u tiny shares, and the "
                   "roles call for %s large, %s medium, %s small and %s tiny",
                   shares->lines[PP_CODE_SHARES_LARGE], shares->lines[PP_CODE_SHARES_MEDIUM],
                   shares->lines[PP_CODE_SHARES_SMALL], shares->lines[PP_CODE_SHARES_TINY],
                   numbers[PP_CODE_SHARES_LARGE], numbers[PP_CODE_SHARES_MEDIUM],
                   numbers[PP_CODE_SHARES_SMALL], numbers[PP_CODE_SHARES_TINY]);
    return false;
}
