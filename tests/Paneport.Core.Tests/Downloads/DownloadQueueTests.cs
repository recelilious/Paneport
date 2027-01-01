// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2 and S7.1.4: the queue by itself over a harness: what a request that cannot save leaves
// behind (section 12), and a commit in the background (section 12, "After a restart").
public sealed class DownloadQueueTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DownloadRecord Queued(SyntheticDepot depot, bool startedByUser = true)
    {
        var record = RunHarness.RecordOf(DownloadKind.Install, depot);
        record.StartedByUser = startedByUser;
        return record;
    }

    // Makes the next save of the record fail, as a full volume does: the name of its temporary file
    // is taken by a folder.
    private static string Block(RunHarness harness)
    {
        var path = Path.Combine(harness.Download.Path, "download.json.tmp");
        Directory.CreateDirectory(path);
        return path;
    }

    private static async Task<DownloadState> StateOnDiskAsync(RunHarness harness) =>
        (await harness.Download.LoadRecordAsync(Token))!.State;

    [Fact]
    public async Task APauseThatCannotBeSavedLeavesTheDownloadQueuedInMemoryAndOnDisk()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        await using var hold = await queue.HoldAsync("A test holds the queue.", Token);
        await queue.AddAsync(Queued(new SyntheticDepot()), Token);
        var blocker = Block(harness);

        await Assert.ThrowsAnyAsync<Exception>(() => queue.PauseAsync(RunHarness.AppId, DownloadStopReason.PausedByUser));

        Assert.Equal(EntryStatus.Queued, queue.ViewOf(RunHarness.AppId)!.Status);
        Assert.Equal(DownloadState.Queued, await StateOnDiskAsync(harness));
        Directory.Delete(blocker);
        await queue.PauseAsync(RunHarness.AppId, DownloadStopReason.PausedByUser);
        Assert.Equal(EntryStatus.Paused, queue.ViewOf(RunHarness.AppId)!.Status);
        Assert.Equal(DownloadState.Paused, await StateOnDiskAsync(harness));
    }

    [Fact]
    public async Task AResumeThatCannotBeSavedLeavesTheDownloadPausedInMemoryAndOnDisk()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        await using var hold = await queue.HoldAsync("A test holds the queue.", Token);
        await queue.AddAsync(Queued(new SyntheticDepot()), Token);
        await queue.PauseAsync(RunHarness.AppId, DownloadStopReason.PausedByUser);
        var blocker = Block(harness);

        await Assert.ThrowsAnyAsync<Exception>(() => queue.ResumeAsync(RunHarness.AppId));

        Assert.Equal(EntryStatus.Paused, queue.ViewOf(RunHarness.AppId)!.Status);
        Assert.Equal(DownloadState.Paused, await StateOnDiskAsync(harness));
        Directory.Delete(blocker);
        Assert.True(await queue.ResumeAsync(RunHarness.AppId));
        Assert.Equal(EntryStatus.Queued, queue.ViewOf(RunHarness.AppId)!.Status);
        Assert.Equal(DownloadState.Queued, await StateOnDiskAsync(harness));
    }

    [Fact]
    public async Task AMoveToTheFrontThatCannotBeSavedLeavesTheOrderInMemoryAndOnDisk()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        await using var hold = await queue.HoldAsync("A test holds the queue.", Token);
        var other = Queued(new SyntheticDepot());
        other.AppId = RunHarness.AppId + 100;
        await queue.AddAsync(other, Token);
        await queue.AddAsync(Queued(new SyntheticDepot()), Token);
        var blocker = Block(harness);

        await Assert.ThrowsAnyAsync<Exception>(() => queue.MoveToFrontAsync(RunHarness.AppId));

        Assert.Equal([RunHarness.AppId + 100, RunHarness.AppId], queue.Snapshot().Select(static view => view.AppId));
        Assert.Equal(1, (await harness.Download.LoadRecordAsync(Token))!.Order);
        Directory.Delete(blocker);
        await queue.MoveToFrontAsync(RunHarness.AppId);
        Assert.Equal([RunHarness.AppId, RunHarness.AppId + 100], queue.Snapshot().Select(static view => view.AppId));
        Assert.Equal(-1, (await harness.Download.LoadRecordAsync(Token))!.Order);
    }

    // Everything of it is there. Without its worker the queue leaves both where they are.
    [Theory]
    [InlineData(false, DownloadWait.SignIn, "Sign in to Steam again")]
    [InlineData(true, DownloadWait.None, null)]
    public async Task ACommitWaitsForNoSignIn(bool commits, DownloadWait waitsFor, string? note)
    {
        using var harness = new RunHarness();
        harness.Steam.Status = new(SteamSessionState.SignedOut, SignInSaved: false, SteamTransport.None, "Made up.");
        await using var queue = new DownloadQueue(harness.Env);
        var record = Queued(new SyntheticDepot());
        record.Phase = commits ? DownloadPhase.Committing : DownloadPhase.Downloading;

        await queue.AddAsync(record, Token);

        var view = queue.ViewOf(RunHarness.AppId)!;
        Assert.Equal((EntryStatus.Queued, waitsFor, note), (view.Status, view.WaitsFor, view.Note));
    }

    [Fact]
    public async Task ACommitThatTheUserDidNotStartFinishesInTheBackground()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        queue.SetForeground(false);
        var depot = new SyntheticDepot().AddFile("bin\\game.exe", 1500, seed: 1);
        harness.Server.Add(depot);
        var plan = PlanOf(depot);
        var download = harness.Download;
        await download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), Token);
        using (var staged = download.OpenStaging(plan))
        {
            WriteAll(staged, plan, depot);
        }

        var record = Queued(depot, startedByUser: false);
        record.Phase = DownloadPhase.Committing;

        await queue.AddAsync(record, Token);
        await queue.WhenCommitsDoneAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Single(harness.Saved);
        Assert.Equal(depot.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(harness.InstallFolder, "bin", "game.exe")));
    }
}
