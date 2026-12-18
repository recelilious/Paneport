// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Gates;

/// <summary>What a run measured of one kind of duration, such as a collection's pause.</summary>
/// <param name="Samples">How many durations were measured.</param>
/// <param name="Median">The median, to the resolution of <see cref="TimingHistogram"/>.</param>
/// <param name="Percentile99">The 99th percentile, to the same resolution.</param>
/// <param name="Longest">The longest duration, exactly.</param>
public sealed record TimingSummary(long Samples, TimeSpan Median, TimeSpan Percentile99, TimeSpan Longest)
{
    /// <summary>The summary of a run that measured nothing.</summary>
    public static readonly TimingSummary None = new(0, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);

    /// <summary>Gives the summary as the page and the record show it.</summary>
    /// <returns>Such as <c>120 samples, median 310 us, 99th percentile 900 us, longest 1,204 us</c>, or <c>none</c>.</returns>
    public string Text() => Samples == 0
        ? "none"
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{Samples:N0} samples, median {Microseconds(Median)} us, 99th percentile {Microseconds(Percentile99)} us, longest {Microseconds(Longest)} us");

    private static string Microseconds(TimeSpan time) =>
        time.TotalMicroseconds.ToString("N0", CultureInfo.InvariantCulture);
}
