// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// Drives the system's background task (section 13). When a download that the user started becomes
// active while the app is in the foreground and no task exists, or the app comes to the foreground
// while such a download runs without a task, it asks for one; the task then
// covers all downloads of the user that follow and ends when none is left to run. Progress goes to
// the system at most once a second. When the system ends the task, the active download is paused,
// nothing starts until the app is in the foreground again, and the task is finished within two
// seconds, whatever a fetch does.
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
    private readonly Dictionary<uint, (long Written, long Total)> _last = [];
    private Task _expiry = Task.CompletedTask;
    private bool _foreground;
    private bool _active;
    private bool _asking;
    private long _doneWritten;
    private long _doneTotal;
    private long _completed;
    private long _all;
    private string _title = string.Empty;
    private string _subtitle = string.Empty;

    internal BackgroundContinuation(IBackgroundDownloadTask? task, DownloadQueue queue, TimeProvider time, ILog log, Action stateChanged)
    {
        _task = task;
        _queue = queue;
        _log = log;
        _stateChanged = stateChanged;
        _throttle = new ProgressThrottle(time, s_reportInterval, Report);
    }

    // Whether downloads go on after the user leaves the app: null until the system was asked.
    internal bool? RunsInBackground { get; private set; }

    internal void SetForeground(bool isForeground)
    {
        lock (_lock)
        {
            _foreground = isForeground;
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
        if (_task is null || !startedByUser)
        {
            return;
        }

        // The worker and the foreground event can come at once; only one of them asks.
        lock (_lock)
        {
            if (!_foreground || _active || _asking)
            {
                return;
            }

            _asking = true;
        }

        var name = _queue.ViewOf(appId)?.Name ?? string.Empty;
        bool accepted;
        try
        {
            accepted = _task.TryBegin(name, "0%", OnExpired);
        }
        catch
        {
            lock (_lock)
            {
                _asking = false;
            }

            throw;
        }

        lock (_lock)
        {
            _asking = false;
            RunsInBackground = accepted;
            if (accepted)
            {
                _active = true;
                _tracked.Clear();
                _last.Clear();
                _doneWritten = 0;
                _doneTotal = 0;
            }
        }

        _log.Write(LogLevel.Information, nameof(BackgroundContinuation), accepted ? "The system accepted the background task." : "The system refused the background task.");
        _stateChanged();
        if (accepted)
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

        lock (_lock)
        {
            if (!_active)
            {
                return;
            }
        }

        var views = _queue.Snapshot();
        bool? finish = null;
        lock (_lock)
        {
            if (!_active)
            {
                return;
            }

            finish = Follow(views);
            if (finish is not null)
            {
                _active = false;
            }
        }

        if (finish is { } succeeded)
        {
            _task.Finish(succeeded);
        }
        else
        {
            _throttle.Request();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _throttle.Dispose();
        await _expiry.ConfigureAwait(false);
        var finish = false;
        lock (_lock)
        {
            finish = _active;
            _active = false;
        }

        if (finish)
        {
            _task?.Finish(false);
        }
    }

    // Must be called with the lock held. Updates what the task covers and the text to report;
    // returns whether the task ends, and how: true when the last downloads finished, false when
    // the ones that are left wait for the user.
    private bool? Follow(IReadOnlyList<EntryView> views)
    {
        var present = new HashSet<uint>();
        foreach (var view in views.Where(static v => v.StartedByUser))
        {
            present.Add(view.AppId);
            _tracked.Add(view.AppId);
            _last[view.AppId] = (view.Written, view.Total ?? 0);
        }

        foreach (var id in _tracked.Where(id => !present.Contains(id)).ToList())
        {
            _doneWritten += _last[id].Written;
            _doneTotal += _last[id].Total;
            _tracked.Remove(id);
            _last.Remove(id);
        }

        var running = views.Where(static v => v.StartedByUser && v.Status is EntryStatus.Queued or EntryStatus.Active).ToList();
        var written = _doneWritten + _last.Values.Sum(static v => v.Written);
        var total = _doneTotal + _last.Values.Sum(static v => v.Total);
        var percent = total > 0 ? (int)Math.Clamp(written * 100 / total, 0, 100) : 0;
        var current = running.Find(static v => v.Status == EntryStatus.Active) ?? running.FirstOrDefault();
        _title = current?.Name ?? _title;
        _subtitle = running.Count > 1
            ? string.Create(CultureInfo.InvariantCulture, $"{percent}%, {running.Count - 1} more waiting")
            : string.Create(CultureInfo.InvariantCulture, $"{percent}%");
        _completed = written;
        _all = total;
        return running.Count == 0 ? _tracked.Count == 0 : null;
    }

    private void Report()
    {
        long completed;
        long total;
        string title;
        string subtitle;
        lock (_lock)
        {
            if (!_active)
            {
                return;
            }

            (completed, total, title, subtitle) = (_completed, _all, _title, _subtitle);
        }

        _task?.Report(completed, total, title, subtitle);
    }

    private void OnExpired()
    {
        lock (_lock)
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            _expiry = Task.Run(async () =>
            {
                await _queue.ExpireAsync(s_expiryBound).ConfigureAwait(false);
                _task?.Finish(false);
            });
        }
    }
}
