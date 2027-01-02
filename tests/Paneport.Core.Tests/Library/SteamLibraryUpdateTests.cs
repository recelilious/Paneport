// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.4: updates. A title is marked when a sync finds new manifests, the update downloads only
// after the user's tap, fetches the changed chunks only, and keeps what the user and the game made.
public sealed class SteamLibraryUpdateTests
{
    private static readonly byte[] s_userSettings = Encoding.ASCII.GetBytes("volume=7\n");
    private static readonly byte[] s_save = Encoding.ASCII.GetBytes("slot one");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SyntheticDepot V1() =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, 1)
            .AddFile("bin\\game.exe", 4000, seed: 1)
            .AddFile("data\\a.pak", 3000, seed: 2)
            .AddFile("old\\gone.txt", 500, seed: 3)
            .AddFile("config\\user.ini", 300, seed: 4, userConfig: true);

    // The game exe is the same, the pak changes, a file is added and one is gone.
    private static SyntheticDepot V2() =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, 2)
            .AddFile("bin\\game.exe", 4000, seed: 1)
            .AddFile("data\\a.pak", 3000, seed: 5)
            .AddFile("new\\added.bin", 700, seed: 6)
            .AddFile("config\\user.ini", 300, seed: 7, userConfig: true);

    private static async Task<(SteamLibrary Library, StateWatcher Watcher)> InstalledAsync(LibraryWorkspace workspace)
    {
        workspace.Offer(V1());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        // The player changes the settings and the game makes a save.
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "config", "user.ini"), s_userSettings, Token);
        Directory.CreateDirectory(Path.Combine(workspace.InstallFolder(), "saves"));
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "saves", "slot1.dat"), s_save, Token);
        return (library, watcher);
    }

    private static void AssertUpdated(LibraryWorkspace workspace, bool goneIsDeleted)
    {
        var v1 = V1();
        var v2 = V2();
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(v1.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(v2.ContentOf("data\\a.pak"), tree["data/a.pak"]);
        Assert.Equal(v2.ContentOf("new\\added.bin"), tree["new/added.bin"]);
        Assert.Equal(s_userSettings, tree["config/user.ini"]);
        Assert.Equal(s_save, tree["saves/slot1.dat"]);
        Assert.Equal(!goneIsDeleted, tree.ContainsKey("old/gone.txt"));
        Assert.Equal(goneIsDeleted ? 5 : 6, tree.Count);
    }

    [Fact]
    public async Task ASyncThatFindsNewManifestsMarksTheTitleAndDownloadsNothing()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        var calls = workspace.Server.ChunkCalls;

        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);

        var title = library.State.TitleOf(AppId)!;
        Assert.True(title.IsInstalled);
        Assert.True(title.IsUpdatePending);
        Assert.Equal(InstallStatus.UpdatePending, title.Install.Status);
        Assert.True(library.IsUpdatePending(AppId));
        Assert.Null(library.State.DownloadOf(AppId));
        Assert.Empty(library.Queue.Snapshot());
        Assert.Equal(calls, workspace.Server.ChunkCalls);
        Assert.False(UpdateCheck.StartsUpdatesByItself);
    }

    // A later build left the folder of an update, and Steam gives the installed version again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateWithAnUnreadableRecordAndNothingNewerCanBeEnded(bool byCancel)
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        await first.DisposeAsync();
        Directory.CreateDirectory(workspace.DownloadFolder());
        await File.WriteAllTextAsync(Path.Combine(workspace.DownloadFolder(), "download.json"), "{\"format\": 2}", Token);

        var library = await workspace.StartAsync();
        var view = Assert.Single(library.Queue.Snapshot());
        Assert.Equal((EntryStatus.Failed, true, library.State.TitleOf(AppId)!.Name), (view.Status, view.IsUpdate, view.Name));

        if (byCancel)
        {
            await library.CancelAsync(AppId);
        }
        else
        {
            Assert.Equal(LibraryTexts.AlreadyInstalled, (await library.ResumeAsync(AppId, CancellationToken.None)).Message);
        }

        Assert.Empty(library.Queue.Snapshot());
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.Equal(s_save, ReadTree(workspace.InstallFolder())["saves/slot1.dat"]);
        Assert.False(library.IsUpdatePending(AppId));
    }

    [Fact]
    public async Task AnUpdateAfterTheTapFetchesOnlyTheChangedChunksAndKeepsWhatThePlayerMade()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);
        var calls = workspace.Server.ChunkCalls;

        var answer = await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && !state.TitleOf(AppId)!.IsUpdatePending);

        Assert.True(answer.IsAccepted);
        Assert.Equal(4, workspace.Server.ChunkCalls - calls);
        AssertUpdated(workspace, goneIsDeleted: true);
        Assert.False(library.IsUpdatePending(AppId));
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal(200u, manifest.BuildId);
        Assert.Equal(2UL, manifest.Depots[0].ManifestId);
        Assert.Equal(4000UL + 3000 + 700 + 300, manifest.SizeOnDisk);
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
    }

    // A game grew a small file that it came with, which the update gives as before. The progress in it stays,
    // also through the commit; a program that changed its size is written again.
    [Fact]
    public async Task AnUpdateKeepsTheProgressThatAGameWroteOverItsOwnFile()
    {
        static SyntheticDepot with(SyntheticDepot depot) => depot.AddFile("data\\profile.sav", 3000, seed: 8);
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(with(V1()));
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        var profile = Path.Combine(workspace.InstallFolder(), "data", "profile.sav");
        byte[] progress = [.. with(V1()).ContentOf("data\\profile.sav"), .. s_save];
        await File.WriteAllBytesAsync(profile, progress, Token);
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "bin", "game.exe"), s_save, Token);
        workspace.Offer(with(V2()), build: 200);
        await library.SyncAsync(Token);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && !state.TitleOf(AppId)!.IsUpdatePending);

        Assert.Equal(progress, await File.ReadAllBytesAsync(profile, Token));
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(V2().ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(V2().ContentOf("data\\a.pak"), tree["data/a.pak"]);
    }

    // The game wrote over two small files that it came with; the update changes one and drops the other.
    [Fact]
    public async Task AnUpdateDoesNotLoseTheProgressInAFileThatItChangesOrDrops()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "data", "a.pak"), s_save, Token);
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "old", "gone.txt"), s_save, Token);
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && !state.TitleOf(AppId)!.IsUpdatePending);

        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(V2().ContentOf("data\\a.pak"), tree["data/a.pak"]);
        Assert.Equal(s_save, tree["old/gone.txt"]);
        Assert.Equal(s_save, await File.ReadAllBytesAsync(Path.Combine(workspace.Folders.KeptOf(AppId), "1", "data", "a.pak"), Token));
    }

    [Fact]
    public async Task AFileOfThePlayerWhereTheUpdateAddsOneIsKeptAside()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        Directory.CreateDirectory(Path.Combine(workspace.InstallFolder(), "new"));
        await File.WriteAllBytesAsync(Path.Combine(workspace.InstallFolder(), "new", "added.bin"), s_save, Token);
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && !state.TitleOf(AppId)!.IsUpdatePending);

        AssertUpdated(workspace, goneIsDeleted: true);
        Assert.Equal(s_save, await File.ReadAllBytesAsync(Path.Combine(workspace.Folders.KeptOf(AppId), "1", "new", "added.bin"), Token));
    }

    [Fact]
    public async Task TheUpdateMarkSurvivesARestartThatHasNoConnection()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await first.SyncAsync(Token);
        await first.AbandonAsync();

        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();

        Assert.True(second.IsUpdatePending(AppId));
        Assert.True(second.State.TitleOf(AppId)!.IsUpdatePending);
        Assert.True(second.State.TitleOf(AppId)!.IsInstalled);
    }

    [Fact]
    public async Task CancellingAnUpdateLeavesTheTitleInstalledAndPending()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);
        var hold = workspace.Server.HoldFrom(workspace.Server.ChunkCalls + 2);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);

        await library.CancelAsync(AppId);
        hold.Release();

        var title = library.State.TitleOf(AppId)!;
        Assert.True(title.IsInstalled);
        Assert.True(title.IsUpdatePending);
        Assert.True(library.IsUpdatePending(AppId));
        Assert.Null(library.State.DownloadOf(AppId));
        Assert.Equal(V1().ContentOf("data\\a.pak"), ReadTree(workspace.InstallFolder())["data/a.pak"]);
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
    }

    [Fact]
    public async Task AnUpdateWithoutTheOldManifestsTreatsEveryFileAsNewAndDeletesNothing()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);
        Directory.Delete(workspace.Folders.InstalledManifestsOf(AppId), recursive: true);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId) && !state.TitleOf(AppId)!.IsUpdatePending);

        AssertUpdated(workspace, goneIsDeleted: false);
    }

    [Theory]
    [InlineData("ApplyUpdate")]
    [InlineData("ReplaceManifests")]
    [InlineData("SteamFacts")]
    [InlineData("AppManifest")]
    [InlineData("DeleteDownload")]
    public async Task AnAppEndedAtAStepOfTheCommitOfAnUpdateFinishesItNextTime(string stepName)
    {
        var step = Enum.Parse<CommitStep>(stepName);
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        workspace.Offer(V2(), build: 200);
        await first.SyncAsync(Token);
        await first.DisposeAsync();

        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var killed = await workspace.StartAsync(async (at, token) =>
        {
            if (at == step)
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });
        await killed.InstallAsync(AppId, CancellationToken.None);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(60), Token);
        await killed.AbandonAsync();

        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();

        Assert.True(second.State.IsFinished(AppId));
        Assert.False(second.State.TitleOf(AppId)!.IsUpdatePending);
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        AssertUpdated(workspace, goneIsDeleted: true);
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal(2UL, manifest.Depots[0].ManifestId);
    }

    [Fact]
    public async Task AnUpdateThatIsPausedStaysAnUpdateAfterARestart()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await first.SyncAsync(Token);
        await first.InstallAsync(AppId, CancellationToken.None);
        await first.PauseAsync(AppId);
        await first.AbandonAsync();

        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();

        var download = second.State.DownloadOf(AppId)!;
        Assert.True(download.IsUpdate);
        Assert.Equal(InstallStatus.Paused, download.Status);
        Assert.True(second.State.TitleOf(AppId)!.IsInstalled);
        Assert.True(second.State.TitleOf(AppId)!.IsUpdatePending);
    }

    [Fact]
    public async Task ATitleInstalledFromANewerBuildThanTheListHasNoUpdatePending()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(V1());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await library.SyncAsync(Token);

        // Steam has a new build since the sync; the install takes it.
        workspace.Offer(V2(), build: 200);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        await library.SyncAsync(Token);

        Assert.False(library.IsUpdatePending(AppId));
        Assert.Equal(InstallStatus.Installed, library.State.TitleOf(AppId)!.Install.Status);
    }

    [Fact]
    public async Task AnUpdateThatSteamTookBackIsNoLongerPendingAfterTheTap()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(V2(), build: 200);
        await library.SyncAsync(Token);
        Assert.True(library.IsUpdatePending(AppId));
        workspace.Offer(V1());

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.False(library.IsUpdatePending(AppId));
    }

    [Fact]
    public async Task ADamagedManifestAtTheCommitIsNotTakenForAnAppliedUpdate()
    {
        await using var workspace = new LibraryWorkspace();
        var other = new SyntheticDepot(OtherAppId + 5, 1).AddFile("shared.bin", 900, seed: 9);
        workspace.Server.Add(V1());
        workspace.Server.Add(V2());
        workspace.Server.Add(other);
        workspace.Source.Apps = [AppOf(AppId, "Lantern Test App", "Lantern Test App", 100, V1(), other)];
        workspace.LogOn();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = await workspace.StartAsync(async (step, abandoned) =>
        {
            if (step == CommitStep.ApplyUpdate)
            {
                stopped.TrySetResult();
                await Task.Delay(Timeout.Infinite, abandoned);
            }
        });
        using var watcher = new StateWatcher(first);
        await first.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        workspace.Source.Apps = [AppOf(AppId, "Lantern Test App", "Lantern Test App", 200, V2(), other)];
        await first.InstallAsync(AppId, CancellationToken.None);
        await stopped.Task.WaitAsync(Token);
        await first.AbandonAsync();

        // The depot that did not change has the same manifest among the installed ones.
        var damaged = new DownloadFolder(new PhysicalFileSystem(), workspace.DownloadFolder())
            .ManifestPathOf(new DepotVersion(AppId, other.DepotId, 1));
        await File.WriteAllBytesAsync(damaged, [1, 2, 3], Token);
        var second = await workspace.StartAsync();

        Assert.Equal(InstallStatus.Failed, second.State.DownloadOf(AppId)!.Status);
        Assert.True(second.IsUpdatePending(AppId));
    }
}
