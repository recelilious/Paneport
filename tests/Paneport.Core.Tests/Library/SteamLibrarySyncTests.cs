// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.1 and S7.1.7: the sync of the list, the state that the library publishes, the list of
// titles of both kinds, and what the log may not hold.
public sealed class SteamLibrarySyncTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void OfferTwo(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
    }

    [Fact]
    public async Task TheFirstLogonStartsOneSyncAndTheListIsKeptForTheNextStart()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();

        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var state = await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);

        Assert.Equal(1, workspace.Source.SyncCount);
        Assert.Equal([AppId, OtherAppId], state.Titles.Select(title => title.AppId).Order());
        Assert.All(state.Titles, title => Assert.True(title.IsOwned));
        Assert.Null(state.SyncProblem);
        Assert.Equal(workspace.Clock.GetUtcNow(), state.SyncedAt);

        // The next start has the kept list before any connection.
        await first.AbandonAsync();
        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();
        Assert.Equal([AppId, OtherAppId], second.State.Titles.Select(title => title.AppId).Order());
        Assert.Equal(1, workspace.Source.SyncCount);
    }

    [Fact]
    public async Task TheNameOfACoverReachesItsTitleAlsoAtTheNextStart()
    {
        await using var workspace = new LibraryWorkspace();
        var app = workspace.Offer(Game());
        workspace.Source.Apps = [app with { Cover = "cover.jpg" }];
        workspace.LogOn();

        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        Assert.Equal("cover.jpg", first.State.TitleOf(AppId)!.Cover);

        await first.AbandonAsync();
        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();
        Assert.Equal("cover.jpg", second.State.TitleOf(AppId)!.Cover);
    }

    [Fact]
    public async Task ALicenseChangeStartsASyncAndOneMoreIsRunOnceNoMatterHowOftenItWasAskedDuringASync()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.Source.SyncGate = gate;
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.IsSyncing);

        workspace.Source.RaiseLicensesChanged();
        workspace.Source.RaiseLicensesChanged();
        _ = library.SyncAsync(Token);
        gate.SetResult();
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);

        // The state can say that no sync runs between the two, so the second one's own end is waited for.
        await watcher.WhenAsync(_ => workspace.Source is { SyncCount: >= 2, SyncsRunning: 0 }, "the second sync's end");

        Assert.Equal(2, workspace.Source.SyncCount);
    }

    [Theory]
    [InlineData(1, "Steam's information for 1 app could not be fetched, so a game may be missing or out of date.")]
    [InlineData(12, "Steam's information for 12 apps could not be fetched, so games may be missing or out of date.")]
    public async Task ASyncThatCouldNotFetchEveryAppKeepsTheRestAndSaysHowManyAreMissing(int missing, string text)
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        (workspace.Source.Unreadable, workspace.Source.NotFetched) = (missing + 5, [.. Enumerable.Range(1, missing).Select(index => OtherAppId + (uint)index)]);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        Assert.Equal(text, library.State.SyncGap);
        Assert.Null(library.State.SyncProblem);
        Assert.Equal(2, library.State.Titles.Count);

        workspace.Source.NotFetched = [];
        await library.SyncAsync(Token);

        // Apps without any information are on every account, so there is nothing to show.
        Assert.Null(library.State.SyncGap);
    }

    [Fact]
    public async Task AnAppThatCannotBeFetchedAnyMoreStaysInTheListAndInItsCache()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var first = await workspace.StartAsync();
        await first.SyncAsync(Token);
        var known = first.State.TitleOf(OtherAppId);

        workspace.Source.NotFetched = [OtherAppId];
        await first.SyncAsync(Token);

        Assert.NotNull(first.State.SyncGap);
        Assert.Equal(known, first.State.TitleOf(OtherAppId));

        await first.AbandonAsync();
        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();
        Assert.Equal([AppId, OtherAppId], second.State.Titles.Select(title => title.AppId).Order());

        // Once Steam no longer names the app at all, it leaves the list.
        workspace.Source.NotFetched = [];
        workspace.Source.Apps = [.. workspace.Source.Apps.Where(app => app.AppId != OtherAppId)];
        workspace.LogOn();
        await second.SyncAsync(Token);
        Assert.Equal([AppId], second.State.Titles.Select(title => title.AppId));
    }

    // The kept list can be older than the installed files: an install reads the app again, and the
    // cache still has what the sync before it read.
    [Fact]
    public async Task AnAppThatCannotBeFetchedGivesNoUpdateFromItsOlderEntry()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game(manifestId: 1));
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using (var watcher = new StateWatcher(first))
        {
            await first.SyncAsync(Token);
            workspace.Offer(Game(manifestId: 2));
            await first.InstallAsync(AppId, CancellationToken.None);
            await watcher.WhenAsync(state => state.IsFinished(AppId));
        }

        await first.AbandonAsync();
        workspace.Source.NotFetched = [AppId];
        var second = await workspace.StartAsync();
        await second.SyncAsync(Token);

        Assert.NotNull(second.State.SyncGap);
        Assert.False(second.State.TitleOf(AppId)!.IsUpdatePending);

        workspace.Source.NotFetched = [];
        workspace.Offer(Game(manifestId: 3));
        await second.SyncAsync(Token);
        Assert.True(second.State.TitleOf(AppId)!.IsUpdatePending);
    }

    [Fact]
    public async Task AFailedSyncKeepsTheListAndSaysWhy()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        var before = library.State.SyncedAt;
        workspace.Clock.Advance(TimeSpan.FromHours(1));
        workspace.Source.SyncFailure = new InvalidOperationException("The network is gone.");

        await library.SyncAsync(Token);

        var state = library.State;
        Assert.Equal(LibraryTexts.SyncFailed, state.SyncProblem);
        Assert.Equal(2, state.Titles.Count);
        Assert.Equal(before, state.SyncedAt);
        Assert.DoesNotContain("network", state.SyncProblem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProgressIsPublishedAtMostEveryQuarterSecondAndTheLastOneIsNeverLost()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        workspace.Offer(Even());
        var hold = workspace.Server.HoldFrom(5);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 4000);
        var other = library.State.TitleOf(OtherAppId);
        var published = library.State.DownloadOf(AppId)!.WrittenBytes;
        workspace.Clock.Advance(TimeSpan.FromMilliseconds(249));
        var early = library.State.DownloadOf(AppId)!.WrittenBytes;
        workspace.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await watcher.WhenAsync(state => state.DownloadOf(AppId)?.WrittenBytes == 4000);

        Assert.True(published <= 4000);
        Assert.True(early <= 4000);
        Assert.Equal(4000, library.State.DownloadOf(AppId)!.WrittenBytes);
        Assert.Equal(7000, library.State.DownloadOf(AppId)!.TotalBytes);
        Assert.Equal(4000 / 7000d, library.State.DownloadOf(AppId)!.Progress, 5);
        Assert.Same(other, library.State.TitleOf(OtherAppId));
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
    }

    [Fact]
    public async Task APausedDownloadShowsNoSpeed()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(5);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 4000);

        await library.PauseAsync(AppId);
        hold.Release();

        var download = library.State.DownloadOf(AppId)!;
        Assert.Equal(InstallStatus.Paused, download.Status);
        Assert.Equal(0, download.BytesPerSecond);
        Assert.Equal(4000, download.WrittenBytes);
    }

    [Fact]
    public async Task TheTitleLibraryListsImportedTitlesAndSteamTitlesWithTheirLaunchPath()
    {
        using var import = new ImportWorkspace();
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.TitleOf(OtherAppId) is not null);
        var imported = new Title(TitleId.Local("imported-game"), "Imported Game", InstallState.Installed, LaunchPath.Unclassified);
        var titles = new TitleLibrary(new FakeLibraryService([imported]), library, import.Compat, import.Log);

        var all = await titles.GetTitlesAsync(Token);

        Assert.Equal(3, all.Count);
        Assert.Equal(imported, all[0]);
        var game = all.Single(title => title.Id == TitleId.Steam(AppId));
        Assert.Equal("Lantern Test App", game.Name);
        Assert.Equal(InstallStatus.Installed, game.InstallState.Status);
        Assert.Equal(LaunchPath.Unclassified, game.LaunchPath);
        Assert.Equal(InstallStatus.NotInstalled, all.Single(title => title.Id == TitleId.Steam(OtherAppId)).InstallState.Status);
    }

    [Fact]
    public async Task NothingThatNamesAPathAKeyOrAFileReachesTheLogWhileDownloadsFail()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        var chunk = depot.Manifest().Files[0].Chunks[1];
        workspace.Server.DamageAlways(chunk.IdText);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var failed = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));
        workspace.Source.SyncFailure = new InvalidOperationException(workspace.Root);
        await library.SyncAsync(Token);
        await library.SignOutAsync(Token);
        workspace.Steam.Status = new SteamSessionStatus(SteamSessionState.Offline, true, SteamTransport.WebSocket, null);

        var lines = workspace.Log.Lines.Select(line => line.Message).ToList();
        Assert.NotEmpty(lines);
        string[] secrets = [workspace.Root, "game.exe", "a.pak", chunk.IdText, workspace.Folders.Library, workspace.Folders.Downloads];
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(lines, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(secret, failed.DownloadOf(AppId)!.Note ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(secret, library.State.SyncProblem ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
    }
}
