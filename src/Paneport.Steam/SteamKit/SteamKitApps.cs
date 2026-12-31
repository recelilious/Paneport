// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Steam.Apps;
using Paneport.Steam.Ports;
using SteamKit2;

namespace Paneport.Steam.SteamKit;

// The app information port over SteamKit2's SteamApps (S2.3.4, S2.3.5 and S7.1.1): PICS access
// tokens, product information of apps and packages, which it copies into the service's own
// key-value tree, and depot keys. An app's information that Steam gives as an address comes through
// AppInfoDownload. PICS may answer one request in several callbacks, so the
// adapter gathers them all before it reads anything.
internal sealed class SteamKitApps(SteamClient client, AppInfoDownload download) : ISteamApps
{
    private readonly SteamApps _apps = client.GetRequiredHandler<SteamApps>();

    public async Task<ulong> GetAppAccessTokenAsync(uint appId, CancellationToken cancellationToken)
    {
        var tokens = await GetAppAccessTokensAsync([appId], cancellationToken).ConfigureAwait(false);
        return tokens.TryGetValue(appId, out var token) ? token : 0;
    }

    public async Task<IReadOnlyDictionary<uint, ulong>> GetAppAccessTokensAsync(IReadOnlyList<uint> appIds, CancellationToken cancellationToken)
    {
        CheckBatch(appIds);
        if (appIds.Count == 0)
        {
            return new Dictionary<uint, ulong>();
        }

        var tokens = await SteamKitJobs.StepAsync(
            () => SteamKitJobs.WaitAsync(_apps.PICSGetAccessTokens(appIds, Array.Empty<uint>()).ToTask(), cancellationToken),
            Connected,
            cancellationToken).ConfigureAwait(false);
        return new Dictionary<uint, ulong>(tokens.AppTokens);
    }

    public async Task<KeyValueNode?> GetAppInfoAsync(uint appId, ulong accessToken, CancellationToken cancellationToken)
    {
        var batch = await GetAppInfosAsync([new ProductRequest(appId, accessToken)], cancellationToken).ConfigureAwait(false);
        if (batch.NotFetched.Contains(appId))
        {
            throw SteamStepException.Of(() => AppInfoBatch.NotFetchedMessage);
        }

        return batch.Infos.TryGetValue(appId, out var info) ? info : null;
    }

    public async Task<IReadOnlyList<PackageContent>> GetPackageContentsAsync(IReadOnlyList<ProductRequest> packages, CancellationToken cancellationToken)
    {
        CheckBatch(packages);
        var contents = new List<PackageContent>();
        if (packages.Count == 0)
        {
            return contents;
        }

        var callbacks = await ProductInfoAsync([], packages, cancellationToken).ConfigureAwait(false);
        foreach (var callback in callbacks)
        {
            foreach (var (packageId, info) in callback.Packages)
            {
                if (info.KeyValues is { } keyValues)
                {
                    contents.Add(PackageReader.Read(packageId, Copy(keyValues)));
                }
            }
        }

        return contents;
    }

    public async Task<AppInfoBatch> GetAppInfosAsync(IReadOnlyList<ProductRequest> apps, CancellationToken cancellationToken)
    {
        CheckBatch(apps);
        if (apps.Count == 0)
        {
            return new AppInfoBatch(new Dictionary<uint, KeyValueNode>(), new HashSet<uint>());
        }

        var callbacks = await ProductInfoAsync(apps, [], cancellationToken).ConfigureAwait(false);
        return await ReadAppsAsync(callbacks, cancellationToken).ConfigureAwait(false);
    }

    // The apps of the callbacks: those whose information Steam sent, and those that it gave an address
    // for, which SteamKit2 marks with UseHttp and an empty tree.
    internal async Task<AppInfoBatch> ReadAppsAsync(
        IReadOnlyList<SteamApps.PICSProductInfoCallback> callbacks,
        CancellationToken cancellationToken)
    {
        var infos = new Dictionary<uint, KeyValueNode>();
        var addresses = new Dictionary<uint, AppInfoDownload.Request>();
        var missingToken = new HashSet<uint>();
        foreach (var callback in callbacks)
        {
            foreach (var (appId, info) in callback.Apps)
            {
                if (info.MissingToken)
                {
                    missingToken.Add(appId);
                }

                if (info.KeyValues is { } keyValues && (!info.UseHttp || keyValues.Children.Count > 0))
                {
                    infos[appId] = Copy(keyValues);
                }
                else if (info.UseHttp)
                {
                    addresses[appId] = new AppInfoDownload.Request(appId, info.HttpUri, info.SHAHash);
                }
            }
        }

        var requests = addresses.Values.Where(request => !infos.ContainsKey(request.AppId)).ToList();
        var fetched = await download.FetchAsync(requests, cancellationToken).ConfigureAwait(false);
        foreach (var (appId, tree) in fetched)
        {
            infos[appId] = Copy(tree);
        }

        return new AppInfoBatch(infos, requests.Select(request => request.AppId).Where(id => !fetched.ContainsKey(id)).ToHashSet())
        {
            MissingToken = missingToken,
        };
    }

    public async Task<DepotKeyResult> GetDepotKeyAsync(uint depotId, uint appId, CancellationToken cancellationToken)
    {
        var callback = await SteamKitJobs.StepAsync(
            () => SteamKitJobs.WaitAsync(_apps.GetDepotDecryptionKey(depotId, appId).ToTask(), cancellationToken),
            Connected,
            cancellationToken).ConfigureAwait(false);
        return new DepotKeyResult((SteamResult)(int)callback.Result, callback.DepotKey);
    }

    // Every callback that answers one request. A request that Steam does not finish answering in
    // time fails, since a half read library would look like a smaller one.
    private async Task<IReadOnlyList<SteamApps.PICSProductInfoCallback>> ProductInfoAsync(
        IReadOnlyList<ProductRequest> apps,
        IReadOnlyList<ProductRequest> packages,
        CancellationToken cancellationToken)
    {
        var appRequests = apps.Select(request => new SteamApps.PICSRequest(request.Id, request.AccessToken)).ToList();
        var packageRequests = packages.Select(request => new SteamApps.PICSRequest(request.Id, request.AccessToken)).ToList();
        var set = await SteamKitJobs.StepAsync(
            () => SteamKitJobs.WaitAsync(_apps.PICSGetProductInfo(appRequests, packageRequests, false).ToTask(), cancellationToken),
            Connected,
            cancellationToken).ConfigureAwait(false);
        if (!set.Complete)
        {
            throw SteamStepException.Of(() => Connected() ? SteamKitJobs.NoAnswer : SteamKitJobs.ConnectionEnded);
        }

        return set.Results ?? [];
    }

    private static void CheckBatch<T>(IReadOnlyList<T> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count > ISteamApps.MaxBatch)
        {
            throw new ArgumentException($"A request holds at most {ISteamApps.MaxBatch} IDs.", nameof(ids));
        }
    }

    private bool Connected() => client.IsConnected;

    // A node with children keeps them; any other node keeps its value.
    private static KeyValueNode Copy(KeyValue node) =>
        node.Children.Count > 0
            ? new KeyValueNode(node.Name ?? string.Empty, [.. node.Children.Select(Copy)])
            : new KeyValueNode(node.Name ?? string.Empty, node.Value);
}
