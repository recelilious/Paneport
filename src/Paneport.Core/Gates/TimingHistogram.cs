// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Gates;

/// <summary>
/// Collects durations in fixed memory, so that a run of four hours can time every fault round trip
/// of a thread that faults every millisecond. The buckets grow by a factor of 2 to the power of 1/8
/// (9 percent) from 1 microsecond, so a median or a percentile is exact to within that width; the
/// longest duration is kept exactly. Any thread may add and summarize.
/// </summary>
public sealed class TimingHistogram
{
    private const int BucketsPerOctave = 8;
    private const int Octaves = 40;

    private readonly long[] _buckets = new long[(BucketsPerOctave * Octaves) + 1];
    private long _samples;
    private long _longestTicks;

    /// <summary>Adds one duration. A duration below 1 microsecond counts as 1 microsecond in its bucket.</summary>
    /// <param name="duration">The duration.</param>
    public void Add(TimeSpan duration)
    {
        var microseconds = Math.Max(duration.TotalMicroseconds, 1.0);
        var index = (int)Math.Min(Math.Floor(Math.Log2(microseconds) * BucketsPerOctave), _buckets.Length - 1);
        Interlocked.Increment(ref _buckets[index]);
        Interlocked.Increment(ref _samples);
        var ticks = duration.Ticks;
        var seen = Interlocked.Read(ref _longestTicks);
        while (ticks > seen)
        {
            var before = Interlocked.CompareExchange(ref _longestTicks, ticks, seen);
            if (before == seen)
            {
                break;
            }

            seen = before;
        }
    }

    /// <summary>Summarizes what was added so far.</summary>
    /// <returns>The summary; <see cref="TimingSummary.None"/> before the first duration.</returns>
    public TimingSummary Summarize()
    {
        var samples = Interlocked.Read(ref _samples);
        if (samples == 0)
        {
            return TimingSummary.None;
        }

        var longest = TimeSpan.FromTicks(Interlocked.Read(ref _longestTicks));
        return new TimingSummary(samples, Quantile(0.5, samples, longest), Quantile(0.99, samples, longest), longest);
    }

    // The upper bound of the bucket that holds the sample of the given rank, never above the longest
    // duration: a bucket's width is 9 percent, and a quantile must not exceed what was seen.
    private TimeSpan Quantile(double fraction, long samples, TimeSpan longest)
    {
        var rank = Math.Max(1, (long)Math.Ceiling(fraction * samples));
        long seen = 0;
        for (var index = 0; index < _buckets.Length; index++)
        {
            seen += Interlocked.Read(ref _buckets[index]);
            if (seen >= rank)
            {
                var upper = TimeSpan.FromMicroseconds(Math.Pow(2, (double)(index + 1) / BucketsPerOctave));
                return upper < longest ? upper : longest;
            }
        }

        return longest;
    }
}
