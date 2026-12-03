// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// The rate of moved events while a finger moves: the intervals between the events of one drag,
// divided by the time they span. A pause longer than the gap, or a new drag, starts a new run, so
// that the time between two drags does not count. Times are the events' own timestamps, never the
// time at which the app handled them. Used from one thread.
internal sealed class MoveRateMeter
{
    // Runs that are not ended are folded into the totals beyond this many, so that a source that
    // never calls End cannot grow the table.
    private const int MaximumOpenRuns = 64;

    private readonly double _gapSeconds;
    private readonly Dictionary<long, Run> _open = [];
    private long _intervals;
    private double _span;

    public MoveRateMeter(double gapSeconds = 0.25)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(gapSeconds, 0);
        _gapSeconds = gapSeconds;
    }

    // The number of events that were added.
    public long Events { get; private set; }

    // Events per second, or null while no run has two events.
    public double? Rate
    {
        get
        {
            var intervals = _intervals;
            var span = _span;
            foreach (var run in _open.Values)
            {
                intervals += run.Count - 1;
                span += run.Last - run.First;
            }

            return span > 0 ? intervals / span : null;
        }
    }

    // Adds an event of the drag with a key (a touch's number, a pointer's identifier).
    public void Add(long key, double timeSeconds)
    {
        Events++;
        if (_open.TryGetValue(key, out var run))
        {
            var gap = timeSeconds - run.Last;
            if (gap >= 0 && gap <= _gapSeconds)
            {
                run.Last = timeSeconds;
                run.Count++;
                return;
            }

            Fold(run);
        }

        if (_open.Count >= MaximumOpenRuns)
        {
            End();
        }

        _open[key] = new Run { First = timeSeconds, Last = timeSeconds, Count = 1 };
    }

    // Ends the drag with a key, so that its next event starts a new run.
    public void End(long key)
    {
        if (_open.Remove(key, out var run))
        {
            Fold(run);
        }
    }

    // Ends every drag.
    public void End()
    {
        foreach (var run in _open.Values)
        {
            Fold(run);
        }

        _open.Clear();
    }

    public void Reset()
    {
        _open.Clear();
        _intervals = 0;
        _span = 0;
        Events = 0;
    }

    private void Fold(Run run)
    {
        _intervals += run.Count - 1;
        _span += run.Last - run.First;
    }

    private sealed class Run
    {
        public double First { get; init; }

        public double Last { get; set; }

        public long Count { get; set; }
    }
}
