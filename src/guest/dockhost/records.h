// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The records of the client's builds that the Dock host can talk to (docs/design/dock-host.md
// sections 7.1 and 9).

#ifndef DOCK_RECORDS_H
#define DOCK_RECORDS_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "client_port.h"
#include "sha256.h"

// One build of the client's library: the file, and the implementation that knows how to call it.
struct dock_record {
    uint64_t size;
    uint8_t sha256[DOCK_SHA256_SIZE];
    const struct dock_client_port *port;
};

struct dock_record_table {
    const struct dock_record *records;
    size_t count;
};

// The table of the program that ships. It is empty until an interface record exists, so every
// library is refused.
extern const struct dock_record_table dock_product_records;

// Whether some record has this size, so that no other file needs to be read.
bool dock_records_know_size(const struct dock_record_table *table, uint64_t size);

// The record of the file with this size and digest, or NULL.
const struct dock_record *dock_records_find(const struct dock_record_table *table, uint64_t size,
                                            const uint8_t sha256[DOCK_SHA256_SIZE]);

#endif
