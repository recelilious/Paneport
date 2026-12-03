// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Display;

/// <summary>
/// Collects the presented times of a game view's drawables and summarizes them as frame rates.
/// Metal calls the presented handler on a thread of its own, so every member locks.
/// </summary>
public sealed class FrameStatistics
{
    // A run of hours at 120 Hz would grow the list without bound. The newest 2^18 times, about 36
    // minutes at 120 Hz, are enough for any gate and cap the memory at 2 MiB.
    private const int Capacity = 1 << 18;

    private readonly Lock _lock = new();
    private readonly List<double> _frameTimes = [];
    private int _next;
    private long _skipped;
    private double _previous;
    private bool _hasPrevious;

    /// <summary>Records the presented time of a drawable.</summary>
    /// <param name="presentedTimeSeconds">
    /// The time in seconds. 0 or less means that the drawable was never shown: it counts as skipped
    /// and does not break the sequence. A time that is not later than the previous one is ignored.
    /// </param>
    public void Add(double presentedTimeSeconds)
    {
        lock (_lock)
        {
            if (presentedTimeSeconds <= 0)
            {
                _skipped++;
                return;
            }

            if (!_hasPrevious)
            {
                _previous = presentedTimeSeconds;
                _hasPrevious = true;
                return;
            }

            if (presentedTimeSeconds <= _previous)
            {
                return;
            }

            var frameTime = presentedTimeSeconds - _previous;
            _previous = presentedTimeSeconds;
            if (_frameTimes.Count < Capacity)
            {
                _frameTimes.Add(frameTime);
            }
            else
            {
                _frameTimes[_next] = frameTime;
                _next = (_next + 1) % Capacity;
            }
        }
    }

    /// <summary>Ends the sequence, so that the time until the next frame is no frame time.</summary>
    public void Pause()
    {
        lock (_lock)
        {
            _hasPrevious = false;
        }
    }

    /// <summary>Forgets every frame time, the skipped frames and the sequence.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _frameTimes.Clear();
            _next = 0;
            _skipped = 0;
            _hasPrevious = false;
        }
    }

    /// <summary>Summarizes what was collected.</summary>
    /// <returns>The summary.</returns>
    public FrameStatisticsSummary Summarize()
    {
        double[] copy;
        long skipped;
        lock (_lock)
        {
            copy = [.. _frameTimes];
            skipped = _skipped;
        }

        // The sort is outside the lock, so that Metal's thread never waits for it.
        return FrameStatisticsSummary.Compute(copy, skipped);
    }
}
