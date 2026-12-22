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

    internal string? Gap { get; private set; }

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

    // The app as Steam gave it last, or null when the latest sync could not read it: what an earlier
    // one read can be older than the installed files, so it says nothing of an update.
    internal SteamOwnedApp? GetCurrent(uint appId)
    {
        lock (_lock)
        {
            return _apps.TryGetValue(appId, out var entry) && !entry.IsKept ? entry.App : null;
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

    // Takes a list, unless a sign-out has ended the list of that epoch meanwhile. An app that could not
    // be fetched stays as the list before had it. Returns the apps of the new list, or null without one.
    internal IReadOnlyList<SteamOwnedApp>? Set(
        IReadOnlyList<SteamOwnedApp> apps,
        IReadOnlyList<uint> notFetched,
        string language,
        DateTimeOffset? syncedAt,
        int epoch)
    {
        var next = new Dictionary<uint, Entry>(apps.Count);
        foreach (var app in apps)
        {
            next[app.AppId] = EntryOf(app, language);
        }

        lock (_lock)
        {
            if (_epoch != epoch)
            {
                return null;
            }

            foreach (var appId in notFetched)
            {
                if (!next.ContainsKey(appId) && _apps.TryGetValue(appId, out var last))
                {
                    next[appId] = EntryOf(last.App, language) with { IsKept = true };
                }
            }

            _apps = next;
            SyncedAt = syncedAt ?? SyncedAt;
            return [.. next.Values.Select(static entry => entry.App)];
        }
    }

    // Takes what Steam says now of one app of the list, so that a title that was installed from it is
    // not compared with the older facts of the last sync.
    internal void Refresh(SteamOwnedApp app, string language)
    {
        var entry = EntryOf(app, language);
        lock (_lock)
        {
            if (_apps.ContainsKey(app.AppId))
            {
                _apps[app.AppId] = entry;
            }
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
            Gap = null;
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

    internal void EndSync(string? problem, string? gap)
    {
        lock (_lock)
        {
            IsSyncing = false;
            Problem = problem;
            Gap = gap;
        }
    }

    private static Entry EntryOf(SteamOwnedApp app, string language)
    {
        var choice = DepotChoice.Choose(app, language, InstallPath.IsFolderName);
        return new Entry(
            app,
            choice.TotalSize is { } size && size <= long.MaxValue ? (long)size : null,
            choice.CanInstall ? null : LibraryTexts.Of(choice.Problem));
    }

    private sealed record Entry(SteamOwnedApp App, long? Size, string? Problem)
    {
        // True while the app is one that the latest sync could not fetch.
        public bool IsKept { get; init; }
    }
}
