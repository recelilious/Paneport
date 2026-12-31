// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// The sync of the library list (section 3) and the update flags that follow it (section 11). One
// sync runs at a time, and a request during a sync makes it run once more. A sync that a sign-out
// outlived cannot bring the list back: the list's epoch tells it, and a closed gate turns every
// request away until the next logon opens it again.
internal sealed class LibrarySync(
    ISteamLibrarySource source,
    OwnedApps owned,
    InstalledLibrary installed,
    DownloadQueue queue,
    SteamLibraryCache cache,
    CompatDatabase compat,
    TimeProvider time,
    ILog log,
    Action publish,
    Func<uint, Task> startUpdate) : IDisposable
{
    private const string LogSource = nameof(LibrarySync);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _cacheGate = new(1, 1);
    private CancellationTokenSource _cancel = new();
    private Task _chain = Task.CompletedTask;
    private bool _running;
    private bool _again;
    private bool _closed;
    private int _closings;

    // True while a sign-out or another account has closed the gate.
    internal bool IsClosed
    {
        get
        {
            lock (_lock)
            {
                return _closed;
            }
        }
    }

    // How often the gate was closed. A request that waits for something compares it, so that it also
    // notices a gate that was closed and opened again meanwhile.
    internal int Closings
    {
        get
        {
            lock (_lock)
            {
                return _closings;
            }
        }
    }

    // Closes the gate: a request does nothing, and the running sync does not run once more. The
    // running sync itself is ended by CancelAsync.
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
            _closings++;
            _again = false;
        }
    }

    // Opens the gate again, at the next logon.
    internal void Open()
    {
        lock (_lock)
        {
            _closed = false;
        }
    }

    // Starts a sync, or asks the running one to run once more. The task completes when the last of
    // them has ended. With the gate closed it does nothing.
    internal Task Request()
    {
        lock (_lock)
        {
            if (_closed)
            {
                return Task.CompletedTask;
            }

            if (_running)
            {
                _again = true;
                return _chain;
            }

            // The token is taken here and not when the worker begins: a cancel that comes between
            // the two replaces it, and would miss the sync that it waits for.
            _running = true;
            _again = false;
            var token = _cancel.Token;
            _chain = Task.Run(() => ChainAsync(token), CancellationToken.None);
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

    // Deletes the cache of the list. A save that is running ends first, and one that comes later
    // finds the list's epoch changed, which the caller made before, and writes nothing.
    internal async Task DeleteCacheAsync()
    {
        await _cacheGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            cache.Delete();
        }
        finally
        {
            _cacheGate.Release();
        }
    }

    public void Dispose()
    {
        _cancel.Dispose();
        _cacheGate.Dispose();
    }

    // Sets the update flag of one title again, after its download finished. Without a list that
    // holds the app, the flag stays.
    internal Task RecheckAsync(uint appId) => ApplyFlagAsync(appId, CancellationToken.None);

    private async Task ChainAsync(CancellationToken token)
    {
        var finished = false;
        try
        {
            while (true)
            {
                await OnceAsync(token).ConfigureAwait(false);
                lock (_lock)
                {
                    if (!_again || _closed)
                    {
                        _running = false;
                        finished = true;
                        return;
                    }

                    _again = false;
                    token = _cancel.Token;
                }
            }
        }
        finally
        {
            // Whatever ended the chain, the next request starts a new one.
            if (!finished)
            {
                lock (_lock)
                {
                    _running = false;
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
        string? gap = null;
        try
        {
            var snapshot = await source.GetLibraryAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await ApplyAsync(snapshot, epoch, cancellationToken).ConfigureAwait(false);
            gap = snapshot.NotFetched.Count > 0 && owned.Epoch == epoch ? LibraryTexts.NotFetched(snapshot.NotFetched.Count) : null;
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

        owned.EndSync(problem, gap);
        publish();
    }

    private async Task ApplyAsync(SteamLibrarySnapshot snapshot, int epoch, CancellationToken cancellationToken)
    {
        var language = await InstallLanguage.LoadAsync(compat, null, log, cancellationToken).ConfigureAwait(false);
        var syncedAt = time.GetUtcNow();
        if (owned.Set(snapshot.Apps, snapshot.NotFetched, language, syncedAt, epoch) is not { } apps)
        {
            return;
        }

        foreach (var line in SteamFactsCount.Lines(snapshot.Apps))
        {
            log.Write(LogLevel.Information, LogSource, line);
        }

        if (snapshot.Unreadable > 0)
        {
            log.Write(LogLevel.Information, LogSource, string.Create(CultureInfo.InvariantCulture, $"{snapshot.Unreadable} apps gave no information that could be read."));
        }

        foreach (var manifest in installed.All())
        {
            await ApplyFlagAsync(manifest.AppId, cancellationToken).ConfigureAwait(false);
        }

        // The epoch is checked under the same gate that the deletion of the cache takes, so that a
        // save cannot come after a sign-out deleted the file.
        await _cacheGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (owned.Epoch != epoch)
            {
                return;
            }

            await cache.SaveAsync(snapshot with { Apps = apps }, syncedAt, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Saving the library cache failed with {exception.GetType().Name}.");
        }
        finally
        {
            _cacheGate.Release();
        }
    }

    // A title that the list does not hold, or that the latest sync could not fetch, keeps its flag. A
    // flag is not cleared while an update of
    // the title is unfinished.
    private async Task ApplyFlagAsync(uint appId, CancellationToken cancellationToken)
    {
        bool? decide(AppManifest manifest)
        {
            var needed = owned.GetCurrent(appId) is { } app ? UpdateCheck.IsNeeded(manifest, app) : null;
            return needed == false && queue.HasUpdate(appId) ? null : needed;
        }

        try
        {
            await installed.SetUpdateNeededAsync(appId, decide, cancellationToken).ConfigureAwait(false);
            if (UpdateCheck.StartsUpdatesByItself && installed.Get(appId) is { UpdateNeeded: true })
            {
                await startUpdate(appId).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Saving an update flag failed with {exception.GetType().Name}.");
        }
    }
}
