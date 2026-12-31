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
    /// has not scanned the installed content, and decides its launch path. Where the player chose
    /// to start the title without Steam, the downloads are held first, the folder is scanned again
    /// and a start that may go ahead has its checks made (C-0007 section 5).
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

    /// <summary>
    /// Gets what a start without Steam carries once its checks have passed, or null. A decision of
    /// <see cref="SteamLaunchVerdict.WithoutSteam"/> starts only with it.
    /// </summary>
    public SteamStartWithoutSteam? WithoutSteam { get; init; }

    /// <summary>Gets why the checks of a start without Steam refused it, or null.</summary>
    public SteamStartRefusal? Refusal { get; init; }

    /// <summary>
    /// Gets the comparison of the program files that a start without Steam made before it was
    /// refused, for the log line of the refusal, or null where it made none.
    /// </summary>
    public ProgramFilesComparison? Compared { get; init; }
}
