// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The sheet that adds a program (<c>docs/design/native-pages.md</c> section 12).</summary>
public sealed class AddingTests : IDisposable
{
    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public AddingTests()
    {
        _fixture.Fakes.Games = _games.Games;
        _fixture.Fakes.ImportedTitles = _games.Workspace.Library;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task TheSheetOpensOnceAndClosesAndForgetsTheFolder()
    {
        var adding = await OpenWithFolderAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        Assert.Same(adding, _fixture.Shelf.Adding);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);

        _fixture.Shelf.CloseAddingCommand.Execute(null);

        Assert.Null(_fixture.Shelf.Adding);
        Assert.False(adding.HasCandidate);
    }

    [Fact]
    public async Task AFolderThatIsStillReadWhenTheSheetClosesIsNotKept()
    {
        _games.Workspace.InImport("Orchard", "clean");
        await _fixture.ShowAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        var adding = _fixture.Shelf.Adding!;
        adding.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportViewModel.IsBusy) && adding.IsBusy)
            {
                _fixture.Shelf.CloseAddingCommand.Execute(null);
            }
        };

        await adding.ChooseCommand.ExecuteAsync(Assert.Single(adding.Folders));

        Assert.Null(_fixture.Shelf.Adding);
        Assert.False(adding.HasCandidate);
    }

    [Fact]
    public async Task AChosenFolderHasTheLikelyProgramChosenAndSaysWhatTheImportDoes()
    {
        var adding = await OpenWithFolderAsync();

        Assert.Equal(2, adding.Programs.Count);
        Assert.Equal((SyntheticFolderProgram, SyntheticFolderProgram), (adding.LikelyProgram, adding.SelectedProgram));
        Assert.EndsWith(" KB", adding.SizeText, StringComparison.Ordinal);
        Assert.EndsWith(" TB", adding.FreeSpaceText, StringComparison.Ordinal);
        Assert.Equal("The files are moved into the library.", adding.WayText);
    }

    [Fact]
    public async Task TheSheetStaysWhileTheFilesAreCopiedAndThenTheNewProgramsPageOpens()
    {
        var adding = await OpenWithFolderAsync();
        var heldWhileCopying = false;
        adding.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportViewModel.IsImporting) && adding.IsImporting)
            {
                _fixture.Shelf.CloseAddingCommand.Execute(null);
                heldWhileCopying = _fixture.Shelf.Adding is not null;
            }
        };
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Frame.SelectedPages.TopChanged += (_, _) => opened.TrySetResult();

        await adding.ImportCommand.ExecuteAsync(null);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(heldWhileCopying);
        Assert.Null(_fixture.Shelf.Adding);
        Assert.Equal(["Orchard"], _fixture.OnDevice);
        Assert.Equal("Orchard", _fixture.Frame.SelectedPages.Top.Header);
        Assert.NotSame(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task AFailedImportStaysInTheSheetWithItsMessage()
    {
        var adding = await OpenWithFolderAsync();
        Directory.Delete(Path.Combine(_games.Workspace.Importer.ImportFolder, "Orchard"), recursive: true);

        await adding.ImportCommand.ExecuteAsync(null);

        Assert.Same(adding, _fixture.Shelf.Adding);
        Assert.NotEmpty(adding.Message);
        Assert.False(adding.IsImporting);
    }

    private const string SyntheticFolderProgram = "game.exe";

    // The shelf with the sheet open over a folder that holds the game and its uninstaller.
    private async Task<ImportViewModel> OpenWithFolderAsync()
    {
        var folder = _games.Workspace.InImport("Orchard", "clean");
        File.Copy(Path.Combine(folder, SyntheticFolderProgram), Path.Combine(folder, "unins000.exe"));
        await _fixture.ShowAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        var adding = _fixture.Shelf.Adding!;
        await adding.ChooseCommand.ExecuteAsync(Assert.Single(adding.Folders));
        return adding;
    }
}
