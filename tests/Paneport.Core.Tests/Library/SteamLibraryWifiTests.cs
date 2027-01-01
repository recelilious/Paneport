// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S8.6.6: downloads that wait for Wi-Fi, because the phone uses its cellular data and the player lets them run on
// Wi-Fi only (docs/design/library-and-downloads.md section 12).
public sealed class SteamLibraryWifiTests
{
    // Each of the seven chunks has 1000 bytes, four of them in the program's file.
    private const int Chunks = 7;
    private const int ChunksOfTheProgram = 4;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static bool Waits(SteamLibraryState state, uint appId) => state.DownloadOf(appId) is
    {
        Status: InstallStatus.Queued, WaitsFor: DownloadWait.Wifi, Note: "Waiting for Wi-Fi",
    };

    // Acts once, on the thread of the run, as it begins to read back what it has.
    private static void AtTheCheck(SteamLibrary library, Action act)
    {
        var acted = 0;
        library.Queue.Changed += (_, _) =>
        {
            if (library.Queue.Snapshot() is [{ Finishing: true }] && Interlocked.Exchange(ref acted, 1) == 0)
            {
                act();
            }
        };
    }

    [Fact]
    public async Task WhatRunsStopsWithWhatItHasAndAllGoOnByThemselvesWithTheWifi()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(4);
        await library.InstallAsync(AppId, CancellationToken.None);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(Chunks - 3, Token);
        await watcher.WhenWrittenAsync(AppId, 3000);

        library.SetWaitsForWifi(true);

        var state = await watcher.WhenAsync(
            static state => Waits(state, AppId) && Waits(state, OtherAppId), "two downloads that wait for Wi-Fi");
        Assert.Equal(3000, state.DownloadOf(AppId)!.WrittenBytes);
        Assert.Equal(Chunks, workspace.Server.ChunkCalls);

        hold.Release();
        library.SetWaitsForWifi(false);
        await watcher.WhenAsync(static state => state.IsFinished(AppId) && state.IsFinished(OtherAppId));
        Assert.Equal(Chunks + (Chunks - 3) + 3, workspace.Server.ChunkCalls);
    }

    // It needs no network any more, so a player who leaves the house just then can play.
    [Fact]
    public async Task ADownloadThatHasEverythingIsStillInstalled()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        AtTheCheck(library, () => library.SetWaitsForWifi(true));

        await library.InstallAsync(AppId, CancellationToken.None);

        var state = await watcher.WhenAsync(static state => state.IsFinished(AppId) || Waits(state, AppId));
        Assert.True(state.IsFinished(AppId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatTheCheckFindsDamagedWaitsToo(bool fetchesAgain)
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Even());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(Chunks + 1);
        AtTheCheck(library, () =>
        {
            File.WriteAllBytes(Path.Combine(workspace.DownloadFolder(), "files", "bin", "game.exe"), []);
            if (!fetchesAgain)
            {
                library.SetWaitsForWifi(true);
            }
        });

        await library.InstallAsync(AppId, CancellationToken.None);
        if (fetchesAgain)
        {
            await hold.WhenEnteredAsync(ChunksOfTheProgram, Token);
            library.SetWaitsForWifi(true);
        }

        await watcher.WhenAsync(static state => Waits(state, AppId), "a download that waits for Wi-Fi");
        Assert.Equal(Chunks + (fetchesAgain ? ChunksOfTheProgram : 0), workspace.Server.ChunkCalls);

        hold.Release();
        library.SetWaitsForWifi(false);
        await watcher.WhenAsync(static state => state.IsFinished(AppId));
    }
}
