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

// S7.1.2: the check of free space (section 7), once before anything is created and once exactly in
// the run, and a disk that fills up during a download.
public sealed class SteamLibrarySpaceTests
{
    private const long Margin = 2L * 1024 * 1024 * 1024;

    [Fact]
    public async Task ANewInstallWithoutRoomIsRefusedBeforeAnyFileExistsWithBothNumbers()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.Free = 1_000_000;
        workspace.LogOn();
        var library = await workspace.StartAsync();

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.Equal(7000 + Margin, answer.SpaceNeeded);
        Assert.Equal(1_000_000, answer.SpaceFree);
        Assert.Contains("2.1 GB are needed and 0.0 GB are free", answer.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(workspace.Folders.Downloads));
        Assert.False(Directory.Exists(workspace.Folders.Library));
        Assert.Empty(library.State.Downloads);
    }

    [Fact]
    public async Task TheMarginIsExactlyTwoGibibytes()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        workspace.Free = 7000 + Margin - 1;
        var below = await library.InstallAsync(AppId, CancellationToken.None);
        workspace.Free = 7000 + Margin;
        var exact = await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.False(below.IsAccepted);
        Assert.Equal(7000 + Margin, below.SpaceNeeded);
        Assert.True(exact.IsAccepted);
    }

    [Fact]
    public async Task ASystemThatGivesNoFreeSpaceDoesNotStopTheDownload()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.Free = null;
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        var answer = await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.True(answer.IsAccepted);
    }

    [Fact]
    public async Task TheRunChecksTheSpaceExactlyWhenTheAppInformationGivesNoSizes()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Server.Add(depot);
        workspace.Source.Apps =
        [
            new SteamOwnedApp(AppId, "Lantern Test App", "game", "Lantern Test App", 1, [new SteamAppDepot(depot.DepotId, AppId, 1, null) { IsOwned = true, IsWindows = true }]),
        ];
        workspace.Free = 100_000_000;
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        var answer = await library.InstallAsync(AppId, CancellationToken.None);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.True(answer.IsAccepted);
        Assert.Equal("There is not enough free space: 2.1 GB are needed and 0.1 GB are free.", state.DownloadOf(AppId)!.Note);
        Assert.Equal(0, workspace.Server.ChunkCalls);
    }

    [Theory]
    [InlineData(false, "There is not enough free space")]
    [InlineData(true, "The files could not be written.")]
    public async Task ADiskThatFailsDuringTheDownloadSaysWhetherTheSpaceRanOut(bool roomLeft, string expected)
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Even();
        workspace.Offer(depot);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(3);

        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(5, TestContext.Current.CancellationToken);
        await watcher.WhenWrittenAsync(AppId, 2000);

        // The files can no longer be written, and the volume has (or has not) room left.
        Sabotage(workspace, depot);
        workspace.Free = roomLeft ? long.MaxValue / 2 : 500;
        hold.Release();
        var failed = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        Assert.StartsWith(expected, failed.DownloadOf(AppId)!.Note, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.Folders.AppManifestOf(AppId)));
        Assert.False(Directory.Exists(workspace.InstallFolder()));
    }

    [Fact]
    public async Task AResumeChecksTheSpaceAgainAndGoesOnWhenThereIsRoom()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Even();
        workspace.Offer(depot);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(3);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(5, TestContext.Current.CancellationToken);
        await watcher.WhenWrittenAsync(AppId, 2000);
        Sabotage(workspace, depot);
        workspace.Free = 500;
        hold.Release();
        await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));
        Restore(workspace, depot);

        var refused = await library.ResumeAsync(AppId, CancellationToken.None);
        workspace.Free = long.MaxValue / 2;
        var accepted = await library.ResumeAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.False(refused.IsAccepted);
        Assert.NotNull(refused.SpaceNeeded);
        Assert.True(accepted.IsAccepted);
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(depot.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(depot.ContentOf("data\\a.pak"), tree["data/a.pak"]);
    }

    // Turns each file under assembly into a folder, so that no chunk can be written to it.
    private static void Sabotage(LibraryWorkspace workspace, SyntheticDepot depot)
    {
        foreach (var name in depot.FileNames)
        {
            var path = InstallPath.Combine(Path.Combine(workspace.DownloadFolder(), "files"), name.Replace('\\', '/'));
            File.Delete(path);
            Directory.CreateDirectory(path);
        }
    }

    private static void Restore(LibraryWorkspace workspace, SyntheticDepot depot)
    {
        foreach (var name in depot.FileNames)
        {
            Directory.Delete(InstallPath.Combine(Path.Combine(workspace.DownloadFolder(), "files"), name.Replace('\\', '/')));
        }
    }
}
