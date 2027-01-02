// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The worker of the queue: it takes one entry at a time, runs it and gives the entry the state that
// the end of the run and the stop that was asked for decide.
internal sealed partial class DownloadQueue
{
    private async Task WorkerAsync()
    {
        var token = _end.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                QueueEntry? entry;
                lock (_lock)
                {
                    entry = PickNext();
                    if (entry is not null)
                    {
                        Claim(entry);
                    }
                }

                if (entry is null)
                {
                    await _wake.Reader.WaitToReadAsync(token).ConfigureAwait(false);
                    _wake.Reader.TryRead(out _);
                    continue;
                }

                Raise(ChangeKind.Structure, entry.AppId);
                Guard(() => ActiveStarted?.Invoke(entry.AppId, entry.Record.StartedByUser), "The start handler");
                await RunEntryAsync(entry).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The queue ends.
        }
    }

    // Must be called with the lock held. The first entry that may run: the user's before the
    // others, a commit without a connection, without Wi-Fi, with the gate closed or in the background,
    // and the others only in the foreground.
    private QueueEntry? PickNext()
    {
        if (_disposed || _suspended || _holdReasons.Count > 0)
        {
            return null;
        }

        var mayFetch = !_closed && !_waitsForWifi && _env.Steam.Status.State == SteamSessionState.LoggedOn;
        foreach (var entry in InRunOrder(_entries.Where(static e => e.Status == EntryStatus.Queued && !e.Reserved)))
        {
            if (entry.Record.Phase != DownloadPhase.Committing && !mayFetch)
            {
                continue;
            }

            // A commit needs no network and is not a download that the user would see, so it may
            // finish in the background too.
            if (!entry.Record.StartedByUser && !_foreground && entry.Record.Phase != DownloadPhase.Committing)
            {
                continue;
            }

            return entry;
        }

        return null;
    }

    // Must be called with the lock held.
    private static void Claim(QueueEntry entry)
    {
        entry.Status = EntryStatus.Active;
        entry.Cts = new CancellationTokenSource();
        entry.RunEnded = NewSignal();
        entry.Stop = StopKind.None;
        entry.StopReason = DownloadStopReason.None;
        entry.NoCancel = false;
        entry.Finishing = false;
        entry.ReadBack = 0;
        entry.Waiters = 0;
        entry.Note = null;
        entry.Rate.Reset();
    }

    private async Task RunEntryAsync(QueueEntry entry)
    {
        DownloadOutcome? outcome = null;
        DownloadRecord record;
        CancellationToken token;
        lock (_lock)
        {
            record = entry.Record.Clone();
            token = entry.Cts!.Token;
        }

        try
        {
            outcome = await new DownloadRun(_env, record, new EntrySink(this, entry)).RunAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped; the stop that was asked for says what the entry becomes. A cancellation that
            // no stop caused, such as a source that lets a timeout escape, is a failure and must not
            // send the entry back to the queue to start again at once.
            bool stopped;
            lock (_lock)
            {
                stopped = entry.Stop != StopKind.None || token.IsCancellationRequested || _disposed;
            }

            if (!stopped)
            {
                _log.Write(LogLevel.Error, LogSource, string.Create(CultureInfo.InvariantCulture, $"The download of app {entry.AppId} was cancelled by nobody."));
                outcome = DownloadOutcome.Failed(DownloadStopReason.Other, DownloadTexts.Other);
            }
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, string.Create(CultureInfo.InvariantCulture, $"The download of app {entry.AppId} ended with {exception.GetType().Name}."));
            outcome = DownloadOutcome.Failed(DownloadStopReason.Other, DownloadTexts.Other);
        }

        await EndRunAsync(entry, outcome).ConfigureAwait(false);
    }

    private async Task EndRunAsync(QueueEntry entry, DownloadOutcome? outcome)
    {
        // What the entry becomes. It keeps its place as the active entry until the disk has the
        // new state, so that a request that comes meanwhile waits for the end and then sees it.
        EntryStatus? status = null;
        var note = (string?)null;
        var reason = DownloadStopReason.None;
        DownloadRecord? save = null;
        var delete = false;
        var finished = false;
        bool abandoned;
        lock (_lock)
        {
            abandoned = _abandoned;
            if (outcome is { Succeeded: true })
            {
                finished = true;
            }
            else if (entry.Stop == StopKind.Cancel)
            {
                delete = true;
            }
            else if (outcome is { Succeeded: false })
            {
                (status, note, reason) = (EntryStatus.Failed, outcome.Message, outcome.Reason);
            }
            else if (entry.Stop == StopKind.Pause)
            {
                (status, note, reason) = (EntryStatus.Paused, DownloadTexts.ForReason(entry.StopReason), entry.StopReason);
            }
            else
            {
                // Back to the queue; for a stop at dispose, as it was on the disk.
                status = EntryStatus.Queued;
            }

            if (status is { } stopped)
            {
                entry.Record.WrittenBytes = entry.Total is { } total ? Math.Clamp(entry.Written, 0, total) : 0;
                entry.Record.TotalBytes = entry.Total;
                save = entry.Record.Clone();
                save.State = stopped switch
                {
                    EntryStatus.Failed => DownloadState.Failed,
                    EntryStatus.Paused => DownloadState.Paused,
                    _ => DownloadState.Queued,
                };
                save.Reason = reason;
            }
        }

        if (!abandoned)
        {
            await FinishEntryAsync(entry, save, delete).ConfigureAwait(false);
        }

        TaskCompletionSource? ended;
        CancellationTokenSource? source;
        lock (_lock)
        {
            if (finished || delete)
            {
                _entries.Remove(entry);

                // A clock that was set back meanwhile gives no time.
                if (finished && entry.Record.StartedUtc is { } started && _env.Time.GetUtcNow() is var now && now >= started)
                {
                    _lastDownloads[entry.AppId] = new DownloadTimes(started, now);
                }
            }
            else if (status is { } next)
            {
                entry.Status = next;
                entry.Note = note;
                if (save is not null)
                {
                    entry.Record.State = save.State;
                    entry.Record.Reason = save.Reason;
                }
            }

            entry.Finishing = false;
            entry.Waiters = 0;
            entry.NoCancel = false;
            entry.Rate.Reset();
            ended = entry.RunEnded;
            source = entry.Cts;
            entry.Cts = null;
        }

        source?.Dispose();

        // The new state is published before a request that waited for the end goes on, so that its
        // caller finds it.
        if (!abandoned)
        {
            Raise(ChangeKind.Structure, entry.AppId);
        }

        ended?.TrySetResult();
        Signal();
        if (!abandoned)
        {
            if (finished && FinishedHandler is { } handler)
            {
                try
                {
                    await handler(entry.AppId).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    _log.Write(LogLevel.Error, LogSource, $"The end handler of the download queue failed with {exception.GetType().Name}.");
                }
            }
        }
    }

    // Saves the record or deletes the folder, as the end of the run asks. A disk error is logged
    // and leaves the state in memory as it is.
    private async Task FinishEntryAsync(QueueEntry entry, DownloadRecord? save, bool delete)
    {
        var folder = new DownloadFolder(_env.Files, _env.Folders.DownloadOf(entry.AppId));
        try
        {
            if (save is not null)
            {
                await folder.SaveRecordAsync(save, CancellationToken.None).ConfigureAwait(false);
            }

            if (delete)
            {
                folder.Delete();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Saving a download failed with {exception.GetType().Name}.");
        }
    }
}
