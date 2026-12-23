// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "candidate.h"

#include "object_check.h"
#include "report.h"

// Where C1 is in the object's table, which entries of it are checked, and their size (section 6.3
// of the record).
#define C1_POSITION 49U
#define CHECKED_ENTRIES (C1_POSITION + 1U)

// X1: the address of a name and of a 32-bit failure code, and the address of an object or 0.
typedef void *(*create_object)(const char *name, uint32_t *failure);

// C1 takes the object alone. The three arguments after it get 0, so that a neighbor that expects
// one gets no chance value if the position is wrong. Only the lowest byte of the answer counts.
typedef uint8_t (*end_client)(void *object, uint64_t zero, uint64_t also_zero, uint64_t third_zero);

static bool bind_exports(struct dock_client *client) {
    static const enum dock_fact facts[DOCK_CANDIDATE_EXPORTS] = {
        DOCK_FACT_EXPORT_X1,
        DOCK_FACT_EXPORT_X2,
        DOCK_FACT_EXPORT_X3,
    };
    bool all = true;
    for (size_t index = 0; index < DOCK_CANDIDATE_EXPORTS; index++) {
        client->functions[index] =
            GetProcAddress(client->library, dock_candidate_names.exports[index]);
        if (client->functions[index] == NULL) {
            all = false;
        }
        dock_report_word(facts[index], client->functions[index] != NULL ? "found" : "missing");
    }
    return all;
}

static bool open_object(struct dock_client *client) {
    uint32_t failure = 0U;
    client->object = ((create_object)(void (*)(void))client->functions[DOCK_CANDIDATE_X1])(
        dock_candidate_names.object, &failure);
    dock_report_word(DOCK_FACT_OBJECT, client->object != NULL ? "given" : "none");
    dock_report_number(DOCK_FACT_FAILURE_CODE, failure);
    return client->object != NULL;
}

// The guard before C1 (docs/design/dock-host.md section 7.5). It reports what it says, without an
// address. Returns the object's table, or NULL.
static const uintptr_t *check_object(const struct dock_client *client) {
    const struct dock_object_check check =
        dock_object_check(client->library, client->object, CHECKED_ENTRIES);
    dock_report_object(DOCK_FACT_GUARD, &check);
    return check.table;
}

static bool close_object(struct dock_client *client) {
    const uintptr_t *table = check_object(client);
    if (table == NULL) {
        return false;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    const end_client end = (end_client)table[C1_POSITION];
    dock_report_number(DOCK_FACT_CLOSE_BYTE, end(client->object, 0U, 0U, 0U));
    return true;
}

const struct dock_client_port dock_candidate_port = {
    .bind = bind_exports,
    .open = open_object,
    .close = close_object,
};
