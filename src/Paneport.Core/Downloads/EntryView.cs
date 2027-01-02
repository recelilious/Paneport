// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Downloads;

// What the library needs to know of one entry, copied so that nothing changes under it.
internal sealed record EntryView(
    uint AppId,
    string Name,
    EntryStatus Status,
    bool IsUpdate,
    bool StartedByUser,
    DownloadPhase Phase,
    long Written,
    long? Total,
    long ReadBack,
    long BytesPerSecond,
    string? Note,
    bool Finishing,
    long DepotBytes,
    int Waiters,
    DownloadWait WaitsFor,
    bool IsUnreadable = false);
