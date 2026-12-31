// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.6: the removal of a title and the sign-out, in the order of section 15.
public sealed class SteamLibraryRemovalTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(SteamLibrary Library, StateWatcher Watcher)> InstalledAsync(LibraryWorkspace workspace, bool withOther = false)
    {
        workspace.Offer(Game());
        if (withOther)
        {
            workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
        }

        workspace.LogOn();
        var library = await workspace.StartAsync();
        var watcher = new StateWatcher(library);
        await watcher.WhenListedAsync(AppId);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        return (library, watcher);
    }

    [Fact]
    public async Task RemovingATitleDeletesItsFilesItsManifestsAndTheAppManifestAndRenewsTheBackupMarks()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        var marks = workspace.Marks;

        await library.RemoveAsync(AppId, Token);

        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(Directory.Exists(workspace.Folders.InstalledManifestsOf(AppId)));
        var title = library.State.TitleOf(AppId)!;
        Assert.False(title.IsInstalled);
        Assert.Equal(InstallStatus.NotInstalled, title.Install.Status);
        Assert.True(workspace.Marks > marks);
        await library.RemoveAsync(AppId, Token);
    }

    [Fact]
    public async Task RemovingATitleWhoseUpdateRunsStopsTheUpdateAndDeletesEverything()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(new SyntheticDepot(SyntheticDepot.DefaultDepotId, 2).AddFile("bin\\game.exe", 4500, 8).AddFile("data\\a.pak", 2500, 9), build: 200);
        await library.SyncAsync(Token);
        var hold = workspace.Server.HoldFrom(workspace.Server.ChunkCalls + 3);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);

        await library.RemoveAsync(AppId, Token);
        hold.Release();

        Assert.Null(library.State.DownloadOf(AppId));
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.False(library.IsUpdatePending(AppId));
        Assert.Empty(library.Queue.Snapshot());
    }

    [Fact]
    public async Task ARemovalThatWasInterruptedAfterTheAppManifestLeavesANotInstalledTitleThatInstallsAgain()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        await first.AbandonAsync();
        await File.WriteAllTextAsync(Path.Combine(workspace.InstallFolder(), "leftover.txt"), "old", Token);
        File.Delete(workspace.Folders.AppManifestOf(AppId));
        WriteMark(workspace, AppId, "Lantern Test App");

        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        Assert.False(second.State.TitleOf(AppId)?.IsInstalled ?? false);

        // The start finishes the removal. An install that comes before that is tested below.
        await second.RemovalsDone;
        var answer = await second.InstallAsync(AppId, CancellationToken.None);
        await secondWatcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.True(answer.IsAccepted);
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(Game().ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.DoesNotContain("leftover.txt", tree.Keys);
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    // A folder that no mark of this title names may hold files of the user. The install does not
    // delete it, whatever it does with it instead.
    [Fact]
    public async Task AFolderThatNoMarkNamesIsNotDeletedByAnInstall()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        await first.AbandonAsync();
        await File.WriteAllTextAsync(Path.Combine(workspace.InstallFolder(), "save.dat"), "mine", Token);
        File.Delete(workspace.Folders.AppManifestOf(AppId));

        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        await second.InstallAsync(AppId, CancellationToken.None);
        await secondWatcher.WhenQueueAsync(views => views.All(view => view.AppId != AppId || view.Status is EntryStatus.Failed or EntryStatus.Paused) || second.State.IsFinished(AppId));

        var saves = Directory.GetFiles(workspace.Folders.Library, "save.dat", SearchOption.AllDirectories);
        Assert.Single(saves);
        Assert.Equal("mine", await File.ReadAllTextAsync(saves[0], Token));
    }

    [Fact]
    public async Task RemovalWritesItsMarkBeforeItDeletesAnythingAndDeletesTheKeptFilesToo()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        var kept = Path.Combine(workspace.Folders.KeptOf(AppId), "1");
        Directory.CreateDirectory(kept);
        await File.WriteAllTextAsync(Path.Combine(kept, "save.dat"), "old", Token);
        string? seen = null;
        files.BeforeDelete = path =>
        {
            if (path == workspace.Folders.AppManifestOf(AppId))
            {
                seen = $"{File.ReadAllText(workspace.Folders.RemovalMarkOf(AppId))}, folder {Directory.Exists(workspace.InstallFolder())}";
            }
        };

        await library.RemoveAsync(AppId, Token);

        Assert.Equal("Lantern Test App, folder True", seen);
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.False(Directory.Exists(workspace.Folders.KeptOf(AppId)));
    }

    [Fact]
    public async Task ARemovalThatCannotDeleteTheAppManifestTouchesNoFileAndTheTitleStaysInstalled()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        files.BeforeDelete = path =>
        {
            if (path == workspace.Folders.AppManifestOf(AppId))
            {
                throw new IOException("A file that is locked.");
            }
        };

        var failure = await Assert.ThrowsAsync<IOException>(() => library.RemoveAsync(AppId, Token));

        Assert.Equal(LibraryTexts.NotAllDeleted, failure.Message);
        Assert.True(Directory.Exists(workspace.InstallFolder()));
        Assert.True(Directory.Exists(workspace.Folders.InstalledManifestsOf(AppId)));
        Assert.True(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.True(library.State.TitleOf(AppId)!.IsInstalled);

        files.BeforeDelete = null;
        await library.RemoveAsync(AppId, Token);
        Assert.False(Directory.Exists(workspace.InstallFolder()));
    }

    [Fact]
    public async Task ARemovalThatFailsLaterKeepsItsMarkAndASecondRemovalFinishesFromIt()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        var block = DeletionBlock.Create(Path.Combine(workspace.InstallFolder(), "bin", "game.exe"));
        try
        {
            var failure = await Assert.ThrowsAsync<IOException>(() => library.RemoveAsync(AppId, Token));
            Assert.Equal(LibraryTexts.NotAllDeleted, failure.Message);
        }
        finally
        {
            block.Dispose();
        }

        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.False(library.State.TitleOf(AppId)!.IsInstalled);
        Assert.Equal("Lantern Test App", File.ReadAllText(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.True(Directory.Exists(workspace.InstallFolder()));

        await library.RemoveAsync(AppId, Token);

        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(Directory.Exists(workspace.Folders.InstalledManifestsOf(AppId)));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    [Fact]
    public async Task AMarkedRemovalIsFinishedAtTheNextStartWithoutHoldingUpTheStart()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        await first.AbandonAsync();
        File.Delete(workspace.Folders.AppManifestOf(AppId));
        WriteMark(workspace, AppId, "Lantern Test App");

        var second = await workspace.StartAsync();
        await second.RemovalsDone;

        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(Directory.Exists(workspace.Folders.InstalledManifestsOf(AppId)));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    [Fact]
    public async Task AMarkedRemovalLeavesTheFolderOfATitleThatIsBeingInstalledAgain()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var first = await workspace.StartAsync();
        var hold = workspace.Server.HoldFrom(1);
        await first.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, CancellationToken.None);
        await first.PauseAsync(AppId);
        await first.AbandonAsync();
        hold.Release();
        Directory.CreateDirectory(workspace.InstallFolder());
        WriteMark(workspace, AppId, "Lantern Test App");

        var second = await workspace.StartAsync();
        await second.RemovalsDone;

        Assert.True(Directory.Exists(workspace.InstallFolder()));
        Assert.True(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));

        // The commit of the install takes the folder for the rest of the removal, and ends the mark.
        using var watcher = new StateWatcher(second);
        await second.ResumeAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.False(Directory.Exists(workspace.Folders.KeptOf(AppId)));
    }

    [Fact]
    public async Task AMarkOfATitleThatIsInstalledIsOnlyDeleted()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace);
        watcher.Dispose();
        await first.AbandonAsync();
        WriteMark(workspace, AppId, "Lantern Test App");

        var second = await workspace.StartAsync();
        await second.RemovalsDone;

        Assert.True(Directory.Exists(workspace.InstallFolder()));
        Assert.True(second.State.TitleOf(AppId)!.IsInstalled);
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("one/two")]
    [InlineData("Lantern Test App\n")]
    [InlineData("Second Test App")]
    [InlineData("")]
    public async Task AMarkThatIsNoPlainFolderNameOrNamesAnotherTitlesFolderDeletesNoFolder(string text)
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace, withOther: true);
        await first.InstallAsync(OtherAppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));
        watcher.Dispose();
        await first.AbandonAsync();
        var outside = Path.Combine(workspace.Folders.Common, "one");
        Directory.CreateDirectory(outside);
        File.Delete(workspace.Folders.AppManifestOf(AppId));
        WriteMark(workspace, AppId, text);

        var second = await workspace.StartAsync();
        await second.RemovalsDone;

        Assert.True(Directory.Exists(workspace.InstallFolder()));
        Assert.True(Directory.Exists(workspace.InstallFolder("Second Test App")));
        Assert.True(Directory.Exists(outside));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    [Fact]
    public async Task ARemovalThatCannotWriteItsMarkDeletesNothing()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        files.BeforeWrite = path =>
        {
            if (path.Contains("removing", StringComparison.Ordinal))
            {
                throw new IOException("A volume that is full.");
            }
        };

        await Assert.ThrowsAsync<IOException>(() => library.RemoveAsync(AppId, Token));

        Assert.True(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.True(Directory.Exists(workspace.InstallFolder()));
        Assert.True(library.State.TitleOf(AppId)!.IsInstalled);
    }

    // An install that failed after its commit had moved the files: the app manifest could not be saved.
    private static async Task<(SteamLibrary Library, FailingFileSystem Files)> FailedAfterTheMoveAsync(LibraryWorkspace workspace)
    {
        var files = new FailingFileSystem();
        workspace.Files = files;
        workspace.Offer(Game());
        workspace.LogOn();
        Directory.CreateDirectory(workspace.InstallFolder());
        await File.WriteAllTextAsync(Path.Combine(workspace.InstallFolder(), "save.dat"), "mine", Token);
        files.BeforeWrite = path =>
        {
            if (path.Contains("appmanifest", StringComparison.Ordinal))
            {
                throw new IOException("A volume that is full.");
            }
        };
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));
        files.BeforeWrite = null;
        Assert.True(File.Exists(Path.Combine(workspace.InstallFolder(), "bin", "game.exe")));
        Assert.False(Directory.Exists(Path.Combine(workspace.DownloadFolder(), "files")));
        return (library, files);
    }

    private static string SaveKeptIn(LibraryWorkspace workspace) =>
        Path.Combine(workspace.Folders.KeptOf(AppId), "1", "Lantern Test App", "save.dat");

    [Fact]
    public async Task CancellingAnInstallThatFailedAfterItsFilesWereMovedDeletesThemAndKeepsWhatIsTheUsers()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, _) = await FailedAfterTheMoveAsync(workspace);

        await library.CancelAsync(AppId);

        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(Directory.Exists(workspace.Folders.InstalledManifestsOf(AppId)));
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.Equal("mine", await File.ReadAllTextAsync(SaveKeptIn(workspace), Token));

        // A new install puts nothing more aside.
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        Assert.Single(Directory.GetDirectories(workspace.Folders.KeptOf(AppId)));
    }

    [Fact]
    public async Task ACancelledInstallWhoseFilesCannotBeDeletedIsMarkedAndTheNextStartFinishesIt()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, _) = await FailedAfterTheMoveAsync(workspace);
        using (DeletionBlock.Create(Path.Combine(workspace.InstallFolder(), "bin", "game.exe")))
        {
            await first.CancelAsync(AppId);
        }

        Assert.Null(first.State.DownloadOf(AppId));
        Assert.Equal("Lantern Test App\nkeep", await File.ReadAllTextAsync(workspace.Folders.RemovalMarkOf(AppId), Token));
        Assert.True(Directory.Exists(workspace.InstallFolder()));
        await first.AbandonAsync();

        var second = await workspace.StartAsync();
        await second.RemovalsDone;

        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
        Assert.Equal("mine", await File.ReadAllTextAsync(SaveKeptIn(workspace), Token));
    }

    [Fact]
    public async Task CancellingAnInstallBeforeItsCommitTouchesNoFolderOfThatName()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        Directory.CreateDirectory(workspace.InstallFolder());
        await File.WriteAllTextAsync(Path.Combine(workspace.InstallFolder(), "save.dat"), "mine", Token);
        var library = await workspace.StartAsync();
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);

        await library.CancelAsync(AppId);
        hold.Release();

        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(workspace.InstallFolder(), "save.dat"), Token));
        Assert.False(File.Exists(workspace.Folders.RemovalMarkOf(AppId)));
    }

    private static void WriteMark(LibraryWorkspace workspace, uint appId, string text)
    {
        var path = workspace.Folders.RemovalMarkOf(appId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public async Task AFolderThatAnotherTitleOwnsIsNotTakenAsALeftover()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace);
        using var _ = watcher;
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "LANTERN TEST APP");

        var answer = await library.InstallAsync(OtherAppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.Equal(Game().ContentOf("bin\\game.exe"), ReadTree(workspace.InstallFolder())["bin/game.exe"]);
    }

    [Fact]
    public async Task SigningOutPausesTheDownloadsRunsTheStepsSignsOffAndOnlyThenDeletesTheCache()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace, withOther: true);
        using var _ = watcher;
        var cache = Path.Combine(workspace.CacheFolder, SteamLibraryCache.FileName);
        await library.SyncAsync(Token);
        Assert.True(File.Exists(cache));
        var hold = workspace.Server.HoldFrom(workspace.Server.ChunkCalls + 1);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);

        var seen = new List<string>();
        library.AddSignOutStep(_ =>
        {
            seen.Add($"{library.State.DownloadOf(OtherAppId)?.Status}, signed off {workspace.Steam.SignOutCalls}, cache {File.Exists(cache)}");
            return Task.CompletedTask;
        });
        library.AddSignOutStep(_ => throw new InvalidOperationException("A step that fails."));
        library.AddSignOutStep(_ =>
        {
            seen.Add("after the failing step");
            return Task.CompletedTask;
        });
        await library.SignOutAsync(Token);
        hold.Release();

        Assert.Equal(["Paused, signed off 0, cache True", "after the failing step"], seen);
        Assert.Equal(1, workspace.Steam.SignOutCalls);
        Assert.False(File.Exists(cache));
        var download = library.State.DownloadOf(OtherAppId)!;
        Assert.Equal(InstallStatus.Paused, download.Status);
        Assert.Equal(DownloadTexts.SignedOut, download.Note);
        var title = library.State.TitleOf(AppId)!;
        Assert.True(title.IsInstalled);
        Assert.False(library.State.TitleOf(OtherAppId)?.IsOwned ?? false);
        Assert.False(library.State.IsSyncing);
        Assert.Null(library.State.SyncedAt);
    }

    [Fact]
    public async Task ASyncThatIsRunningWhenTheUserSignsOutCannotBringTheListBack()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await InstalledAsync(workspace, withOther: true);
        using var _ = watcher;
        var cache = Path.Combine(workspace.CacheFolder, SteamLibraryCache.FileName);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.Source.SyncGate = gate;
        var syncing = library.SyncAsync(Token);
        await watcher.WhenAsync(state => state.IsSyncing);

        await library.SignOutAsync(Token);
        gate.SetResult();
        await syncing;

        Assert.False(File.Exists(cache));
        Assert.Null(library.State.TitleOf(OtherAppId));
        Assert.False(library.State.IsSyncing);
        Assert.True(library.State.TitleOf(AppId)!.IsInstalled);
    }

    [Fact]
    public async Task AFreshStartAfterSigningOutListsOnlyTheInstalledTitles()
    {
        await using var workspace = new LibraryWorkspace();
        var (first, watcher) = await InstalledAsync(workspace, withOther: true);
        watcher.Dispose();
        await first.SyncAsync(Token);
        await first.SignOutAsync(Token);
        await first.DisposeAsync();
        workspace.Steam.Status = new Paneport.Core.Steam.SteamSessionStatus(Paneport.Core.Steam.SteamSessionState.SignedOut, false, Paneport.Core.Steam.SteamTransport.WebSocket, null);

        var second = await workspace.StartAsync();

        Assert.Equal([AppId], second.State.Titles.Select(title => title.AppId));
    }
}
