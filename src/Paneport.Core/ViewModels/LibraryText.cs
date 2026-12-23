// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The words and numbers that the pages of the library share: one formatter for sizes, speeds and
/// percentages, so that every page writes them the same way.
/// </summary>
public static class LibraryText
{
    /// <summary>What the page of a title asks before it removes the title, which also tells what stays.</summary>
    public const string RemovalQuestion =
        "Remove this game from this device? Its files are deleted. Saves inside the game's folder go with it. Saves in the Windows files stay.";

    private static readonly string[] s_units = ["KB", "MB", "GB", "TB"];

    /// <summary>The text for a size in bytes with decimal units, such as <c>12.4 GB</c>.</summary>
    /// <param name="bytes">The size; a negative one counts as 0.</param>
    /// <returns>The size with one decimal above 999 bytes. The invariant culture writes the number.</returns>
    public static string Size(long bytes)
    {
        if (bytes < 1000)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{Math.Max(bytes, 0)} B");
        }

        double value = bytes;
        var unit = -1;

        // 999.96 would round to 1000.0 in its own unit, so it moves up to the next one.
        do
        {
            value /= 1000;
            unit++;
        }
        while (value >= 999.95 && unit < s_units.Length - 1);
        return string.Create(CultureInfo.InvariantCulture, $"{value:0.0} {s_units[unit]}");
    }

    /// <summary>The text for a speed, such as <c>12.4 MB/s</c>.</summary>
    /// <param name="bytesPerSecond">The bytes in a second.</param>
    /// <returns>The speed.</returns>
    public static string Speed(long bytesPerSecond) => Size(bytesPerSecond) + "/s";

    /// <summary>The whole percentage of a progress, which never reads 100 before the work is done.</summary>
    /// <param name="progress">The progress from 0 to 1.</param>
    /// <returns>The percentage from 0 to 100.</returns>
    public static int Percent(double progress)
    {
        // Rounding to six decimals first removes the binary error of the product, which is
        // 28.999999999999996 for 0.29. Rounding down then gives the whole percentage.
        var percent = (int)Math.Floor(Math.Round(progress * 100, 6));
        return progress < 1 && percent >= 100 ? 99 : percent;
    }

    /// <summary>Words for how long ago something was, such as <c>5 minutes ago</c>.</summary>
    /// <param name="age">How long ago it was; a negative age counts as none.</param>
    /// <returns>The words, such as <c>just now</c>, <c>1 minute ago</c> or <c>3 days ago</c>.</returns>
    public static string Ago(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return Count((int)age.TotalMinutes, "minute");
        }

        return age < TimeSpan.FromDays(1) ? Count((int)age.TotalHours, "hour") : Count((int)age.TotalDays, "day");
    }

    private static string Count(int count, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count == 1 ? string.Empty : "s")} ago");
}
