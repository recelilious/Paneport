// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.2 and S7.1.3: what the table of section 10 says of content that Steam no longer gives, for a
// title with two depots and for a chunk, and of a cancellation that nobody asked for.
public sealed class SteamLibraryRefusalTests
{
    private const string GoneText = "Steam's servers no longer have this content. Cancel the download and install the game again.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SyntheticDepot First(ulong manifestId = 1) =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, manifestId).AddFile("bin\\game.exe", 1500, seed: 1);

    private static SyntheticDepot Second(ulong manifestId = 1) =>
        new SyntheticDepot(OtherAppId + 5, manifestId).AddFile("data\\a.pak", 1500, seed: 2 + (int)manifestId);

    private static SyntheticDepot OneChunk() => new SyntheticDepot().AddFile("a.bin", 1500, chunkSize: 2000);

    // A title of two depots whose second manifest Steam refuses with this failure. The download is
    // accepted while the session is not logged on.
    private static async Task<(SteamLibrary Library, StateWatcher Watcher)> TwoDepotsAsync(LibraryWorkspace workspace, DepotContentFailure failure)
    {
        workspace.Server.Add(First());
        workspace.Server.Add(Second());
        workspace.Source.Apps = [AppOf(AppId, "Lantern Test App", "Lantern Test App", 100, First(), Second())];
        workspace.Server.RefuseManifest(Second().DepotId, 1, failure);
        var library = await workspace.StartAsync();
        var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        return (library, watcher);
    }

    // Moves the clock a second at a time until the condition holds. A timer that the code under test
    // has not set yet is simply met by a later step, so no step depends on the order of two threads.
    private static async Task DriveAsync(LibraryWorkspace workspace, Func<bool> done)
    {
        for (var step = 0; !done(); step++)
        {
            Assert.True(step < 1_000_000, "The condition was never reached.");
            workspace.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }
    }

    [Fact]
    public async Task ASecondDepotThatSteamNoLongerGivesIsReplacedByTheCurrentManifestsAlthoughTheFirstWasHad()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await TwoDepotsAsync(workspace, DepotContentFailure.NotGranted);
        using var _ = watcher;
        workspace.Server.Add(Second(manifestId: 2));
        workspace.Source.Apps = [AppOf(AppId, "Lantern Test App", "Lantern Test App", 200, First(), Second(manifestId: 2))];

        workspace.LogOn();
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(Second(manifestId: 2).ContentOf("data\\a.pak"), ReadTree(workspace.InstallFolder())["data/a.pak"]);
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal([1UL, 2UL], manifest.Depots.Select(static depot => depot.ManifestId).Order());
        Assert.Equal(200u, manifest.BuildId);
    }

    [Fact]
    public async Task ASecondDepotWithoutAccessAndNoOtherManifestFailsAsNoAccessWithoutLooping()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await TwoDepotsAsync(workspace, DepotContentFailure.NotGranted);
        using var _ = watcher;

        workspace.LogOn();
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Contains("no access", state.DownloadOf(AppId)!.Note, StringComparison.Ordinal);
        Assert.Equal(0, workspace.Server.ChunkCalls);
        Assert.Equal(2, workspace.Server.ManifestCalls);
    }

    [Fact]
    public async Task ASecondDepotThatEveryServerRefusesFailsAfterThreeRoundsWithTheTextOfGoneContent()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await TwoDepotsAsync(workspace, DepotContentFailure.Refused);
        using var _ = watcher;
        workspace.LogOn();

        await DriveAsync(workspace, () => library.State.DownloadOf(AppId)?.Status == InstallStatus.Failed);

        var state = library.State;
        Assert.Equal(GoneText, state.DownloadOf(AppId)!.Note);
        Assert.Equal(1 + 15, workspace.Server.ManifestCalls);
        Assert.Equal(0, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task ASecondDepotThatTheServersFailOnIsWaitedForWithoutEnd()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await TwoDepotsAsync(workspace, DepotContentFailure.ServersFailed);
        using var _ = watcher;
        workspace.LogOn();

        await DriveAsync(workspace, () => workspace.Server.ManifestCalls >= 1 + 20);

        Assert.Equal(InstallStatus.Downloading, library.State.DownloadOf(AppId)!.Status);
    }

    [Fact]
    public async Task AChunkThatEveryServerRefusesFailsTheDownloadAfterThreeRounds()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(OneChunk());
        workspace.Server.FailAfter(0, DepotContentFailure.Refused);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await DriveAsync(workspace, () => library.State.DownloadOf(AppId)?.Status == InstallStatus.Failed);

        var state = library.State;
        Assert.Equal(GoneText, state.DownloadOf(AppId)!.Note);
        Assert.Equal(15, workspace.Server.ChunkCalls);
        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
    }

    [Fact]
    public async Task AChunkThatTheServersFailOnNeverEndsTheDownload()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(OneChunk());
        workspace.Server.FailAfter(0, DepotContentFailure.ServersFailed);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await DriveAsync(workspace, () => workspace.Server.ChunkCalls >= 4 * 5);

        Assert.Equal(InstallStatus.Downloading, library.State.DownloadOf(AppId)!.Status);
    }

    [Fact]
    public async Task ACancellationThatNobodyAskedForFailsTheDownloadAndDoesNotRestartIt()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.Server.CancelChunks();
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.Equal("The download could not be finished.", state.DownloadOf(AppId)!.Note);
        var calls = workspace.Server.ChunkCalls;
        await library.DisposeAsync();
        Assert.Equal(calls, workspace.Server.ChunkCalls);
    }
}
