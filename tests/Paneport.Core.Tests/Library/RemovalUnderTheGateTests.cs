// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S8.5.30: a removal of a title and an export of the saves never run at the same time
// (docs/design/save-export.md section 9.4). Every way to remove a title keeps what reads the games' files out
// until the title has gone or stays, and removes nothing while something reads them.
public sealed class RemovalUnderTheGateTests : IDisposable
{
    private const uint App = SteamSamples.FirstId;
    private const string Name = "Orchard";

    private readonly SteamGameFixture _games = new();
    private readonly SteamPageFixture _pages = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NoTitleIsRemovedWhileFilesAreRead(bool withWindowsFiles)
    {
        var (id, added) = await AddedPageAsync();
        var steam = await SteamPageAsync(_games.Games);
        string[] saves = [_games.AddOwnFiles(id), _games.AddOwnFiles(TitleId.Steam(App))];
        added.AskRemovalCommand.Execute(null);
        steam.AskRemovalCommand.Execute(null);

        using (await _games.FileGate.ReadAsync(Token))
        {
            await Remove(added, withWindowsFiles).ExecuteAsync(null);
            await Remove(steam, withWindowsFiles).ExecuteAsync(null);
        }

        Assert.Equal((TitleTexts.FilesAreRead, false, false), (added.Status, added.IsRemoved, added.ConfirmsRemoval));
        Assert.Equal((TitleTexts.FilesAreRead, false), (steam.AnswerText, steam.ConfirmsRemoval));
        Assert.True(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
        Assert.Empty(_pages.Library.Calls);
        Assert.All(saves, save => Assert.True(File.Exists(save)));
        Assert.Equal(0, _games.Controller.RemovalsWithFiles);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task AnExportWaitsUntilAnAddedTitleIsGone(bool withWindowsFiles, bool fails)
    {
        var (id, page) = await AddedPageAsync();
        _games.AddOwnFiles(id);
        page.AskRemovalCommand.Execute(null);
        using var busy = new TitleDetailsViewModelTests.BusyImporter(_games.Workspace);
        var command = Remove(page, withWindowsFiles);

        var removal = command.ExecuteAsync(null);
        var export = _games.FileGate.ReadAsync(Token);

        Assert.False(export.IsCompleted);
        if (fails)
        {
            // The removal is given up while it waits for the importer.
            command.Cancel();
            _ = await Record.ExceptionAsync(() => removal);
        }

        await busy.EndAsync();
        if (!fails)
        {
            await removal;
        }

        (await export).Dispose();
        Assert.Equal(!fails, page.IsRemoved);
        Assert.Equal(fails, Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task AnExportWaitsUntilASteamTitleIsGone(bool withWindowsFiles, bool fails)
    {
        var page = await SteamPageAsync(_games.Games);
        _games.AddOwnFiles(TitleId.Steam(App));
        page.AskRemovalCommand.Execute(null);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pages.Library.RemoveGate = held.Task;
        _pages.Library.RemoveFailure = fails ? new IOException("The files could not be deleted.") : null;

        var removal = Remove(page, withWindowsFiles).ExecuteAsync(null);
        var export = _games.FileGate.ReadAsync(Token);

        Assert.False(export.IsCompleted);
        held.SetResult();
        await removal;

        (await export).Dispose();
        Assert.Equal(fails ? [] : [$"remove {App}"], _pages.Library.Calls);
    }

    [Fact]
    public async Task ASteamTitleWithoutGamesIsRemovedAsBefore()
    {
        var page = await SteamPageAsync(games: null);
        page.AskRemovalCommand.Execute(null);

        // No gate is there, so that nothing can keep the removal back.
        using (await _games.FileGate.ReadAsync(Token))
        {
            await Remove(page, withWindowsFiles: false).ExecuteAsync(null);
        }

        Assert.Equal([$"remove {App}"], _pages.Library.Calls);
    }

    private static IAsyncRelayCommand Remove(TitleDetailsViewModel page, bool withWindowsFiles) =>
        (IAsyncRelayCommand)(withWindowsFiles ? page.RemoveWithWindowsFilesCommand : page.RemoveCommand);

    private static IAsyncRelayCommand Remove(SteamTitleDetailsViewModel page, bool withWindowsFiles) =>
        (IAsyncRelayCommand)(withWindowsFiles ? page.RemoveWithWindowsFilesCommand : page.RemoveCommand);

    private async Task<(TitleId Id, TitleDetailsViewModel Page)> AddedPageAsync()
    {
        var id = await _games.Workspace.ImportAsync(Name, "clean");
        var title = new Title(id, Name, InstallState.Installed, LaunchPath.Direct);
        var page = new TitleDetailsViewModel(new TitleViewModel(title), _games.Fakes.Log, _games.Games);
        await page.LoadAsync(Token);
        page.NotifyShown();
        return (id, page);
    }

    private async Task<SteamTitleDetailsViewModel> SteamPageAsync(GameServices? games)
    {
        _pages.Library.Publish(SteamSamples.State([SteamSamples.Installed(App, Name)]));
        var services = new SteamLibraryServices(_pages.Library, _pages.Dispatcher, _games.Files.Database, _pages.Time)
        {
            Games = games,
        };
        var page = new SteamTitleDetailsViewModel(App, Name, services, _pages.Fakes.Log);
        await _pages.ShowAsync(page);
        return page;
    }
}
