// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2 and S7.1.3: what a run does before the commit (sections 7, 8 and 10): the check of free
// space comes before the first file, the read-back demands every chunk of the plan, and the manifests
// are whole when the phase `committing` is saved.
public sealed class DownloadRunTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SyntheticDepot Game() =>
        new SyntheticDepot()
            .AddFile("bin\\game.exe", 4500, seed: 1)
            .AddFile("data\\a.pak", 2500, seed: 2);

    private static (RunHarness Harness, DownloadRecord Record, SyntheticDepot Depot) Prepared()
    {
        var harness = new RunHarness();
        var depot = Game();
        harness.Server.Add(depot);
        return (harness, RunHarness.RecordOf(DownloadKind.Install, depot), depot);
    }

    [Fact]
    public async Task ARunThatTheSpaceRefusesCreatesNoFileInTheDownloadsFolder()
    {
        var (harness, record, _) = Prepared();
        using (harness)
        {
            harness.Free = 1024;

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.Equal(DownloadStopReason.NoSpace, outcome.Reason);
            Assert.False(Directory.Exists(harness.Download.FilesPath));
            Assert.False(File.Exists(harness.Download.JournalPath));
            Assert.Equal(0, harness.Server.ChunkCalls);
        }
    }

    [Fact]
    public async Task TheSpaceIsCheckedAgainWhenTheReadBackDropsChunks()
    {
        var (harness, record, _) = Prepared();
        using (harness)
        {
            harness.Sink.OnFinishing = () =>
            {
                File.WriteAllBytes(Path.Combine(harness.Download.FilesPath, "bin", "game.exe"), []);
                harness.Free = 1024;
                harness.Sink.OnFinishing = null;
            };

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.Equal(DownloadStopReason.NoSpace, outcome.Reason);
            Assert.Equal(DownloadTestSupport.PlanOf(Game()).Chunks.Count, harness.Server.ChunkCalls);
        }
    }

    [Fact]
    public async Task AManifestThatIsDamagedBeforeTheCommitIsFetchedAgain()
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            harness.Sink.OnFinishing = () =>
            {
                File.WriteAllBytes(harness.Download.ManifestPathOf(depot.Version(RunHarness.AppId)), [1, 2, 3]);
                harness.Sink.OnFinishing = null;
            };

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.True(outcome.Succeeded);
            Assert.Equal(2, harness.Server.ManifestCalls);
            Assert.True(File.Exists(Path.Combine(harness.Folders.InstalledManifestsOf(RunHarness.AppId), "4100000101-1.manifest")));
        }
    }

    [Fact]
    public async Task ARunWhoseWorkersAllEndWithACancellationNobodyAskedForFailsAndDoesNotCommit()
    {
        var (harness, record, _) = Prepared();
        using (harness)
        {
            harness.ContentOverride = new CancellingContent(harness.Server);

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.False(outcome.Succeeded);
            Assert.Equal(DownloadStopReason.Other, outcome.Reason);
            Assert.Equal(0, harness.Sink.Commits);
            Assert.False(Directory.Exists(harness.InstallFolder));
        }
    }

    [Fact]
    public async Task AManifestThatIsDamagedAfterThePhaseWasSavedFailsWithAClearText()
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            record.Phase = DownloadPhase.Committing;
            var download = harness.Download;
            await download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), Token);
            File.WriteAllBytes(download.ManifestPathOf(depot.Version(RunHarness.AppId)), [1, 2, 3]);

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.False(outcome.Succeeded);
            Assert.Equal(DownloadTexts.ManifestDamaged, outcome.Message);
        }
    }

    // A source whose chunks always end with a cancellation that the caller did not ask for.
    private sealed class CancellingContent(IDepotContentSource inner) : IDepotContentSource
    {
        public Task<DepotManifestData> GetManifestAsync(DepotVersion depot, CancellationToken cancellationToken) =>
            inner.GetManifestAsync(depot, cancellationToken);

        public Task<ReadOnlyMemory<byte>> GetChunkAsync(DepotVersion depot, ManifestChunk chunk, CancellationToken cancellationToken) =>
            throw new OperationCanceledException();
    }
}
