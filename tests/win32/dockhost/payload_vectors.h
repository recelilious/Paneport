// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The payloads that both sides of the token's way test: the C# test that builds them
// (tests/Paneport.Steam.Tests/DockSteamHandoffTests.cs, which reads this file) and dockhost_unit.c,
// which takes them apart. All names and tokens are made up.
//
// LIMITS(name, payload) are the longest name and the longest whole payload, in bytes. Each side
// checks its own constants against them, so that neither can change alone. PAYLOAD(what, name,
// token, bytes) is one that the app builds from the name and the token, and DAMAGED(what, bytes)
// one that dockhost.exe refuses. The bytes are hexadecimal digits, each entry is on a line of its
// own, and no text holds an escape but \xNN.

LIMITS(256, 16384)

PAYLOAD("a name and a token", "player_1", "a.b-c", "0800000005000000706c617965725f3100612e622d6300")
PAYLOAD("the shortest texts", "a", "b", "010000000100000061006200")
PAYLOAD("a name outside ASCII", "sp\xc3\xafler\xe2\x82\xac", "tok",
        "0a000000030000007370c3af6c6572e282ac00746f6b00")

DAMAGED("no bytes", "")
DAMAGED("the lengths alone", "0100000001000000")
DAMAGED("no name", "0000000001000000006200")
DAMAGED("no token", "0100000000000000610000")
DAMAGED("both empty", "00000000000000000000")
DAMAGED("one byte too many", "01000000010000006100620000")
DAMAGED("one byte too few", "0100000001000000610062")
DAMAGED("a name that is longer than it says", "01000000020000006162006200")
DAMAGED("a token that is longer than it says", "02000000010000006100626200")
DAMAGED("a zero inside the name", "0300000001000000610063006200")
DAMAGED("a zero inside the token", "0100000003000000610062006300")
DAMAGED("no zero after the name", "010000000100000061616200")
DAMAGED("no zero after the token", "010000000100000061006262")
DAMAGED("lengths whose sum overflows 32 bits", "ffffffff0300000061006200")
DAMAGED("lengths in the other byte order", "000000010000000161006200")
DAMAGED("a token without the form", "612e622d632e642d652e66")
