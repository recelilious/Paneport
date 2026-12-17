// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Tests.Fakes;

// A clock that moves only when a test calls Advance, and that fires the timers which fall due on
// the way, each at its own moment. Task.Delay with this clock ends when the test has moved far
// enough. FakeTimeProvider stays as it is, for the tests that need no timers.
internal sealed class ManualClock : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<ManualTimer> _timers = [];
    private readonly List<TaskCompletionSource> _timerWaiters = [];
    private DateTimeOffset _now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    // The number of timers that are set and not yet due.
    public int TimerCount
    {
        get
        {
            lock (_lock)
            {
                return _timers.Count(static timer => timer.IsSet);
            }
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _now;
        }
    }

    public override long GetTimestamp() => GetUtcNow().UtcTicks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    // Moves the clock and fires the timers that fall due, the earliest first.
    public void Advance(TimeSpan time)
    {
        DateTimeOffset target;
        lock (_lock)
        {
            target = _now + time;
        }

        while (true)
        {
            ManualTimer? due;
            lock (_lock)
            {
                due = _timers.Where(timer => timer.IsSet && timer.Due <= target).MinBy(static timer => timer.Due);
                if (due is null)
                {
                    _now = target;
                    return;
                }

                _now = due.Due > _now ? due.Due : _now;
                due.Fire();
            }

            due.Callback(due.State);
        }
    }

    // Moves the clock a second at a time until the condition holds, but only while a timer is set:
    // while none is, the code under test is busy rather than waiting, so the test waits a moment of
    // real time instead; a timer that is not set yet is met by a later step. It fails once the clock
    // has moved a day, which a run that retries without end reaches in some seconds, or after a
    // minute of real time, so that a slow machine with a busy run does not fail.
    public async Task DriveAsync(Func<bool> done, string failure, CancellationToken cancellationToken)
    {
        var started = global::System.Diagnostics.Stopwatch.StartNew();
        var moved = TimeSpan.Zero;
        while (!done())
        {
            Xunit.Assert.True(moved < TimeSpan.FromDays(1) && started.Elapsed < TimeSpan.FromSeconds(60), failure);
            if (TimerCount == 0)
            {
                await Task.Delay(1, cancellationToken);
                continue;
            }

            Advance(TimeSpan.FromSeconds(1));
            moved += TimeSpan.FromSeconds(1);
            await Task.Yield();
        }
    }

    // Completes when at least this many timers are set; a test calls it before it advances, so that
    // the code under test has reached its wait.
    public Task WhenTimersAsync(int count, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_timers.Count(static timer => timer.IsSet) >= count)
            {
                return Task.CompletedTask;
            }

            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _timerWaiters.Add(waiter);
            return WaitAgainAsync(waiter.Task, count, cancellationToken);
        }
    }

    // Completes when a timer is set that falls due after exactly this time. Another timer, such as
    // the one that spaces out progress, does not count.
    public async Task WhenDueInAsync(TimeSpan time, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                if (_timers.Exists(timer => timer.IsSet && timer.Due == _now + time))
                {
                    return;
                }

                var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _timerWaiters.Add(waiter);
                changed = waiter.Task;
            }

            await changed.WaitAsync(cancellationToken);
        }
    }

    private async Task WaitAgainAsync(Task first, int count, CancellationToken cancellationToken)
    {
        await first.WaitAsync(cancellationToken);
        await WhenTimersAsync(count, cancellationToken);
    }

    private void Changed(ManualTimer timer)
    {
        List<TaskCompletionSource> waiters;
        lock (_lock)
        {
            if (!_timers.Contains(timer))
            {
                _timers.Add(timer);
            }

            waiters = [.. _timerWaiters];
            _timerWaiters.Clear();
        }

        foreach (var waiter in waiters)
        {
            waiter.TrySetResult();
        }
    }

    private void Remove(ManualTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period;

        public TimerCallback Callback { get; } = callback;

        public object? State { get; } = state;

        public DateTimeOffset Due { get; private set; }

        public bool IsSet { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock._lock)
            {
                _period = period;
                IsSet = dueTime != Timeout.InfiniteTimeSpan;
                Due = IsSet ? clock._now + dueTime : default;
            }

            clock.Changed(this);
            return true;
        }

        // Called with the clock's lock held, when the timer is due.
        public void Fire()
        {
            if (_period != Timeout.InfiniteTimeSpan && _period > TimeSpan.Zero)
            {
                Due += _period;
            }
            else
            {
                IsSet = false;
            }
        }

        public void Dispose()
        {
            IsSet = false;
            clock.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
