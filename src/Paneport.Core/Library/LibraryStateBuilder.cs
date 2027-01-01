// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Core.Library;

// Makes the state that the library publishes. A change of the titles builds the list again; a change
// of progress alone replaces the one title that it concerns, so that a library of thousands of
// titles is not built four times a second. Not thread-safe; the library calls it one at a time.
internal sealed class LibraryStateBuilder(OwnedApps owned, InstalledLibrary installed, Func<uint, DownloadTimes?> lastDownloadOf)
{
    private SteamTitle[] _titles = [];
    private Dictionary<uint, int> _index = [];

    // Builds the state with the whole title list.
    internal SteamLibraryState Build(IReadOnlyList<EntryView> downloads, Func<SteamLibraryState, SteamLibraryState> decorate)
    {
        var views = downloads.ToDictionary(static view => view.AppId);
        var manifests = installed.All().ToDictionary(static manifest => manifest.AppId);
        var ids = new HashSet<uint>(owned.Ids());
        ids.UnionWith(manifests.Keys);
        var titles = new List<SteamTitle>(ids.Count);
        foreach (var id in ids)
        {
            titles.Add(TitleOf(id, manifests.GetValueOrDefault(id), views.GetValueOrDefault(id)));
        }

        titles.Sort(static (a, b) =>
        {
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.AppId.CompareTo(b.AppId);
        });
        _titles = [.. titles];
        _index = new Dictionary<uint, int>(_titles.Length);
        for (var i = 0; i < _titles.Length; i++)
        {
            _index[_titles[i].AppId] = i;
        }

        return decorate(new SteamLibraryState(_titles, DownloadsOf(downloads)));
    }

    // Builds the state after progress changed for these titles: only they are made again.
    internal SteamLibraryState Replace(IReadOnlyList<EntryView> downloads, IReadOnlyCollection<uint> changed, Func<SteamLibraryState, SteamLibraryState> decorate)
    {
        var titles = (SteamTitle[])_titles.Clone();
        foreach (var id in changed)
        {
            if (_index.TryGetValue(id, out var at))
            {
                titles[at] = TitleOf(id, installed.Get(id), downloads.FirstOrDefault(view => view.AppId == id));
            }
        }

        _titles = titles;
        return decorate(new SteamLibraryState(_titles, DownloadsOf(downloads)));
    }

    private SteamTitle TitleOf(uint appId, AppManifest? manifest, EntryView? view)
    {
        var facts = owned.Facts(appId);
        var isInstalled = manifest is not null;
        var install = view is not null
            ? StateOf(view)
            : isInstalled
                ? (manifest!.UpdateNeeded ? InstallState.UpdatePending : InstallState.Installed)
                : InstallState.NotInstalled;
        return new SteamTitle(
            appId,
            manifest?.Name ?? facts?.App.Name ?? view?.Name ?? LibraryTexts.UnnamedApp(appId),
            facts?.App.Type ?? string.Empty,
            install)
        {
            IsOwned = facts is not null,
            IsInstalled = isInstalled,
            IsUpdatePending = isInstalled && (manifest!.UpdateNeeded || view is { IsUpdate: true }),
            Size = isInstalled ? (long)manifest!.SizeOnDisk : facts?.Size,
            InstallProblem = isInstalled || view is not null ? null : facts?.Problem,
            LastDownload = isInstalled ? lastDownloadOf(appId) : null,
            Cover = facts?.App.Cover,
        };
    }

    private static InstallState StateOf(EntryView view)
    {
        var progress = ProgressOf(view);
        return view.Status switch
        {
            EntryStatus.Active => InstallState.Downloading(progress),
            EntryStatus.Queued => InstallState.Queued(progress),
            EntryStatus.Paused => InstallState.Paused(progress),
            _ => InstallState.Failed(progress),
        };
    }

    private static double ProgressOf(EntryView view) =>
        view.Total is > 0 and var total ? Math.Clamp((double)view.Written / total, 0, 1) : 0;

    private static SteamDownload[] DownloadsOf(IReadOnlyList<EntryView> views) =>
        [.. views.Select(static view => new SteamDownload(
            view.AppId,
            view.Name,
            view.Status switch
            {
                EntryStatus.Active => InstallStatus.Downloading,
                EntryStatus.Queued => InstallStatus.Queued,
                EntryStatus.Paused => InstallStatus.Paused,
                _ => InstallStatus.Failed,
            })
        {
            IsUpdate = view.IsUpdate,
            WrittenBytes = view.Written,
            TotalBytes = view.Total,
            BytesPerSecond = view.BytesPerSecond,
            Note = view.Note,
            WaitsFor = view.WaitsFor,
            IsFinishing = view.Finishing,
        })];
}
