// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.Core.Launch;

/// <summary>
/// What a launch of a Steam title gets from the Steam side: the title's current classification and
/// decision, and its install (docs/design/steam-classification.md section 9).
/// </summary>
public interface ISteamLaunchSource
{
    /// <summary>
    /// Makes sure the title's classification is current, scanning its install folder when this run
    /// has not scanned the installed content, and decides its launch path.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The decision, the merged title and its install.</returns>
    Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken);
}

/// <summary>What <see cref="ISteamLaunchSource.PrepareAsync"/> found.</summary>
/// <param name="Decision">The launch decision.</param>
/// <param name="Title">The title as the compatibility database merges it.</param>
/// <param name="Install">The install, or null when the title is not installed.</param>
public sealed record SteamLaunchPreparation(SteamLaunchDecision Decision, CompatTitle Title, SteamInstall? Install)
{
    /// <summary>Gets what this run's scan of the install folder cost, or null without one, for the session record.</summary>
    public SteamScanCost? ScanCost { get; init; }

    /// <summary>Gets the times of the title's download, or null when none ended in this run, for the session record.</summary>
    public DownloadTimes? LastDownload { get; init; }
}
