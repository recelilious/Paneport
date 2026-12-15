// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>
/// What the page of a Steam title needs of the classifier: this run's latest scan, a scan on demand
/// and word of every scan that ended (<c>docs/design/steam-classification.md</c> section 11).
/// </summary>
public interface ISteamClassification
{
    /// <summary>Occurs on any thread after a scan ended, with the title's app ID.</summary>
    event EventHandler<uint>? Classified;

    /// <summary>Gets the latest scan of a title in this run, or null.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The scan.</returns>
    SteamScan? LatestOf(uint appId);

    /// <summary>Scans the title's install folder, whatever this run scanned before.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The scan, or null when the title is not installed.</returns>
    Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken);
}
