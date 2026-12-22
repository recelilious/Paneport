// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "records.h"

#include <string.h>

const struct dock_record_table dock_product_records = {NULL, 0U};

bool dock_records_know_size(const struct dock_record_table *table, uint64_t size) {
    for (size_t index = 0; index < table->count; index++) {
        if (table->records[index].size == size) {
            return true;
        }
    }
    return false;
}

const struct dock_record *dock_records_find(const struct dock_record_table *table, uint64_t size,
                                            const uint8_t sha256[DOCK_SHA256_SIZE]) {
    for (size_t index = 0; index < table->count; index++) {
        const struct dock_record *record = &table->records[index];
        if (record->size == size && memcmp(record->sha256, sha256, DOCK_SHA256_SIZE) == 0) {
            return record;
        }
    }
    return NULL;
}
