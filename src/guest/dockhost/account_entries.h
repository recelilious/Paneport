// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Every function of an object of the client's library that the third round (third_round.h) calls
// beyond those of round_entries.h, by the IDs of the interface record
// (docs/design/dock-interfaces.md sections 8, 9 and 11 to 13). An account and its token are in the
// process when these are called. Together with round_entries.h this is all that the round can call:
// round.c looks a position up in these two tables and has no other way to a function of an object.
//
// U2 stands at 1 and U19 at 3, on both sides of a position that makes a saved sign-in worthless,
// and U1 at 56 between two more that must never be called (section 14.5 of the record). A test
// compares each line with the record, in both directions, and refuses those positions
// (tests/Paneport.Core.Tests/Dock/DockRoundEntriesTests.cs). It reads the lines below as they
// stand, so each keeps its form. Never change a number here without the record.

#ifndef DOCK_ACCOUNT_ENTRIES_H
#define DOCK_ACCOUNT_ENTRIES_H

// ENTRY(ID, interface, position), with the interface that the ID's letter names. In their order:
// takes the token and the name; starts the sign-in; whether it still tries; whether terms have to
// be accepted; whether the account has an app; which apps it has; signs off; the state of an app;
// whether downloads are on; one value of an app's information.
// clang-format off
#define DOCK_ACCOUNT_ENTRIES(ENTRY) \
    ENTRY(U1, USER, 56) \
    ENTRY(U2, USER, 1) \
    ENTRY(U6, USER, 9) \
    ENTRY(U7, USER, 137) \
    ENTRY(U10, USER, 181) \
    ENTRY(U11, USER, 182) \
    ENTRY(U19, USER, 3) \
    ENTRY(A1, APP_MANAGER, 71) \
    ENTRY(A13, APP_MANAGER, 40) \
    ENTRY(I2, APP_INFO, 0)
// clang-format on

#endif
