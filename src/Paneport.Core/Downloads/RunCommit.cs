// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Downloads;

// The commit of an install or an update (sections 10 and 11), written so that a run can start at
// it after a stop at any point: each step looks at the disk and does what is still to do. Nothing
// here is cancelled, so a title is never left half moved by a request.
internal sealed class RunCommit(RunEnvironment env, DownloadRecord record, DownloadFolder folder)
{
    internal async Task RunAsync()
    {
        var versions = record.Depots.Select(static depot => depot.Version).ToList();
        var installedFolder = env.Folders.InstalledManifestsOf(record.AppId);
        var (manifests, applyDone) = await ReadNewManifestsAsync(versions, installedFolder).ConfigureAwait(false);

        // An update's plan is made here only to know what it deletes and which files were there
        // before, which the old and the new manifests alone say. The old ones also say which of those
        // files were changed since. When they are missing or damaged, nothing is deleted.
        InstalledFiles? old = null;
        if (record.Kind == DownloadKind.Update && !applyDone)
        {
            old = await LoadOldAsync(installedFolder).ConfigureAwait(false) is { } oldManifests
                ? new InstalledFiles(oldManifests, static _ => null)
                : null;
        }

        var plan = InstallPlan.Create(manifests, old);
        var target = env.Folders.InstallFolderOf(record.InstallFolder);
        var staged = Path.Combine(folder.Path, "files");
        if (record.Kind == DownloadKind.Install)
        {
            await StepAsync(CommitStep.MoveFiles).ConfigureAwait(false);
            if (Directory.Exists(staged) && Directory.Exists(target) && env.FolderUsedByOther(record.AppId, record.InstallFolder))
            {
                throw new RunFailure(DownloadStopReason.Other, DownloadTexts.FolderTaken);
            }

            InstallCommit.MoveInstall(staged, target, env.FolderIsLeftover(record.AppId, record.InstallFolder), Keep(target));
        }
        else if (!applyDone)
        {
            await StepAsync(CommitStep.ApplyUpdate).ConfigureAwait(false);
            InstallCommit.ApplyUpdate(
                staged,
                target,
                plan.Deletions,
                old is null ? null : plan.IsInstalledFile,
                Keep(target),
                old is null ? null : InstallCommit.ChangedSince(target, old.Manifests));
        }

        await StepAsync(CommitStep.ReplaceManifests).ConfigureAwait(false);
        InstallCommit.ReplaceManifests(folder, installedFolder, versions);

        await StepAsync(CommitStep.SteamFacts).ConfigureAwait(false);
        await SaveSteamFactsAsync(manifests, installedFolder, target).ConfigureAwait(false);

        await StepAsync(CommitStep.AppManifest).ConfigureAwait(false);
        await env.SaveAppManifest(ManifestOf(plan), CancellationToken.None).ConfigureAwait(false);
        env.MarkBackups();

        await StepAsync(CommitStep.DeleteDownload).ConfigureAwait(false);
        folder.Delete();
    }

    private KeepAside Keep(string target) => new(env.Folders.KeptOf(record.AppId), target, env.Log);

    // What Steam said of the build, beside its manifests (section 6). It comes before the app
    // manifest, so that an installed title of this version has it.
    private async Task SaveSteamFactsAsync(IReadOnlyList<DepotManifestData> manifests, string installedFolder, string target)
    {
        if (record.SteamFacts is not { } steam)
        {
            // What an earlier commit left speaks of other manifests, and goes with them (C-0007
            // section 5).
            env.Files.DeleteFile(Path.Combine(installedFolder, InstalledSteamFactsFile.FileName));
            return;
        }

        var (programs, folders) = InstalledSteamFactsFile.SpellingsOf(target, manifests, steam.Launch);
        var facts = new InstalledSteamFacts(
            InstalledSteamFactsFile.CurrentFormat,
            [.. record.Depots.Select(static depot => new InstalledSteamDepot(depot.DepotId, depot.ManifestId, depot.CustomExecutable))],
            steam,
            programs,
            folders);
        await InstalledSteamFactsFile.WriteAsync(env.Files, installedFolder, facts, CancellationToken.None).ConfigureAwait(false);
    }

    private Task StepAsync(CommitStep step) =>
        env.CommitHook is { } hook ? hook(step, env.AbandonToken) : Task.CompletedTask;

    private AppManifest ManifestOf(InstallPlan plan) => new(
        record.AppId,
        record.Name,
        record.InstallFolder,
        (uint)Math.Min(record.BuildId, uint.MaxValue),
        record.Language,
        UpdateNeeded: false,
        env.Time.GetUtcNow(),
        (ulong)plan.InstalledBytes,
        [.. record.Depots.Select(static depot => new AppManifestDepot(depot.DepotId, depot.ManifestId, depot.Size))]);

    // The new manifests are in the download's folder until ReplaceManifests moves them. One that is
    // only in the installed folder was moved, so ApplyUpdate had finished before. One that is there
    // and damaged says nothing of that: the commit fails, and nothing is taken for applied.
    private async Task<(List<DepotManifestData> Manifests, bool ApplyDone)> ReadNewManifestsAsync(
        List<DepotVersion> versions,
        string installedFolder)
    {
        var installed = new DownloadFolder(env.Files, installedFolder);
        var manifests = new List<DepotManifestData>(versions.Count);
        var applyDone = false;
        foreach (var version in versions)
        {
            var manifest = await folder.LoadManifestAsync(version, CancellationToken.None).ConfigureAwait(false);
            if (manifest is null && !env.Files.FileExists(folder.ManifestPathOf(version)))
            {
                manifest = await installed.LoadManifestAsync(version, CancellationToken.None).ConfigureAwait(false);
                applyDone |= manifest is not null;
            }

            manifests.Add(manifest ?? throw new RunFailure(DownloadStopReason.Other, DownloadTexts.ManifestDamaged));
        }

        return (manifests, applyDone);
    }

    // The manifests that the installed files came from, or null when one of them is missing or
    // damaged.
    private async Task<List<DepotManifestData>?> LoadOldAsync(string installedFolder)
    {
        if (env.InstalledOf(record.AppId) is not { } installed)
        {
            return null;
        }

        var store = new DownloadFolder(env.Files, installedFolder);
        var manifests = new List<DepotManifestData>(installed.Depots.Count);
        foreach (var depot in installed.Depots)
        {
            var version = new DepotVersion(record.AppId, depot.DepotId, depot.ManifestId);
            if (await store.LoadManifestAsync(version, CancellationToken.None).ConfigureAwait(false) is not { } manifest)
            {
                return null;
            }

            manifests.Add(manifest);
        }

        return manifests;
    }
}
