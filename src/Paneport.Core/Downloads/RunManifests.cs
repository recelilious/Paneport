// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Gets the manifests of a download: from its folder, else from Steam, saved before any chunk is
// written (section 11). When Steam no longer gives a manifest and nothing is saved yet, the app is
// read again once and the manifests that it has now are taken instead.
internal sealed class RunManifests(RunEnvironment env, DownloadRecord record, DownloadFolder folder, ContentRetry retry, IRunSink sink)
{
    internal async Task<IReadOnlyList<DepotManifestData>> LoadAsync(CancellationToken cancellationToken)
    {
        var refreshed = false;
        while (true)
        {
            var result = new DepotManifestData?[record.Depots.Count];
            var saved = 0;
            try
            {
                for (var i = 0; i < result.Length; i++)
                {
                    var version = record.Depots[i].Version;
                    var manifest = await folder.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false);
                    if (manifest is null)
                    {
                        manifest = await retry.RunAsync(
                            token => env.Content.GetManifestAsync(version, token),
                            fetched => fetched.DepotId == version.DepotId && fetched.ManifestId == version.ManifestId,
                            forManifest: true,
                            cancellationToken).ConfigureAwait(false);
                        await folder.SaveManifestAsync(version, manifest, cancellationToken).ConfigureAwait(false);
                    }

                    result[i] = manifest;
                    saved++;
                }

                return result!;
            }
            catch (ContentGaveUp gaveUp)
            {
                if (!refreshed && saved == 0)
                {
                    refreshed = true;
                    if (await TryTakeCurrentAsync(cancellationToken).ConfigureAwait(false))
                    {
                        continue;
                    }
                }

                if (gaveUp.Failure == DepotContentFailure.NotGranted)
                {
                    throw new RunFailure(DownloadStopReason.NoAccess, DownloadTexts.NoAccess);
                }

                await retry.WaitForSteamAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<bool> TryTakeCurrentAsync(CancellationToken cancellationToken)
    {
        var fresh = await env.RefreshDepots(record, cancellationToken).ConfigureAwait(false);
        if (fresh is null || fresh.Depots.Count == 0 || SameVersions(record.Depots, fresh.Depots))
        {
            return false;
        }

        record.Depots = [.. fresh.Depots];
        record.BuildId = fresh.BuildId;
        sink.RecordChanged(record.Clone());
        await folder.SaveRecordAsync(record.Clone(), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static bool SameVersions(List<DownloadDepot> left, IReadOnlyList<DownloadDepot> right) =>
        left.Count == right.Count
        && left.Zip(right).All(static pair => pair.First.Version == pair.Second.Version);
}
