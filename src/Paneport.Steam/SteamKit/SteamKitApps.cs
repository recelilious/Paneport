// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Steam.Apps;
using Paneport.Steam.Ports;
using SteamKit2;

namespace Paneport.Steam.SteamKit;

// The app information port over SteamKit2's SteamApps (S2.3.4, S2.3.5 and S7.1.1): PICS access
// tokens, product information of apps and packages, which it copies into the service's own
// key-value tree, and depot keys. PICS may answer one request in several callbacks, so the
// adapter gathers them all before it reads anything.
internal sealed class SteamKitApps(SteamClient client) : ISteamApps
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
        var infos = await GetAppInfosAsync([new ProductRequest(appId, accessToken)], cancellationToken).ConfigureAwait(false);
        return infos.TryGetValue(appId, out var info) ? info : null;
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

    public async Task<IReadOnlyDictionary<uint, KeyValueNode>> GetAppInfosAsync(IReadOnlyList<ProductRequest> apps, CancellationToken cancellationToken)
    {
        CheckBatch(apps);
        var infos = new Dictionary<uint, KeyValueNode>();
        if (apps.Count == 0)
        {
            return infos;
        }

        var callbacks = await ProductInfoAsync(apps, [], cancellationToken).ConfigureAwait(false);
        foreach (var callback in callbacks)
        {
            foreach (var (appId, info) in callback.Apps)
            {
                // An app that Steam gives only as an address (UseHttp) has no tree here.
                if (!info.UseHttp && info.KeyValues is { } keyValues)
                {
                    infos[appId] = Copy(keyValues);
                }
            }
        }

        return infos;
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
            throw new SteamStepException(Connected() ? SteamKitJobs.NoAnswer : SteamKitJobs.ConnectionEnded);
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
