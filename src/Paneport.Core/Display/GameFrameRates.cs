// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Display;

/// <summary>
/// The frame rates of a game, from the times between its presents (docs/design/session-flow.md
/// section 7): the median, the 1% low as the rate at the 99th percentile of frame times, and the
/// rate of the mean of the slowest 1% of them.
/// </summary>
/// <param name="Frames">The number of frame times.</param>
/// <param name="MedianFramesPerSecond">1 / the median frame time; 0 without frame times.</param>
/// <param name="LowOnePercentFramesPerSecond">
/// 1 / the frame time at the 99th percentile: with the times in rising order, the one at position
/// ceil(0.99 * count), counted from 1. Null without frame times.
/// </param>
/// <param name="SlowestOnePercentFramesPerSecond">
/// 1 / the mean of the slowest ceil(count / 100) frame times; null without frame times.
/// </param>
/// <param name="Seconds">The sum of the frame times.</param>
public readonly record struct GameFrameRates(
    int Frames,
    double MedianFramesPerSecond,
    double? LowOnePercentFramesPerSecond,
    double? SlowestOnePercentFramesPerSecond,
    double Seconds)
{
    /// <summary>The rates of no frame times.</summary>
    public static GameFrameRates None { get; } = new(0, 0, null, null, 0);

    /// <summary>Works out the rates of a series of frame times.</summary>
    /// <param name="frameTimesSeconds">The frame times, each above 0, in any order.</param>
    /// <returns>The rates.</returns>
    public static GameFrameRates Compute(IReadOnlyCollection<double> frameTimesSeconds)
    {
        ArgumentNullException.ThrowIfNull(frameTimesSeconds);
        var count = frameTimesSeconds.Count;
        if (count == 0)
        {
            return None;
        }

        var sorted = frameTimesSeconds.ToArray();
        Array.Sort(sorted);
        var median = count % 2 == 1 ? sorted[count / 2] : (sorted[(count / 2) - 1] + sorted[count / 2]) / 2;

        // ceil(0.99 * count) in whole numbers, so that no rounding of 0.99 moves the position.
        var position = (int)(((99L * count) + 99) / 100);
        var slowest = (count + 99) / 100;
        var slowestSum = 0.0;
        for (var index = count - slowest; index < count; index++)
        {
            slowestSum += sorted[index];
        }

        return new GameFrameRates(
            count, 1 / median, 1 / sorted[position - 1], slowest / slowestSum, frameTimesSeconds.Sum());
    }
}
