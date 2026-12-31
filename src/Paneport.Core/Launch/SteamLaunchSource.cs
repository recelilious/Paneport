// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Texts;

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
    private readonly ProgramFilesCheck _files;

    /// <summary>Creates the source.</summary>
    /// <param name="library">The library manager.</param>
    /// <param name="classifier">The classifier of install folders.</param>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="installs">Finds the install folders.</param>
    /// <param name="files">Compares the program files before a start without Steam.</param>
    public SteamLaunchSource(
        ISteamLibrary library,
        SteamTitleClassifier classifier,
        CompatDatabase compat,
        ISteamInstalls installs,
        ProgramFilesCheck files)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(installs);
        ArgumentNullException.ThrowIfNull(files);
        _library = library;
        _classifier = classifier;
        _compat = compat;
        _installs = installs;
        _files = files;
    }

    /// <inheritdoc />
    public async Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken)
    {
        // Only the player's choice leads to a start without Steam, which is prepared differently.
        var entry = await _compat.LoadAsync(TitleId.Steam(appId), cancellationToken).ConfigureAwait(false);
        return entry.Effective.WithoutSteam
            ? await PrepareChosenAsync(appId, cancellationToken).ConfigureAwait(false)
            : (await LookAsync(appId, scanAnew: false, cancellationToken).ConfigureAwait(false)).Preparation;
    }

    // The comparison cannot keep a writer out, so nothing may write to the title's folder from
    // before it is looked at until the session ends. The file manager refuses every change from the
    // launch's first phase on, and the controller has waited out one that was under way. Downloads,
    // updates and their commits are held here, and the hold goes to whoever starts the title.
    private async Task<SteamLaunchPreparation> PrepareChosenAsync(uint appId, CancellationToken cancellationToken)
    {
        var hold = await _library.HoldAsync(DownloadTexts.WaitingForGame, cancellationToken).ConfigureAwait(false);
        var kept = false;
        try
        {
            // Everything is looked at anew, the folder too: a scan of this run may be of files that
            // have changed since.
            var (look, scan) = await LookAsync(appId, scanAnew: true, cancellationToken).ConfigureAwait(false);
            if (look.Decision.Verdict != SteamLaunchVerdict.WithoutSteam || look.Install is not { } install)
            {
                return look;
            }

            var notInLibrary = look with { Refusal = new(SteamStartRefusalKind.NotInLibrary, string.Empty) };
            if (!ListHolds(appId))
            {
                return notInLibrary;
            }

            var comparison = await _files.CompareAsync(install, cancellationToken).ConfigureAwait(false);
            if (comparison.Verdict != ProgramFilesVerdict.Same)
            {
                return look with
                {
                    Refusal = new(SteamStartRefusalKind.FilesNotAsSent, comparison.FilePath),
                    Compared = comparison,
                };
            }

            // While a large game is compared, Steam can announce an update, and the list can lose
            // the title, as at a sign-out.
            if (_library.IsUpdatePending(appId))
            {
                var pending = SteamLaunchDecision.Decide(installed: true, updatePending: true, look.Title, scan: null);
                return look with { Decision = pending, Compared = comparison };
            }

            if (!ListHolds(appId))
            {
                return notInLibrary with { Compared = comparison };
            }

            kept = true;
            return look with
            {
                WithoutSteam = new(comparison, hold)
                {
                    Protection = SteamLaunchDecision.ProtectionOf(look.Title, scan),
                    HasOtherPrograms = look.Title.Device.Entry?.Executable is not null || scan?.Programs.Count > 1,
                },
            };
        }
        finally
        {
            if (!kept)
            {
                await hold.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    // Whether the latest list of the account has the title.
    private bool ListHolds(uint appId) =>
        _library.State.Titles.FirstOrDefault(title => title.AppId == appId)?.IsOwned == true;

    // What the launch decision rests on, and the scan of this run behind it.
    private async Task<(SteamLaunchPreparation Preparation, SteamScan? Scan)> LookAsync(
        uint appId, bool scanAnew, CancellationToken cancellationToken)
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
            scan = scanAnew
                ? await _classifier.ClassifyAsync(appId, cancellationToken).ConfigureAwait(false)
                : await _classifier.EnsureCurrentAsync(appId, cancellationToken).ConfigureAwait(false);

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
        var preparation = new SteamLaunchPreparation(decision, title, install)
        {
            ScanCost = scan?.Cost,
            LastDownload = state?.LastDownload,
        };
        return (preparation, scan);
    }
}
