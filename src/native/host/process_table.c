// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "process_table.h"

#include <stddef.h>

#include "paneport/session.h"

// Returns whether another process may take the record: it was never used, or its process was
// started by another one and has its process-exited event.
static bool is_free(const pp_process_record_t *record) {
    if (record->handle == 0U) {
        return true;
    }
    if (record->parent == 0U) {
        return false;
    }
    return record->exit_place != 0U;
}

pp_process_record_t *pp_process_table_add(pp_process_table_t *table, uint64_t parent,
                                          uint32_t role) {
    // A record that was never used has the place 0, so it goes first.
    pp_process_record_t *taken = NULL;
    for (size_t index = 0U; index < PP_PROCESS_TABLE_SIZE; index++) {
        pp_process_record_t *record = &table->records[index];
        if (is_free(record) && (taken == NULL || record->exit_place < taken->exit_place)) {
            taken = record;
        }
    }
    if (taken == NULL) {
        return NULL;
    }
    table->last_handle++;
    *taken = (pp_process_record_t){
        .handle = table->last_handle,
        .parent = parent,
        .role = role,
        .state = PP_PROCESS_STARTING,
    };
    return taken;
}

pp_process_record_t *pp_process_table_find(pp_process_table_t *table, uint64_t handle) {
    if (handle == 0U) {
        return NULL;
    }
    for (size_t index = 0U; index < PP_PROCESS_TABLE_SIZE; index++) {
        if (table->records[index].handle == handle) {
            return &table->records[index];
        }
    }
    return NULL;
}

void pp_process_table_note_exit_posted(pp_process_table_t *table, pp_process_record_t *record) {
    table->exits_posted++;
    record->exit_place = table->exits_posted;
}

pp_process_record_t *pp_process_table_next_open(pp_process_table_t *table, uint64_t handle) {
    pp_process_record_t *next = NULL;
    for (size_t index = 0U; index < PP_PROCESS_TABLE_SIZE; index++) {
        pp_process_record_t *record = &table->records[index];
        if (record->handle > handle && record->exit_place == 0U &&
            (next == NULL || record->handle < next->handle)) {
            next = record;
        }
    }
    return next;
}

bool pp_process_table_has_starting(const pp_process_table_t *table, uint64_t parent) {
    for (size_t index = 0U; index < PP_PROCESS_TABLE_SIZE; index++) {
        const pp_process_record_t *record = &table->records[index];
        if (record->handle != 0U && record->parent == parent &&
            record->state == PP_PROCESS_STARTING) {
            return true;
        }
    }
    return false;
}
