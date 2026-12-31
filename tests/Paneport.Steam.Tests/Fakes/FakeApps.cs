// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Apps;
using Paneport.Steam.Ports;

namespace Paneport.Steam.Tests.Fakes;

// App and package information and depot keys that a test sets up. It records each batch that is
// asked for, with the access tokens that came with it, and refuses a batch above the limit as the
// adapter does.
internal sealed class FakeApps : ISteamApps
{
    private readonly Lock _lock = new();
    private readonly List<IReadOnlyList<ProductRequest>> _packageBatches = [];
    private readonly List<IReadOnlyList<ProductRequest>> _appBatches = [];
    private readonly List<IReadOnlyList<uint>> _tokenBatches = [];
    private int _depotKeyCalls;

    public ulong AccessToken { get; set; } = 7;

    // The access token of an app that differs from the default.
    public Dictionary<uint, ulong> AppTokens { get; } = [];

    public Dictionary<uint, KeyValueNode> Infos { get; } = [];

    // The apps that Steam gives only an address for, from which the information cannot be fetched.
    public HashSet<uint> NotFetched { get; } = [];

    // The apps whose information Steam marks as incomplete, since it wanted a token.
    public HashSet<uint> MissingToken { get; } = [];

    // What the packages hold, by package ID. A package that is not here is one that Steam leaves out.
    public Dictionary<uint, PackageContent> Packages { get; } = [];

    public DepotKeyResult DepotKey { get; set; } = new(SteamResult.AccessDenied, null);

    // A key per depot, when a test wants them to differ; each call returns a copy, as Steam's answer
    // is a new array each time.
    public Dictionary<uint, byte[]> DepotKeys { get; } = [];

    public ulong? AccessTokenAsked { get; private set; }

    // When set, every request that needs Steam fails with it.
    public Exception? Failure { get; set; }

    // Runs before a depot key is returned; a test can hold the answer there.
    public Func<Task>? BeforeDepotKey { get; set; }

    public int DepotKeyCalls => Volatile.Read(ref _depotKeyCalls);

    public IReadOnlyList<IReadOnlyList<ProductRequest>> PackageBatches
    {
        get
        {
            lock (_lock)
            {
                return [.. _packageBatches];
            }
        }
    }

    public IReadOnlyList<IReadOnlyList<ProductRequest>> AppBatches
    {
        get
        {
            lock (_lock)
            {
                return [.. _appBatches];
            }
        }
    }

    public IReadOnlyList<IReadOnlyList<uint>> TokenBatches
    {
        get
        {
            lock (_lock)
            {
                return [.. _tokenBatches];
            }
        }
    }

    public Task<ulong> GetAppAccessTokenAsync(uint appId, CancellationToken cancellationToken) => Task.FromResult(AccessToken);

    public Task<IReadOnlyDictionary<uint, ulong>> GetAppAccessTokensAsync(IReadOnlyList<uint> appIds, CancellationToken cancellationToken)
    {
        Check(appIds.Count);
        lock (_lock)
        {
            _tokenBatches.Add([.. appIds]);
        }

        IReadOnlyDictionary<uint, ulong> tokens = appIds.ToDictionary(id => id, id => AppTokens.TryGetValue(id, out var token) ? token : AccessToken);
        return Task.FromResult(tokens);
    }

    public Exception? AppInfoFailure { get; set; }

    public Task<KeyValueNode?> GetAppInfoAsync(uint appId, ulong accessToken, CancellationToken cancellationToken)
    {
        if (AppInfoFailure is { } failure)
        {
            throw failure;
        }

        AccessTokenAsked = accessToken;
        return Task.FromResult(Infos.TryGetValue(appId, out var info) ? info : null);
    }

    public Task<IReadOnlyList<PackageContent>> GetPackageContentsAsync(IReadOnlyList<ProductRequest> packages, CancellationToken cancellationToken)
    {
        Check(packages.Count);
        lock (_lock)
        {
            _packageBatches.Add([.. packages]);
        }

        IReadOnlyList<PackageContent> contents = [.. packages.Where(request => Packages.ContainsKey(request.Id)).Select(request => Packages[request.Id])];
        return Task.FromResult(contents);
    }

    public Task<AppInfoBatch> GetAppInfosAsync(IReadOnlyList<ProductRequest> apps, CancellationToken cancellationToken)
    {
        Check(apps.Count);
        lock (_lock)
        {
            _appBatches.Add([.. apps]);
        }

        var infos = apps
            .Where(request => Infos.ContainsKey(request.Id))
            .ToDictionary(request => request.Id, request => Infos[request.Id]);
        return Task.FromResult(new AppInfoBatch(infos, apps.Select(request => request.Id).Where(NotFetched.Contains).ToHashSet())
        {
            MissingToken = apps.Select(request => request.Id).Where(MissingToken.Contains).ToHashSet(),
        });
    }

    public async Task<DepotKeyResult> GetDepotKeyAsync(uint depotId, uint appId, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _depotKeyCalls);
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (BeforeDepotKey is { } before)
        {
            await before();
        }

        return DepotKeys.TryGetValue(depotId, out var key) ? new DepotKeyResult(SteamResult.OK, [.. key]) : DepotKey;
    }

    private void Check(int count)
    {
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (count > ISteamApps.MaxBatch)
        {
            throw new ArgumentException("A request holds too many IDs.");
        }
    }
}
