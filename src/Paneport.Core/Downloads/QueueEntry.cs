// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// One download in the queue. Every field is guarded by the lock of the queue that owns the entry.
internal sealed class QueueEntry(DownloadRecord record, RateWindow rate)
{
    internal uint AppId => Record.AppId;

    internal DownloadRecord Record { get; set; } = record;

    internal EntryStatus Status { get; set; }

    // The folder's record cannot be read, and this one stands in for it. Only a new record replaces it.
    internal bool IsUnreadable { get; init; }

    // What a stopped download says: why it stopped or failed. Null for none.
    internal string? Note { get; set; }

    internal long Written { get; set; }

    internal long? Total { get; set; }

    // The bytes that the run's check of the files has read back. Each check starts over.
    internal long ReadBack { get; set; }

    internal bool Finishing { get; set; }

    // The number of fetches that wait for Steam.
    internal int Waiters { get; set; }

    // A request is writing the entry's record, so that no run starts on it meanwhile.
    internal bool Reserved { get; set; }

    internal StopKind Stop { get; set; }

    internal DownloadStopReason StopReason { get; set; }

    // The commit has begun, so that nothing cancels the run any more.
    internal bool NoCancel { get; set; }

    internal CancellationTokenSource? Cts { get; set; }

    // Completes when the run has ended and the entry has its new state.
    internal TaskCompletionSource? RunEnded { get; set; }

    internal RateWindow Rate { get; } = rate;
}
