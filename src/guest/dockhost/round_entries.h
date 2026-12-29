// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Every function of an object of the client's library that the second round calls, and every event
// that it knows, by the IDs of the interface record (docs/design/dock-interfaces.md). The round has
// no other way to a function of an object. The third round calls these too, and beside them those
// of account_entries.h. A test compares both lists with the record: each value is the one of its
// entry, no position of the record's section 14.5 is here, and the functions are the ones that its
// step T4 names (tests/Paneport.Core.Tests/Dock/DockRoundEntriesTests.cs). It reads the lines below
// as they stand, so each keeps its form.

#ifndef DOCK_ROUND_ENTRIES_H
#define DOCK_ROUND_ENTRIES_H

// ENTRY(ID, interface, position), with the interface that the ID's letter names.
// clang-format off
#define DOCK_ROUND_ENTRIES(ENTRY) \
    ENTRY(C1, CLIENT, 49) \
    ENTRY(C2, CLIENT, 2) \
    ENTRY(C3, CLIENT, 8) \
    ENTRY(C4, CLIENT, 14) \
    ENTRY(C5, CLIENT, 17) \
    ENTRY(C6, CLIENT, 24) \
    ENTRY(C7, CLIENT, 43) \
    ENTRY(C9, CLIENT, 19) \
    ENTRY(C10, CLIENT, 7) \
    ENTRY(C11, CLIENT, 12) \
    ENTRY(C12, CLIENT, 6) \
    ENTRY(C13, CLIENT, 1) \
    ENTRY(H4, UTILITIES, 0) \
    ENTRY(H5, UTILITIES, 33) \
    ENTRY(U3, USER, 4) \
    ENTRY(U4, USER, 5) \
    ENTRY(U5, USER, 6) \
    ENTRY(U15, USER, 92) \
    ENTRY(U16, USER, 131) \
    ENTRY(U20, USER, 74) \
    ENTRY(U21, USER, 172) \
    ENTRY(U22, USER, 173) \
    ENTRY(A2, APP_MANAGER, 75) \
    ENTRY(A3, APP_MANAGER, 76)

// EVENT(ID, number, size, other size): the two sizes differ where the record names two.
#define DOCK_ROUND_EVENTS(EVENT) \
    EVENT(E1, 101, 0, 0) \
    EVENT(E2, 102, 8, 8) \
    EVENT(E3, 103, 4, 4) \
    EVENT(E4, 703, 16, 16) \
    EVENT(E5, 1020087, 10, 10) \
    EVENT(E6, 1020094, 264, 264) \
    EVENT(E7, 1270006, 16, 16) \
    EVENT(E8, 1270010, 12, 12) \
    EVENT(E9, 1270027, 524, 528) \
    EVENT(E10, 1020030, 20, 20) \
    EVENT(E11, 1020078, 12, 12) \
    EVENT(E12, 1280025, 4, 4) \
    EVENT(E13, 1280031, 4, 4) \
    EVENT(E14, 1080003, 84, 88)
// clang-format on

#endif
