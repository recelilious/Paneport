// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// The sync of the library list (section 3) and the update flags that follow it (section 11). One
// sync runs at a time, and a request during a sync makes it run once more. A sync that a sign-out
// outlived cannot bring the list back: the list's epoch tells it.
internal sealed class LibrarySync(
    ISteamLibrarySource source,
    OwnedApps owned,
    InstalledLibrary installed,
    DownloadQueue queue,
    SteamLibraryCache cache,
    ISettingsStore settings,
    TimeProvider time,
    ILog log,
    Action publish,
    Func<uint, Task> startUpdate) : IDisposable
{
    private const string LogSource = nameof(LibrarySync);

    private readonly Lock _lock = new();
    private CancellationTokenSource _cancel = new();
    private Task _chain = Task.CompletedTask;
    private bool _running;
    private bool _again;

    // Starts a sync, or asks the running one to run once more. The task completes when the last of
    // them has ended.
    internal Task Request()
    {
        lock (_lock)
        {
            if (_running)
            {
                _again = true;
                return _chain;
            }

            _running = true;
            _chain = Task.Run(ChainAsync, CancellationToken.None);
            return _chain;
        }
    }

    // Cancels the running sync and drops a request for another, and waits for the end.
    internal async Task CancelAsync(CancellationToken cancellationToken)
    {
        Task chain;
        CancellationTokenSource old;
        lock (_lock)
        {
            _again = false;
            old = _cancel;
            _cancel = new CancellationTokenSource();
            chain = _chain;
        }

        await old.CancelAsync().ConfigureAwait(false);
        try
        {
            await chain.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The caller stopped waiting; the sync ends on its own.
        }
        finally
        {
            old.Dispose();
        }
    }

    public void Dispose() => _cancel.Dispose();

    // Sets the update flag of one title again, after its download finished. Without a list that
    // holds the app, the flag stays.
    internal async Task RecheckAsync(uint appId)
    {
        if (installed.Get(appId) is { } manifest && owned.Get(appId) is { } app)
        {
            await ApplyFlagAsync(manifest, app, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task ChainAsync()
    {
        while (true)
        {
            CancellationToken token;
            lock (_lock)
            {
                _again = false;
                token = _cancel.Token;
            }

            await OnceAsync(token).ConfigureAwait(false);
            lock (_lock)
            {
                if (!_again)
                {
                    _running = false;
                    return;
                }
            }
        }
    }

    private async Task OnceAsync(CancellationToken cancellationToken)
    {
        var epoch = owned.Epoch;
        owned.BeginSync();
        publish();
        string? problem = null;
        try
        {
            var snapshot = await source.GetLibraryAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (owned.Epoch == epoch)
            {
                await ApplyAsync(snapshot, epoch, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // A sign-out or the end of the library; nothing is said of it.
        }
        catch (SteamStepException exception)
        {
            problem = exception.Message;
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"The sync ended with {exception.GetType().Name}.");
            problem = LibraryTexts.SyncFailed;
        }

        owned.EndSync(problem);
        publish();
    }

    private async Task ApplyAsync(SteamLibrarySnapshot snapshot, int epoch, CancellationToken cancellationToken)
    {
        var language = await LanguageAsync(cancellationToken).ConfigureAwait(false);
        var syncedAt = time.GetUtcNow();
        owned.Set(snapshot.Apps, language, syncedAt);
        if (snapshot.Unreadable > 0)
        {
            log.Write(LogLevel.Information, LogSource, string.Create(CultureInfo.InvariantCulture, $"{snapshot.Unreadable} apps gave no information that could be read."));
        }

        var byId = snapshot.Apps.ToDictionary(static app => app.AppId);
        foreach (var manifest in installed.All())
        {
            if (byId.TryGetValue(manifest.AppId, out var app))
            {
                await ApplyFlagAsync(manifest, app, cancellationToken).ConfigureAwait(false);
            }
        }

        if (owned.Epoch != epoch)
        {
            return;
        }

        try
        {
            await cache.SaveAsync(snapshot, syncedAt, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Saving the library cache failed with {exception.GetType().Name}.");
        }
    }

    // A title that the sync did not return keeps its flag. A flag is not cleared while an update of
    // the title is unfinished.
    private async Task ApplyFlagAsync(AppManifest manifest, SteamOwnedApp app, CancellationToken cancellationToken)
    {
        if (UpdateCheck.IsNeeded(manifest, app) is not { } needed || (!needed && queue.HasUpdate(manifest.AppId)))
        {
            return;
        }

        try
        {
            await installed.SetUpdateNeededAsync(manifest.AppId, needed, cancellationToken).ConfigureAwait(false);
            if (needed && UpdateCheck.StartsUpdatesByItself)
            {
                await startUpdate(manifest.AppId).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Saving an update flag failed with {exception.GetType().Name}.");
        }
    }

    private async Task<string> LanguageAsync(CancellationToken cancellationToken)
    {
        try
        {
            return SteamLanguages.NameFor((await settings.LoadAsync(cancellationToken).ConfigureAwait(false)).Locale);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Loading the settings failed with {exception.GetType().Name}.");
            return SteamLanguages.Fallback;
        }
    }
}
