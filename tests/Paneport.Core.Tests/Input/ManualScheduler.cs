// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Input;

// Runs delayed actions when a test moves the fake clock past them, in the order of their due times.
internal sealed class ManualScheduler(FakeTimeProvider time)
{
    private readonly List<Entry> _entries = [];

    public int Pending => _entries.Count(entry => !entry.Cancelled);

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var entry = new Entry(time.GetUtcNow() + delay, action);
        _entries.Add(entry);
        return entry;
    }

    public void Advance(TimeSpan span)
    {
        var target = time.GetUtcNow() + span;
        while (_entries.Where(entry => !entry.Cancelled && entry.Due <= target).MinBy(entry => entry.Due) is { } next)
        {
            _entries.Remove(next);

            // One that a stall of the main thread held up runs late. The clock never goes back.
            if (next.Due > time.GetUtcNow())
            {
                time.Advance(next.Due - time.GetUtcNow());
            }

            next.Action();
        }

        if (target > time.GetUtcNow())
        {
            time.Advance(target - time.GetUtcNow());
        }
    }

    private sealed class Entry(DateTimeOffset due, Action action) : IDisposable
    {
        public DateTimeOffset Due { get; } = due;

        public Action Action { get; } = action;

        public bool Cancelled { get; private set; }

        public void Dispose() => Cancelled = true;
    }
}
