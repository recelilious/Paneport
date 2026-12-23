// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// What a run of the memory page does (docs/design/memory.md section 11).
internal enum MemoryRunKind
{
    // Writes fresh memory at a set rate until iOS closes the app.
    FillUntilClosed,

    // Writes up to 90 % of the limit, frees the memory and goes on reading for five minutes.
    FillAndFree,

    // Writes nothing and reads while a game runs, until the tester stops it.
    Watch,

    // Reads while the memory tier's canary writes 512 MiB through the tier's file.
    TierCanary,
}
