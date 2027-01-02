// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// Removal and sign-out, in the order of section 15.
public sealed partial class SteamLibrary
{
    // A mark holds one folder name and at most one word, so it never needs more than this.
    private const int MaxMarkBytes = 1024;

    // The second line of the mark of a cancelled install, whose kept files stay.
    private const string KeepWord = "keep";

    // What a removal mark says: the folder to delete, and whether the files in kept/ stay.
    private readonly record struct RemovalMark(string Folder, bool KeepsFiles);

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
                // The mark says which folder the removal began on, so that a removal that is cut
                // short can be finished, and no other folder is taken for its rest.
                if (!await TryAsync(() => WriteMarkAsync(appId, new RemovalMark(manifest.InstallFolder, KeepsFiles: false))).ConfigureAwait(false))
                {
                    throw new IOException(LibraryTexts.NotAllDeleted);
                }

                // The app manifest goes first: from here on the title counts as not installed. When
                // it cannot go, the title stays installed and no file of the game is touched.
                if (!await TryAsync(() => _installed.DeleteAsync(appId, CancellationToken.None)).ConfigureAwait(false))
                {
                    DeleteMarkQuietly(appId);
                    PublishFull();
                    throw new IOException(LibraryTexts.NotAllDeleted);
                }

                failed = !await CompleteRemovalAsync(appId, new RemovalMark(manifest.InstallFolder, KeepsFiles: false)).ConfigureAwait(false);
            }
            else if (ReadMark(appId, out var exists) is { } marked && !IsStale(appId, marked.Folder))
            {
                // A removal that failed before: the title is not installed, but its mark is here.
                failed = !await CompleteRemovalAsync(appId, marked).ConfigureAwait(false);
            }
            else if (exists)
            {
                DeleteMarkQuietly(appId);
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
        // The gate closes first: no sync starts and no download is queued or resumed until the next
        // logon, so nothing of this account can come back while the steps below run.
        BeginSignOut();
        var tokenFailed = false;
        var listFailed = false;
        try
        {
            await ForgetListAsync(cancellationToken).ConfigureAwait(false);

            // 1. The downloads stop and wait as paused. A commit that has begun finishes alone.
            await PauseAllAsync(relabel: true).ConfigureAwait(false);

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

            // 3. The list's cache goes before the saved sign-in does: the app can end right after
            // that, and the next start would show the list of an account that is signed out. The
            // last deletion reports a failure.
            await TryAsync(_sync.DeleteCacheAsync).ConfigureAwait(false);

            // 4. The saved sign-in is deleted and the session signed off, whatever came before,
            // also when the caller gave up waiting meanwhile.
            tokenFailed = !await TryAsync(() => _options.Steam.SignOutAsync(CancellationToken.None)).ConfigureAwait(false);

            // 5. What came in while the steps ran goes again, and the cache goes last, so that no
            // save can come after it.
            await ForgetListAsync(cancellationToken).ConfigureAwait(false);
            await PauseAllAsync(relabel: false).ConfigureAwait(false);
            listFailed = !await TryAsync(_sync.DeleteCacheAsync).ConfigureAwait(false);
        }
        finally
        {
            EndSignOut();
        }

        PublishFull();
        if (tokenFailed)
        {
            throw new IOException(LibraryTexts.SignInNotDeleted);
        }

        if (listFailed)
        {
            throw new IOException(LibraryTexts.ListNotDeleted);
        }
    }

    // Another account than the last one is logging on. What the last one had is forgotten before
    // the logon can use it: the downloads pause as at a sign-out, and the list and its cache go.
    private void OnAccountChanged(object? sender, EventArgs e)
    {
        if (_stopped)
        {
            return;
        }

        CloseGate();
        _owned.Clear();
        Task previous;
        lock (_stepsLock)
        {
            previous = _forgetting;
        }

        var next = Task.Run(() => ForgetForAccountAsync(previous), CancellationToken.None);
        lock (_stepsLock)
        {
            _forgetting = next;
        }
    }

    private async Task ForgetForAccountAsync(Task previous)
    {
        await previous.ConfigureAwait(false);
        await ForgetListAsync(CancellationToken.None).ConfigureAwait(false);
        await PauseAllAsync(relabel: true).ConfigureAwait(false);
        await ForgetListAsync(CancellationToken.None).ConfigureAwait(false);
        await TryAsync(_sync.DeleteCacheAsync).ConfigureAwait(false);
        PublishFull();
    }

    // Forgets the list and ends the sync that may bring it back. The state says so at once: a page that is drawn
    // while the steps of a sign-out run would otherwise ask for what they delete, such as a title's cover.
    private async Task ForgetListAsync(CancellationToken cancellationToken)
    {
        _owned.Clear();
        PublishFull();
        await TryAsync(() => _sync.CancelAsync(cancellationToken)).ConfigureAwait(false);
    }

    // Pauses every download with the signed-out note. Each title's gate is taken without a way out,
    // so that no title is skipped, and a commit that has begun is left to finish.
    private async Task PauseAllAsync(bool relabel)
    {
        foreach (var (appId, _) in _queue.Folders())
        {
            await TryAsync(async () =>
            {
                using (await _gates.EnterAsync(appId, CancellationToken.None).ConfigureAwait(false))
                {
                    await _queue.PauseAsync(appId, DownloadStopReason.SignedOut, relabel, waitForCommit: false).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
    }

    private void BeginSignOut()
    {
        lock (_stepsLock)
        {
            _signOuts++;
        }

        CloseGate();
    }

    // The gate holds for the list and for the downloads.
    private void CloseGate()
    {
        _sync.Close();
        _queue.SetClosed(true);
    }

    private void OpenGate()
    {
        _sync.Open();
        _queue.SetClosed(false);
    }

    // The gate stays closed until the next logon, unless the session is still logged on: then the
    // sign-out did not work, and the list comes back with a sync.
    private void EndSignOut()
    {
        bool reopen;
        lock (_stepsLock)
        {
            _signOuts--;
            reopen = _signOuts == 0 && !_stopped && _options.Steam.Status.State == SteamSessionState.LoggedOn;
            if (reopen)
            {
                OpenGate();
            }
        }

        if (reopen)
        {
            _ = _sync.Request();
        }
    }

    // Deletes what a commit moved to the library before it failed, when the user cancels that
    // install. Its staged files are gone then, and the title's folder is Paneport's own. It is marked
    // first, so that the next install or the next start finishes the rest of a deletion that fails.
    // What was moved to kept/ is the user's, who asked for no removal, so it stays; only the mark of a
    // removal that was not finished before still counts for it.
    private async Task DiscardInstallAsync(DownloadRecord record)
    {
        var (appId, folder) = (record.AppId, record.InstallFolder);
        var staged = new DownloadFolder(_options.Files, _options.Folders.DownloadOf(appId)).FilesPath;
        if (Directory.Exists(staged) || !Directory.Exists(_options.Folders.InstallFolderOf(folder)) || IsStale(appId, folder))
        {
            return;
        }

        var mark = new RemovalMark(folder, KeepsFiles: ReadMark(appId, out _) is not { KeepsFiles: false } before || before.Folder != folder);
        if (await TryAsync(() => WriteMarkAsync(appId, mark)).ConfigureAwait(false))
        {
            await CompleteRemovalAsync(appId, mark).ConfigureAwait(false);
        }
    }

    // Deletes the folder, the installed manifests and, unless the mark keeps them, the kept files of
    // a title, and then the mark. Returns whether everything went. A step that fails does not stop
    // the next, and the mark stays.
    private async Task<bool> CompleteRemovalAsync(uint appId, RemovalMark mark)
    {
        var failed = false;
        failed |= !await TryAsync(() => DeleteTreeAsync(_options.Folders.InstallFolderOf(mark.Folder))).ConfigureAwait(false);
        failed |= !await TryAsync(() => DeleteTreeAsync(_options.Folders.InstalledManifestsOf(appId))).ConfigureAwait(false);
        if (!mark.KeepsFiles)
        {
            failed |= !await TryAsync(() => DeleteTreeAsync(_options.Folders.KeptOf(appId))).ConfigureAwait(false);
        }

        if (!failed)
        {
            failed |= !await TryAsync(() =>
            {
                DeleteMark(appId);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }

        return !failed;
    }

    // Finishes the removals that were cut short, one title's gate at a time, on a worker that the
    // start does not wait for.
    private async Task FinishMarkedRemovalsAsync(CancellationToken cancellationToken)
    {
        foreach (var appId in MarkedTitles())
        {
            try
            {
                using (await _gates.EnterAsync(appId, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_queue.ViewOf(appId) is not null)
                    {
                        // The title is being installed again. Its commit replaces the folder that the
                        // mark names and may be at it now, so nothing is deleted under it.
                        continue;
                    }

                    if (ReadMark(appId, out _) is not { } mark || IsStale(appId, mark.Folder))
                    {
                        // A mark that is no folder name, a title that is installed again, or a folder
                        // that another title uses: the mark goes and no folder is touched.
                        DeleteMarkQuietly(appId);
                    }
                    else if (!await CompleteRemovalAsync(appId, mark).ConfigureAwait(false))
                    {
                        _log.Write(LogLevel.Warning, nameof(SteamLibrary), string.Create(CultureInfo.InvariantCulture, $"The removal of app {appId} is not finished; its mark stays."));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _log.Write(LogLevel.Warning, nameof(SteamLibrary), $"Finishing a removal ended with {exception.GetType().Name}.");
            }
        }

        PublishFull();
    }

    // True when the mark must not be acted on: the title has an app manifest again, or another
    // installed title uses the folder.
    private bool IsStale(uint appId, string folder) =>
        _installed.Get(appId) is not null
        || File.Exists(_options.Folders.AppManifestOf(appId))
        || _installed.FolderUsedByOther(appId, folder);

    // The app IDs that have a mark; only the exact spelling that the library writes counts.
    private List<uint> MarkedTitles()
    {
        var found = new List<uint>();
        var folder = Path.GetDirectoryName(_options.Folders.RemovalMarkOf(0))!;
        try
        {
            if (!Directory.Exists(folder))
            {
                return found;
            }

            foreach (var path in Directory.EnumerateFiles(folder, "steam-*"))
            {
                var digits = Path.GetFileName(path)["steam-".Length..];
                if (digits is [>= '1' and <= '9', ..] && uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var appId))
                {
                    found.Add(appId);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, nameof(SteamLibrary), $"Listing the removal marks failed with {exception.GetType().Name}.");
        }

        return found;
    }

    // The mark, or null when it is missing, cannot be read or names no plain folder. It is a file that
    // anyone could have changed, so its size is checked before it is read, and its text like a
    // manifest's.
    private RemovalMark? ReadMark(uint appId, out bool exists)
    {
        var path = _options.Folders.RemovalMarkOf(appId);
        exists = File.Exists(path);
        if (!exists)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is 0 or > MaxMarkBytes)
            {
                return null;
            }

            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            var lines = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes).Split('\n');
            return InstallPath.IsFolderName(lines[0]) && lines is [_] or [_, KeepWord]
                ? new RemovalMark(lines[0], KeepsFiles: lines.Length == 2)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return null;
        }
    }

    // True when the mark of this title names this folder: the folder is the rest of a removal that
    // was cut short, and may be replaced. Any other folder may hold files that are not Paneport's.
    private bool MarkNames(uint appId, string folder) =>
        ReadMark(appId, out _) is { } mark
        && string.Equals(mark.Folder, folder, StringComparison.Ordinal)
        && !_installed.FolderUsedByOther(appId, folder);

    private async Task WriteMarkAsync(uint appId, RemovalMark mark)
    {
        var path = _options.Folders.RemovalMarkOf(appId);
        var temporary = path + ".tmp";
        _options.Files.CreateDirectory(Path.GetDirectoryName(path)!);
        await _options.Files.WriteAllBytesAsync(temporary, Encoding.UTF8.GetBytes(mark.KeepsFiles ? mark.Folder + "\n" + KeepWord : mark.Folder), CancellationToken.None).ConfigureAwait(false);
        _options.Files.ReplaceFile(temporary, path);
    }

    // A mark that is not there is not an error.
    private void DeleteMark(uint appId)
    {
        var path = _options.Folders.RemovalMarkOf(appId);

        // Deleting in a folder that is not there is an error on some file systems.
        if (_options.Files.DirectoryExists(Path.GetDirectoryName(path)!))
        {
            _options.Files.DeleteFile(path);
            _options.Files.DeleteFile(path + ".tmp");
        }
    }

    private void DeleteMarkQuietly(uint appId)
    {
        try
        {
            DeleteMark(appId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, nameof(SteamLibrary), $"Deleting a removal mark failed with {exception.GetType().Name}.");
        }
    }

    // Saves the app manifest of an install or an update. A mark that a failed removal left is of no
    // use any more: the title is installed again, and its folder is its own.
    private async Task SaveAppManifestAsync(AppManifest manifest, CancellationToken cancellationToken)
    {
        await _installed.SaveAsync(manifest, cancellationToken).ConfigureAwait(false);
        DeleteMarkQuietly(manifest.AppId);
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
