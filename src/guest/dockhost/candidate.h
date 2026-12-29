// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The candidate port: the first round of the interface record (docs/design/dock-interfaces.md
// sections 6 and 14.2) as a client port, for the modes of try.h alone. Every fact in it is a
// candidate that no device has confirmed. It holds bind, open and close and nothing else, and
// dock_run refuses a record whose port is not whole, so no other way leads here. The program that
// ships does not hold it (eng/mac/build-dockhost.sh checks it).

#ifndef DOCK_CANDIDATE_H
#define DOCK_CANDIDATE_H

#include "client_port.h"

// The names that the record gives, by its IDs. candidate_names.c holds the real ones for the device
// test build. The test programs link names of our own instead, which the stub client exports.
struct dock_candidate_names {
    // The exported functions X1, X2 and X3.
    const char *exports[3];
    // The name N1, by which X1 is asked for the client object.
    const char *object;
};

extern const struct dock_candidate_names dock_candidate_names;

// Where bind puts the exported functions in the client's list of functions.
enum dock_candidate_export {
    DOCK_CANDIDATE_X1,
    DOCK_CANDIDATE_X2,
    DOCK_CANDIDATE_X3,
    DOCK_CANDIDATE_EXPORTS,
};

// - bind finds X1, X2 and X3, and reports each. It calls none. The second and the third round
//   (round.h) use bind and open too, and call X2 and X3 themselves.
// - open asks X1 for the client object, and reports the answer and the failure code.
// - close checks the object and calls C1 once. It is true whatever C1 answers, whose lowest byte it
//   reports, and false when the check refuses the object, and then C1 was not called.
extern const struct dock_client_port dock_candidate_port;

#endif
