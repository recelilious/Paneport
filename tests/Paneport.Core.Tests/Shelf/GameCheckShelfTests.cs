// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// S8.5.23: the check program on the shelf (docs/design/native-pages.md section 4) and in the input check.
public sealed class GameCheckShelfTests : IDisposable
{
    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public GameCheckShelfTests()
    {
        _fixture.Fakes.Games = _games.Games;
        _fixture.Fakes.InputCheck = new FakeInputCheckSource();
        _fixture.Added.Add(ShelfFixture.Check);
    }

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task ItStandsAfterTheProgramsOfThePlayerAlsoWhenItWasUsedLast()
    {
        _fixture.Added.AddRange([ShelfFixture.Program("orchard", "Orchard"), ShelfFixture.Program("zebra", "Zebra")]);
        await _fixture.Store.PlayedAsync(GameCheck.Id);

        await _fixture.ShowAsync();

        Assert.Equal(["Orchard", "Zebra", "Game check"], _fixture.OnDevice);
        Assert.Equal("Comes with Paneport", _fixture.Row("Game check").Line);
        Assert.Null(_fixture.Shelf.Empty);
    }

    [Theory]
    [InlineData(ShelfSource.All, "Orchard,Game check")]
    [InlineData(ShelfSource.Steam, "")]
    [InlineData(ShelfSource.Files, "Orchard")]
    public async Task ItShowsOnlyWithEverySourceChosen(ShelfSource source, string names)
    {
        _fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await _fixture.ShowAsync();

        _fixture.Shelf.Menu[1][(int)source].Command.Execute(null);

        Assert.Equal(names.Split(',', StringSplitOptions.RemoveEmptyEntries), _fixture.OnDevice);
    }

    [Fact]
    public async Task AloneItStandsAboveThePageOfTheEmptyShelf()
    {
        await _fixture.ShowAsync();

        Assert.Equal(["Game check"], _fixture.OnDevice);
        Assert.Equal("Nothing here yet", _fixture.Shelf.Empty!.Title);
        Assert.Equal(["Sign in to Steam", "Add a program from a file"], _fixture.Shelf.Empty.Buttons.Select(button => button.Text));

        // The row can be started, so the line on the preparation stands above it.
        Assert.Equal("The first start takes a few seconds to prepare", _fixture.Shelf.Subtitle);

        await _fixture.SelectAsync(FrameTabKind.Downloads);
        _fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await _fixture.SelectAsync(FrameTabKind.Library);

        Assert.Equal(["Orchard", "Game check"], _fixture.OnDevice);
        Assert.Null(_fixture.Shelf.Empty);
    }

    // Trouble with Steam is said by the empty shelf's page, and not a second time below the row.
    [Fact]
    public async Task AloneItAddsNoSecondLineOnTrouble()
    {
        _fixture.SignedIn();
        await _fixture.ShowAsync();

        _fixture.Library.Publish(_fixture.Library.State with { SyncProblem = "Made-up problem." });
        _fixture.Run();

        Assert.Equal(["Game check"], _fixture.OnDevice);
        Assert.StartsWith("Made-up problem.", _fixture.Shelf.Empty!.Detail, StringComparison.Ordinal);
        Assert.Empty(_fixture.Shelf.TroubleText);
    }

    [Fact]
    public async Task TheInputCheckOpensItsPageAndStartsNothing()
    {
        _games.Workspace.BringGameCheck();
        await _games.Workspace.Importer.PlaceGameCheckAsync();
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(FrameTabKind.Settings);
        var pages = _fixture.Frame.SelectedPages;
        await OpenInputCheckAsync(pages);

        var row = Assert.IsType<InputCheckViewModel>(pages.Top).GameCheckRow!;
        Assert.Equal(("Game check", RowKind.Page), (row.Name, row.Kind));
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)row.Command!).ExecuteAsync(null);

        var page = Assert.IsType<TitlePageViewModel>(pages.Top);
        Assert.Equal(GameCheck.Id, page.Id);
        Assert.Null(_games.Controller.Title);

        // It always uses the shared Windows files, so its advanced settings have no row for them.
        Assert.Equal(2, await AdvancedRowsAsync(page, pages));
    }

    // S8.5.23: a program that the user added under that name, to an app without the check program, is ordinary.
    [Fact]
    public async Task AProgramOfThatNameThatTheUserAddedIsOrdinaryOnTheShelfAndItsPage()
    {
        var workspace = new ImportWorkspace();
        var id = await workspace.AddUnderTheCheckProgramsNameAsync();
        workspace.BringGameCheck();
        await workspace.Importer.PlaceGameCheckAsync();
        using var games = new SteamGameFixture(workspace: workspace);
        var fixture = new ShelfFixture();
        fixture.Fakes.Games = games.Games;
        fixture.Fakes.ImportedTitles = workspace.Library;
        await fixture.ShowAsync();

        var row = fixture.Row("Paneport check");
        Assert.StartsWith("From a file", row.Line, StringComparison.Ordinal);
        Assert.Null(fixture.Shelf.Empty);

        await row.OpenCommand.ExecuteAsync(null);
        var pages = fixture.Frame.SelectedPages;
        var page = Assert.IsType<TitlePageViewModel>(pages.Top);
        Assert.Equal(id, page.Id);
        Assert.NotEmpty(page.Menu);
        Assert.Equal(3, await AdvancedRowsAsync(page, pages));
    }

    private static async Task<int> AdvancedRowsAsync(TitlePageViewModel page, PageStack pages)
    {
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Settings!.Advanced.Command!).ExecuteAsync(null);
        return Assert.Single(Assert.IsType<TitleAdvancedViewModel>(pages.Top).Groups).Rows.Count;
    }

    [Fact]
    public async Task WithoutTheProgramTheInputCheckHasNoRowForIt()
    {
        _fixture.Added.Clear();
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(FrameTabKind.Settings);
        var pages = _fixture.Frame.SelectedPages;

        await OpenInputCheckAsync(pages);

        Assert.Null(Assert.IsType<InputCheckViewModel>(pages.Top).GameCheckRow);
    }

    private static Task OpenInputCheckAsync(PageStack pages)
    {
        var row = SettingsPageTests.Plain(Assert.IsType<SettingsPageViewModel>(pages.Top), "Check controller and touch");
        return ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)row.Command!).ExecuteAsync(null);
    }
}
