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

    // Whether TryBegin says yes.
    public bool Accepts { get; set; } = true;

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

    public bool TryBegin(string title, string subtitle, Action expired)
    {
        lock (_lock)
        {
            _begins.Add((title, subtitle));
            if (!Accepts)
            {
                return false;
            }

            _expired = expired;
            return true;
        }
    }

    public void Report(long completed, long total, string title, string subtitle)
    {
        lock (_lock)
        {
            _reports.Add(new BackgroundReport(completed, total, title, subtitle));
        }
    }

    public void Finish(bool succeeded)
    {
        lock (_lock)
        {
            _finishes.Add(succeeded);
            _expired = null;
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
}
