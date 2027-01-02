// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.2 and S7.1.3: an app that is ended in the middle of a download or of its commit. Dropping
// a library without any orderly saving and starting another over the same folders plays the next
// start; the content server counts what the new instance still fetches.
public sealed class SteamLibraryResumeTests
{
    [Fact]
    public async Task AnAppEndedAfterSomeChunksFetchesOnlyTheMissingOnesNextTime()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Even();
        workspace.Offer(depot);
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var hold = workspace.Server.HoldFrom(4);

        await first.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(4, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 3000);
        await first.AbandonAsync();
        hold.Release();

        Assert.Equal(7, workspace.Server.ChunkCalls);
        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        await secondWatcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(11, workspace.Server.ChunkCalls);
        Assert.Equal(3, workspace.Server.AllFetches.Values.Count(count => count == 1));
        Assert.Equal(4, workspace.Server.AllFetches.Values.Count(count => count == 2));
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(depot.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(depot.ContentOf("data\\a.pak"), tree["data/a.pak"]);
    }

    [Fact]
    public async Task AChunkThatWasWrittenButNotJournalledIsFetchedAgain()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Even();
        workspace.Offer(depot);
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var hold = workspace.Server.HoldFrom(3);

        await first.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(5, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 2000);
        await first.AbandonAsync();
        hold.Release();

        // The bytes of a chunk that the journal does not hold are in its file: the app was ended
        // between the write and the record.
        var plan = PlanOf(depot);
        int[] journalled;
        using (var journal = ChunkJournal.Open(Path.Combine(workspace.DownloadFolder(), "chunks.journal"), plan))
        {
            journalled = journal.WrittenIndexes();
        }

        var planted = plan.Chunks.First(chunk => !journalled.Contains(chunk.Index));
        foreach (var place in planted.Places)
        {
            using var handle = File.OpenHandle(
                InstallPath.Combine(Path.Combine(workspace.DownloadFolder(), "files"), plan.Files[place.FileIndex].Path),
                FileMode.Open,
                FileAccess.Write,
                FileShare.ReadWrite);
            RandomAccess.Write(handle, ContentOf(planted, depot), place.Offset);
        }

        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        await secondWatcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(2, workspace.Server.FetchesOf(planted.Chunk.IdText));
        Assert.Equal(7 + (7 - journalled.Length), workspace.Server.ChunkCalls);
        Assert.Equal(depot.ContentOf("bin\\game.exe"), ReadTree(workspace.InstallFolder())["bin/game.exe"]);
    }

    [Theory]
    [InlineData("MoveFiles")]
    [InlineData("ReplaceManifests")]
    [InlineData("SteamFacts")]
    [InlineData("AppManifest")]
    [InlineData("DeleteDownload")]
    public async Task AnAppEndedAtAStepOfTheCommitOfAnInstallFinishesItNextTime(string stepName)
    {
        var step = Enum.Parse<CommitStep>(stepName);
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        workspace.LogOn();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = await workspace.StartAsync(async (at, token) =>
        {
            if (at == step)
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        await first.InstallAsync(AppId, CancellationToken.None);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        await first.AbandonAsync();

        // A start that has a download in its commit phase finishes it, with no connection.
        workspace.SetSession(Paneport.Core.Steam.SteamSessionState.Offline);
        var second = await workspace.StartAsync();

        var state = second.State;
        Assert.True(state.IsFinished(AppId));
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(depot.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(depot.ContentOf("data\\a.pak"), tree["data/a.pak"]);
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.True(File.Exists(Path.Combine(workspace.Folders.InstalledManifestsOf(AppId), "4100000101-1.manifest")));
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal(7000UL, manifest.SizeOnDisk);
        Assert.Equal(8, workspace.Server.ChunkCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadWithAnUnreadableRecordGoesOnFromWhatItHolds(bool fromDownloadsPage)
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Even();
        workspace.Offer(depot);
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var hold = workspace.Server.HoldFrom(4);
        await first.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 3000);
        await first.PauseAsync(AppId);
        await first.DisposeAsync();
        hold.Release();
        var path = Path.Combine(workspace.DownloadFolder(), "download.json");
        await File.WriteAllTextAsync(path, "{\"format\": 2}", TestContext.Current.CancellationToken);
        var fetchedBefore = workspace.Server.ChunkCalls;

        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        Assert.Equal(LibraryTexts.SteamApp(AppId), second.State.DownloadOf(AppId)!.Name);

        // Too little for the whole title, enough for what is missing and the reserve.
        workspace.Free = FreeSpace.Needed(4000);
        Assert.Equal(
            InstallAnswer.Accepted,
            fromDownloadsPage ? await second.ResumeAsync(AppId, CancellationToken.None) : await second.InstallAsync(AppId, CancellationToken.None));
        await secondWatcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(4, workspace.Server.ChunkCalls - fetchedBefore);
        Assert.Equal(depot.ContentOf("bin\\game.exe"), ReadTree(workspace.InstallFolder())["bin/game.exe"]);
    }

    [Fact]
    public async Task APausedDownloadShowsItsProgressAfterARestart()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var hold = workspace.Server.HoldFrom(4);
        await first.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 3000);
        await first.PauseAsync(AppId);
        await first.DisposeAsync();
        hold.Release();

        var second = await workspace.StartAsync();

        var paused = second.State.DownloadOf(AppId)!;
        Assert.Equal(InstallStatus.Paused, paused.Status);
        Assert.Equal(3000, paused.WrittenBytes);
        Assert.Equal(7000, paused.TotalBytes);
    }
}
