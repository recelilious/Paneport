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

    private static SyntheticDepot Program => new SyntheticDepot().AddFile("bin\\game.exe", 1500, seed: 1);

    private static DownloadRecord Queued(SyntheticDepot depot, bool startedByUser = true)
    {
        var record = RunHarness.RecordOf(DownloadKind.Install, depot);
        record.StartedByUser = startedByUser;
        return record;
    }

    // A download of which everything is there, as it is when the app ended during its commit.
    private static async Task<DownloadRecord> ReadyToCommitAsync(RunHarness harness, bool startedByUser)
    {
        var depot = Program;
        harness.Server.Add(depot);
        var plan = PlanOf(depot);
        var download = harness.Download;
        await download.SaveManifestAsync(depot.Version(RunHarness.AppId), depot.Manifest(), Token);
        using (var staged = download.OpenStaging(plan))
        {
            WriteAll(staged, plan, depot);
        }

        var record = Queued(depot, startedByUser);
        record.Phase = DownloadPhase.Committing;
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

    // What only the player can bring stands before the Wi-Fi, and a connection comes with it.
    [Theory]
    [InlineData(SteamSessionState.LoggedOn, true, DownloadWait.Wifi, "Waiting for Wi-Fi")]
    [InlineData(SteamSessionState.Connecting, true, DownloadWait.Wifi, "Waiting for Wi-Fi")]
    [InlineData(SteamSessionState.Offline, true, DownloadWait.Wifi, "Waiting for Wi-Fi")]
    [InlineData(SteamSessionState.SignedOut, false, DownloadWait.SignIn, "Sign in to Steam again")]
    public async Task WithoutWifiADownloadSaysWhatItLacksFirst(
        SteamSessionState state, bool saved, DownloadWait waitsFor, string note)
    {
        using var harness = new RunHarness();
        harness.Steam.Status = new(state, saved, SteamTransport.None, Problem: null);
        await using var queue = new DownloadQueue(harness.Env);
        await queue.AddAsync(Queued(new SyntheticDepot()), Token);

        queue.SetWaitsForWifi(true);

        var view = queue.ViewOf(RunHarness.AppId)!;
        Assert.Equal((EntryStatus.Queued, waitsFor, note), (view.Status, view.WaitsFor, view.Note));

        // A game that runs is the nearer reason.
        await using var hold = await queue.HoldAsync("A test holds the queue.", Token);
        view = queue.ViewOf(RunHarness.AppId)!;
        Assert.Equal((DownloadWait.None, "A test holds the queue."), (view.WaitsFor, view.Note));
    }

    // The commit stands behind the download, so the worker has passed that one once the commit is done.
    [Theory]
    [InlineData(false, DownloadWait.Wifi)]
    [InlineData(true, DownloadWait.None)]
    public async Task WithoutWifiOrBehindAClosedGateOnlyWhatIsLeftToInstallRuns(bool closed, DownloadWait waitsFor)
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        queue.SetWaitsForWifi(!closed);
        queue.SetClosed(closed);
        var waiting = Queued(new SyntheticDepot());
        waiting.AppId = RunHarness.AppId + 100;
        await queue.AddAsync(waiting, Token);

        await queue.AddAsync(await ReadyToCommitAsync(harness, startedByUser: true), Token);
        await queue.WhenCommitsDoneAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Single(harness.Saved);
        var view = Assert.Single(queue.Snapshot());
        Assert.Equal(
            (RunHarness.AppId + 100, EntryStatus.Queued, waitsFor), (view.AppId, view.Status, view.WaitsFor));
        Assert.Equal((0, 0), (harness.Server.ManifestCalls, harness.Server.ChunkCalls));
    }

    [Fact]
    public async Task ACheckThatFetchesAgainStartsItsCountOver()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        var entry = new QueueEntry(Queued(Program), new RateWindow(harness.Clock));
        var sink = new EntrySink(queue, entry);
        sink.Finishing();
        sink.ReadBack(1500);
        Assert.Equal(1500, entry.ReadBack);

        sink.FetchingAgain();

        Assert.Equal(0, entry.ReadBack);
    }

    [Fact]
    public async Task ACommitThatTheUserDidNotStartFinishesInTheBackground()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);
        queue.SetForeground(false);

        await queue.AddAsync(await ReadyToCommitAsync(harness, startedByUser: false), Token);
        await queue.WhenCommitsDoneAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Single(harness.Saved);
        Assert.Equal(Program.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(harness.InstallFolder, "bin", "game.exe")));
    }

    [Theory]
    [InlineData("\"PausedByUser\"", "\"SomethingOfALaterBuild\"")]
    [InlineData("\"format\": 1", "\"format\": 2")]
    public async Task ARecordThatCannotBeReadKeepsItsFolderAndShowsAsFailed(string known, string later)
    {
        using var harness = new RunHarness();
        var record = Queued(Program);
        record.State = DownloadState.Paused;
        record.Reason = DownloadStopReason.PausedByUser;
        await harness.Download.SaveRecordAsync(record, Token);
        var path = Path.Combine(harness.Download.Path, DownloadFolder.RecordName);
        var text = await File.ReadAllTextAsync(path, Token);
        Assert.Contains(known, text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text.Replace(known, later, StringComparison.Ordinal), Token);
        var fetched = Path.Combine(harness.Download.FilesPath, "pack.dat");
        Directory.CreateDirectory(harness.Download.FilesPath);
        await File.WriteAllTextAsync(fetched, "hours of a download", Token);

        await using var queue = new DownloadQueue(harness.Env);
        await queue.LoadAsync(Token);

        Assert.True(File.Exists(fetched));
        var view = Assert.Single(queue.Snapshot());
        Assert.Equal(
            (RunHarness.AppId, record.Name, EntryStatus.Failed, false, true),
            (view.AppId, view.Name, view.Status, view.IsUpdate, view.IsUnreadable));
        Assert.Equal(DownloadTexts.Other, view.Note);

        // Nothing but a new download writes over what a later build may still read.
        Assert.False(await queue.ResumeAsync(RunHarness.AppId));
        await queue.PauseAsync(RunHarness.AppId, DownloadStopReason.SignedOut, relabel: true);
        Assert.Contains(later, await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);

        await queue.CancelAsync(RunHarness.AppId);

        Assert.False(Directory.Exists(harness.Download.Path));
        Assert.Empty(queue.Snapshot());
    }

    [Fact]
    public async Task AFolderWithoutARecordIsDeleted()
    {
        using var harness = new RunHarness();
        Directory.CreateDirectory(harness.Download.FilesPath);
        await using var queue = new DownloadQueue(harness.Env);

        await queue.LoadAsync(Token);

        Assert.False(Directory.Exists(harness.Download.Path));
    }
}
