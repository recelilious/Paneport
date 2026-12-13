// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Apps;

namespace Paneport.Steam.Ports;

// App information and depot keys, which the SteamKit2 adapter implements over SteamApps. Each
// call needs a logged-on session. The batched calls take at most MaxBatch IDs, as PICS limits a
// request, and throw ArgumentException for more; the library source splits its work.
internal interface ISteamApps
{
    // The most IDs that one PICS request holds.
    const int MaxBatch = 100;

    // The access token that PICS asks for an app's information, or 0 when the account gets none.
    // It is never logged.
    Task<ulong> GetAppAccessTokenAsync(uint appId, CancellationToken cancellationToken);

    // The access tokens of a batch of apps, by app ID. An app that Steam gives no token for is
    // left out. Never logged.
    Task<IReadOnlyDictionary<uint, ulong>> GetAppAccessTokensAsync(IReadOnlyList<uint> appIds, CancellationToken cancellationToken);

    // The app's information as a key-value tree, or null when Steam returns none for the app.
    Task<KeyValueNode?> GetAppInfoAsync(uint appId, ulong accessToken, CancellationToken cancellationToken);

    // The apps and depots of a batch of packages, each requested with the license's access token.
    // A package that Steam leaves out is left out here.
    Task<IReadOnlyList<PackageContent>> GetPackageContentsAsync(IReadOnlyList<ProductRequest> packages, CancellationToken cancellationToken);

    // The information of a batch of apps, by app ID, from every answer that Steam sent. An app that
    // Steam leaves out, or gives only as an address to fetch it from, is left out.
    Task<IReadOnlyDictionary<uint, KeyValueNode>> GetAppInfosAsync(IReadOnlyList<ProductRequest> apps, CancellationToken cancellationToken);

    Task<DepotKeyResult> GetDepotKeyAsync(uint depotId, uint appId, CancellationToken cancellationToken);
}
