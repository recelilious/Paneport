// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Threading.Channels;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The entries of the download queue, their order and the one worker that runs them
// (docs/design/library-and-downloads.md section 12). One lock guards the state in memory; nothing
// awaits, touches the disk or raises an event while it holds the lock. A request that changes the
// active entry cancels its run and waits for the run's end before it changes the disk, and a
// request for a title is made while the caller holds that title's gate (TitleGates), so that
// requests for one title run one after the other. The requests are in DownloadQueue.Requests.cs.
internal sealed partial class DownloadQueue : IAsyncDisposable
{
    private const string LogSource = nameof(DownloadQueue);
    private const string DirectoryPrefix = "steam-";

    private readonly Lock _lock = new();
    private readonly List<QueueEntry> _entries = [];
    private readonly Dictionary<uint, DownloadTimes> _lastDownloads = [];
    private readonly List<string> _holdReasons = [];
    private readonly List<Task> _stops = [];
    private readonly RunEnvironment _env;
    private readonly ILog _log;
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly CancellationTokenSource _end = new();
    private Task _worker = Task.CompletedTask;
    private TaskCompletionSource _changed = NewSignal();
    private bool _foreground;
    private bool _waitsForWifi;
    private bool _closed;
    private bool _suspended;
    private bool _abandoned;
    private bool _disposed;

    internal DownloadQueue(RunEnvironment env)
    {
        ArgumentNullException.ThrowIfNull(env);
        _env = env;
        _log = env.Log;
    }

    // Raised on any thread after the state changed, never with the lock held.
    internal event Action<ChangeKind, uint>? Changed;

    // Raised when the user starts or resumes a download, before the queue shows the new state. The
    // background task does not ask for a new task after an expiry before this or a return to the
    // foreground (section 13).
    internal event Action? UserActed;

    private void RaiseUserActed() => Guard(() => UserActed?.Invoke(), "The user handler");

    // Called by the worker before it runs an entry: the title and whether the user started it.
    internal Action<uint, bool>? ActiveStarted { get; set; }

    // Called by the worker after a download has finished and its entry is gone.
    internal Func<uint, Task>? FinishedHandler { get; set; }

    // Reads the entries from the folders of the downloads and starts the worker. A folder without a
    // record is deleted, and so is one whose record cannot be used, such as an update of a title that
    // is not installed.
    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        var folders = new List<(uint AppId, DownloadFolder Folder)>();
        if (Directory.Exists(_env.Folders.Downloads))
        {
            foreach (var path in Directory.EnumerateDirectories(_env.Folders.Downloads, DirectoryPrefix + "*"))
            {
                var digits = Path.GetFileName(path)[DirectoryPrefix.Length..];
                if (uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var appId)
                    && appId != 0
                    && Path.GetFileName(path) == DirectoryPrefix + appId.ToString(CultureInfo.InvariantCulture))
                {
                    folders.Add((appId, new DownloadFolder(_env.Files, path)));
                }
            }
        }

        foreach (var (appId, folder) in folders.OrderBy(static item => item.AppId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = await folder.LoadRecordAsync(cancellationToken).ConfigureAwait(false);
            if (record is null && folder.HasRecord)
            {
                // A later build may have written a value that this one does not know, and what was
                // fetched must outlast the way back. It shows as a failed download, so that the player
                // can cancel it or ask for it again, which writes a new record over this one.
                _log.Write(LogLevel.Warning, LogSource, string.Create(CultureInfo.InvariantCulture, $"The record of app {appId}'s download cannot be read; its folder stays."));
                var stand = await StandInAsync(folder, appId, cancellationToken).ConfigureAwait(false);
                lock (_lock)
                {
                    _entries.Add(stand);
                }

                continue;
            }

            if (record is null || !IsUsable(record, appId))
            {
                _log.Write(LogLevel.Warning, LogSource, string.Create(CultureInfo.InvariantCulture, $"The download of app {appId} cannot be read and is deleted."));
                DeleteQuietly(folder);
                continue;
            }

            var entry = new QueueEntry(record, new RateWindow(_env.Time))
            {
                Status = record.State switch
                {
                    DownloadState.Paused => EntryStatus.Paused,
                    DownloadState.Failed => EntryStatus.Failed,
                    _ => EntryStatus.Queued,
                },
                Note = record.State == DownloadState.Queued ? null : DownloadTexts.ForReason(record.Reason),
                Written = record.WrittenBytes,
                Total = record.TotalBytes,
            };
            lock (_lock)
            {
                _entries.Add(entry);
            }
        }

        _env.Steam.StatusChanged += OnSteamChanged;
        _worker = Task.Run(WorkerAsync, CancellationToken.None);
        Raise(ChangeKind.Structure, 0);
    }

    // The entries in the order in which they run, then the paused and the failed ones.
    internal IReadOnlyList<EntryView> Snapshot()
    {
        lock (_lock)
        {
            var steam = _env.Steam.Status;
            var views = new List<EntryView>(_entries.Count);
            foreach (var entry in InRunOrder(_entries.Where(static e => e.Status is EntryStatus.Queued or EntryStatus.Active)))
            {
                views.Add(ViewOf(entry, steam));
            }

            foreach (var entry in _entries.Where(static e => e.Status is EntryStatus.Paused or EntryStatus.Failed).OrderBy(static e => e.Record.Order).ThenBy(static e => e.AppId))
            {
                views.Add(ViewOf(entry, steam));
            }

            return views;
        }
    }

    // The view of one entry, or null when the queue holds none for the title.
    internal EntryView? ViewOf(uint appId)
    {
        lock (_lock)
        {
            return _entries.Find(e => e.AppId == appId) is { } entry ? ViewOf(entry, _env.Steam.Status) : null;
        }
    }

    // The times of the title's download that finished last in this run, or null.
    internal DownloadTimes? LastDownloadOf(uint appId)
    {
        lock (_lock)
        {
            return _lastDownloads.GetValueOrDefault(appId);
        }
    }

    // The reason of the newest hold, or null.
    internal string? HoldReason
    {
        get
        {
            lock (_lock)
            {
                return _holdReasons.Count > 0 ? _holdReasons[^1] : null;
            }
        }
    }

    // Names of the install folders that downloads hold, for the check that no two titles share one.
    internal IReadOnlyList<(uint AppId, string Folder)> Folders()
    {
        lock (_lock)
        {
            return [.. _entries.Select(static e => (e.AppId, e.Record.InstallFolder))];
        }
    }

    // True when an unfinished update of the title is in the queue.
    internal bool HasUpdate(uint appId)
    {
        lock (_lock)
        {
            return _entries.Exists(e => e.AppId == appId && e.Record.Kind == DownloadKind.Update);
        }
    }

    internal void SetForeground(bool isForeground)
    {
        Task? stop = null;
        lock (_lock)
        {
            _foreground = isForeground;
            if (isForeground)
            {
                _suspended = false;
            }
        }

        if (!isForeground)
        {
            // Downloads that the user did not start run only while the app is open.
            stop = StopActiveAsync(static entry => !entry.Record.StartedByUser, StopKind.Requeue, DownloadStopReason.None);
            Track(stop);
        }

        Signal();
        Raise(ChangeKind.Structure, 0);
    }

    // While a sign-out or another account has closed the library's gate, nothing begins that needs the session. What the
    // last account left would otherwise begin with the next logon, before the library has paused it.
    internal void SetClosed(bool closed)
    {
        lock (_lock)
        {
            _closed = closed;
        }

        Signal();
    }

    // While downloads wait for Wi-Fi, nothing is fetched: the active one goes back to the queue with what it has
    // written, and the worker takes only what is left to install. They go on by themselves once the wait ends.
    internal void SetWaitsForWifi(bool waits)
    {
        lock (_lock)
        {
            if (_waitsForWifi == waits)
            {
                return;
            }

            _waitsForWifi = waits;
        }

        StopWhatWaitsForWifi();
        Signal();
        Raise(ChangeKind.Structure, 0);
    }

    // The run fetches again what its check found damaged, so it has not got everything any more.
    internal void FetchAgain(QueueEntry entry)
    {
        Update(entry, ChangeKind.Structure, () =>
        {
            entry.Finishing = false;
            entry.ReadBack = 0;
        });
        StopWhatWaitsForWifi();
    }

    // The system ends the background task: the active download is paused, and when the app is in the
    // background, nothing starts until it is in the foreground again. Waits for the run to end for at most the bound, which a
    // source that ignores its cancellation cannot make longer.
    internal async Task ExpireAsync(TimeSpan bound)
    {
        lock (_lock)
        {
            // Only in the background: in the foreground the next download goes on, and the task
            // that it would ask for is held back by BackgroundContinuation until the user acts.
            _suspended = !_foreground;
        }

        var stop = StopActiveAsync(static _ => true, StopKind.Pause, DownloadStopReason.StoppedBySystem);
        Track(stop);
        using var limit = new CancellationTokenSource();
        var timer = Task.Delay(bound, _env.Time, limit.Token);
        await Task.WhenAny(stop, timer).ConfigureAwait(false);
        await limit.CancelAsync().ConfigureAwait(false);
        Raise(ChangeKind.Structure, 0);
    }

    // Completes when no entry that is in its commit phase is queued or running. A start of the app
    // finishes an install that was stopped (section 10).
    internal async Task WhenCommitsDoneAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                if (!_entries.Exists(static e => e.Record.Phase == DownloadPhase.Committing && e.Status is EntryStatus.Queued or EntryStatus.Active))
                {
                    return;
                }

                changed = _changed.Task;
            }

            await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Stops everything and leaves the disk resumable: an active download goes back to the queue on
    // disk, and a commit that has begun is finished first.
    public async ValueTask DisposeAsync()
    {
        List<Task> ended;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ended = [];
            foreach (var entry in _entries.Where(static e => e.Status == EntryStatus.Active))
            {
                SetStop(entry, StopKind.Dispose, DownloadStopReason.None);
                ended.Add(entry.RunEnded!.Task);
            }
        }

        CancelActive();
        await Task.WhenAll(ended).ConfigureAwait(false);
        await _end.CancelAsync().ConfigureAwait(false);
        _env.Steam.StatusChanged -= OnSteamChanged;
        await _worker.ConfigureAwait(false);
        Task[] pending;
        lock (_lock)
        {
            pending = [.. _stops];
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
        _end.Dispose();
    }

    // Drops the queue as a killed app would: nothing is saved or raised from now on, and the runs
    // are told to end. Returns when the worker has ended, which closes the files of the runs.
    internal async Task AbandonAsync()
    {
        lock (_lock)
        {
            _abandoned = true;
            _disposed = true;
            foreach (var entry in _entries.Where(static e => e.Status == EntryStatus.Active))
            {
                SetStop(entry, StopKind.Dispose, DownloadStopReason.None);
            }
        }

        CancelActive();
        await _end.CancelAsync().ConfigureAwait(false);
        _env.Steam.StatusChanged -= OnSteamChanged;
        await _worker.ConfigureAwait(false);
    }

    // Writes into an entry under the lock and then lets the queue publish.
    internal void Update(QueueEntry entry, ChangeKind kind, Action change)
    {
        lock (_lock)
        {
            change();
        }

        Raise(kind, entry.AppId);
    }

    // Claims the commit for the entry, unless a stop was requested before.
    internal bool TryBeginCommit(QueueEntry entry)
    {
        lock (_lock)
        {
            if (entry.Stop != StopKind.None)
            {
                return false;
            }

            entry.NoCancel = true;
            return true;
        }
    }

    internal void ReleaseHold(string reason)
    {
        lock (_lock)
        {
            _holdReasons.Remove(reason);
        }

        Signal();
        Raise(ChangeKind.Structure, 0);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static IEnumerable<QueueEntry> InRunOrder(IEnumerable<QueueEntry> entries) =>
        entries.OrderByDescending(static e => e.Record.StartedByUser).ThenBy(static e => e.Record.Order).ThenBy(static e => e.AppId);

    private bool IsUsable(DownloadRecord record, uint appId) =>
        record.AppId == appId
        && InstallPath.IsFolderName(record.InstallFolder)
        && record.Depots.Count > 0
        && !string.IsNullOrWhiteSpace(record.Name)
        && (record.Kind != DownloadKind.Update || _env.InstalledOf(appId) is not null);

    // The entry of a download whose record cannot be read. What it holds is only to be shown: nothing
    // runs on it or saves it.
    private async Task<QueueEntry> StandInAsync(DownloadFolder folder, uint appId, CancellationToken cancellationToken)
    {
        var installed = _env.InstalledOf(appId);
        var name = installed?.Name ?? await folder.LoadNameAsync(cancellationToken).ConfigureAwait(false);
        var record = new DownloadRecord
        {
            AppId = appId,
            Name = string.IsNullOrWhiteSpace(name) ? LibraryTexts.SteamApp(appId) : name,
            InstallFolder = installed?.InstallFolder ?? string.Empty,
            Kind = installed is null ? DownloadKind.Install : DownloadKind.Update,
            StartedByUser = true,
            State = DownloadState.Failed,
            Reason = DownloadStopReason.Other,
        };
        return new QueueEntry(record, new RateWindow(_env.Time))
        {
            Status = EntryStatus.Failed,
            Note = DownloadTexts.ForReason(record.Reason),
            IsUnreadable = true,
        };
    }

    private void DeleteQuietly(DownloadFolder folder)
    {
        try
        {
            folder.Delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Deleting a download failed with {exception.GetType().Name}.");
        }
    }

    // Must be called with the lock held.
    private EntryView ViewOf(QueueEntry entry, SteamSessionStatus steam)
    {
        var waitsFor = WaitOf(entry, steam);
        return new(
            entry.AppId,
            entry.Record.Name,
            entry.Status,
            entry.Record.Kind == DownloadKind.Update,
            entry.Record.StartedByUser,
            entry.Record.Phase,
            entry.Written,
            entry.Total,
            entry.ReadBack,
            entry.Status == EntryStatus.Active ? entry.Rate.PerSecond() : 0,
            NoteOf(entry, waitsFor),
            entry.Finishing,
            entry.Record.Depots.Sum(static depot => (long)Math.Min(depot.Size, long.MaxValue / 64)),
            entry.Waiters,
            waitsFor,
            entry.IsUnreadable);
    }

    // A run that has everything only reads it back and installs it, which needs no network. Called without the lock.
    private void StopWhatWaitsForWifi()
    {
        bool waits;
        lock (_lock)
        {
            waits = _waitsForWifi;
        }

        if (waits)
        {
            Track(StopActiveAsync(static entry => !entry.Finishing, StopKind.Requeue, DownloadStopReason.None));
        }
    }

    // Must be called with the lock held. What the session lacks for the entry: one that runs fetches what Steam granted
    // it before, until a fetch waits. A commit needs nothing of Steam, and a hold is the nearer reason. A sign-in stands
    // before Wi-Fi, because only the player brings it, and Wi-Fi before a connection, which comes with it.
    private DownloadWait WaitOf(QueueEntry entry, SteamSessionStatus steam)
    {
        var waits = entry.Status switch
        {
            EntryStatus.Active => entry.Waiters > 0,
            EntryStatus.Queued => _holdReasons.Count == 0 && entry.Record.Phase != DownloadPhase.Committing,
            _ => false,
        };
        return !waits ? DownloadWait.None
            : steam.NeedsSignIn ? DownloadWait.SignIn
            : _waitsForWifi ? DownloadWait.Wifi
            : steam.State == SteamSessionState.LoggedOn ? DownloadWait.None
            : steam.IsAtRest ? DownloadWait.NewTry
            : DownloadWait.Connection;
    }

    // Must be called with the lock held.
    private string? NoteOf(QueueEntry entry, DownloadWait waitsFor) => entry.Status switch
    {
        _ when waitsFor != DownloadWait.None => DownloadTexts.WaitingFor(waitsFor),

        // The session is logged on, and Steam's servers do not answer.
        EntryStatus.Active => entry.Waiters > 0 ? DownloadTexts.WaitingForSteam : null,
        EntryStatus.Queued when _holdReasons.Count > 0 => _holdReasons[^1],
        EntryStatus.Queued => !entry.Record.StartedByUser && !_foreground && entry.Record.Phase != DownloadPhase.Committing
            ? DownloadTexts.WaitingForTheApp
            : null,
        _ => entry.Note,
    };

    private void OnSteamChanged(object? sender, EventArgs e)
    {
        Signal();
        Raise(ChangeKind.Structure, 0);
    }

    private void Signal() => _wake.Writer.TryWrite(true);

    private void Raise(ChangeKind kind, uint appId)
    {
        TaskCompletionSource old;
        bool abandoned;
        lock (_lock)
        {
            abandoned = _abandoned;
            old = _changed;
            if (kind == ChangeKind.Structure)
            {
                _changed = NewSignal();
            }
        }

        if (abandoned)
        {
            return;
        }

        if (kind == ChangeKind.Structure)
        {
            old.TrySetResult();
        }

        Guard(() => Changed?.Invoke(kind, appId), "A listener");
    }

    // Runs what is not the queue's own. An exception there must not end the worker or a run.
    private void Guard(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, $"{what} of the download queue failed with {exception.GetType().Name}.");
        }
    }

    private void Track(Task task)
    {
        lock (_lock)
        {
            _stops.RemoveAll(static t => t.IsCompleted);
            _stops.Add(task);
        }
    }

    // Must be called with the lock held. The first stop wins, except that a cancel overrides.
    private static void SetStop(QueueEntry entry, StopKind kind, DownloadStopReason reason)
    {
        if (entry.Stop == StopKind.None || (kind == StopKind.Cancel && entry.Stop != StopKind.Dispose))
        {
            entry.Stop = kind;
            entry.StopReason = reason;
        }
    }

    // Cancels the runs of the entries that were told to stop. Called without the lock.
    private void CancelActive()
    {
        List<CancellationTokenSource> sources;
        lock (_lock)
        {
            sources = [.. _entries.Where(static e => e.Status == EntryStatus.Active && e.Stop != StopKind.None && !e.NoCancel && e.Cts is not null).Select(static e => e.Cts!)];
        }

        foreach (var source in sources)
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The run ended and its source is gone: there is nothing left to cancel.
            }
        }
    }
}
