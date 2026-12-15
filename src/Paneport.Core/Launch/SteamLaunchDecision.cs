// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Launch;

/// <summary>
/// The launch decision of a Steam title with its reasons (docs/design/steam-classification.md
/// section 8): C-0008 sections 1 and 5 through <see cref="LaunchRule"/>, after the install state.
/// </summary>
/// <param name="Verdict">What the title may do.</param>
/// <param name="Reasons">Why it does not take the Direct path; empty for <see cref="SteamLaunchVerdict.Direct"/>.</param>
public sealed record SteamLaunchDecision(SteamLaunchVerdict Verdict, IReadOnlyList<SteamLaunchReason> Reasons)
{
    /// <summary>Gets whether the title may start now.</summary>
    public bool CanLaunch => Verdict == SteamLaunchVerdict.Direct;

    /// <summary>Decides a title's launch path.</summary>
    /// <param name="installed">Whether the title is installed, with no download of it unfinished.</param>
    /// <param name="updatePending">Whether an update of it is pending.</param>
    /// <param name="title">The title as the compatibility database merges it.</param>
    /// <param name="scan">The latest scan of this run, or null.</param>
    /// <returns>The decision.</returns>
    public static SteamLaunchDecision Decide(bool installed, bool updatePending, CompatTitle title, SteamScan? scan)
    {
        ArgumentNullException.ThrowIfNull(title);
        throw new NotImplementedException();
    }

    /// <summary>The line for the user that says one reason.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>One English sentence.</returns>
    public static string TextOf(SteamLaunchReason reason) => throw new NotImplementedException();
}
