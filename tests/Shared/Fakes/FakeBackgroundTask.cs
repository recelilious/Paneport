// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Tests.Fakes;

// The system's background task, recording each call. A test decides whether the system accepts the
// task and plays its expiration.
internal sealed class FakeBackgroundTask : IBackgroundDownloadTask
{
    private readonly Lock _lock = new();
    private readonly List<(string Title, string Subtitle)> _begins = [];
    private readonly List<BackgroundReport> _reports = [];
    private readonly List<bool> _finishes = [];
    private Action? _expired;
    private object? _request;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Whether TryBegin says yes.
    public bool Accepts { get; set; } = true;

    // Whether the system ends the task while TryBegin has not answered yet.
    public bool ExpireInsideBegin { get; set; }

    // Whether Finish records the call and then fails, as a platform call may.
    public bool FinishThrows { get; set; }

    public IReadOnlyList<(string Title, string Subtitle)> Begins
    {
        get
        {
            lock (_lock)
            {
                return [.. _begins];
            }
        }
    }

    public IReadOnlyList<BackgroundReport> Reports
    {
        get
        {
            lock (_lock)
            {
                return [.. _reports];
            }
        }
    }

    // The argument of each Finish call, in order.
    public IReadOnlyList<bool> Finishes
    {
        get
        {
            lock (_lock)
            {
                return [.. _finishes];
            }
        }
    }

    // Whether the system has started the accepted task, which it does at once unless a test says no.
    public bool Starts { get; set; } = true;

    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return Starts && _expired is not null;
            }
        }
    }

    public bool TryBegin(object request, string title, string subtitle, Action expired)
    {
        lock (_lock)
        {
            _begins.Add((title, subtitle));
            Wake();
            if (!Accepts)
            {
                return false;
            }

            _expired = expired;
            _request = request;
        }

        if (ExpireInsideBegin)
        {
            expired();
        }

        return true;
    }

    public void Report(long completed, long total, string title, string subtitle)
    {
        lock (_lock)
        {
            _reports.Add(new BackgroundReport(completed, total, title, subtitle));
            Wake();
        }
    }

    // A finish of a request that is not the current one is not recorded: the task ignores it.
    public void Finish(object request, bool succeeded)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(_request, request))
            {
                return;
            }

            _finishes.Add(succeeded);
            Wake();
            _expired = null;
            if (FinishThrows)
            {
                throw new InvalidOperationException("The platform call failed.");
            }
        }
    }

    // Waits until the task has seen what the predicate asks for, such as a number of finishes.
    public async Task WhenAsync(Func<FakeBackgroundTask, bool> predicate, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                changed = _changed.Task;
            }

            if (predicate(this))
            {
                return;
            }

            await changed.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
        }
    }

    // Plays the system ending the task. It does nothing when no task was accepted.
    public void Expire()
    {
        Action? expired;
        lock (_lock)
        {
            expired = _expired;
        }

        expired?.Invoke();
    }

    // Must be called with the lock held.
    private void Wake() => Interlocked.Exchange(ref _changed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
}
