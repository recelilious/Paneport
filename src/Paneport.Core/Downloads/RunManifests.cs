// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Gets the manifests of a download: from its folder, else from Steam, saved before any chunk is
// written (section 11). When Steam no longer gives a manifest, the app is read again once and the
// manifests that it has now are taken instead, whatever other manifests were had already. Before
// the commit, every manifest is checked once more.
internal sealed class RunManifests(RunEnvironment env, DownloadRecord record, DownloadFolder folder, ContentRetry retry, IRunSink sink)
{
    // Rounds in a row in which every server refused a manifest, with the session logged on.
    private int _refusedRounds;

    internal async Task<IReadOnlyList<DepotManifestData>> LoadAsync(CancellationToken cancellationToken)
    {
        var refreshed = false;
        _refusedRounds = 0;
        while (true)
        {
            var result = new DepotManifestData?[record.Depots.Count];
            try
            {
                for (var i = 0; i < result.Length; i++)
                {
                    var version = record.Depots[i].Version;
                    result[i] = await folder.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false)
                        ?? await FetchAsync(version, cancellationToken).ConfigureAwait(false);
                }

                return result!;
            }
            catch (ContentGaveUp gaveUp)
            {
                // Stale manifests of the older versions that are in the folder stay unused: they
                // are looked up by depot and manifest ID.
                if (!refreshed)
                {
                    // A refresh that got no answer does not count: the next round asks again.
                    var fresh = await env.RefreshDepots(record, cancellationToken).ConfigureAwait(false);
                    refreshed = fresh is not null;
                    if (fresh is not null && await TryTakeAsync(fresh, cancellationToken).ConfigureAwait(false))
                    {
                        continue;
                    }
                }

                await EndOrWaitAsync(gaveUp, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Checks that every manifest of the record is in the folder and whole, just before the phase
    // `committing` is saved, and gets again from Steam and saves each one that is not. The record
    // is not changed here: the files are written, so the manifests must be the same ones.
    internal async Task EnsureSavedAsync(CancellationToken cancellationToken)
    {
        foreach (var depot in record.Depots)
        {
            _refusedRounds = 0;
            var version = depot.Version;
            if (await folder.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            while (true)
            {
                try
                {
                    await FetchAsync(version, cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (ContentGaveUp gaveUp)
                {
                    await EndOrWaitAsync(gaveUp, cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    // Ends the run when Steam does not grant the manifest, or when every server refused it a few
    // rounds in a row, as for a chunk. Any other failure waits for Steam, and the caller asks again.
    private async Task EndOrWaitAsync(ContentGaveUp gaveUp, CancellationToken cancellationToken)
    {
        switch (gaveUp.Failure)
        {
            case DepotContentFailure.NotGranted:
                throw new RunFailure(DownloadStopReason.NoAccess, DownloadTexts.NoAccess);
            case DepotContentFailure.Refused:
                _refusedRounds = retry.IsLoggedOn ? _refusedRounds + 1 : 0;
                if (_refusedRounds >= ContentRetry.RefusedRounds)
                {
                    throw new RunFailure(DownloadStopReason.ContentGone, DownloadTexts.ContentGone);
                }

                break;
            default:
                _refusedRounds = 0;
                break;
        }

        await retry.WaitForSteamAsync(cancellationToken).ConfigureAwait(false);
    }

    // Asks Steam for a manifest and saves it. Gives up with ContentGaveUp.
    private async Task<DepotManifestData> FetchAsync(DepotVersion version, CancellationToken cancellationToken)
    {
        var manifest = await retry.RunAsync(
            token => env.Content.GetManifestAsync(version, token),
            fetched => fetched.DepotId == version.DepotId && fetched.ManifestId == version.ManifestId,
            forManifest: true,
            cancellationToken).ConfigureAwait(false);
        await folder.SaveManifestAsync(version, manifest, cancellationToken).ConfigureAwait(false);
        return manifest;
    }

    // Takes the manifests that the app has now. False when they are the ones that it had.
    private async Task<bool> TryTakeAsync(RefreshedDepots fresh, CancellationToken cancellationToken)
    {
        if (fresh.Depots.Count == 0 || SameVersions(record.Depots, fresh.Depots))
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
