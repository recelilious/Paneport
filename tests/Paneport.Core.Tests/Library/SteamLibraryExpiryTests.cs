// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.4: what the end of the system's task does (section 13): in the foreground and in the
// background, when ending the task fails, and when the system ends it before it has answered.
public sealed class SteamLibraryExpiryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void OfferTwo(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
    }

    // Two downloads in the foreground; the first holds its fetches until the test releases them.
    private static async Task<(SteamLibrary Library, StateWatcher Watcher, ServerHold Hold)> TwoRunningAsync(LibraryWorkspace workspace)
    {
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync(withBackground: true);
        var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1, ignoreCancellation: true);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);
        return (library, watcher, hold);
    }

    [Fact]
    public async Task AnExpiryInTheForegroundPausesOneDownloadAndTheNextGoesOnWithoutANewTask()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await TwoRunningAsync(workspace);
        using var _ = watcher;

        workspace.Background.Expire();
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));

        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(AppId)!.Status);
        Assert.Single(workspace.Background.Begins);
    }

    [Fact]
    public async Task AResumeByTheUserAfterAnExpiryAsksForANewTask()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await TwoRunningAsync(workspace);
        using var _ = watcher;
        workspace.Background.Expire();
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        hold.Release();
        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));

        await library.ResumeAsync(AppId, Token);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(2, workspace.Background.Begins.Count);
    }

    [Fact]
    public async Task AFinishThatFailsAtTheExpiryDoesNotStopTheDispose()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        workspace.Background.FinishThrows = true;
        var library = await workspace.StartAsync(withBackground: true);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        workspace.Background.Expire();
        await workspace.Background.WhenAsync(task => task.Finishes.Count == 1, Token);
        hold.Release();
        var failure = await Record.ExceptionAsync(() => library.DisposeAsync().AsTask());

        Assert.Null(failure);
    }

    [Fact]
    public async Task AnExpiryThatComesInsideTheAnswerOfTheSystemStillEndsTheTask()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        workspace.Background.ExpireInsideBegin = true;
        var library = await workspace.StartAsync(withBackground: true);
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await workspace.Background.WhenAsync(task => task.Finishes.Count >= 1, Token);

        Assert.Equal([false], workspace.Background.Finishes);
        Assert.Empty(workspace.Background.Reports);
    }
}
