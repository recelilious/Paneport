// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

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
    public async Task ARunThatTheSpaceRefusesCreatesNoStagedFileAndNoJournal()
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
    public async Task TheReadBackAndTheFlushAfterItTellHowFarTheyAre()
    {
        var (harness, record, _) = Prepared();
        using (harness)
        {
            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.True(outcome.Succeeded);
            var told = harness.Sink.ReadBacks;

            // Once for each chunk as the count grows, then once for each of the two files flushed.
            var chunks = DownloadTestSupport.PlanOf(Game()).Chunks.Count;
            Assert.Equal(chunks + 2, told.Count);
            Assert.Equal(told.Order(), told);
            Assert.Equal([harness.Sink.Total, harness.Sink.Total, harness.Sink.Total], told.TakeLast(3));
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
    public async Task WhetherAFileHasTheFlagOfCegIsNotedForEachDepot()
    {
        using var harness = new RunHarness();
        var marked = new SyntheticDepot(SyntheticDepot.DefaultDepotId, 1).AddFile("bin\\game.exe", 1500);
        marked.HasCustomExecutable = true;
        var plain = new SyntheticDepot(SyntheticDepot.DefaultDepotId + 1, 1).AddFile("data\\a.pak", 1500, seed: 2);
        harness.Server.Add(marked);
        harness.Server.Add(plain);
        var record = RunHarness.RecordOf(DownloadKind.Install, marked, plain);

        var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

        Assert.True(outcome.Succeeded);
        Assert.Equal([true, false], harness.Sink.Records[^1].Depots.Select(depot => depot.CustomExecutable));
    }

    // The kept manifest does not hold the flag, so one that the app saved just before it ended, or
    // that an older version saved, is not taken as it is.
    [Theory]
    [InlineData(null, 1)]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public async Task AKeptManifestIsFetchedAgainOnlyWithoutANotedAnswer(bool? noted, int calls)
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            depot.HasCustomExecutable = true;
            await harness.Download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), Token);
            record.Depots[0].CustomExecutable = noted;

            var outcome = await new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token);

            Assert.True(outcome.Succeeded);
            Assert.Equal(calls, harness.Server.ManifestCalls);
            Assert.All(harness.Sink.Records, saved => Assert.Equal(noted ?? true, saved.Depots[0].CustomExecutable));
        }
    }

    [Fact]
    public async Task AKeptManifestWithoutANotedAnswerThatSteamNoLongerGivesNeverCountsAsOneWithoutTheFlag()
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            await harness.Download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), Token);
            harness.Server.RefuseManifest(depot.DepotId, 1, DepotContentFailure.Refused);

            var outcome = await DriveAsync(harness, new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token));

            Assert.Equal(DownloadStopReason.ContentGone, outcome.Reason);
            Assert.Null(record.Depots[0].CustomExecutable);
        }
    }

    [Fact]
    public async Task TheNotedAnswersAndTheFactsFollowAChangeOfTheDepots()
    {
        using var harness = new RunHarness();
        var stays = new SyntheticDepot(SyntheticDepot.DefaultDepotId, 1).AddFile("bin\\game.exe", 1500);
        stays.HasCustomExecutable = true;
        var gone = new SyntheticDepot(SyntheticDepot.DefaultDepotId + 1, 1).AddFile("data\\a.pak", 1500, seed: 2);
        var newer = new SyntheticDepot(gone.DepotId, 2).AddFile("data\\a.pak", 1500, seed: 3);
        harness.Server.Add(stays);
        harness.Server.Add(gone);
        harness.Server.Add(newer);
        harness.Server.RefuseManifest(gone.DepotId, 1, DepotContentFailure.Refused);
        var record = RunHarness.RecordOf(DownloadKind.Install, stays, gone);
        record.SteamFacts = Facts(Option("bin/old.exe"));
        harness.Refresh = (_, _) => Task.FromResult<RefreshedDepots?>(new RefreshedDepots(
            [new DownloadDepot(stays.Version(RunHarness.AppId), 1), new DownloadDepot(newer.Version(RunHarness.AppId), 1)], 200)
        {
            SteamFacts = Facts(Option("bin/game.exe")),
        });

        var outcome = await DriveAsync(harness, new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token));

        Assert.True(outcome.Succeeded);
        // The answer that was noted for the depot that stays saves asking for its manifest again.
        Assert.Equal(1, harness.Server.ManifestCallsOf(stays.DepotId, 1));
        var last = harness.Sink.Records[^1];
        Assert.Equal([true, false], last.Depots.Select(depot => depot.CustomExecutable));
        Assert.Equal("bin/game.exe", Assert.Single(last.SteamFacts!.Launch).Executable);
        var facts = await InstalledSteamFactsFile.ReadAsync(
            new PhysicalFileSystem(), harness.Folders.InstalledManifestsOf(RunHarness.AppId), Token);
        Assert.NotNull(facts);
        Assert.Equal([1UL, 2UL], facts.Depots.Select(depot => depot.ManifestId));
    }

    // Moves the clock while the run waits on it, until the run has ended.
    private static async Task<DownloadOutcome> DriveAsync(RunHarness harness, Task<DownloadOutcome> run)
    {
        try
        {
            await harness.Clock.DriveAsync(() => run.IsCompleted, "The run never ended.", Token);
        }
        catch
        {
            // The run goes on after the test has failed; its fault, if any, is observed here.
            _ = run.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw;
        }

        return await run;
    }

    [Fact]
    public async Task AManifestThatIsDamagedBeforeTheCommitAndThatSteamRefusesEndsTheRunAfterThreeRounds()
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            harness.Sink.OnFinishing = () =>
            {
                File.WriteAllBytes(harness.Download.ManifestPathOf(depot.Version(RunHarness.AppId)), [1, 2, 3]);
                harness.Server.RefuseManifest(depot.DepotId, 1, DepotContentFailure.Refused);
                harness.Sink.OnFinishing = null;
            };

            var outcome = await DriveAsync(harness, new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token));

            Assert.Equal(DownloadStopReason.ContentGone, outcome.Reason);
            Assert.Equal(1 + 15, harness.Server.ManifestCalls);
            Assert.Equal(0, harness.Sink.Commits);
        }
    }

    [Fact]
    public async Task ARefreshThatGotNoAnswerIsAskedForAgain()
    {
        var (harness, record, depot) = Prepared();
        using (harness)
        {
            var newer = new SyntheticDepot(depot.DepotId, manifestId: 2).AddFile("bin\\game.exe", 1500, seed: 3);
            harness.Server.Add(newer);
            harness.Server.RefuseManifest(depot.DepotId, 1, DepotContentFailure.ServersFailed);
            var asked = 0;
            harness.Refresh = (_, _) => Task.FromResult(
                ++asked == 1 ? null : new RefreshedDepots([new DownloadDepot(newer.Version(RunHarness.AppId), 1)], 200));

            var outcome = await DriveAsync(harness, new DownloadRun(harness.Env, record, harness.Sink).RunAsync(Token));

            Assert.True(outcome.Succeeded);
            Assert.Equal(2, asked);
            Assert.Equal(200u, Assert.Single(harness.Saved).BuildId);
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
