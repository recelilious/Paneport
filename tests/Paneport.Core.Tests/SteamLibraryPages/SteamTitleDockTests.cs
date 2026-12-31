// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S8.0.1: what the page of a Dock title says and offers (docs/design/dock-host.md sections 4.1 and 6),
// over the real launch flow, readiness check and download, with made-up packages.
public sealed class SteamTitleDockTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private readonly SteamPageFixture _fixture = new();
    private readonly FakeSteamClassification _classification = new();
    private SteamGameFixture _games = new(dock: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakeDock Dock => _games.Dock!;

    public void Dispose() => _games.Dispose();

    // What ships today: no build is pinned.
    [Fact]
    public async Task WithoutAPinnedBuildThePageSaysThatItIsNotSupportedYetAndOffersNothing()
    {
        _games.Dispose();
        _games = new SteamGameFixture(dock: true, pinned: false);
        Dock.Tokens.SignIn = null;

        var page = await OpenAsync();

        Assert.Equal(SteamTitleDetailsViewModel.NeedsDock, page.LaunchText);
        Assert.Equal(
            [SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound), SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown)],
            page.LaunchReasonItems);
        Assert.False(page.ShowsPlay);
        Assert.False(page.ShowsDockDownload);
        Assert.Empty(page.LaunchStatus);
    }

    [Fact]
    public async Task WithoutASignInThePageAsksForOne()
    {
        Dock.Tokens.SignIn = null;

        var page = await OpenAsync();

        Assert.Equal(DockTexts.NotSignedIn, page.LaunchText);
        Assert.False(page.ShowsPlay);
        Assert.False(page.ShowsDockDownload);

        // Back from the sign-in, the page reads it again.
        Dock.Tokens.SignIn = new SavedSignIn("made-up", new Secret("made-up-token"));
        page.NotifyHidden();
        await ShowAsync(page);

        Assert.True(page.ShowsDockDownload);
    }

    [Fact]
    public async Task MissingPackagesAreOfferedWithTheirSizeAndNothingIsFetchedWithoutATap()
    {
        var page = await OpenAsync();

        Assert.Equal(DockTexts.Offer(FakeDock.PackageSize), page.LaunchText);
        Assert.Equal("Download (3.1 MB)", page.DockDownloadText);
        Assert.True(page.ShowsDockDownload);
        Assert.True(page.CanDownloadDock);
        Assert.False(page.IsDownloadingDock);
        Assert.False(page.ShowsPlay);
        Assert.Empty(Dock.Requests);
    }

    [Fact]
    public async Task ATapDownloadsAndThenTheTitleCanStart()
    {
        Dock.PackageGate = Gate();
        var page = await OpenAsync();

        var download = page.DownloadDockCommand.ExecuteAsync(null);

        Assert.Equal(DockTexts.Downloading, page.LaunchText);
        Assert.True(page.IsDownloadingDock);
        Assert.True(page.ShowsDockDownload);
        Assert.False(page.CanDownloadDock);
        Assert.Equal("0 B of 3.1 MB", page.DockProgressText);
        Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(DockTexts.StartsWithSteam, page.LaunchText);
        Assert.False(page.IsDownloadingDock);
        Assert.False(page.ShowsDockDownload);
        Assert.True(page.CanLaunch);
        Assert.Single(Dock.Requests);
    }

    // The page reads anew what is missing, and the phone may need a moment for it. Until then nothing
    // may offer the packages that have just arrived.
    [Fact]
    public async Task AfterTheDownloadTheOfferDoesNotComeBackWhileThePageReads()
    {
        var page = await OpenAsync();
        Dock.PackageGate = Gate();
        var download = page.DownloadDockCommand.ExecuteAsync(null);
        Dock.Tokens.ReadGate = Gate();
        Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.False(page.ShowsDockDownload);
        Assert.False(page.CanDownloadDock);
        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);

        Dock.Tokens.ReadGate.SetResult();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!page.CanLaunch)
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    [Fact]
    public async Task ACancelBringsTheOfferBackWithoutANote()
    {
        Dock.PackageGate = Gate();
        var page = await OpenAsync();
        var download = page.DownloadDockCommand.ExecuteAsync(null);

        page.CancelDockDownloadCommand.Execute(null);
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(DockTexts.Offer(FakeDock.PackageSize), page.LaunchText);
        Assert.True(page.CanDownloadDock);
        Assert.Empty(page.DockNote);
    }

    [Fact]
    public async Task AFailedDownloadSaysWhyAndCanBeTriedAgain()
    {
        Dock.Failures["Package"] = new ClientPackageNotServedException();
        var page = await OpenAsync();

        await page.DownloadDockCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(DockTexts.NoLongerServed, page.DockNote);
        Assert.True(page.CanDownloadDock);
    }

    // The download is the app's: the page that is opened again shows it.
    [Fact]
    public async Task ADownloadGoesOnWhenThePageIsLeftAndShowsWhenItIsOpenedAgain()
    {
        Dock.PackageGate = Gate();
        var page = await OpenAsync();
        var download = page.DownloadDockCommand.ExecuteAsync(null);
        page.NotifyHidden();

        var again = await OpenAsync();
        Assert.True(again.IsDownloadingDock);
        Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.True(again.CanLaunch);
    }

    [Fact]
    public async Task ADockTitleThatIsReadyStartsAndShowsHowItEnded()
    {
        Dock.StorePackage();
        var page = await OpenAsync();
        Assert.True(page.CanLaunch);

        await page.LaunchCommand.ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        Assert.Equal(DockTexts.PreparingGame, page.LaunchText);
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 72, 7, 0));
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _games.Dispatcher.RunPending();

        Assert.Equal(DockTexts.DescribeExit(72), page.LaunchText);
        Assert.False(page.CanLaunch);
    }

    // The refusal heads the place, and the package that does not match is offered again at once.
    [Fact]
    public async Task APackageThatFailsItsCheckIsOfferedAgain()
    {
        Dock.StorePackage();
        await File.WriteAllTextAsync(Dock.PackagePath, "damaged", Token);
        Dock.Client = DockClientOutcome.PackagesUnusable;
        var page = await OpenAsync();

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);
        Assert.Equal(DockTexts.PackagesNotSupported, page.LaunchStatus);
        Assert.True(page.CanDownloadDock);

        // A tap on the offer ends what the page says of the launch.
        await page.DownloadDockCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10), Token);
        Assert.Equal(DockTexts.StartsWithSteam, page.LaunchText);
        Assert.Empty(page.LaunchStatus);
        Assert.True(page.CanLaunch);
    }

    [Fact]
    public async Task WhileThePhoneReadsTheSignInThePageSaysThatItChecks()
    {
        Dock.Tokens.ReadGate = Gate();
        var page = await OpenAsync();
        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.False(page.ShowsPlay);

        Dock.Tokens.ReadGate.SetResult();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!page.ShowsDockDownload)
        {
            await Task.Delay(5, timeout.Token);
        }

        Assert.Equal(DockTexts.Offer(FakeDock.PackageSize), page.LaunchText);
    }

    [Fact]
    public async Task ABuildThatRunsNoGameOffersNoDownload()
    {
        _games.Session.Unavailable = "No game runs in this build.";

        var page = await OpenAsync();

        Assert.True(page.ShowsDockDownload);
        Assert.False(page.CanDownloadDock);
        Assert.Equal("No game runs in this build.", page.LaunchStatus);
    }

    // A stored 32-bit result can be that of a program that would not start any more, as after an
    // update whose scan iOS ended with the app. Its line offers no start, so nothing else reads the
    // files again.
    [Theory]
    [InlineData(true, TitleArchitecture.X64)]
    [InlineData(false, TitleArchitecture.X64)]
    [InlineData(true, TitleArchitecture.X86)]
    [InlineData(false, TitleArchitecture.X86)]
    public async Task ThePageHasTheFilesCheckedOnceBeforeItSaysThatAGameIs32Bit(
        bool steamApi, TitleArchitecture found)
    {
        _games.Dispose();
        _games = new SteamGameFixture(dock: true, pinned: false);
        Task scanStores(TitleArchitecture architecture) =>
            _games.Files.DeviceAsync(Id, steamApi, steamStub: false, architecture: architecture);
        await scanStores(TitleArchitecture.X86);
        _classification.OnClassify = _ => scanStores(found);

        var page = await ShowTitleAsync();
        await page.LineCheck.WaitAsync(TimeSpan.FromSeconds(10), Token);

        var thirtyBit = steamApi ? DockTexts.ThirtyBitSteam : DockTexts.ThirtyBit;
        Assert.Equal([Id], _classification.Calls);
        Assert.Equal(found == TitleArchitecture.X86 ? thirtyBit : LaunchTexts.NoKnownProgram, page.LaunchText);
    }

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task<SteamTitleDetailsViewModel> OpenAsync()
    {
        await _games.Files.DockAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.Dock, [SteamLaunchReason.NeedsDockPath]));
        return await ShowTitleAsync();
    }

    private async Task<SteamTitleDetailsViewModel> ShowTitleAsync()
    {
        var title = SteamSamples.Installed(Id, "Lantern Test App");
        _fixture.Library.Publish(SteamSamples.State([title]));
        var services = new SteamLibraryServices(_fixture.Library, _fixture.Dispatcher, _games.Files.Database, _fixture.Time)
        {
            Classification = _classification,
            Games = _games.Games,
        };
        return await ShowAsync(new SteamTitleDetailsViewModel(Id, title.Name, services, _fixture.Fakes.Log));
    }

    private async Task<SteamTitleDetailsViewModel> ShowAsync(SteamTitleDetailsViewModel page)
    {
        await _fixture.ShowAsync(page);
        await page.ShownRead.WaitAsync(TimeSpan.FromSeconds(10), Token);
        _fixture.Dispatcher.RunPending();
        return page;
    }
}
