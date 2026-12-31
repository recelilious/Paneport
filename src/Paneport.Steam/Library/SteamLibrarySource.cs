// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Steam.Apps;
using Paneport.Steam.Logging;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using static System.FormattableString;

namespace Paneport.Steam.Library;

// The account's library from Steam's product information (S7.1.1, library-and-downloads.md
// section 3): the licenses that count give packages, the packages give apps and depots, and the
// apps give names, types and depots. Packages and apps are read in batches of at most 100, each
// batch dropped before the next, so that an account with thousands of apps never holds all of
// Steam's key-value trees at once. Logs hold counts only.
internal sealed class SteamLibrarySource : ISteamLibrarySource
{
    private const string LogSource = "SteamLibrary";

    private readonly SteamSession _session;
    private readonly ISteamApps _apps;
    private readonly RedactingLog _log;
    private readonly Lock _lock = new();

    // The owned sets of the license list last read, kept so that GetAppAsync does not read every
    // package again.
    private OwnedSets? _owned;

    public SteamLibrarySource(SteamSession session, ISteamApps apps, RedactingLog log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _apps = apps;
        _log = log;
        session.LicensesChanged += (_, _) =>
        {
            Forget();
            LicensesChanged?.Invoke(this, EventArgs.Empty);
        };
        session.StatusChanged += (_, _) =>
        {
            if (session.Status.State is SteamSessionState.SignedOut or SteamSessionState.SigningOut)
            {
                Forget();
            }
        };
    }

    public event EventHandler? LicensesChanged;

    public async Task<SteamLibrarySnapshot> GetLibraryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var owned = await OwnedAsync(cancellationToken).ConfigureAwait(false);
            var (apps, unreadable, notFetched) = await ReadAppsAsync([.. owned.Apps.Order()], owned, cancellationToken).ConfigureAwait(false);
            var covers = apps.Count(static app => app.Cover is not null);
            _log.Write(
                LogLevel.Information,
                LogSource,
                Invariant($"Read the library: {owned.Apps.Count} owned apps, {apps.Count} with Windows depots, {unreadable} unreadable, {notFetched.Count} of them not fetched. {covers} of the apps name a cover."));
            return new SteamLibrarySnapshot(apps, unreadable) { NotFetched = notFetched };
        }
        catch (Exception exception) when (Translate(exception, cancellationToken) is { } failure)
        {
            throw failure;
        }
    }

    public async Task<SteamOwnedApp?> GetAppAsync(uint appId, CancellationToken cancellationToken)
    {
        try
        {
            var owned = await OwnedAsync(cancellationToken).ConfigureAwait(false);
            if (!owned.Apps.Contains(appId))
            {
                return null;
            }

            var (apps, _, notFetched) = await ReadAppsAsync([appId], owned, cancellationToken).ConfigureAwait(false);
            if (notFetched.Count > 0)
            {
                throw SteamStepException.Of(() => AppInfoBatch.NotFetchedMessage);
            }

            return apps.Count == 0 ? null : apps[0];
        }
        catch (Exception exception) when (Translate(exception, cancellationToken) is { } failure)
        {
            throw failure;
        }
    }

    // The cancel of the caller and the step exceptions stay as they are; anything else that a
    // port throws becomes a plain failure whose message names nothing, and only its type is logged.
    private SteamStepException? Translate(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is SteamStepException or ArgumentException || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            return null;
        }

        _log.Write(LogLevel.Warning, LogSource, $"Reading the library failed with {exception.GetType().Name}.");
        return SteamStepException.Of(() => SteamTexts.LibraryUnreadable, exception);
    }

    private void Forget()
    {
        lock (_lock)
        {
            _owned = null;
        }
    }

    // The apps and depots of the packages that the licenses give, from the last read when the
    // license list is still the same one.
    // True when the account's licenses hold the app, and null when they do not say so.
    internal async Task<bool?> HasAppAsync(uint appId, CancellationToken cancellationToken) =>
        (await OwnedAsync(cancellationToken).ConfigureAwait(false)).Apps.Contains(appId) ? true : null;

    private async Task<OwnedSets> OwnedAsync(CancellationToken cancellationToken)
    {
        if (!_session.IsLoggedOn)
        {
            throw SteamStepException.Of(() => SteamTexts.SignInFirst);
        }

        var list = await _session.GetLicensesAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (_owned is { } known && ReferenceEquals(known.List, list))
            {
                return known;
            }
        }

        var requests = list.Counting()
            .GroupBy(license => license.PackageId)
            .Select(group => new ProductRequest(group.Key, group.Max(license => license.AccessToken)))
            .ToList();
        var apps = new HashSet<uint>();
        var depots = new HashSet<uint>();
        var described = 0;
        var withoutApps = 0;
        foreach (var batch in requests.Chunk(ISteamApps.MaxBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var contents = await _apps.GetPackageContentsAsync(batch, cancellationToken).ConfigureAwait(false);
            described += contents.Count;
            foreach (var content in contents)
            {
                withoutApps += content.AppIds.Count == 0 ? 1 : 0;
                apps.UnionWith(content.AppIds);
                depots.UnionWith(content.DepotIds);
            }
        }

        _log.Write(
            LogLevel.Information,
            LogSource,
            Invariant($"Read {requests.Count} packages of {list.Count} licenses: {apps.Count} apps, {depots.Count} depots. Steam described {described} of the packages, {withoutApps} of them without an app."));
        var owned = new OwnedSets(list, apps, depots);

        // A read in which Steam left packages out is not kept, so that the next one asks for them again.
        if (described == requests.Count)
        {
            lock (_lock)
            {
                _owned = owned;
            }
        }

        return owned;
    }

    // The apps of the IDs that have at least one owned Windows depot, how many gave no information
    // that could be read, and those of them whose information could not be fetched.
    private async Task<(List<SteamOwnedApp> Apps, int Unreadable, List<uint> NotFetched)> ReadAppsAsync(
        IReadOnlyList<uint> appIds,
        OwnedSets owned,
        CancellationToken cancellationToken)
    {
        var read = new List<LibraryAppInfo>();
        var leftOut = new List<LibraryAppInfo>();
        var unreadable = 0;
        var notFetched = new List<uint>();
        foreach (var batch in appIds.Chunk(ISteamApps.MaxBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var infos = await ReadInfosAsync(batch, cancellationToken).ConfigureAwait(false);
            foreach (var appId in batch)
            {
                // The tree is dropped with the batch; only the small record stays.
                if (!infos.Infos.TryGetValue(appId, out var tree) || AppInfoReader.ReadLibraryApp(appId, tree, infos.MissingToken.Contains(appId)) is not { } app)
                {
                    unreadable++;
                    if (infos.NotFetched.Contains(appId))
                    {
                        notFetched.Add(appId);
                    }

                    continue;
                }

                (app.Depots.Any(depot => IsInstallable(depot, owned)) ? read : leftOut).Add(app);
            }
        }

        LogLeftOut(leftOut);

        // An app with a depot of another app whose information could not be fetched is left out as well:
        // without the manifest it would look like a title that has nothing to install.
        var (taken, keys, missing) = await ReadTakenManifestsAsync(read, cancellationToken).ConfigureAwait(false);
        var incomplete = read
            .Where(app => app.Depots.Any(depot => IsInstallable(depot, owned) && TakenFrom(depot) is { } other && missing.Contains(other)))
            .Select(app => app.AppId)
            .ToHashSet();
        notFetched.AddRange(incomplete);
        var apps = read.Where(app => !incomplete.Contains(app.AppId)).Select(app => Build(app, owned, taken, keys)).ToList();
        return (apps, unreadable + incomplete.Count, notFetched);
    }

    // Why owned apps are not in the list, as numbers only: they have no Windows depot, or they have one
    // and no package of the account holds it.
    private void LogLeftOut(List<LibraryAppInfo> leftOut)
    {
        if (leftOut.Count == 0)
        {
            return;
        }

        var withoutWindows = leftOut.Where(app => !app.Depots.Any(depot => depot.IsWindows)).ToList();
        var notHeld = leftOut.Count - withoutWindows.Count;
        var games = leftOut.Count(IsGame);
        var gamesWithoutWindows = withoutWindows.Count(IsGame);
        _log.Write(
            LogLevel.Information,
            LogSource,
            Invariant($"Left out {leftOut.Count} owned apps: {withoutWindows.Count} without a Windows depot, {gamesWithoutWindows} of them games, and {notHeld} whose Windows depots no package holds, {games - gamesWithoutWindows} of them games."));
    }

    private static bool IsGame(LibraryAppInfo app) => app.Type == "game";

    // The information of a batch of apps, with their access tokens.
    private async Task<AppInfoBatch> ReadInfosAsync(IReadOnlyList<uint> appIds, CancellationToken cancellationToken)
    {
        var tokens = await _apps.GetAppAccessTokensAsync(appIds, cancellationToken).ConfigureAwait(false);
        var requests = appIds.Select(id => new ProductRequest(id, tokens.TryGetValue(id, out var token) ? token : 0)).ToList();
        return await _apps.GetAppInfosAsync(requests, cancellationToken).ConfigureAwait(false);
    }

    // The manifests of depots that an app takes from another app (depotfromapp) without sharing the
    // install, from that other app's information, read in batches as well, the keys of each such
    // app that may mark CEG, and the other apps whose information could not be fetched.
    private async Task<(
        Dictionary<(uint AppId, uint DepotId), (ulong? ManifestId, ulong? Size)> Taken,
        Dictionary<uint, SteamCegKeys> Keys,
        HashSet<uint> Missing)> ReadTakenManifestsAsync(
        List<LibraryAppInfo> apps,
        CancellationToken cancellationToken)
    {
        var wanted = new Dictionary<uint, HashSet<uint>>();
        foreach (var depot in apps.SelectMany(app => app.Depots))
        {
            if (TakenFrom(depot) is { } other)
            {
                if (!wanted.TryGetValue(other, out var depots))
                {
                    wanted[other] = depots = [];
                }

                depots.Add(depot.DepotId);
            }
        }

        var taken = new Dictionary<(uint AppId, uint DepotId), (ulong? ManifestId, ulong? Size)>();
        var keys = new Dictionary<uint, SteamCegKeys>();
        var missing = new HashSet<uint>();
        foreach (var batch in wanted.Keys.Order().Chunk(ISteamApps.MaxBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var infos = await ReadInfosAsync(batch, cancellationToken).ConfigureAwait(false);
            missing.UnionWith(infos.NotFetched);
            foreach (var otherId in batch)
            {
                infos.Infos.TryGetValue(otherId, out var tree);
                keys[otherId] = AppInfoReader.ReadKeys(tree, infos.MissingToken.Contains(otherId));
                foreach (var depotId in wanted[otherId])
                {
                    taken[(otherId, depotId)] = AppInfoReader.ReadDepotManifest(tree, depotId);
                }
            }
        }

        return (taken, keys, missing);
    }

    private static bool IsInstallable(LibraryDepotInfo depot, OwnedSets owned) => depot.IsWindows && owned.Depots.Contains(depot.DepotId);

    // The app that a depot's manifest comes from, when it is another one and the install is not shared.
    private static uint? TakenFrom(LibraryDepotInfo depot) => depot.IsSharedInstall ? null : depot.DepotFromApp;

    private static SteamOwnedApp Build(
        LibraryAppInfo app,
        OwnedSets owned,
        Dictionary<(uint AppId, uint DepotId), (ulong? ManifestId, ulong? Size)> taken,
        Dictionary<uint, SteamCegKeys> keys)
    {
        // The keys of the title and of every app that a depot comes from which it may install.
        var ceg = app.Depots
            .Where(depot => IsInstallable(depot, owned))
            .Select(TakenFrom)
            .OfType<uint>()
            .Aggregate(app.Facts.Keys, (all, other) => all.CombineWith(keys[other]));
        var depots = new List<SteamAppDepot>(app.Depots.Count);
        foreach (var depot in app.Depots)
        {
            var contentApp = app.AppId;
            var manifest = depot.ManifestId;
            var size = depot.Size;
            if (TakenFrom(depot) is { } other)
            {
                contentApp = other;
                (manifest, var otherSize) = taken.GetValueOrDefault((other, depot.DepotId));
                size = otherSize ?? size;
            }

            depots.Add(new SteamAppDepot(depot.DepotId, contentApp, manifest, size)
            {
                IsOwned = owned.Depots.Contains(depot.DepotId),
                IsWindows = depot.IsWindows,
                Architecture = depot.Architecture,
                Language = depot.Language,
                DlcAppId = depot.DlcAppId,
                IsLowViolence = depot.IsLowViolence,
                IsSharedInstall = depot.IsSharedInstall,
            });
        }

        return new SteamOwnedApp(app.AppId, app.Name, app.Type, app.InstallFolder, app.BuildId, depots)
        {
            Cover = app.Cover,
            Facts = app.Facts with { Keys = ceg },
        };
    }

    // The apps and depots that the packages of the counting licenses hold, for one license list.
    private sealed record OwnedSets(SteamLicenseList List, HashSet<uint> Apps, HashSet<uint> Depots);
}
