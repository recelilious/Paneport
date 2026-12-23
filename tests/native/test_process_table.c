// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.1.4: the table of a session's processes (process_table.h): handles that count up and never
// come back, the order in which records are taken again, a table full of processes that have not
// ended, and the searches that session.c makes.

#include <stddef.h>
#include <stdint.h>

#include "paneport/session.h"
#include "pp_check.h"
#include "process_table.h"

// Adds a process that parent starts, checks its record and returns its handle.
static uint64_t add(pp_process_table_t *table, uint64_t parent) {
    pp_process_record_t *record = pp_process_table_add(table, parent, PP_PROGRAM_HELPER);
    PP_CHECK(record != NULL);
    PP_CHECK_EQUAL(record->parent, parent);
    PP_CHECK_EQUAL(record->role, PP_PROGRAM_HELPER);
    PP_CHECK_EQUAL(record->state, PP_PROCESS_STARTING);
    PP_CHECK_EQUAL(record->exit_code, 0U);
    PP_CHECK(!record->started);
    PP_CHECK_EQUAL(record->started_at, 0U);
    PP_CHECK_EQUAL(record->exit_place, 0U);
    PP_CHECK(!record->left_behind);
    PP_CHECK(pp_process_table_find(table, record->handle) == record);
    return record->handle;
}

// Ends the process and notes its process-exited event.
static void end(pp_process_table_t *table, uint64_t handle) {
    pp_process_record_t *record = pp_process_table_find(table, handle);
    PP_CHECK(record != NULL);
    record->state = PP_PROCESS_EXITED;
    record->exit_code = 7U;
    record->started = true;
    record->started_at = 5U;
    record->left_behind = true;
    pp_process_table_note_exit_posted(table, record);
}

// Handles count up from 1, and 0 and a handle that was never given out name nothing.
static void handles_count_up(void) {
    static pp_process_table_t table;
    PP_CHECK(pp_process_table_find(&table, 0U) == NULL);
    PP_CHECK(pp_process_table_find(&table, 1U) == NULL);
    PP_CHECK_EQUAL(add(&table, 0U), 1U);
    PP_CHECK_EQUAL(add(&table, 1U), 2U);
    PP_CHECK_EQUAL(add(&table, 2U), 3U);
    PP_CHECK(pp_process_table_find(&table, 0U) == NULL);
    PP_CHECK(pp_process_table_find(&table, 4U) == NULL);
    // A process that ended keeps its record, and the next one a handle of its own.
    end(&table, 2U);
    PP_CHECK_EQUAL(add(&table, 1U), 4U);
    PP_CHECK_EQUAL(pp_process_table_find(&table, 2U)->exit_code, 7U);
}

// Fills the table: the launched program, and every other record with a process that it started.
static void fill(pp_process_table_t *table) {
    PP_CHECK_EQUAL(add(table, 0U), 1U);
    for (uint64_t handle = 2U; handle <= PP_PROCESS_TABLE_SIZE; handle++) {
        PP_CHECK_EQUAL(add(table, 1U), handle);
    }
}

// Once every record was used, a new process takes that of the process whose exit was posted first,
// not the one with the lowest handle, and the old handle names nothing any more.
static void records_are_taken_again_oldest_first(void) {
    static pp_process_table_t table;
    fill(&table);
    end(&table, 90U);
    end(&table, 20U);
    end(&table, 55U);
    PP_CHECK_EQUAL(add(&table, 1U), PP_PROCESS_TABLE_SIZE + 1U);
    PP_CHECK(pp_process_table_find(&table, 90U) == NULL);
    PP_CHECK(pp_process_table_find(&table, 20U) != NULL);
    PP_CHECK_EQUAL(add(&table, 1U), PP_PROCESS_TABLE_SIZE + 2U);
    PP_CHECK(pp_process_table_find(&table, 20U) == NULL);
    PP_CHECK(pp_process_table_find(&table, 55U) != NULL);
    // One that took a record counts anew: it comes after 55.
    end(&table, PP_PROCESS_TABLE_SIZE + 1U);
    PP_CHECK_EQUAL(add(&table, 1U), PP_PROCESS_TABLE_SIZE + 3U);
    PP_CHECK(pp_process_table_find(&table, 55U) == NULL);
    PP_CHECK(pp_process_table_find(&table, PP_PROCESS_TABLE_SIZE + 1U) != NULL);
}

// A table full of processes whose process-exited event is still to come refuses another one and
// uses up no handle for it. The end alone does not free a record: its event does.
static void full_table_refuses(void) {
    static pp_process_table_t table;
    fill(&table);
    PP_CHECK(pp_process_table_add(&table, 1U, PP_PROGRAM_TITLE) == NULL);
    pp_process_record_t *record = pp_process_table_find(&table, 40U);
    record->state = PP_PROCESS_EXITED;
    PP_CHECK(pp_process_table_add(&table, 1U, PP_PROGRAM_TITLE) == NULL);
    pp_process_table_note_exit_posted(&table, record);
    PP_CHECK_EQUAL(add(&table, 1U), PP_PROCESS_TABLE_SIZE + 1U);
    PP_CHECK(pp_process_table_add(&table, 1U, PP_PROGRAM_TITLE) == NULL);
}

// The launched program's record is never taken, though its process ended first.
static void launched_program_keeps_its_record(void) {
    static pp_process_table_t table;
    fill(&table);
    end(&table, 1U);
    PP_CHECK(pp_process_table_add(&table, 2U, PP_PROGRAM_TITLE) == NULL);
    end(&table, 2U);
    PP_CHECK_EQUAL(add(&table, 3U), PP_PROCESS_TABLE_SIZE + 1U);
    PP_CHECK(pp_process_table_find(&table, 1U) != NULL);
    PP_CHECK_EQUAL(pp_process_table_find(&table, 1U)->exit_code, 7U);
}

// The processes without a process-exited event come in the order of their handles, also when a
// later process took an earlier record.
static void open_processes_come_in_order(void) {
    static pp_process_table_t table;
    PP_CHECK(pp_process_table_next_open(&table, 0U) == NULL);
    fill(&table);
    for (uint64_t handle = 2U; handle <= PP_PROCESS_TABLE_SIZE; handle++) {
        if (handle != 77U) {
            end(&table, handle);
        }
    }
    const uint64_t later = add(&table, 77U);
    static const uint64_t k_first[] = {1U, 77U};
    uint64_t handle = 0U;
    for (size_t index = 0U; index < sizeof k_first / sizeof k_first[0]; index++) {
        const pp_process_record_t *next = pp_process_table_next_open(&table, handle);
        PP_CHECK(next != NULL);
        PP_CHECK_EQUAL(next->handle, k_first[index]);
        handle = next->handle;
    }
    PP_CHECK(pp_process_table_next_open(&table, handle) == pp_process_table_find(&table, later));
    PP_CHECK(pp_process_table_next_open(&table, later) == NULL);
}

// A process that is starting counts for the one that started it, and only until it runs or ends.
static void starting_ones_count_for_their_parent(void) {
    static pp_process_table_t table;
    PP_CHECK(!pp_process_table_has_starting(&table, 0U));
    PP_CHECK_EQUAL(add(&table, 0U), 1U);
    pp_process_table_find(&table, 1U)->state = PP_PROCESS_RUNNING;
    PP_CHECK(!pp_process_table_has_starting(&table, 1U));
    PP_CHECK_EQUAL(add(&table, 1U), 2U);
    PP_CHECK_EQUAL(add(&table, 2U), 3U);
    PP_CHECK(pp_process_table_has_starting(&table, 1U));
    PP_CHECK(pp_process_table_has_starting(&table, 2U));
    PP_CHECK(!pp_process_table_has_starting(&table, 3U));
    pp_process_table_find(&table, 2U)->state = PP_PROCESS_RUNNING;
    PP_CHECK(!pp_process_table_has_starting(&table, 1U));
    PP_CHECK(pp_process_table_has_starting(&table, 2U));
    pp_process_table_find(&table, 3U)->state = PP_PROCESS_EXITED;
    PP_CHECK(!pp_process_table_has_starting(&table, 2U));
}

int main(int argc, char **argv) {
    static const pp_test_case_t k_cases[] = {
        {"handles_count_up", handles_count_up},
        {"records_are_taken_again_oldest_first", records_are_taken_again_oldest_first},
        {"full_table_refuses", full_table_refuses},
        {"launched_program_keeps_its_record", launched_program_keeps_its_record},
        {"open_processes_come_in_order", open_processes_come_in_order},
        {"starting_ones_count_for_their_parent", starting_ones_count_for_their_parent},
    };
    return pp_run_case(argc, argv, k_cases, PP_CASE_COUNT(k_cases));
}
