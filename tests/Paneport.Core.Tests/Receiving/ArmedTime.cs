// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// The test's clock, which also tells what its timers were set to. A test moves the clock only once the server has
// set the limit that the test is about, so that a busy computer cannot make the limit begin later than the test
// counts from.
internal sealed class ArmedTime(FakeTimeProvider clock) : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<TimeSpan> _set = [];

    public override long TimestampFrequency => clock.TimestampFrequency;

    public override long GetTimestamp() => clock.GetTimestamp();

    public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(this, clock.CreateTimer(callback, state, dueTime, period));
        Note(dueTime);
        return timer;
    }

    public void Advance(double seconds) => clock.Advance(TimeSpan.FromSeconds(seconds));

    // How often a timer was set to this many seconds.
    public int Settings(double seconds)
    {
        lock (_lock)
        {
            return _set.Count(time => time == TimeSpan.FromSeconds(seconds));
        }
    }

    public Task SetAsync(double seconds, int times) =>
        Wait.UntilAsync(() => Settings(seconds) >= times, $"a limit of {seconds} s, {times} times");

    private void Note(TimeSpan dueTime)
    {
        lock (_lock)
        {
            _set.Add(dueTime);
        }
    }

    private sealed class Timer(ArmedTime owner, ITimer timer) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            var changed = timer.Change(dueTime, period);
            owner.Note(dueTime);
            return changed;
        }

        public void Dispose() => timer.Dispose();

        public ValueTask DisposeAsync() => timer.DisposeAsync();
    }
}

internal static class Wait
{
    // For what another thread does in its own time.
    public static async Task UntilAsync(Func<bool> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "Waited in vain for " + what + ".");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }
}
