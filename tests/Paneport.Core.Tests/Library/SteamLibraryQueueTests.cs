// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.2: the queue of downloads: its order, pause, resume, cancel, the restart of an app with a
// full queue, holds, entries that the user did not start, and requests that come at the same time.
public sealed class SteamLibraryQueueTests
{
    private const uint ThirdAppId = 4_100_000_300;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SyntheticDepot Second(uint appId, int seed = 7) =>
        new SyntheticDepot(appId + 1, 1).AddFile("main.bin", 2500, seed);

    private static void OfferTwo(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(Second(OtherAppId), OtherAppId, "Second Test App", "Second Test App");
    }

    private static void OfferThree(LibraryWorkspace workspace)
    {
        OfferTwo(workspace);
        workspace.Offer(Second(ThirdAppId, 9), ThirdAppId, "Third Test App", "Third Test App");
    }

    private static uint[] Order(IReadOnlyList<EntryView> views) => [.. views.Select(view => view.AppId)];

    [Fact]
    public async Task DownloadsRunOneAfterTheOtherInTheOrderOfTheRequests()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);

        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        var state = library.State;

        Assert.Equal(InstallStatus.Downloading, state.DownloadOf(AppId)!.Status);
        Assert.Equal(InstallStatus.Queued, state.DownloadOf(OtherAppId)!.Status);
        Assert.Equal(ChunkFetcher.Workers, workspace.Server.ChunkCalls);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        Assert.Equal(8 + 3, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task AQueuedDownloadMovesToTheFrontAndTakesTheTurnFromTheActiveOne()
    {
        await using var workspace = new LibraryWorkspace();
        OfferThree(workspace);

        // The order of the installs, from the app manifests, each of which is written last. The state
        // would not do: the next title can be installed as well before the test looks at it.
        var installed = new ConcurrentQueue<uint>();
        workspace.Files = new FailingFileSystem
        {
            BeforeWrite = path =>
            {
                foreach (var appId in new[] { AppId, OtherAppId, ThirdAppId })
                {
                    if (Path.GetFileName(path).StartsWith(Path.GetFileName(workspace.Folders.AppManifestOf(appId)), StringComparison.Ordinal))
                    {
                        installed.Enqueue(appId);
                    }
                }
            },
        };
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await library.InstallAsync(ThirdAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        await library.MoveToFrontAsync(ThirdAppId);

        // The front of the queue is the download that runs: the active one goes back to the line.
        Assert.Equal([ThirdAppId, AppId, OtherAppId], Order(library.Queue.Snapshot()));
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(ThirdAppId) && state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        Assert.Equal([ThirdAppId, AppId, OtherAppId], installed);
    }

    [Fact]
    public async Task PausingTheActiveDownloadLetsTheNextOneRunAndResumingQueuesItAtTheEnd()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        await library.PauseAsync(AppId);
        await watcher.WhenAsync(state => state.IsStatus(OtherAppId, InstallStatus.Downloading));
        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(AppId)!.Status);
        var answer = await library.ResumeAsync(AppId, CancellationToken.None);

        Assert.True(answer.IsAccepted);
        Assert.Equal(InstallStatus.Queued, library.State.DownloadOf(AppId)!.Status);
        Assert.Equal([OtherAppId, AppId], Order(library.Queue.Snapshot()));
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
    }

    [Fact]
    public async Task CancellingADownloadDeletesWhatItWroteAndLeavesTheTitleNotInstalled()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenListedAsync(AppId);
        var hold = workspace.Server.HoldFrom(3);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        await watcher.WhenQueueAsync(views => views.Any(view => view.Written > 0));
        Assert.True(Directory.Exists(workspace.DownloadFolder()));

        await library.CancelAsync(AppId);
        hold.Release();

        Assert.Null(library.State.DownloadOf(AppId));
        Assert.False(library.State.TitleOf(AppId)!.IsInstalled);
        Assert.Equal(InstallStatus.NotInstalled, library.State.TitleOf(AppId)!.Install.Status);
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.False(Directory.Exists(workspace.InstallFolder()));
        Assert.Empty(library.Queue.Snapshot());
    }

    [Fact]
    public async Task AnAppWithAFullQueueStartsAgainWithTheSameEntries()
    {
        await using var workspace = new LibraryWorkspace();
        OfferThree(workspace);
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using var watcher = new StateWatcher(first);
        var hold = workspace.Server.HoldFrom(1);
        await first.InstallAsync(AppId, CancellationToken.None);
        await first.InstallAsync(OtherAppId, CancellationToken.None);
        await first.InstallAsync(ThirdAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        await first.PauseAsync(ThirdAppId);
        await first.AbandonAsync();
        hold.Release();

        var second = await workspace.StartAsync();
        using var secondWatcher = new StateWatcher(second);
        var state = await secondWatcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));

        // The paused download stays paused, and the ones that were active and queued run.
        Assert.Equal(InstallStatus.Paused, state.DownloadOf(ThirdAppId)!.Status);
        Assert.Equal(7000, ReadTree(workspace.InstallFolder()).Values.Sum(content => content.Length));
    }

    [Fact]
    public async Task AnEntryThatTheUserDidNotStartRunsOnlyInTheForegroundAndAfterTheUsersOwn()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(foreground: false);
        using var watcher = new StateWatcher(library);

        await library.EnqueueAsync(OtherAppId, startedByUser: false, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsStatus(OtherAppId, InstallStatus.Queued));
        Assert.Equal(0, workspace.Server.ChunkCalls);

        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        library.SetForeground(true);

        Assert.Equal(InstallStatus.Downloading, library.State.DownloadOf(AppId)!.Status);
        Assert.Equal(InstallStatus.Queued, library.State.DownloadOf(OtherAppId)!.Status);
        Assert.Equal([AppId, OtherAppId], Order(library.Queue.Snapshot()));
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
    }

    [Fact]
    public async Task AHoldStopsTheDownloadAndGivesItBackWhenTheHoldIsDisposed()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(3);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        var holdOne = await library.HoldAsync("A game runs.", Token);
        var holdTwo = await library.HoldAsync("The Dock host runs.", Token);
        var held = library.State;
        await holdOne.DisposeAsync();
        await holdOne.DisposeAsync();
        var afterOne = library.State;
        await holdTwo.DisposeAsync();
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.NotNull(held.HoldReason);
        Assert.Equal(InstallStatus.Queued, held.DownloadOf(AppId)!.Status);
        Assert.NotNull(afterOne.HoldReason);
        Assert.Equal(InstallStatus.Queued, afterOne.DownloadOf(AppId)!.Status);
        Assert.Null(library.State.HoldReason);
    }

    [Fact]
    public async Task AHoldThatComesDuringACommitWaitsForTheCommitToEnd()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var library = await workspace.StartAsync(async (step, token) =>
        {
            if (step == CommitStep.MoveFiles)
            {
                reached.TrySetResult();
                await go.Task.WaitAsync(token);
            }
        });
        await library.InstallAsync(AppId, CancellationToken.None);
        await reached.Task.WaitAsync(Token);

        var holding = library.HoldAsync("A game runs.", Token);
        await Task.Yield();
        Assert.False(holding.IsCompleted);
        go.SetResult();
        await using var hold = await holding;

        Assert.True(library.State.IsFinished(AppId));
    }

    [Fact]
    public async Task AHoldThatIsCancelledWhileItWaitsIsGivenBack()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var library = await workspace.StartAsync(async (step, token) =>
        {
            if (step == CommitStep.MoveFiles)
            {
                reached.TrySetResult();
                await go.Task.WaitAsync(token);
            }
        });
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await reached.Task.WaitAsync(Token);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var holding = library.HoldAsync("A game runs.", cancel.Token);
        await watcher.WhenAsync(state => state.HoldReason is not null);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => holding);
        go.SetResult();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.HoldReason is null);
    }

    [Fact]
    public async Task RequestsThatCrossEachOtherNeverThrowAndLeaveAConsistentQueue()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(2);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);

        var requests = new List<Task>();
        for (var i = 0; i < 4; i++)
        {
            requests.Add(library.PauseAsync(AppId));
            requests.Add(library.InstallAsync(AppId, CancellationToken.None));
            requests.Add(library.InstallAsync(OtherAppId, CancellationToken.None));
            requests.Add(library.MoveToFrontAsync(OtherAppId));
            requests.Add(library.ResumeAsync(AppId, CancellationToken.None));
        }

        hold.Release();
        await Task.WhenAll(requests);
        await library.CancelAsync(OtherAppId);
        await library.ResumeAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Null(library.State.DownloadOf(OtherAppId));
        Assert.Equal(7000, ReadTree(workspace.InstallFolder()).Values.Sum(content => content.Length));
    }

    [Fact]
    public async Task AListenerThatThrowsDoesNotStopTheQueue()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        library.Queue.Changed += static (_, _) => throw new InvalidOperationException("A test's listener.");

        await library.InstallAsync(AppId, CancellationToken.None);

        await watcher.WhenAsync(state => state.IsFinished(AppId));
    }
}
