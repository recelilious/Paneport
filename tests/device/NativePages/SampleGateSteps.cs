// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.DeviceTest.NativePages;

// The page of the Steam gate needs steps to open. The walk asks for none of them.
internal sealed class SampleGateSteps : ISteamGateSteps
{
    public Task<int> CountLicensesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<SteamAppInfo> ReadAppInfoAsync(uint appId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<SteamGrant> GetDepotKeyAsync(uint depotId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<SteamGrant> GetManifestRequestCodeAsync(uint depotId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<ManifestSummary> DownloadManifestAsync(uint depotId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<ChunkRunResult> DownloadChunksAsync(int count, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task DeleteTestDataAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
