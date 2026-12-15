// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Launch;

/// <summary>
/// What a launch of a Steam title gets from the Steam side: the title's current classification and
/// decision, its install, and the hold of the downloads (docs/design/steam-classification.md section 9).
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

    /// <summary>Pauses the downloads until the hold is disposed, as a game session asks.</summary>
    /// <param name="reason">Why, for the Downloads page.</param>
    /// <param name="cancellationToken">Cancels the wait for the queue.</param>
    /// <returns>The hold.</returns>
    Task<IAsyncDisposable> HoldDownloadsAsync(string reason, CancellationToken cancellationToken);
}

/// <summary>What <see cref="ISteamLaunchSource.PrepareAsync"/> found.</summary>
/// <param name="Decision">The launch decision.</param>
/// <param name="Title">The title as the compatibility database merges it.</param>
/// <param name="Install">The install, or null when the title is not installed.</param>
public sealed record SteamLaunchPreparation(SteamLaunchDecision Decision, CompatTitle Title, SteamInstall? Install);
