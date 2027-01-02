// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>What a tap on a row and on its Start do with a program that can start, through the whole frame.</summary>
public sealed class ShelfStartTests : IDisposable
{
    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public ShelfStartTests() => _fixture.Fakes.Games = _games.Games;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartOpensTheProgramsPageAndStartsItAndTheRowOnlyOpensThePage(bool taps)
    {
        var id = await AddAsync();
        var row = _fixture.Row("Orchard");

        await (taps ? row.RunCommand : row.OpenCommand).ExecuteAsync(null);
        var page = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal("Orchard", page.Header);
        Assert.Equal(taps ? GameLaunchPhase.Running : GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    // An older version's record may refuse or warn of a program that only what was found may, so the start
    // waits until the files are read once more.
    [Fact]
    public async Task StartOfAProgramWithAnOlderRecordChecksItsFilesAndThenStartsIt()
    {
        var id = await AddAsync();
        await _games.Workspace.Device.UpdateAsync(
            id, entry => entry! with { Drm = entry.Drm! with { SteamApi = true, SteamStub = true } }, Token);

        await _fixture.Row("Orchard").RunCommand.ExecuteAsync(null);

        var page = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);
        Assert.Null(page.Question);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
    }

    // The page says that a protected program will most likely not open. The first start from the shelf
    // stops there, so that the player can read it, and a later one goes on.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFirstStartOfAProtectedProgramWaitsForATapOnItsPage(bool played)
    {
        var id = await AddAsync("wrapper");
        if (played)
        {
            await _fixture.Store.PlayedAsync(id);
            await _fixture.ShowAsync();
        }

        await _fixture.Row("Orchard").RunCommand.ExecuteAsync(null);
        var page = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(played ? GameLaunchPhase.Running : GameLaunchPhase.Idle, _games.Controller.Phase);
        if (!played)
        {
            Assert.Equal((true, TitlePageTexts.ProtectedCanBeTried), (page.CanAct, page.Line));
            Assert.Null(page.Question);
            await page.ActCommand.ExecuteAsync(null);
            Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        }
    }

    // A Steam game that may be tried without Steam: Start opens its page, which asks, and the yes
    // saves the choice and starts it (docs/design/start-without-steam.md section 6).
    [Fact]
    public async Task StartOfASteamGameThatMayBeTriedAsksOnItsPageAndTheYesStartsIt()
    {
        await TriableAsync();
        await _fixture.ShowAsync();
        _fixture.Publish([Triable]);

        var page = await StartTheTriableAsync();

        Assert.Equal("Try it", page.Question?.YesText);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
        await ((IAsyncRelayCommand)page.Question!.Yes).ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
    }

    // The same game for a player who is not signed in: its page leads to the sign-in and is there again
    // after it, reads the list and offers the start, which only a tap begins.
    [Fact]
    public async Task ASignInFromTheGamesPageLeadsBackToThatPage()
    {
        var steam = _fixture.Fakes.Steam;
        steam.Status = SteamSessionStatus.Initial with { SignInSaved = false };
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        await _fixture.ShowAsync();
        var page = await StartTheTriableAsync();
        Assert.Equal((TitleAction.SignIn, null), (page.Action, page.Question));

        await page.ActCommand.ExecuteAsync(null);
        var signIn = Assert.IsType<SignInViewModel>(_fixture.Frame.SelectedPages.Top);
        (signIn.AccountName, signIn.Password) = ("sample", "sample");
        signIn.SignInCommand.Execute(null);
        _fixture.SignedIn();
        steam.LastAttempt!.End(new(SignInOutcome.LoggedOn, TimeSpan.Zero, TimeSpan.Zero, Problem: null));

        // The page that comes back reads its entries again, and what it read has to arrive on the same
        // thread that runs the posts. Otherwise the two write the page's line at the same time.
        var ui = new FakeUiThread(_fixture.Fakes.Dispatcher);
        ui.RunUntil(() => _fixture.Frame.SelectedPages.Top != signIn, Token);
        Assert.Same(page, _fixture.Frame.SelectedPages.Top);
        ui.RunUntil(() => page.Reload.IsCompleted, Token);
        Assert.Equal((TitleAction.Start, false, LibraryTexts.ReadingFromSteam), (page.Action, page.CanAct, page.Line));
        _fixture.Publish([Triable]);
        Assert.Equal((TitleAction.Start, true, null), (page.Action, page.CanAct, page.Question));
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    [Fact]
    public async Task ThePageOfAGameWithoutAListConnectsAgain()
    {
        var steam = _fixture.Fakes.Steam;
        steam.Status = new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        await _fixture.ShowAsync();
        var page = await StartTheTriableAsync();
        Assert.Equal((TitleAction.AskSteamAgain, 0), (page.Action, steam.ResumeCalls));

        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal(1, steam.ResumeCalls);
    }

    private static SteamTitle Triable => SteamSamples.Installed(SteamSamples.FirstId, "Lantern Test App");

    // The game's files are on the phone, and no list was read since a sign-out.
    private static SteamLibraryState WithoutAList =>
        SteamSamples.State([Triable with { IsOwned = false }]) with { SyncedAt = null };

    private async Task TriableAsync()
    {
        _fixture.Fakes.Compat = _games.Files.Database;
        _fixture.Fakes.UseSteamClassification = true;
        _games.Files.Bundled(SteamSamples.FirstId, CegStatus.No);
        await _games.Files.DeviceAsync(SteamSamples.FirstId, steamApi: true, steamStub: false);
        await _games.PrepareWithoutSteamAsync(SteamSamples.FirstId);
        var found = new DrmClassification { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown };
        _fixture.Fakes.SteamClassification.SetLatest(
            SteamSamples.FirstId, new SteamScan(SteamSamples.FirstId, "build 1", new ClassificationResult(found, [], null)));
    }

    // A tap on Start on the shelf, until the page has done with it.
    private async Task<TitlePageViewModel> StartTheTriableAsync()
    {
        await _fixture.Row(Triable.Name).RunCommand.ExecuteAsync(null);
        var page = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);
        return page;
    }

    private async Task<TitleId> AddAsync(string kind = "clean")
    {
        var id = await _games.Workspace.ImportAsync("Orchard", kind);
        _fixture.Added.Add(new Title(id, "Orchard", InstallState.Installed, LaunchPath.Direct));
        await _fixture.ShowAsync();
        return id;
    }
}
