// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// What one run tells the queue: it writes into the entry under the queue's lock and then lets the
// queue publish. Nothing here waits.
internal sealed class EntrySink(DownloadQueue queue, QueueEntry entry) : IRunSink
{
    public void Total(long bytes) => queue.Update(entry, ChangeKind.Structure, () => entry.Total = bytes);

    public void Written(Func<long> bytes) => queue.Update(entry, ChangeKind.Progress, () => entry.Written = bytes());

    public void Fetched(long bytes) => queue.Update(entry, ChangeKind.Progress, () => entry.Rate.Add(bytes));

    public void Waiting(int change) => queue.Update(entry, ChangeKind.Structure, () => entry.Waiters = Math.Max(0, entry.Waiters + change));

    public void Finishing() => queue.Update(entry, ChangeKind.Structure, () => entry.Finishing = true);

    public void ReadBack(long bytes) => queue.Update(entry, ChangeKind.Progress, () => entry.ReadBack = bytes);

    public void FetchingAgain() => queue.FetchAgain(entry);

    public bool TryBeginCommit() => queue.TryBeginCommit(entry);

    public void RecordChanged(DownloadRecord record) => queue.Update(entry, ChangeKind.Structure, () =>
    {
        entry.Record.Depots = record.Depots;
        entry.Record.BuildId = record.BuildId;
        entry.Record.SteamFacts = record.SteamFacts;
        entry.Record.Phase = record.Phase;
    });
}
