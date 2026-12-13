// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// The apps of the account's latest list, with what a page needs to say of each: the size of an
// install, or why the title cannot be installed. The depot choice is made once when the list
// arrives, and not each time the state is built. The sync's state lives here too.
internal sealed class OwnedApps
{
    private readonly Lock _lock = new();
    private Dictionary<uint, Entry> _apps = [];
    private int _epoch;

    internal bool IsSyncing { get; private set; }

    internal DateTimeOffset? SyncedAt { get; private set; }

    internal string? Problem { get; private set; }

    // Changes whenever a sign-out ends the account's list, so that a sync that began before it
    // cannot bring the list back.
    internal int Epoch
    {
        get
        {
            lock (_lock)
            {
                return _epoch;
            }
        }
    }

    internal bool Contains(uint appId)
    {
        lock (_lock)
        {
            return _apps.ContainsKey(appId);
        }
    }

    internal SteamOwnedApp? Get(uint appId)
    {
        lock (_lock)
        {
            return _apps.TryGetValue(appId, out var entry) ? entry.App : null;
        }
    }

    internal IReadOnlyList<uint> Ids()
    {
        lock (_lock)
        {
            return [.. _apps.Keys];
        }
    }

    // What a page says of an owned app that is not installed: its size, or why it cannot be.
    internal (SteamOwnedApp App, long? Size, string? Problem)? Facts(uint appId)
    {
        lock (_lock)
        {
            return _apps.TryGetValue(appId, out var entry) ? (entry.App, entry.Size, entry.Problem) : null;
        }
    }

    internal void Set(IReadOnlyList<SteamOwnedApp> apps, string language, DateTimeOffset? syncedAt)
    {
        var next = new Dictionary<uint, Entry>(apps.Count);
        foreach (var app in apps)
        {
            var choice = DepotChoice.Choose(app, language, InstallPath.IsFolderName);
            next[app.AppId] = new Entry(
                app,
                choice.TotalSize is { } size && size <= long.MaxValue ? (long)size : null,
                choice.CanInstall ? null : LibraryTexts.Of(choice.Problem));
        }

        lock (_lock)
        {
            _apps = next;
            SyncedAt = syncedAt ?? SyncedAt;
        }
    }

    // Forgets the list: after a sign-out no title of the account is known.
    internal void Clear()
    {
        lock (_lock)
        {
            _apps = [];
            SyncedAt = null;
            Problem = null;
            _epoch++;
        }
    }

    internal void BeginSync()
    {
        lock (_lock)
        {
            IsSyncing = true;
        }
    }

    internal void EndSync(string? problem)
    {
        lock (_lock)
        {
            IsSyncing = false;
            Problem = problem;
        }
    }

    private sealed record Entry(SteamOwnedApp App, long? Size, string? Problem);
}
