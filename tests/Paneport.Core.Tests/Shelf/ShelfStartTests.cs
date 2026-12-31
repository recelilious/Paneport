// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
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
        const uint AppId = SteamSamples.FirstId;
        _fixture.Fakes.Compat = _games.Files.Database;
        _fixture.Fakes.UseSteamClassification = true;
        _games.Files.Bundled(AppId, CegStatus.No);
        await _games.Files.DeviceAsync(AppId, steamApi: true, steamStub: false);
        await _games.PrepareWithoutSteamAsync(AppId);
        await _fixture.ShowAsync();
        _fixture.Publish([SteamSamples.Installed(AppId, "Lantern Test App")]);

        await _fixture.Row("Lantern Test App").RunCommand.ExecuteAsync(null);
        var page = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal("Try it", page.Question?.YesText);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
        await ((IAsyncRelayCommand)page.Question!.Yes).ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
    }

    private async Task<TitleId> AddAsync(string kind = "clean")
    {
        var id = await _games.Workspace.ImportAsync("Orchard", kind);
        _fixture.Added.Add(new Title(id, "Orchard", InstallState.Installed, LaunchPath.Direct));
        await _fixture.ShowAsync();
        return id;
    }
}
