// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The requests that change the queue: add, pause, resume, move, cancel and hold. A request for a
// title is made while the caller holds the title's gate. Each looks at the entry again after it
// has waited for a run to end, so that two requests at once leave the state that the later one
// finds after the earlier one.
internal sealed partial class DownloadQueue
{
    // Puts a new download at the end of its group and saves its record, which creates the folder.
    // False when the title already has an entry, or when isAllowed says no. It is asked while the
    // queue is locked, so a sign-out that came before is seen, and one that comes after finds the entry.
    // The entry of a download whose record cannot be read gives way to the new one.
    internal async Task<bool> AddAsync(DownloadRecord record, CancellationToken cancellationToken, Func<bool>? isAllowed = null)
    {
        QueueEntry entry;
        QueueEntry? unreadable;
        DownloadRecord save;
        lock (_lock)
        {
            unreadable = _entries.Find(e => e.AppId == record.AppId);
            if (unreadable is { IsUnreadable: false } || isAllowed?.Invoke() == false)
            {
                return false;
            }

            if (unreadable is not null)
            {
                _entries.Remove(unreadable);
            }

            record.State = DownloadState.Queued;
            record.Reason = DownloadStopReason.None;
            record.Order = NextOrder(record.StartedByUser);
            record.StartedUtc = _env.Time.GetUtcNow();
            entry = new QueueEntry(record, new RateWindow(_env.Time)) { Status = EntryStatus.Queued, Reserved = true };
            _entries.Add(entry);
            save = record.Clone();
        }

        try
        {
            await new DownloadFolder(_env.Files, _env.Folders.DownloadOf(record.AppId)).SaveRecordAsync(save, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_lock)
            {
                _entries.Remove(entry);
                if (unreadable is not null)
                {
                    _entries.Add(unreadable);
                }
            }

            Raise(ChangeKind.Structure, record.AppId);
            throw;
        }

        if (record.StartedByUser)
        {
            RaiseUserActed();
        }

        Unreserve(entry);
        return true;
    }

    // Stops a queued or active download and keeps what it has written. With relabel, a download
    // that is paused already gets the reason too, as at a sign-out. A commit that has begun cannot be
    // stopped: the call waits for its end, or with waitForCommit false leaves it to finish alone.
    internal async Task PauseAsync(uint appId, DownloadStopReason reason, bool relabel = false, bool waitForCommit = true)
    {
        while (true)
        {
            Task? ended = null;
            DownloadRecord? save = null;
            QueueEntry? kept = null;
            lock (_lock)
            {
                var entry = _entries.Find(e => e.AppId == appId);
                if (entry is null || entry.Status == EntryStatus.Failed || (entry.Status == EntryStatus.Paused && !relabel))
                {
                    return;
                }

                if (entry.Status == EntryStatus.Active)
                {
                    if (!entry.NoCancel)
                    {
                        SetStop(entry, StopKind.Pause, reason);
                    }
                    else if (!waitForCommit)
                    {
                        return;
                    }

                    ended = entry.RunEnded!.Task;
                }
                else
                {
                    // The disk is changed first and the memory after it, so that a save that fails
                    // leaves both as they were. Meanwhile the worker may not take the entry.
                    entry.Reserved = true;
                    save = entry.Record.Clone();
                    save.State = DownloadState.Paused;
                    save.Reason = reason;
                    kept = entry;
                }
            }

            if (save is not null)
            {
                try
                {
                    await SaveAsync(appId, save).ConfigureAwait(false);
                }
                catch
                {
                    Unreserve(kept!);
                    throw;
                }

                lock (_lock)
                {
                    kept!.Status = EntryStatus.Paused;
                    kept.Note = DownloadTexts.ForReason(reason);
                    kept.Record.State = DownloadState.Paused;
                    kept.Record.Reason = reason;
                }

                Unreserve(kept);
                return;
            }

            CancelActive();
            await ended!.ConfigureAwait(false);
        }
    }

    // Puts a paused or failed download back to the end of its group. False when the title has no
    // such download, or only one whose record cannot be read.
    internal async Task<bool> ResumeAsync(uint appId)
    {
        QueueEntry entry;
        DownloadRecord save;
        lock (_lock)
        {
            if (_entries.Find(e => e.AppId == appId) is not { Status: EntryStatus.Paused or EntryStatus.Failed, IsUnreadable: false } found)
            {
                return false;
            }

            // Saved first and applied after it, so that a save that fails leaves memory and disk as
            // they were. Two entries that are resumed at once may get one place; the title's ID
            // then decides.
            entry = found;
            entry.Reserved = true;
            save = entry.Record.Clone();
            save.State = DownloadState.Queued;
            save.Reason = DownloadStopReason.None;
            save.Order = NextOrder(save.StartedByUser);
        }

        try
        {
            await SaveAsync(appId, save).ConfigureAwait(false);
        }
        catch
        {
            Unreserve(entry);
            throw;
        }

        lock (_lock)
        {
            entry.Status = EntryStatus.Queued;
            entry.Note = null;
            entry.Record.State = DownloadState.Queued;
            entry.Record.Reason = DownloadStopReason.None;
            entry.Record.Order = save.Order;
        }

        RaiseUserActed();
        Unreserve(entry);
        return true;
    }

    // Makes a queued download the next one. An active download that it passes goes back to the
    // queue as the second.
    internal async Task MoveToFrontAsync(uint appId)
    {
        QueueEntry entry;
        DownloadRecord save;
        lock (_lock)
        {
            if (_entries.Find(e => e.AppId == appId) is not { Status: EntryStatus.Queued } found)
            {
                return;
            }

            var running = InRunOrder(_entries.Where(static e => e.Status is EntryStatus.Queued or EntryStatus.Active)).ToList();
            if (running[0] == found)
            {
                return;
            }

            entry = found;
            var sameGroup = running.Where(e => e.Record.StartedByUser == entry.Record.StartedByUser).Min(static e => e.Record.Order);
            entry.Reserved = true;
            save = entry.Record.Clone();
            save.Order = sameGroup - 1;
        }

        try
        {
            await SaveAsync(appId, save).ConfigureAwait(false);
        }
        catch
        {
            Unreserve(entry);
            throw;
        }

        bool stopActive;
        lock (_lock)
        {
            // Applied after the save, as for a resume; the download that runs now is the one to pass.
            entry.Record.Order = save.Order;
            var active = _entries.Find(static e => e.Status == EntryStatus.Active);
            stopActive = active is not null && InRunOrder([entry, active]).First() == entry;
        }

        Unreserve(entry);

        if (stopActive)
        {
            await StopActiveAsync(static _ => true, StopKind.Requeue, DownloadStopReason.None).ConfigureAwait(false);
        }
    }

    // Deletes a download with its folder. An active run is stopped first, and a commit that has
    // begun is awaited. An install whose commit began and then failed may have moved its files to the
    // library already, and those go too.
    internal async Task CancelAsync(uint appId)
    {
        while (true)
        {
            Task? ended = null;
            DownloadRecord? committed = null;
            lock (_lock)
            {
                var entry = _entries.Find(e => e.AppId == appId);
                if (entry is { Status: EntryStatus.Active })
                {
                    if (!entry.NoCancel)
                    {
                        SetStop(entry, StopKind.Cancel, DownloadStopReason.None);
                    }

                    ended = entry.RunEnded!.Task;
                }
                else if (entry is not null)
                {
                    _entries.Remove(entry);
                    committed = entry.Record is { Kind: DownloadKind.Install, Phase: DownloadPhase.Committing } ? entry.Record.Clone() : null;
                }
            }

            if (ended is null)
            {
                if (committed is not null && _env.DiscardInstall is { } discard)
                {
                    await discard(committed).ConfigureAwait(false);
                }

                // A download can have thousands of files, and the caller may be the UI thread.
                await Task.Run(() => DeleteQuietly(new DownloadFolder(_env.Files, _env.Folders.DownloadOf(appId)))).ConfigureAwait(false);
                Raise(ChangeKind.Structure, appId);
                return;
            }

            CancelActive();
            await ended.ConfigureAwait(false);
        }
    }

    // Stops the active download, waits until no run is active and then returns a hold. A hold that
    // is cancelled while it waits is given back.
    internal async Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _holdReasons.Add(reason);
        }

        Raise(ChangeKind.Structure, 0);
        try
        {
            while (true)
            {
                Task? ended;
                lock (_lock)
                {
                    var active = _entries.Find(static e => e.Status == EntryStatus.Active);
                    if (active is null)
                    {
                        break;
                    }

                    if (!active.NoCancel)
                    {
                        SetStop(active, StopKind.Requeue, DownloadStopReason.None);
                    }

                    ended = active.RunEnded!.Task;
                }

                CancelActive();
                await ended.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            ReleaseHold(reason);
            throw;
        }

        return new QueueHold(this, reason);
    }

    // Stops the active download when the predicate says so. The task completes when its run has
    // ended; for a commit that has begun, when the commit is done.
    internal Task StopActiveAsync(Func<QueueEntry, bool> matches, StopKind kind, DownloadStopReason reason)
    {
        Task? ended = null;
        lock (_lock)
        {
            var active = _entries.Find(e => e.Status == EntryStatus.Active && matches(e));
            if (active is not null)
            {
                if (!active.NoCancel)
                {
                    SetStop(active, kind, reason);
                }

                ended = active.RunEnded!.Task;
            }
        }

        CancelActive();
        return ended ?? Task.CompletedTask;
    }

    // Must be called with the lock held.
    private long NextOrder(bool startedByUser)
    {
        var group = _entries.Where(e => e.Record.StartedByUser == startedByUser).Select(static e => e.Record.Order).ToList();
        return group.Count == 0 ? 0 : group.Max() + 1;
    }

    private void Unreserve(QueueEntry entry)
    {
        lock (_lock)
        {
            entry.Reserved = false;
        }

        Signal();
        Raise(ChangeKind.Structure, entry.AppId);
    }

    private async Task SaveAsync(uint appId, DownloadRecord record)
    {
        if (_abandoned)
        {
            return;
        }

        await new DownloadFolder(_env.Files, _env.Folders.DownloadOf(appId)).SaveRecordAsync(record, CancellationToken.None).ConfigureAwait(false);
    }
}
