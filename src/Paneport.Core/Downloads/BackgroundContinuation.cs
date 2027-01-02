// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// Drives the system's background task (section 13). When a download that the user started becomes
// active while the app is in the foreground and no task exists, or the app comes to the foreground
// while such a download runs without a task, it asks for one; the task then
// covers all downloads of the user that follow and ends when none is left to run, also while the
// queue is held: a game that holds it counts on iOS suspending the app in the background, which an
// open task prevents. Progress goes to
// the system at most once a second, and counts each byte twice: when it is written and when it is read
// back before the commit. When the system ends the task, the active download is paused,
// nothing starts until the app is in the foreground again, and the task is finished within two
// seconds, whatever a fetch does. An expiry in the foreground pauses the active download only: the
// next one goes on, but asks for no new task until the user starts or resumes a download or the
// app comes to the foreground again.
internal sealed class BackgroundContinuation : IAsyncDisposable
{
    private static readonly TimeSpan s_expiryBound = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan s_reportInterval = TimeSpan.FromSeconds(1);

    private readonly IBackgroundDownloadTask? _task;
    private readonly DownloadQueue _queue;
    private readonly ILog _log;
    private readonly Action _stateChanged;
    private readonly ProgressThrottle _throttle;
    private readonly Lock _lock = new();
    private readonly HashSet<uint> _tracked = [];
    private readonly Dictionary<uint, (long Written, long ReadBack, long Total)> _last = [];
    private readonly Func<IReadOnlyList<EntryView>> _snapshot;
    private Task _expiry = Task.CompletedTask;
    private bool _foreground;
    private bool _active;
    private bool _asking;
    private bool _heldBack;
    private bool _keptRunning;
    private object _request = new();
    private long _doneWritten;
    private long _doneTotal;
    private long _doneReadBack;
    private long _completed;
    private long _all;
    private string _title = string.Empty;
    private string _subtitle = string.Empty;

    internal BackgroundContinuation(
        IBackgroundDownloadTask? task,
        DownloadQueue queue,
        TimeProvider time,
        ILog log,
        Action stateChanged,
        Func<IReadOnlyList<EntryView>>? snapshot = null)
    {
        _task = task;
        _queue = queue;
        _snapshot = snapshot ?? queue.Snapshot;
        queue.UserActed += OnUserActed;
        _log = log;
        _stateChanged = stateChanged;
        _throttle = new ProgressThrottle(time, s_reportInterval, Report);
    }

    // Whether downloads go on after the user leaves the app: null until the system was asked.
    internal bool? RunsInBackground { get; private set; }

    // Whether the task has run without a break since the app last entered the background, so that iOS
    // did not suspend the app and its connections meanwhile.
    internal bool KeptRunning
    {
        get
        {
            lock (_lock)
            {
                return _keptRunning;
            }
        }
    }

    // True while the calling thread holds the lock that orders the snapshots; for the tests.
    internal bool HoldsLock => _lock.IsHeldByCurrentThread;

    internal void SetForeground(bool isForeground)
    {
        lock (_lock)
        {
            _foreground = isForeground;
            if (isForeground)
            {
                _heldBack = false;
            }
            else
            {
                _keptRunning = _active && !_asking && _task is { IsRunning: true };
            }
        }

        if (isForeground && _task is not null
            && _queue.Snapshot().FirstOrDefault(static view => view.Status == EntryStatus.Active) is { } active)
        {
            OnActive(active.AppId, active.StartedByUser);
        }
    }

    // A download became the active one. Only one that the user started asks for the task.
    internal void OnActive(uint appId, bool startedByUser)
    {
        // A commit can still run while the queue is held, but nothing follows it.
        if (_task is null || !startedByUser || _queue.HoldReason is not null)
        {
            return;
        }

        // The worker and the foreground event can come at once; only one of them asks.
        var request = new object();
        lock (_lock)
        {
            if (!_foreground || _active || _asking || _heldBack)
            {
                return;
            }

            // The task counts as begun from now, so that an expiry inside TryBegin is not lost;
            // nothing is reported before TryBegin has answered.
            _asking = true;
            _active = true;
            _request = request;
        }

        var name = _queue.ViewOf(appId)?.Name ?? string.Empty;
        bool accepted;
        try
        {
            accepted = _task.TryBegin(request, name, "0%", () => OnExpired(request));
        }
        catch
        {
            lock (_lock)
            {
                _asking = false;
                _active = false;
            }

            throw;
        }

        bool expiredAtOnce;
        lock (_lock)
        {
            _asking = false;
            RunsInBackground = accepted;

            // The system may end the task before it has answered; OnExpired has finished it then.
            expiredAtOnce = accepted && !_active;
            if (accepted && _active)
            {
                _tracked.Clear();
                _last.Clear();
                _doneWritten = 0;
                _doneTotal = 0;
                _doneReadBack = 0;
            }
            else
            {
                _active = false;
            }
        }

        _log.Write(LogLevel.Information, nameof(BackgroundContinuation), accepted ? "The system accepted the background task." : "The system refused the background task.");
        _stateChanged();
        if (accepted && !expiredAtOnce)
        {
            OnQueueChanged();
        }
    }

    // The queue changed: follow the user's downloads, report, and end the task when none is left.
    internal void OnQueueChanged()
    {
        if (_task is null)
        {
            return;
        }

        bool? finish = null;
        object request;
        lock (_lock)
        {
            request = _request;
            if (!_active || _asking)
            {
                return;
            }

            // The snapshot is taken here, so that snapshots are applied in the order they were
            // taken. The queue never calls this class with its own lock held, so the order of the
            // two locks is always this one first.
            var views = _snapshot();
            finish = Follow(views, _queue.HoldReason is not null);
            if (finish is not null)
            {
                _active = false;
                _keptRunning = false;
            }
        }

        if (finish is { } succeeded)
        {
            FinishQuietly(request, succeeded);
        }
        else
        {
            _throttle.Request();
        }
    }

    // The user started or resumed a download: a new task may be asked for again.
    private void OnUserActed()
    {
        lock (_lock)
        {
            _heldBack = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _throttle.Dispose();
        await _expiry.ConfigureAwait(false);
        bool finish;
        object request;
        lock (_lock)
        {
            finish = _active;
            request = _request;
            _active = false;
            _keptRunning = false;
        }

        if (finish)
        {
            FinishQuietly(request, false);
        }
    }

    // Tells the system that the task has ended. A failure of the platform is logged by type and goes
    // no further: it must not stop an expiry or a dispose half way.
    private void FinishQuietly(object request, bool succeeded)
    {
        try
        {
            _task?.Finish(request, succeeded);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, nameof(BackgroundContinuation), $"Finishing the background task failed with {exception.GetType().Name}.");
        }
    }

    // Must be called with the lock held. Updates what the task covers and the text to report;
    // returns whether the task ends, and how: true when the last downloads finished, false when
    // the ones that are left wait for the user, or for whoever holds the queue.
    private bool? Follow(IReadOnlyList<EntryView> views, bool isHeld)
    {
        var present = new HashSet<uint>();
        foreach (var view in views.Where(static v => v.StartedByUser))
        {
            present.Add(view.AppId);
            _tracked.Add(view.AppId);
            _last[view.AppId] = (view.Written, view.ReadBack, view.Total ?? 0);
        }

        foreach (var id in _tracked.Where(id => !present.Contains(id)).ToList())
        {
            _doneWritten += _last[id].Written;
            _doneTotal += _last[id].Total;
            _doneReadBack += _last[id].ReadBack;
            _tracked.Remove(id);
            _last.Remove(id);
        }

        var running = views.Where(static v => v.StartedByUser && v.Status is EntryStatus.Queued or EntryStatus.Active).ToList();
        var written = _doneWritten + _last.Values.Sum(static v => v.Written);
        var total = _doneTotal + _last.Values.Sum(static v => v.Total);
        var percent = total > 0 ? (int)Math.Clamp(written * 100 / total, 0, 100) : 0;
        var current = running.Find(static v => v.Status == EntryStatus.Active) ?? running.FirstOrDefault();
        _title = current?.Name ?? _title;

        // A number that stands still says nothing, so what it waits for stands in its place.
        _subtitle = current is { WaitsFor: not DownloadWait.None and var waitsFor } ? DownloadTexts.WaitingFor(waitsFor)
            : running.Count > 1 ? DownloadTexts.MoreWaiting(percent, running.Count - 1)
            : string.Create(CultureInfo.InvariantCulture, $"{percent}%");

        // The system may end a task whose progress stands still, so the read-back before the commit
        // counts too; the percentage in the text stays that of the bytes written.
        _completed = written + _doneReadBack + _last.Values.Sum(static v => v.ReadBack);
        _all = 2 * total;

        // While the queue is held only a commit that has begun goes on; the waiting ones do not count.
        var goesOn = isHeld ? running.Exists(static v => v.Status == EntryStatus.Active) : running.Count > 0;
        return goesOn ? null : _tracked.Count == 0;
    }

    private void Report()
    {
        long completed;
        long total;
        string title;
        string subtitle;
        lock (_lock)
        {
            if (!_active || _asking)
            {
                return;
            }

            (completed, total, title, subtitle) = (_completed, _all, _title, _subtitle);
        }

        _task?.Report(completed, total, title, subtitle);
    }

    // Pauses the active download and ends the task, whatever goes wrong on the way: the end of the
    // task is the one thing that must happen.
    private async Task ExpireAsync(object request)
    {
        try
        {
            await _queue.ExpireAsync(s_expiryBound).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, nameof(BackgroundContinuation), $"Pausing the download at the expiry failed with {exception.GetType().Name}.");
        }
        finally
        {
            FinishQuietly(request, false);
        }
    }

    private void OnExpired(object request)
    {
        lock (_lock)
        {
            if (!_active || !ReferenceEquals(_request, request))
            {
                return;
            }

            _active = false;
            _keptRunning = false;
            _heldBack = _foreground;
            _expiry = Task.Run(() => ExpireAsync(request));
        }
    }
}
