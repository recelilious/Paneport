// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Diagnostics;

namespace Paneport.Core.Memory;

/// <summary>The result of the launch check.</summary>
/// <param name="Verdict">What the check found.</param>
/// <param name="Needs">What the launch needs; null without an estimate or a limit.</param>
/// <param name="LimitBytes">The memory limit of the reading that the check used.</param>
/// <param name="GameModeLevelReached">Whether that limit had reached the Game Mode level.</param>
public sealed record LaunchMemoryResult(
    LaunchMemoryVerdict Verdict, LaunchMemoryNeeds? Needs, ulong LimitBytes, bool GameModeLevelReached)
{
    /// <summary>Gets a value indicating whether the title may start.</summary>
    public bool Starts => Verdict != LaunchMemoryVerdict.DoesNotFit;

    /// <summary>Says what the check found, with its numbers, for the user and the log.</summary>
    /// <returns>The message.</returns>
    public string Describe()
    {
        switch (Verdict)
        {
            case LaunchMemoryVerdict.NoEstimate:
                return "This game has no memory estimate, so Paneport starts it and watches its memory.";
            case LaunchMemoryVerdict.LimitUnknown:
                return "The memory limit is unknown, so Paneport starts the game without checking it.";
            default:
                break;
        }

        var needs = Needs.GetValueOrDefault();
        var pool = needs.JitPoolBytes == 0 ? string.Empty : $"{Megabytes(needs.JitPoolBytes)} for the JIT pool, ";
        var start = Verdict == LaunchMemoryVerdict.Fits ? "This game fits in memory" : "This game does not fit in memory";
        return $"{start}. It needs about {Megabytes(needs.TotalBytes)}: {Megabytes(needs.FootprintBytes)} that Paneport "
            + $"uses now, {pool}{Megabytes(needs.SessionStartBytes)} to start the Windows session, "
            + $"{Megabytes(needs.EstimateBytes)} for the game and a margin of {Megabytes(needs.MarginBytes)}. "
            + $"The memory limit is {Megabytes(LimitBytes)}.";
    }

    private static string Megabytes(ulong bytes) =>
        string.Create(CultureInfo.InvariantCulture, $"{bytes / MemoryLimitCheck.BytesPerMegabyte:N0} MB");
}
