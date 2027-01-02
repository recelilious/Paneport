// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// The requests for one title: install, update, pause, resume, move and cancel. Each holds the
// title's gate, so that requests for one title run one after the other.
public sealed partial class SteamLibrary
{
    /// <inheritdoc />
    public async Task<InstallAnswer> InstallAsync(uint appId, CancellationToken cancellationToken)
    {
        await WhenOpenAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return await EnqueueAsync(appId, startedByUser: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task PauseAsync(uint appId)
    {
        using (await _gates.EnterAsync(appId, CancellationToken.None).ConfigureAwait(false))
        {
            await _queue.PauseAsync(appId, DownloadStopReason.PausedByUser).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<InstallAnswer> ResumeAsync(uint appId, CancellationToken cancellationToken)
    {
        await WhenOpenAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        using (await _gates.EnterAsync(appId, cancellationToken).ConfigureAwait(false))
        {
            if (_queue.ViewOf(appId) is not { IsUnreadable: true })
            {
                return await ResumeCoreAsync(appId).ConfigureAwait(false);
            }
        }

        // Its record cannot be read, so it is asked for anew and goes on from what its folder holds.
        return await EnqueueAsync(appId, startedByUser: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task MoveToFrontAsync(uint appId)
    {
        using (await _gates.EnterAsync(appId, CancellationToken.None).ConfigureAwait(false))
        {
            await _queue.MoveToFrontAsync(appId).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task CancelAsync(uint appId)
    {
        using (await _gates.EnterAsync(appId, CancellationToken.None).ConfigureAwait(false))
        {
            await _queue.CancelAsync(appId).ConfigureAwait(false);
        }
    }

    // Puts the install or the update of a title into the queue. A title that the user did not ask
    // for is queued the same way, and runs only while the app is open; today nothing does that
    // (UpdateCheck.StartsUpdatesByItself).
    internal async Task<InstallAnswer> EnqueueAsync(uint appId, bool startedByUser, CancellationToken cancellationToken)
    {
        using (await _gates.EnterAsync(appId, cancellationToken).ConfigureAwait(false))
        {
            var closings = _sync.Closings;
            if (LacksSignIn() is { } signedOut)
            {
                return signedOut;
            }

            var existing = _queue.ViewOf(appId);
            if (existing is { IsUnreadable: false })
            {
                return existing.Status is EntryStatus.Paused or EntryStatus.Failed
                    ? await ResumeCoreAsync(appId).ConfigureAwait(false)
                    : InstallAnswer.Accepted;
            }

            SteamOwnedApp? app;
            try
            {
                app = await _options.Source.GetAppAsync(appId, cancellationToken).ConfigureAwait(false);
            }
            catch (SteamStepException exception)
            {
                // Without a session that is the reason, whatever the step says.
                return LacksSignIn()
                    ?? (_options.Steam.Status.State == SteamSessionState.LoggedOn
                        ? InstallAnswer.Refused(exception.Message)
                        : InstallAnswer.Refused(LibraryTexts.SteamNotReached) with { Needs = SteamNeed.Connection });
            }

            if (app is null)
            {
                return InstallAnswer.Refused(LibraryTexts.NotListed);
            }

            // A sign-out may have begun while Steam was asked.
            if (LacksSignIn() is { } signedOutMeanwhile)
            {
                return signedOutMeanwhile;
            }

            var installed = _installed.Get(appId);
            var language = installed?.Language ?? await InstallLanguage.LoadAsync(_options.Compat, appId, _log, cancellationToken).ConfigureAwait(false);
            _owned.Refresh(app, language);
            var choice = DepotChoice.Choose(app, language, InstallPath.IsFolderName);
            if (!choice.CanInstall)
            {
                return InstallAnswer.Refused(LibraryTexts.Of(choice.Problem));
            }

            if (installed is not null && UpdateCheck.SameDepots(choice.Depots, installed.Depots))
            {
                // Steam went back to the installed version, or the list was older than the install.
                await _installed.SetUpdateNeededAsync(appId, false, cancellationToken).ConfigureAwait(false);
                if (existing is not null)
                {
                    // Nothing goes on from a download that cannot be read.
                    await _queue.CancelAsync(appId).ConfigureAwait(false);
                }

                return InstallAnswer.Refused(LibraryTexts.AlreadyInstalled);
            }

            var folder = installed?.InstallFolder ?? app.InstallFolder!;
            if (FolderIsTaken(appId, folder))
            {
                return InstallAnswer.Refused(LibraryTexts.FolderTaken);
            }

            // A download whose record cannot be read holds part of the title already, so that only the
            // run can tell how much is still to write.
            if (installed is null && existing is null
                && choice.TotalSize is { } total && total <= long.MaxValue
                && !SpaceIsEnough((long)total, out var refusal))
            {
                return refusal;
            }

            // The flag is saved only now that nothing refuses the update any more, so that a
            // refused request leaves no file. A cancelled update then stays pending.
            if (installed is { UpdateNeeded: false })
            {
                await _installed.SetUpdateNeededAsync(appId, true, cancellationToken).ConfigureAwait(false);
            }

            var record = new DownloadRecord
            {
                AppId = appId,
                Name = app.Name,
                InstallFolder = folder,
                BuildId = app.BuildId ?? 0,
                Language = choice.Language,
                Depots = [.. choice.Depots.Select(static depot => new DownloadDepot(depot.Version, depot.Size ?? 0))],
                SteamFacts = app.Facts,
                Kind = installed is null ? DownloadKind.Install : DownloadKind.Update,
                StartedByUser = startedByUser,
            };

            // No sign-out and no other account since the request began: the download would start
            // under the next logon by itself. The title has no entry, so nothing else refuses it.
            return await _queue.AddAsync(record, cancellationToken, () => _sync.Closings == closings).ConfigureAwait(false)
                ? InstallAnswer.Accepted
                : LacksSignIn() ?? InstallAnswer.Refused(LibraryTexts.NotSignedIn);
        }
    }

    private async Task<InstallAnswer> ResumeCoreAsync(uint appId)
    {
        if (LacksSignIn() is { } signedOut)
        {
            return signedOut;
        }

        if (_queue.ViewOf(appId) is not { } view)
        {
            return InstallAnswer.Refused(LibraryTexts.NoDownload);
        }

        var accepted = _options.Steam.Status.State == SteamSessionState.LoggedOn
            ? InstallAnswer.Accepted
            : InstallAnswer.Accepted with { Needs = SteamNeed.Connection };
        if (view.Status is EntryStatus.Queued or EntryStatus.Active)
        {
            return accepted;
        }

        // What is left to write: the plan's size when it is known, else the sizes of the depots.
        // The sizes of an update's changed files are not known before its plan, so its run decides.
        var size = view.Total ?? (view.IsUpdate ? null : view.DepotBytes);
        if (size is { } known && known > 0 && !SpaceIsEnough(Math.Max(0, known - view.Written), out var refusal))
        {
            return refusal;
        }

        return await _queue.ResumeAsync(appId).ConfigureAwait(false)
            ? accepted
            : InstallAnswer.Refused(LibraryTexts.NoDownload);
    }

    // The refusal of a request while nobody is signed in, or null. A player whose sign-in is kept is asked for no other.
    private InstallAnswer? LacksSignIn() =>
        _sync.IsClosed || _options.Steam.Status is { State: not SteamSessionState.LoggedOn, SignInSaved: false }
            ? InstallAnswer.Refused(LibraryTexts.NotSignedIn) with { Needs = SteamNeed.SignIn }
            : null;

    private bool FolderIsTaken(uint appId, string folder) =>
        _installed.FolderUsedByOther(appId, folder)
        || _queue.Folders().Any(other => other.AppId != appId && string.Equals(other.Folder, folder, StringComparison.OrdinalIgnoreCase));

    private bool SpaceIsEnough(long bytesToWrite, out InstallAnswer refusal)
    {
        var free = _options.FreeBytes(_options.Folders.Downloads);
        if (FreeSpace.IsEnough(free, bytesToWrite))
        {
            refusal = InstallAnswer.Accepted;
            return true;
        }

        var needed = FreeSpace.Needed(bytesToWrite);
        refusal = InstallAnswer.Refused(FreeSpace.NotEnoughText(needed, free!.Value)) with { SpaceNeeded = needed, SpaceFree = free };
        return false;
    }
}
