// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The shares of the JIT code pool that the processes of one run with the pool got, and their
// judgment against the processes' roles (S8.1.4; docs/design/pseudo-processes.md section 9.2 has
// the rule). The Wine fork picks a process's share by its role and says it in its log, once for
// each process that is gone, in a line "process memory:". When the wanted share had no room, a line
// "jit pool: a new process gets room for" said so before the process started. The lines number a
// process as Windows does and the host's events name it by a handle, so the judgment compares how
// many processes had each share, and not which. The functions take no lock and call nothing of the
// host, so that the unit tests can judge lines that no runtime wrote. The harness's child calls
// pp_code_shares_note with its own lock held, because the lines arrive on the host's event thread.

#ifndef PP_HARNESS_CODE_SHARES_H
#define PP_HARNESS_CODE_SHARES_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "event_log.h"

// The shares, from the largest to the smallest.
typedef enum pp_code_share_t {
    PP_CODE_SHARES_LARGE,
    PP_CODE_SHARES_MEDIUM,
    PP_CODE_SHARES_SMALL,
    PP_CODE_SHARES_TINY,
    PP_CODE_SHARES_COUNT,
} pp_code_share_t;

// The room for what is wrong with the first line that could not be read.
#define PP_CODE_SHARES_FAULT_SIZE 256U

// What the lines said so far. It starts zeroed.
typedef struct pp_code_shares_t {
    // How many "process memory:" lines named each share.
    unsigned lines[PP_CODE_SHARES_COUNT];
    // How many processes got less than each share, which they wanted, and how many got each share
    // in place of a larger one.
    unsigned lessened_from[PP_CODE_SHARES_COUNT];
    unsigned lessened_to[PP_CODE_SHARES_COUNT];
    // Empty while every line could be read.
    char fault[PP_CODE_SHARES_FAULT_SIZE];
} pp_code_shares_t;

// Notes a line of the runtime's log. Every line but the two above is ignored.
void pp_code_shares_note(pp_code_shares_t *shares, const char *line);

// Judges the lines of a whole run against its events, its launched program's handle, and how many
// programs the harness started itself through the fork, of which the host sends no events. A
// process that ended without a start may or may not have a line. Nothing is judged when the session
// left processes behind, since those have no line. Returns false with what is wrong in reason.
bool pp_code_shares_judge(const pp_code_shares_t *shares, const pp_event_log_t *events,
                          uint64_t program, unsigned launches, char *reason, size_t reason_size);

#endif
