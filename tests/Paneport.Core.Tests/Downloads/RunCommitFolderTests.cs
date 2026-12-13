// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3: what the commit of an install does with a folder that is in the title's place already
// (section 6): a folder that a removal marked is deleted, one of another installed title refuses the
// install, and any other is moved aside.
public sealed class RunCommitFolderTests
{
    private static async Task<(RunHarness Harness, DownloadRecord Record, SyntheticDepot Depot)> PreparedAsync()
    {
        var harness = new RunHarness();
        var depot = new SyntheticDepot().AddFile("bin\\game.exe", 1500, seed: 1);
        var record = RunHarness.RecordOf(DownloadKind.Install, depot);
        record.Phase = DownloadPhase.Committing;
        var plan = PlanOf(depot);
        var download = harness.Download;
        await download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), CancellationToken.None);
        using (var staged = download.OpenStaging(plan))
        {
            WriteAll(staged, plan, depot);
        }

        Directory.CreateDirectory(harness.InstallFolder);
        File.WriteAllText(Path.Combine(harness.InstallFolder, "save.sav"), "mine");
        return (harness, record, depot);
    }

    [Fact]
    public async Task AFolderThatNoRemovalMarkedAndNoTitleOwnsIsMovedAsideAndTheInstallFinishes()
    {
        var (harness, record, depot) = await PreparedAsync();
        using (harness)
        {
            harness.Leftover = false;
            harness.UsedByOther = false;

            await new RunCommit(harness.Env, record, harness.Download).RunAsync();

            Assert.Equal("mine", File.ReadAllText(Path.Combine(harness.Folders.KeptOf(RunHarness.AppId), "1", "Lantern Test App", "save.sav")));
            Assert.Equal(depot.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(harness.InstallFolder, "bin", "game.exe")));
            Assert.Single(harness.Saved);
        }
    }

    [Fact]
    public async Task AFolderThatARemovalMarkedIsDeleted()
    {
        var (harness, record, _) = await PreparedAsync();
        using (harness)
        {
            harness.Leftover = true;

            await new RunCommit(harness.Env, record, harness.Download).RunAsync();

            Assert.False(Directory.Exists(harness.Folders.KeptOf(RunHarness.AppId)));
            Assert.False(File.Exists(Path.Combine(harness.InstallFolder, "save.sav")));
            Assert.Single(harness.Saved);
        }
    }

    [Fact]
    public async Task AFolderOfAnotherInstalledTitleFailsTheCommitAndIsNotTouched()
    {
        var (harness, record, _) = await PreparedAsync();
        using (harness)
        {
            harness.Leftover = false;
            harness.UsedByOther = true;

            var failure = await Assert.ThrowsAsync<RunFailure>(() => new RunCommit(harness.Env, record, harness.Download).RunAsync());

            Assert.Equal(DownloadTexts.FolderTaken, failure.Message);
            Assert.True(File.Exists(Path.Combine(harness.InstallFolder, "save.sav")));
            Assert.False(Directory.Exists(harness.Folders.KeptOf(RunHarness.AppId)));
            Assert.Empty(harness.Saved);
        }
    }
}
