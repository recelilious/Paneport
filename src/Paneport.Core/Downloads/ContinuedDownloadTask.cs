// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

/// <summary>
/// The background task of the downloads (<c>docs/design/library-and-downloads.md</c> section 13)
/// over the system's scheduler. It keeps the latest progress for the moment when the system starts
/// the task, completes the task exactly once, and ends it by itself when the caller does not
/// answer an expiration within two seconds.
/// </summary>
/// <remarks>Thread-safe. No call out of the class is made with a lock held.</remarks>
public sealed class ContinuedDownloadTask : IBackgroundDownloadTask
{
    private static readonly TimeSpan s_answerBound = TimeSpan.FromSeconds(2);

    private readonly IContinuedTaskScheduler _scheduler;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly Lock _lock = new();
    private Request? _current;

    /// <summary>Creates the task over a scheduler.</summary>
    /// <param name="scheduler">The system's scheduler.</param>
    /// <param name="time">The clock of the two second rule.</param>
    /// <param name="log">The log.</param>
    public ContinuedDownloadTask(IContinuedTaskScheduler scheduler, TimeProvider time, ILog log)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _scheduler = scheduler;
        _time = time;
        _log = log;
    }

    /// <inheritdoc />
    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return _current is { Task: not null, Done: false };
            }
        }
    }

    /// <inheritdoc />
    public bool TryBegin(object request, string title, string subtitle, Action expired)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(subtitle);
        ArgumentNullException.ThrowIfNull(expired);
        if (!_scheduler.IsRegistered)
        {
            return false;
        }

        Request current;
        lock (_lock)
        {
            if (_current is not null)
            {
                return false;
            }

            current = new Request(request, expired) { Title = title, Subtitle = subtitle };
            current.Started = task => OnStarted(current, task);
            _current = current;
        }

        var accepted = false;
        try
        {
            accepted = _scheduler.Submit(title, subtitle, current.Started);
        }
        catch (Exception exception)
        {
            Warn("Submitting the background task", exception);
        }

        IContinuedTask? stray = null;
        var deliverExpiry = false;
        lock (_lock)
        {
            current.Returned = true;
            if (!accepted)
            {
                current.Done = true;
                stray = current.Task;
                if (ReferenceEquals(_current, current))
                {
                    _current = null;
                }
            }
            else
            {
                deliverExpiry = current.ExpiryPending && !current.Done;
            }
        }

        if (!accepted)
        {
            Complete(stray, succeeded: false);
            return false;
        }

        if (deliverExpiry)
        {
            // An expiry that came during the call is told after it, and never on the caller's stack.
            _ = Task.Run(() => Expire(current));
        }

        return true;
    }

    /// <inheritdoc />
    public void Report(long completed, long total, string title, string subtitle)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(subtitle);
        Request? request;
        lock (_lock)
        {
            request = _current;
            if (request is null)
            {
                return;
            }

            // NSProgress needs a total above zero.
            if (total <= 0)
            {
                (completed, total) = (0, 1);
            }

            request.Completed = Math.Clamp(completed, 0, total);
            request.Total = total;
            request.Title = title;
            request.Subtitle = subtitle;
            request.Dirty = true;
        }

        Push(request);
    }

    /// <inheritdoc />
    public void Finish(object request, bool succeeded)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request? current;
        lock (_lock)
        {
            // A request that ended by itself is not current any more; a newer one may be.
            current = _current;
            if (current is null || !ReferenceEquals(current.Key, request))
            {
                return;
            }

            _current = null;
            current.Done = true;
        }

        current.Timer?.Dispose();
        if (current.Task is { } task)
        {
            Complete(task, succeeded);
        }
        else
        {
            try
            {
                _scheduler.Cancel(current.Started);
            }
            catch (Exception exception)
            {
                Warn("Taking the background task request back", exception);
            }
        }
    }

    private void OnStarted(Request request, IContinuedTask task)
    {
        var late = false;
        lock (_lock)
        {
            if (request.Done || request.Task is not null)
            {
                late = true;
            }
            else
            {
                request.Task = task;
                request.Dirty = true;
            }
        }

        if (late)
        {
            // A task that nobody wants is never left open.
            Complete(task, succeeded: false);
            return;
        }

        try
        {
            task.SetExpirationHandler(() => OnExpired(request));
        }
        catch (Exception exception)
        {
            Warn("Setting the expiration handler", exception);
        }

        Push(request);
    }

    private void OnExpired(Request request)
    {
        lock (_lock)
        {
            if (request.Done || request.ExpiryPending)
            {
                return;
            }

            if (!request.Returned)
            {
                request.ExpiryPending = true;
                return;
            }
        }

        Expire(request);
    }

    private void Expire(Request request)
    {
        lock (_lock)
        {
            if (request.Done || request.Expired)
            {
                return;
            }

            request.Expired = true;
            request.Timer = _time.CreateTimer(_ => EndByItself(request), null, s_answerBound, Timeout.InfiniteTimeSpan);
        }

        try
        {
            request.ExpiredCallback();
        }
        catch (Exception exception)
        {
            Warn("The expiration callback", exception);
        }
    }

    // The system ends an app that does not answer, so the task is completed without the caller.
    private void EndByItself(Request request)
    {
        IContinuedTask? task;
        lock (_lock)
        {
            if (request.Done)
            {
                return;
            }

            request.Done = true;
            task = request.Task;
            if (ReferenceEquals(_current, request))
            {
                _current = null;
            }
        }

        request.Timer?.Dispose();
        Complete(task, succeeded: false);
    }

    // Sends the latest values to the started task. One caller pushes at a time, so that an older
    // value never comes after a newer one, and the call into the system holds no lock.
    private void Push(Request request)
    {
        lock (_lock)
        {
            if (request.Pushing)
            {
                return;
            }

            request.Pushing = true;
        }

        while (true)
        {
            IContinuedTask? task;
            long completed;
            long total;
            string title;
            string subtitle;
            lock (_lock)
            {
                if (!request.Dirty || request.Done || request.Task is null)
                {
                    request.Pushing = false;
                    return;
                }

                request.Dirty = false;
                (task, completed, total, title, subtitle) = (request.Task, request.Completed, request.Total, request.Title, request.Subtitle);
            }

            try
            {
                task.SetText(title, subtitle);
                task.SetProgress(completed, total);
            }
            catch (Exception exception)
            {
                Warn("Reporting progress to the background task", exception);
            }
        }
    }

    private void Complete(IContinuedTask? task, bool succeeded)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            task.Complete(succeeded);
        }
        catch (Exception exception)
        {
            Warn("Completing the background task", exception);
        }
    }

    private void Warn(string what, Exception exception) =>
        _log.Write(LogLevel.Warning, nameof(ContinuedDownloadTask), $"{what} failed with {exception.GetType().Name}.");

    // One request of TryBegin and what became of it. Every field is guarded by the lock.
    private sealed class Request(object key, Action expired)
    {
        public object Key { get; } = key;

        public Action ExpiredCallback { get; } = expired;

        // What the scheduler was given, which names the request there too.
        public Action<IContinuedTask> Started { get; set; } = static _ => { };

        public IContinuedTask? Task { get; set; }

        public ITimer? Timer { get; set; }

        public bool Returned { get; set; }

        public bool Done { get; set; }

        public bool Expired { get; set; }

        public bool ExpiryPending { get; set; }

        public bool Pushing { get; set; }

        public bool Dirty { get; set; } = true;

        public long Completed { get; set; }

        public long Total { get; set; } = 1;

        public string Title { get; set; } = string.Empty;

        public string Subtitle { get; set; } = string.Empty;
    }
}
