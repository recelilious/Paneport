// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

// Removal and sign-out, in the order of section 15.
public sealed partial class SteamLibrary
{
    /// <inheritdoc />
    public async Task RemoveAsync(uint appId, CancellationToken cancellationToken)
    {
        using (await _gates.EnterAsync(appId, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The run stops first, and a commit that has begun is finished, so that nothing writes
            // into the folder that goes. A paused download cannot start again meanwhile.
            await _queue.PauseAsync(appId, DownloadStopReason.PausedByUser).ConfigureAwait(false);
            var failed = false;
            if (_installed.Get(appId) is { } manifest)
            {
                // The app manifest goes first: from here on the title counts as not installed.
                failed |= !await TryAsync(() => _installed.DeleteAsync(appId, CancellationToken.None)).ConfigureAwait(false);
                failed |= !await TryAsync(() => DeleteTreeAsync(_options.Folders.InstallFolderOf(manifest.InstallFolder))).ConfigureAwait(false);
                failed |= !await TryAsync(() => DeleteTreeAsync(_options.Folders.InstalledManifestsOf(appId))).ConfigureAwait(false);
            }

            await _queue.CancelAsync(appId).ConfigureAwait(false);
            _options.MarkBackups();
            PublishFull();
            if (failed)
            {
                throw new IOException(LibraryTexts.NotAllDeleted);
            }
        }
    }

    /// <inheritdoc />
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        // The list is forgotten first, so that a sync that runs now cannot bring it back.
        _owned.Clear();
        await TryAsync(() => _sync.CancelAsync(cancellationToken)).ConfigureAwait(false);

        // 1. The downloads stop and wait as paused.
        foreach (var (appId, _) in _queue.Folders())
        {
            await TryAsync(async () =>
            {
                using (await _gates.EnterAsync(appId, cancellationToken).ConfigureAwait(false))
                {
                    await _queue.PauseAsync(appId, DownloadStopReason.SignedOut, relabel: true).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }

        // 2. The steps that other parts registered. One that fails does not stop the others.
        Func<CancellationToken, Task>[] steps;
        lock (_stepsLock)
        {
            steps = [.. _signOutSteps];
        }

        foreach (var step in steps)
        {
            await TryAsync(() => step(cancellationToken)).ConfigureAwait(false);
        }

        // 3. The saved sign-in is deleted and the session signed off, whatever came before, also
        // when the caller gave up waiting meanwhile.
        await TryAsync(() => _options.Steam.SignOutAsync(CancellationToken.None)).ConfigureAwait(false);

        // 4. The cache of the list.
        await TryAsync(() =>
        {
            _cache.Delete();
            return Task.CompletedTask;
        }).ConfigureAwait(false);
        PublishFull();
    }

    // A title can have thousands of files, and the caller may be the UI thread.
    private static Task DeleteTreeAsync(string path) => Task.Run(() => SafeTree.DeleteTree(path));

    // Runs one step of a removal or a sign-out; a step that fails is logged by its exception's type
    // and does not stop the next. Returns whether it succeeded.
    private async Task<bool> TryAsync(Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(SteamLibrary), $"A step ended with {exception.GetType().Name}.");
            return false;
        }
    }
}
