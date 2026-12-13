// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

// The installed titles in memory, over the store of app manifests. A title's manifest is saved from
// one place at a time, because the store's temporary file has a fixed name for each title. An
// app manifest whose install folder is not one plain name counts as missing: no path is made of it.
internal sealed class InstalledLibrary(InstalledTitles store, ILog log)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, AppManifest> _items = [];
    private readonly ConcurrentDictionary<uint, SemaphoreSlim> _gates = new();

    // Raised after the set of installed titles or one of them changed, never with a lock held.
    internal event Action<uint>? Changed;

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        var manifests = await store.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            _items.Clear();
            foreach (var manifest in manifests)
            {
                if (InstallPath.IsFolderName(manifest.InstallFolder))
                {
                    _items[manifest.AppId] = manifest;
                }
                else
                {
                    log.Write(LogLevel.Warning, nameof(InstalledLibrary), $"The app manifest of app {manifest.AppId} names a folder that is not allowed; it counts as missing.");
                }
            }
        }
    }

    internal AppManifest? Get(uint appId)
    {
        lock (_lock)
        {
            return _items.GetValueOrDefault(appId);
        }
    }

    internal IReadOnlyList<AppManifest> All()
    {
        lock (_lock)
        {
            return [.. _items.Values];
        }
    }

    // True when the app manifest of another title names the folder, ignoring letter case.
    internal bool FolderUsedByOther(uint appId, string folder)
    {
        lock (_lock)
        {
            return _items.Values.Any(item => item.AppId != appId && string.Equals(item.InstallFolder, folder, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal async Task SaveAsync(AppManifest manifest, CancellationToken cancellationToken)
    {
        using (await EnterAsync(manifest.AppId, cancellationToken).ConfigureAwait(false))
        {
            await store.SaveAsync(manifest, cancellationToken).ConfigureAwait(false);
            lock (_lock)
            {
                _items[manifest.AppId] = manifest;
            }
        }

        Changed?.Invoke(manifest.AppId);
    }

    // Sets the update flag of an installed title; false when it has none or the flag is the same.
    internal Task<bool> SetUpdateNeededAsync(uint appId, bool needed, CancellationToken cancellationToken) =>
        SetUpdateNeededAsync(appId, _ => needed, cancellationToken);

    // The same with a decision that is made while nothing else changes the title, so that two that
    // decide at once cannot leave the older answer. Null leaves the flag as it is.
    internal async Task<bool> SetUpdateNeededAsync(uint appId, Func<AppManifest, bool?> decide, CancellationToken cancellationToken)
    {
        using (await EnterAsync(appId, cancellationToken).ConfigureAwait(false))
        {
            if (Get(appId) is not { } current || decide(current) is not { } needed || current.UpdateNeeded == needed)
            {
                return false;
            }

            var changed = current with { UpdateNeeded = needed };
            await store.SaveAsync(changed, cancellationToken).ConfigureAwait(false);
            lock (_lock)
            {
                _items[appId] = changed;
            }
        }

        Changed?.Invoke(appId);
        return true;
    }

    // The title counts as not installed from here on; the file follows. A file that cannot be
    // deleted throws, and the title is put back in memory, so that memory says what the disk does.
    internal async Task DeleteAsync(uint appId, CancellationToken cancellationToken)
    {
        try
        {
            using (await EnterAsync(appId, cancellationToken).ConfigureAwait(false))
            {
                AppManifest? removed;
                lock (_lock)
                {
                    _items.Remove(appId, out removed);
                }

                try
                {
                    store.Delete(appId);
                }
                catch
                {
                    if (removed is not null)
                    {
                        lock (_lock)
                        {
                            _items[appId] = removed;
                        }
                    }

                    throw;
                }
            }
        }
        finally
        {
            Changed?.Invoke(appId);
        }
    }

    private async Task<IDisposable> EnterAsync(uint appId, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(appId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Release(gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}
