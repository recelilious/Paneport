// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.Core.Launch;

/// <summary>
/// The Steam side of a launch over the library manager, the classifier and the compatibility
/// database (docs/design/steam-classification.md sections 6, 8 and 9).
/// </summary>
public sealed class SteamLaunchSource : ISteamLaunchSource
{
    private readonly ISteamLibrary _library;
    private readonly SteamTitleClassifier _classifier;
    private readonly CompatDatabase _compat;
    private readonly ISteamInstalls _installs;

    /// <summary>Creates the source.</summary>
    /// <param name="library">The library manager.</param>
    /// <param name="classifier">The classifier of install folders.</param>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="installs">Finds the install folders.</param>
    public SteamLaunchSource(
        ISteamLibrary library, SteamTitleClassifier classifier, CompatDatabase compat, ISteamInstalls installs)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(installs);
        _library = library;
        _classifier = classifier;
        _compat = compat;
        _installs = installs;
    }

    /// <inheritdoc />
    public async Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken)
    {
        var state = _library.State.Titles.FirstOrDefault(title => title.AppId == appId);
        var updatePending = _library.IsUpdatePending(appId) || state?.IsUpdatePending == true;
        var install = state?.IsInstalled == true
            ? await _installs.FindAsync(appId, cancellationToken).ConfigureAwait(false)
            : null;

        // A title whose files are about to change is not scanned (section 6).
        SteamScan? scan;
        if (install is not null && !updatePending)
        {
            scan = await _classifier.EnsureCurrentAsync(appId, cancellationToken).ConfigureAwait(false);

            // The app manifest went away while the scan waited: the title is not installed any more.
            // An update that became known meanwhile keeps the title from starting.
            install = scan is null ? null : install;
            updatePending |= _library.IsUpdatePending(appId);
        }
        else
        {
            scan = _classifier.LatestOf(appId);
        }

        var title = await _compat.LoadAsync(TitleId.Steam(appId), cancellationToken).ConfigureAwait(false);
        var decision = SteamLaunchDecision.Decide(install is not null, updatePending, title, scan);
        return new SteamLaunchPreparation(decision, title, install) { ScanCost = scan?.Cost, LastDownload = state?.LastDownload };
    }
}
