// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Display;

/// <summary>
/// The frame rate of a run, worked out from the frame times that <see cref="FrameStatistics"/>
/// collected (docs/design/game-view-and-overlay.md section 4).
/// </summary>
/// <param name="Frames">The number of frame times.</param>
/// <param name="Skipped">The number of frames that were never shown.</param>
/// <param name="MedianFramesPerSecond">The reciprocal of the median frame time; 0 without frame times.</param>
/// <param name="OnePercentLowFramesPerSecond">
/// The reciprocal of the mean of the slowest 1% of the frame times, or null without frame times.
/// </param>
/// <param name="MeasuredSeconds">
/// The sum of the frame times. Pauses and forgotten frame times are not in it, so it can be shorter
/// than the run.
/// </param>
public readonly record struct FrameStatisticsSummary(
    int Frames,
    long Skipped,
    double MedianFramesPerSecond,
    double? OnePercentLowFramesPerSecond,
    double MeasuredSeconds)
{
    /// <summary>
    /// Works out the summary of a list of frame times. The median of an even count is the mean of
    /// the two middle values. The 1% low takes the slowest 1% of the times, rounded up and at least
    /// one.
    /// </summary>
    /// <param name="frameTimesSeconds">The frame times in seconds, each above 0, in any order.</param>
    /// <param name="skipped">The number of frames that were never shown.</param>
    /// <returns>The summary.</returns>
    public static FrameStatisticsSummary Compute(IReadOnlyList<double> frameTimesSeconds, long skipped)
    {
        ArgumentNullException.ThrowIfNull(frameTimesSeconds);
        var count = frameTimesSeconds.Count;
        if (count == 0)
        {
            return new FrameStatisticsSummary(0, skipped, 0, null, 0);
        }

        double measured = 0;
        var sorted = new double[count];
        for (var i = 0; i < count; i++)
        {
            sorted[i] = frameTimesSeconds[i];
            measured += sorted[i];
        }

        Array.Sort(sorted);
        var median = count % 2 == 1
            ? sorted[count / 2]
            : (sorted[(count / 2) - 1] + sorted[count / 2]) / 2;

        // Whole numbers, so that exactly 100 frames give one slowest frame and 101 give two.
        var slowest = (count + 99) / 100;
        double sum = 0;
        for (var i = count - slowest; i < count; i++)
        {
            sum += sorted[i];
        }

        return new FrameStatisticsSummary(count, skipped, 1 / median, 1 / (sum / slowest), measured);
    }
}
