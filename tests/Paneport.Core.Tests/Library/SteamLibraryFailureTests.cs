// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.2 and S7.1.3: what the table of section 10 says of a chunk or a manifest that goes wrong,
// with the waits on the clock that the test moves.
public sealed class SteamLibraryFailureTests
{
    private static SyntheticDepot OneChunk() => new SyntheticDepot().AddFile("a.bin", 1500, chunkSize: 2000);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AChunkThatIsDamagedOnceIsFetchedAgainAndTheInstallFinishes()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        var chunk = depot.Manifest().Files[0].Chunks[2];
        workspace.Server.DamageOnce(chunk.IdText);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(2, workspace.Server.FetchesOf(chunk.IdText));
        Assert.Equal(depot.ContentOf("bin\\game.exe"), ReadTree(workspace.InstallFolder())["bin/game.exe"]);
    }

    [Fact]
    public async Task AChunkThatIsAlwaysDamagedFailsTheDownloadAfterThreeFetches()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        var chunk = depot.Manifest().Files[0].Chunks[2];
        workspace.Server.DamageAlways(chunk.IdText);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Equal(3, workspace.Server.FetchesOf(chunk.IdText));
        Assert.Equal("Steam's servers sent damaged data.", state.DownloadOf(AppId)!.Note);
        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
    }

    [Fact]
    public async Task ServersThatFailAreWaitedForOneTwoFourAndEightSeconds()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(OneChunk());
        workspace.Server.FailFirst(4);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        foreach (var (wait, calls) in new[] { (1, 1), (2, 2), (4, 3), (8, 4) })
        {
            await workspace.Clock.WhenDueInAsync(TimeSpan.FromSeconds(wait), Token);
            Assert.Equal(calls, workspace.Server.ChunkCalls);
            workspace.Clock.Advance(TimeSpan.FromSeconds(wait) - TimeSpan.FromMilliseconds(1));
            Assert.Equal(calls, workspace.Server.ChunkCalls);
            workspace.Clock.Advance(TimeSpan.FromMilliseconds(1));
        }

        await watcher.WhenAsync(state => state.IsFinished(AppId));
        Assert.Equal(5, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task AfterFiveFailedAttemptsTheDownloadWaitsForSteamAndBeginsAgain()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(OneChunk());
        workspace.Server.FailFirst(5);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        foreach (var wait in new[] { 1, 2, 4, 8 })
        {
            await workspace.Clock.WhenDueInAsync(TimeSpan.FromSeconds(wait), Token);
            workspace.Clock.Advance(TimeSpan.FromSeconds(wait));
        }

        var waiting = await watcher.WhenAsync(state => state.DownloadOf(AppId)?.Note == "Waiting for Steam");
        Assert.Equal(
            (InstallStatus.Downloading, DownloadWait.None),
            (waiting.DownloadOf(AppId)!.Status, waiting.DownloadOf(AppId)!.WaitsFor));
        await workspace.Clock.WhenDueInAsync(TimeSpan.FromSeconds(30), Token);
        workspace.Clock.Advance(TimeSpan.FromSeconds(29));
        Assert.Equal(5, workspace.Server.ChunkCalls);
        workspace.Clock.Advance(TimeSpan.FromSeconds(1));

        await watcher.WhenAsync(state => state.IsFinished(AppId));
        Assert.Equal(6, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task ADownloadThatLosesTheConnectionGoesOnWhenTheSessionIsLoggedOnAgain()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);

        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        workspace.SetSession(SteamSessionState.Reconnecting);
        workspace.Server.GoOffline();
        hold.Release();
        await watcher.WhenQueueAsync(views => views.Any(view => view.Waiters == ChunkFetcher.Workers), "six fetches that wait");
        var waiting = library.State;
        workspace.Server.ComeBack();
        workspace.LogOn();
        await watcher.WhenAsync(state => state.IsFinished(AppId), "the end after the logon");

        Assert.Equal(InstallStatus.Downloading, waiting.DownloadOf(AppId)!.Status);
        Assert.Equal(0, waiting.DownloadOf(AppId)!.BytesPerSecond);
        Assert.Equal(depot.ContentOf("data\\a.pak"), ReadTree(workspace.InstallFolder())["data/a.pak"]);
    }

    [Fact]
    public async Task AChunkThatSteamGrantsNoAccessToFailsTheDownload()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.Server.FailAfter(0, DepotContentFailure.NotGranted);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Contains("no access", state.DownloadOf(AppId)!.Note, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
    }

    [Fact]
    public async Task AManifestThatSteamNoLongerGivesIsReplacedByTheCurrentOnesOnce()
    {
        await using var workspace = new LibraryWorkspace();
        var old = Game(manifestId: 1);
        var current = Game(manifestId: 2, seed: 5);
        workspace.Offer(old);
        workspace.Server.RefuseManifest(old.DepotId, 1, DepotContentFailure.NotGranted);
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        // The download is accepted while Steam still names the old manifest, and waits for a logon.
        await library.InstallAsync(AppId, CancellationToken.None);
        workspace.Offer(current, build: 200);
        workspace.LogOn();
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(current.ContentOf("bin\\game.exe"), ReadTree(workspace.InstallFolder())["bin/game.exe"]);
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal(2UL, manifest.Depots[0].ManifestId);
        Assert.Equal(200u, manifest.BuildId);
    }

    [Fact]
    public async Task AManifestThatSteamGrantsNoAccessToFailsWhenTheAppHasNoOtherOne()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        workspace.Server.RefuseManifest(depot.DepotId, 1, DepotContentFailure.NotGranted);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Contains("no access", state.DownloadOf(AppId)!.Note, StringComparison.Ordinal);
        Assert.Equal(1, workspace.Server.ManifestCalls);
        Assert.Equal(0, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task AFileThatTheContentWouldWriteOutsideTheTitleFailsTheDownloadWithoutWritingIt()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = new SyntheticDepot().AddFile("..\\escape.bin", 1500);
        workspace.Offer(depot);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Contains("name", state.DownloadOf(AppId)!.Note, StringComparison.Ordinal);
        Assert.Equal(0, workspace.Server.ChunkCalls);
        Assert.False(File.Exists(Path.Combine(workspace.Folders.Common, "escape.bin")));
    }
}
