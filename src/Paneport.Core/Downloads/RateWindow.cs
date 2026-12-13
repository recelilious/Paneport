// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The speed of a download: the bytes that were written in the last five seconds by the clock.
// Not thread-safe; the queue's lock guards it.
internal sealed class RateWindow(TimeProvider time)
{
    private const int WindowSeconds = 5;

    private readonly Queue<(long Tick, long Bytes)> _samples = new();
    private long _sum;

    internal void Add(long bytes)
    {
        var now = time.GetTimestamp();
        _samples.Enqueue((now, bytes));
        _sum += bytes;
        Trim(now);
    }

    internal void Reset()
    {
        _samples.Clear();
        _sum = 0;
    }

    // Bytes in a second. Over the first seconds the sum is divided by one second at least, so that
    // a download that has just begun does not show a speed that it never had.
    internal long PerSecond()
    {
        var now = time.GetTimestamp();
        Trim(now);
        if (_samples.Count == 0)
        {
            return 0;
        }

        var elapsed = (double)(now - _samples.Peek().Tick) / time.TimestampFrequency;
        return (long)(_sum / Math.Clamp(elapsed, 1.0, WindowSeconds));
    }

    private void Trim(long now)
    {
        var oldest = now - (WindowSeconds * time.TimestampFrequency);
        while (_samples.Count > 0 && _samples.Peek().Tick < oldest)
        {
            _sum -= _samples.Dequeue().Bytes;
        }
    }
}
