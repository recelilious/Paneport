// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.5: the continuation in the background (section 13): when the task is asked for, what it is
// told, and what happens when the system ends it.
public sealed class SteamLibraryBackgroundTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void OfferTwo(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
    }

    [Fact]
    public async Task ADownloadThatTheUserStartedInTheForegroundAsksForOneTaskAndEndsItWithSuccess()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        Assert.Single(workspace.Background.Begins);
        Assert.Equal("Lantern Test App", workspace.Background.Begins[0].Title);
        Assert.Equal([true], workspace.Background.Finishes);
        Assert.True(library.State.RunsInBackground);
    }

    [Fact]
    public async Task OneTaskCoversTheDownloadsThatFollowAndTheSubtitleSaysHowManyWait()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);

        // Both are in the queue before the first one runs.
        var gate = await library.HoldAsync("Test.", Token);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await gate.DisposeAsync();
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        await workspace.Background.WhenAsync(task => task.Reports.Count >= 1, Token);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        Assert.Single(workspace.Background.Begins);
        Assert.Equal([true], workspace.Background.Finishes);
        Assert.Contains("1 more waiting", workspace.Background.Reports[0].Subtitle, StringComparison.Ordinal);
        Assert.Equal("Lantern Test App", workspace.Background.Reports[0].Title);
    }

    [Fact]
    public async Task NoTaskIsAskedForWhenTheAppIsNotInTheForegroundOrTheUserDidNotStartTheDownload()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true, foreground: false);
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        library.SetForeground(true);
        await library.EnqueueAsync(OtherAppId, startedByUser: false, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));

        Assert.Empty(workspace.Background.Begins);
        Assert.Empty(workspace.Background.Finishes);
        Assert.Null(library.State.RunsInBackground);
    }

    [Fact]
    public async Task ARefusalIsRememberedAndTheNextDownloadAsksAgain()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        workspace.Background.Accepts = false;
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        Assert.False(library.State.RunsInBackground);
        workspace.Background.Accepts = true;
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        Assert.Equal(2, workspace.Background.Begins.Count);
        Assert.True(library.State.RunsInBackground);
    }

    [Fact]
    public async Task ProgressGoesToTheSystemAtMostOnceASecond()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(5);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenWrittenAsync(AppId, 4000);
        await workspace.Background.WhenAsync(task => task.Reports.Count >= 1, Token);

        // Everything so far happened in the same instant of the clock: one report.
        Assert.Single(workspace.Background.Reports);
        workspace.Clock.Advance(TimeSpan.FromMilliseconds(900));
        Assert.Single(workspace.Background.Reports);
        workspace.Clock.Advance(TimeSpan.FromMilliseconds(100));
        await workspace.Background.WhenAsync(task => task.Reports.Count == 2, Token);

        // The report that waited has the progress of the moment.
        Assert.Equal(4000, workspace.Background.Reports[1].Completed);
        Assert.Equal(14000, workspace.Background.Reports[1].Total);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
    }

    [Fact]
    public async Task WhenTheSystemEndsTheTaskTheActiveDownloadPausesAndNothingStartsUntilTheAppIsOpenAgain()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);

        // A fetch that ignores its cancellation cannot hold the end of the task.
        var hold = workspace.Server.HoldFrom(1, ignoreCancellation: true);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        library.SetForeground(false);
        workspace.Background.Expire();
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        Assert.Equal([false], workspace.Background.Finishes);
        var paused = library.State.DownloadOf(AppId)!;
        Assert.Equal(InstallStatus.Paused, paused.Status);
        Assert.Equal(DownloadTexts.StoppedByTheSystem, paused.Note);
        Assert.Equal(InstallStatus.Queued, library.State.DownloadOf(OtherAppId)!.Status);
        Assert.Equal(ChunkFetcher.Workers, workspace.Server.ChunkCalls);

        hold.Release();
        library.SetForeground(true);
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));
        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(AppId)!.Status);
    }

    [Fact]
    public async Task TheTaskEndsWithoutSuccessWhenOnlyDownloadsThatWaitForTheUserAreLeft()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);

        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        await library.PauseAsync(OtherAppId);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        Assert.Equal([false], workspace.Background.Finishes);
        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(OtherAppId)!.Status);
    }

    // S8.6.6: the percentage of iOS's own line stands still then, so the line says why. Where the system ends the task,
    // nothing is paused, and the downloads go on with the app.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhileTheDownloadsWaitForWifiTheTaskSaysSoAndStaysUntilTheSystemEndsIt(bool ends)
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        library.SetForeground(false);

        library.SetWaitsForWifi(true);
        await watcher.WhenAsync(static state => state.IsStatus(AppId, InstallStatus.Queued));

        // The state is there a moment before the task hears of it, so one second of the clock could come too early.
        while (workspace.Background.Reports is not [.., { Title: "Lantern Test App", Subtitle: "Waiting for Wi-Fi" }])
        {
            workspace.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5, Token);
        }

        Assert.Empty(workspace.Background.Finishes);
        if (ends)
        {
            workspace.Background.Expire();
            await workspace.Background.WhenAsync(static task => task.Finishes.Count == 1, Token);
            Assert.Equal([InstallStatus.Queued, InstallStatus.Queued], library.State.Downloads.Select(download => download.Status));
        }

        hold.Release();
        library.SetWaitsForWifi(false);
        if (ends)
        {
            library.SetForeground(true);
        }

        await watcher.WhenAsync(static state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == (ends ? 2 : 1), Token);
        Assert.Equal(ends ? [false, true] : [true], workspace.Background.Finishes);
    }

    [Fact]
    public async Task ADownloadThatRunsWhenTheAppComesToTheForegroundGetsATaskThen()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true, foreground: false);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        Assert.Empty(workspace.Background.Begins);

        library.SetForeground(true);

        Assert.Single(workspace.Background.Begins);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        Assert.Equal([true], workspace.Background.Finishes);
    }

    // A4: a game counts on iOS suspending the app in the background, which an open task prevents.
    [Fact]
    public async Task AGameThatHoldsTheQueueEndsTheTaskAndTheDownloadAsksForANewOneAfterIt()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        var game = await library.HoldAsync("A game is running.", Token);

        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        Assert.Equal([false], workspace.Background.Finishes);
        Assert.False(workspace.Background.IsRunning);

        // A trip to the background and back during the game asks for nothing.
        library.SetForeground(false);
        Assert.False(library.KeptRunning);
        library.SetForeground(true);
        Assert.Single(workspace.Background.Begins);

        hold.Release();
        await game.DisposeAsync();
        await watcher.WhenAsync(state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 2, Token);
        Assert.Equal(2, workspace.Background.Begins.Count);
        Assert.Equal([false, true], workspace.Background.Finishes);
    }

    [Fact]
    public async Task ACommitThatRunsWhenAGameTakesTheHoldKeepsTheTaskToItsEnd()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var library = await workspace.StartAsync(
            async (step, _) =>
            {
                if (step == CommitStep.MoveFiles)
                {
                    entered.TrySetResult();
                    await release.Task;
                }
            },
            withBackground: true);
        await library.InstallAsync(AppId, CancellationToken.None);
        await entered.Task.WaitAsync(Token);

        var holding = library.HoldAsync("A game is running.", Token);
        Assert.Empty(workspace.Background.Finishes);
        Assert.True(workspace.Background.IsRunning);

        release.SetResult();
        await using var game = await holding;
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        Assert.Equal([true], workspace.Background.Finishes);
    }

    // B5: whether a return to the foreground finds the connections as they were.
    [Fact]
    public async Task TheLibrarySaysWhetherTheTaskKeptTheAppRunningInTheBackground()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);
        Assert.False(library.KeptRunning);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        // Accepted, but not started: iOS may suspend the app.
        workspace.Background.Starts = false;
        library.SetForeground(false);
        Assert.False(library.KeptRunning);
        library.SetForeground(true);

        workspace.Background.Starts = true;
        library.SetForeground(false);
        Assert.True(library.KeptRunning);

        // The task ends in the background, and iOS suspends the app after it.
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        Assert.False(library.KeptRunning);
    }

    [Fact]
    public async Task ACommitThatRunsLongDoesNotHoldTheEndOfTheTask()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var library = await workspace.StartAsync(
            async (step, _) =>
            {
                if (step == CommitStep.MoveFiles)
                {
                    entered.TrySetResult();
                    await release.Task;
                }
            },
            withBackground: true);
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await entered.Task.WaitAsync(Token);

        // The bound of the expiry's own wait; the timer that spaces out progress does not count.
        workspace.Background.Expire();
        await workspace.Clock.WhenDueInAsync(TimeSpan.FromMilliseconds(1500), Token);
        Assert.Empty(workspace.Background.Finishes);
        workspace.Clock.Advance(TimeSpan.FromMilliseconds(1500));
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);

        // The commit goes on to its end all the same.
        Assert.Equal([false], workspace.Background.Finishes);
        release.SetResult();
        await watcher.WhenAsync(state => state.IsFinished(AppId));
    }
}
