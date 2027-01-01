// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Controls;
using Paneport.Core.Tests.Saves;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// The native page of an added program (docs/design/native-pages.md section 11), over the page model that keeps
// the rules, a real import of synthetic files and the real launch flow.
public sealed class AddedTitlePageTests : IDisposable
{
    private const string Name = "Orchard";

    private readonly SteamGameFixture _games = new();
    private readonly FakeNavigator _navigator = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Theory]
    [InlineData("clean", TitleAction.Start, true)]
    [InlineData("steam", TitleAction.Start, false)]
    [InlineData("wrapper", TitleAction.Start, true)]
    [InlineData("no program", TitleAction.ChooseProgram, true)]
    [InlineData("folder gone", TitleAction.Start, false)]
    [InlineData("no games", TitleAction.Start, false)]
    [InlineData("session used", TitleAction.Start, false)]
    public async Task TheButtonAndItsLineSayWhetherTheProgramStarts(string state, TitleAction action, bool canAct)
    {
        var id = await _games.Workspace.ImportAsync(
            Name, state switch { "steam" => "steam-api-file", "wrapper" => "wrapper", _ => "clean" });
        var line = string.Empty;
        switch (state)
        {
            case "steam":
                line = TitlePageTexts.NeedsSteam;
                break;
            case "wrapper":
                line = TitlePageTexts.ProtectedCanBeTried;
                break;
            case "no program":
                await _games.Workspace.Device.UpdateAsync(id, entry => entry! with { Executable = null }, Token);
                line = TitlePageTexts.ProgramNotKnown;
                break;
            case "folder gone":
                Directory.Delete(_games.Workspace.Importer.InstallFolderOf(id), recursive: true);
                line = LaunchTexts.FolderMissing;
                break;
            case "no games":
                line = TitleTexts.StartsNoGames;
                break;
            case "session used":
                _games.Controller.LaunchSession.MarkUsed(SessionUser.Game);
                line = TitleTexts.SessionUsed;
                break;
        }

        var page = await OpenAsync(id, state == "no games" ? null : _games.Games, state != "folder gone");
        await page.OpenCheck;

        Assert.Equal((action, canAct, line), (page.Action, page.CanAct, page.Line));
        Assert.Equal(state == "no program", page.Program.Value == TitlePageTexts.NotChosenYet);
        Assert.Equal((TitlePageTexts.FromFile, state is not ("folder gone" or "no games")), (page.SourceLine, page.HasSettings));
    }

    // S8.5.23: the check program of the app is no program of the player's.
    [Fact]
    public async Task TheCheckProgramHasItsSettingsAndNothingToRemoveRateOrChoose()
    {
        _games.Workspace.ReviewGameCheck(_games.Workspace.BringGameCheck());
        await _games.Workspace.Importer.PlaceGameCheckAsync();

        var page = await OpenAsync(GameCheck.Id);

        Assert.Equal(("Comes with Paneport", true, true), (page.SourceLine, page.CanAct, page.HasSettings));
        Assert.Equal(GameCheckTexts.Explained, page.Line);
        Assert.Null(page.Rating);
        Assert.Empty(page.Menu);
        Assert.False(page.HasSection || page.OffersPrograms || page.OffersSwitch);

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((GameCheck.Id, GameLaunchPhase.Running), (_games.Controller.Title, _games.Controller.Phase));
    }

    // What keeps the check program from starting goes before the words on what it is for, and nothing is asked.
    [Fact]
    public async Task ACheckProgramThatDoesNotStartSaysWhy()
    {
        _games.Workspace.ReviewGameCheck(_games.Workspace.BringGameCheck());
        await _games.Workspace.Importer.PlaceGameCheckAsync();
        _games.Controller.LaunchSession.MarkUsed(SessionUser.Game);

        var page = await OpenAsync(GameCheck.Id);

        Assert.False(page.CanAct);
        Assert.Contains(TitleTexts.SessionUsed, page.Line, StringComparison.Ordinal);
        Assert.False(page.OffersSwitch);
    }

    // It has no reviewed values then, and like any added program it starts.
    [Fact]
    public async Task ACheckProgramThatIsNotTheReviewedOneStarts()
    {
        _games.Workspace.BringGameCheck();
        _games.Workspace.ReviewGameCheck(new string('a', 64));
        await _games.Workspace.Importer.PlaceGameCheckAsync();

        var page = await OpenAsync(GameCheck.Id);

        Assert.Equal((true, GameCheckTexts.Explained), (page.CanAct, page.Line));
    }

    [Fact]
    public async Task WhileThePreparationIsMissingTheButtonStartsAgain()
    {
        var id = await ImportedAsync();
        _games.JitOff();
        var page = await OpenAsync(id);

        // The frame's sheet lies over the page then, and gets the phone ready.
        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((TitleAction.Start, true, _games.Controller.Message), (page.Action, page.CanAct, page.Line));

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.NeedsJit, _games.Controller.Phase);
        Assert.Empty(_navigator.Pushed);
        page.NotifyHidden();
        _games.JitOn();
        page.NotifyShown();

        Assert.Equal((TitleAction.Start, true, string.Empty), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task WhileTheProgramRunsAndAfterItsEndTheLineSaysSo()
    {
        var page = await OpenAsync(await ImportedAsync());

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((true, _games.Controller.Message), (page.IsBusy, page.Line));

        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 0, 0));
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _games.Dispatcher.RunPending();

        Assert.False(page.CanAct);
        Assert.Equal(LaunchTexts.GameEnded + Environment.NewLine + TitleTexts.SessionUsed, page.Line);
    }

    [Theory]
    [InlineData("clean")]
    [InlineData("wrapper")]
    public async Task ATapOnStartStartsAtOnceAndAsksNothing(string kind)
    {
        var page = await OpenAsync(await _games.Workspace.ImportAsync(Name, kind));
        await page.OpenCheck;
        Assert.Equal((false, false, null), (page.HasSection, page.OffersSwitch, page.Question));

        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal((null, GameLaunchPhase.Running), (page.Question, _games.Controller.Phase));
        Assert.Equal((false, true, _games.Controller.Message), (page.CanAct, page.IsBusy, page.Line));
        Assert.Empty(page.Menu);
    }

    // An older version stored true for what it could not rule out, so the files are read once more before
    // the page says anything of the record.
    [Fact]
    public async Task AnOlderRecordIsCheckedBeforeThePageSaysAnythingOfIt()
    {
        var id = await ImportedAsync();
        await _games.Workspace.Device.UpdateAsync(
            id, entry => entry! with { Drm = entry.Drm! with { SteamApi = true, SteamStub = true } }, Token);
        using var busy = new TitleDetailsViewModelTests.BusyImporter(_games.Workspace);

        var page = await OpenAsync(id);
        Assert.Equal((false, true, TitleTexts.Checking), (page.CanAct, page.IsBusy, page.Line));
        await busy.EndAsync();

        // On the app's one thread the page is never seen between its changes. Here it is, so the whole state is waited for.
        await TitleDetailsViewModelTests.WaitForAsync(
            () => (page.CanAct, page.IsBusy, page.Line) == (true, false, string.Empty));
    }

    [Fact]
    public async Task AnotherProgramCanBeChosenFromTheFolder()
    {
        var id = await _games.Workspace.ImportAsync(Name, "clean");
        _games.Workspace.AddProgram(id, "bin/orchard.exe");
        var page = await OpenAsync(id);
        Assert.Equal((true, "game.exe", true), (page.OffersPrograms, page.Program.Value, page.Program.CanChange));
        var menu = page.Program.Menu;
        Assert.Equal(
            [("game.exe", string.Empty, true), ("orchard.exe", "bin", false)],
            menu.Single().Select(entry => (entry.Text, entry.Detail, entry.IsChecked)));
        await page.LoadAsync(Token);
        Assert.Same(menu, page.Program.Menu);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)menu[0][1].Command).ExecuteAsync(null);

        Assert.Equal("orchard.exe", page.Program.Value);
        Assert.True(page.Program.Menu[0][1].IsChecked);
        Assert.Equal(TitleTexts.ProgramChanged, page.Line);
    }

    // The button opens the menu of the row and starts nothing, also once a game has used the session.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhereNobodyKnowsTheProgramTheButtonAsksForIt(bool sessionUsed)
    {
        var id = await _games.Workspace.ImportAsync(Name, "clean");
        _games.Workspace.AddProgram(id, "bin/orchard.exe");
        await _games.Workspace.Device.UpdateAsync(id, entry => entry! with { Executable = null }, Token);
        if (sessionUsed)
        {
            _games.Controller.LaunchSession.MarkUsed(SessionUser.Game);
        }

        var page = await OpenAsync(id);
        Assert.Equal((TitleAction.ChooseProgram, true), (page.Action, page.CanAct));
        Assert.EndsWith(TitlePageTexts.ProgramNotKnown, page.Line, StringComparison.Ordinal);
        Assert.Equal(sessionUsed, page.Line.StartsWith(TitleTexts.SessionUsed, StringComparison.Ordinal));
        Assert.Equal(
            [("game.exe", "Probably this one"), ("orchard.exe", "bin")],
            page.ActionMenu.Single().Select(entry => (entry.Text, entry.Detail)));

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.ActionMenu[0][1].Command).ExecuteAsync(null);
        Assert.Equal(("orchard.exe", TitleAction.Start, !sessionUsed), (page.Program.Value, page.Action, page.CanAct));
        Assert.Empty(page.ActionMenu);
    }

    // The line that the program was changed does not take the place of what to expect of the new one.
    [Fact]
    public async Task AProtectedProgramThatIsChosenIsWarnedOfBesideTheChange()
    {
        var id = await _games.Workspace.ImportAsync(Name, "clean");
        var wrapped = new SyntheticImage { EntrySection = 2 };
        wrapped.ExtraSections.Add(".bind");
        await File.WriteAllBytesAsync(_games.Workspace.AddProgram(id, "bin/orchard.exe"), wrapped.Build(), Token);
        var page = await OpenAsync(id);
        Assert.Empty(page.Line);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Program.Menu[0][1].Command).ExecuteAsync(null);

        Assert.Equal(("orchard.exe", true), (page.Program.Value, page.CanAct));
        Assert.Equal(TitleTexts.ProgramChanged + Environment.NewLine + TitlePageTexts.ProtectedCanBeTried, page.Line);
    }

    [Fact]
    public async Task TheDeveloperModeAddsTheProgramAndTheReasonsInTheWordsOfTheDatabase()
    {
        var id = await _games.Workspace.ImportAsync(Name, "steam-api-file");
        Assert.Empty((await OpenAsync(id)).Facts);
        _games.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };

        var page = await OpenAsync(id);

        Assert.Equal("Developer", page.FactsHeader);
        Assert.Equal(["File that starts", "Launch path", "Reasons"], page.Facts.Select(fact => fact.Name));
        Assert.All(page.Facts, fact => Assert.Equal(RowKind.Fact, fact.Kind));
        Assert.Equal(("game.exe", "Cannot start"), (page.Facts[0].Value, page.Facts[1].Value));
        Assert.Contains("steam", page.Facts[2].Detail, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(page.Line, page.Facts[2].Detail);
    }

    [Fact]
    public async Task ThePageLeavesOnceAfterTheProgramIsRemoved()
    {
        var page = await OpenAsync(await ImportedAsync());
        var entry = page.Menu.Single().Single();
        Assert.Equal((TitlePageTexts.RemoveFromPhone, true), (entry.Text, entry.IsDestructive));

        entry.Command.Execute(null);
        Assert.Equal(TitlePageTexts.RemoveQuestion(Name), page.Question!.Title);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Question.Yes).ExecuteAsync(null);

        Assert.Same(page, Assert.Single(_navigator.Left));
        Assert.Null(page.Question);
    }

    // Windows files of its own give a second way to remove, which stands first and keeps them. Its control presets go
    // both ways.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task TheQuestionBeforeARemovalNamesWhatTheTitleHasOfItsOwn(bool hasOwnFiles, bool hasPresets)
    {
        var id = await ImportedAsync();
        if (hasOwnFiles)
        {
            _games.AddOwnFiles(id);
        }

        await _games.Workspace.Presets.SaveAsync(
            new(ControlPresetNames.NewOwn(), hasPresets ? id : null, TestPresets.Orchard), Token);

        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);

        var question = page.Question!;
        var presets = hasPresets ? " " + TitlePageTexts.OwnControlPresetsGo : string.Empty;
        Assert.Equal(
            hasOwnFiles
                ? ($"{TitlePageTexts.RemoveExplainedWithOwnFiles}{presets} {TitlePageTexts.NothingComesBack}",
                    TitlePageTexts.RemoveOnlyGame, TitlePageTexts.RemoveWindowsFilesToo)
                : (TitlePageTexts.RemoveExplained + presets, null, TitlePageTexts.Remove),
            (question.Text, question.OtherText, question.YesText));
        Assert.Equal((hasOwnFiles, true), (question.Other is not null, question.IsDestructive));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheChoiceSaysWhetherTheWindowsFilesGoToo(bool filesGoToo)
    {
        var id = await ImportedAsync();
        var save = _games.AddOwnFiles(id);
        var preset = new OwnPreset(ControlPresetNames.NewOwn(), id, TestPresets.Orchard);
        await _games.Workspace.Presets.SaveAsync(preset, Token);
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);

        await RunAsync(filesGoToo ? page.Question!.Yes : page.Question!.Other!);

        Assert.Same(page, Assert.Single(_navigator.Left));
        Assert.False(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
        Assert.Equal(!filesGoToo, File.Exists(save));
        Assert.Null(await _games.Workspace.Presets.FindAsync(preset.Id, id, Token));
        Assert.False(_games.Controller.IsRemovingWindowsFiles(id));
    }

    [Fact]
    public async Task AProgramWhoseWindowsFilesCannotBeSetAsideStaysAndThePageSaysSo()
    {
        var id = await ImportedAsync();
        var save = _games.AddOwnFiles(id);
        _games.Prefixes.Files = _games.Remover(new WatchedPrefixFiles(failMove: 1));
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);

        await RunAsync(page.Question!.Yes);

        Assert.Empty(_navigator.Left);
        Assert.Equal(TitleTexts.CouldNotRemove(nameof(ImportException)), page.Line);
        Assert.True(File.Exists(save));
        Assert.True(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
        Assert.Equal((false, true), (page.IsBusy, page.CanAct));
        Assert.Single(page.Menu);
    }

    [Fact]
    public async Task WhileTheWindowsFilesGoThePageIsBusyAndTheProgramDoesNotStart()
    {
        var id = await ImportedAsync();
        _games.AddOwnFiles(id);
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var removal = RunAsync(page.Question!.Yes);

        Assert.Equal((true, false, false, TitleTexts.Removing), (page.IsBusy, page.CanAct, page.CanSwitch, page.Line));
        Assert.Empty(page.Menu);
        var start = _games.Controller.LaunchAsync(id, Token);
        Assert.Equal((GameLaunchPhase.Idle, true), (_games.Controller.Phase, start.IsCompleted));

        // The player went back and opened the program again.
        var later = await OpenAsync(id);
        Assert.Equal((true, false, TitleTexts.Removing), (later.IsBusy, later.CanAct, later.Line));
        Assert.Empty(later.Menu);

        _games.Prefixes.DeletionGate.SetResult();
        await removal;

        Assert.False(_games.Controller.IsRemovingWindowsFiles(id));
        await TitleDetailsViewModelTests.WaitForAsync(() => _navigator.Left.Count == 2);
        Assert.Equal([page, later], _navigator.Left.Order(Comparer<PageViewModel>.Create((one, _) => one == page ? -1 : 1)));
    }

    [Fact]
    public async Task WhileFilesAreCopiedTheWindowsFilesStayAndThePageSaysWhy()
    {
        var id = await ImportedAsync();
        var save = _games.AddOwnFiles(id);
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);
        using (await _games.FileGate.ReadAsync(Token))
        {
            await RunAsync(page.Question!.Yes);
        }

        Assert.Equal((TitleTexts.FilesAreRead, false, true), (page.Line, page.IsBusy, page.CanAct));
        Assert.Empty(_navigator.Left);
        Assert.True(File.Exists(save));
        Assert.True(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
    }

    // The removal is the way out of an entry that cannot be read, so the note that cannot be written keeps
    // nothing back.
    [Fact]
    public async Task AProgramWithADamagedEntryGoesWithItsWindowsFiles()
    {
        var id = await ImportedAsync();
        var save = _games.AddOwnFiles(id);
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);
        BreakEntry(id);

        await RunAsync(page.Question!.Yes);

        Assert.Same(page, Assert.Single(_navigator.Left));
        Assert.False(File.Exists(save));
        Assert.False(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(id)));
    }

    [Fact]
    public async Task AProgramThatStaysWithoutItsWindowsFilesSaysThatTheyAreGone()
    {
        var id = await ImportedAsync();
        var save = _games.AddOwnFiles(id);
        var page = await OpenAsync(id);
        page.Menu.Single().Single().Command.Execute(null);

        using (KeepFilesOf(_games.Workspace.Importer.InstallFolderOf(id)))
        {
            await RunAsync(page.Question!.Yes);
        }

        Assert.False(File.Exists(save));
        Assert.Empty(_navigator.Left);
        Assert.Equal((TitleTexts.OnlyWindowsFilesRemoved, false), (page.Line, page.IsBusy));
    }

    [Fact]
    public async Task WhileAnotherTitleIsPreparedTheLineSaysWhyTheStartWaits()
    {
        var other = await _games.Workspace.ImportAsync("Meadow", "clean");
        var id = await ImportedAsync();
        var openBefore = await OpenAsync(id);
        _games.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = _games.Controller.LaunchAsync(other, Token);
        await TitleDetailsViewModelTests.WaitForAsync(() => _games.Controller.Phase == GameLaunchPhase.Preparing);

        var openedThen = await OpenAsync(id);

        var waits = (TitleAction.Start, false, TitlePageTexts.AnotherIsStarting);
        Assert.Equal(waits, (openBefore.Action, openBefore.CanAct, openBefore.Line));
        Assert.Equal(waits, (openedThen.Action, openedThen.CanAct, openedThen.Line));

        _games.Prefixes.Gate.SetResult();
        await launch;

        Assert.Equal((false, TitleTexts.SessionUsed), (openedThen.CanAct, openedThen.Line));
    }

    [Fact]
    public async Task AProgramWhoseEntryCannotBeReadOffersNoStart()
    {
        var id = await ImportedAsync();
        BreakEntry(id);

        var page = await OpenAsync(id);

        Assert.Equal((false, CommonTexts.PageNotLoaded), (page.CanAct, page.Settings!.Note));
    }

    // An exception that leaves a command of the page would end the app.
    [Theory]
    [InlineData("start")]
    [InlineData("another program")]
    public async Task AnEntryThatBreaksUnderTheOpenPageLetsNothingOutOfATap(string tap)
    {
        var id = await ImportedAsync();
        _games.Workspace.AddProgram(id, "other.exe");
        var page = await OpenAsync(id);
        BreakEntry(id);

        await (tap switch
        {
            "start" => page.ActCommand.ExecuteAsync(null),
            _ => ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Program.Menu[0][1].Command).ExecuteAsync(null),
        });

        Assert.NotEqual(string.Empty, page.Line);
    }

    // A removal that waits for the importer's other work ends after the shelf has read the programs again.
    [Fact]
    public async Task AProgramWhoseRemovalEndsAfterTheReturnLeavesTheShelf()
    {
        await ImportedAsync();
        var fixture = await ShowFrameAsync();
        var page = await TapAsync(fixture, FrameTabKind.Library);
        using var busy = new TitleDetailsViewModelTests.BusyImporter(_games.Workspace);
        var removal = RemoveAsync(page);

        fixture.Frame.SelectedPages.GoBackFrom(page);
        await fixture.Shelf.LoadAsync(Token);
        Assert.Equal([Name], fixture.OnDevice);
        await busy.EndAsync();
        await removal;

        await TitleDetailsViewModelTests.WaitForAsync(() => fixture.Shelf.Empty is not null);
        Assert.Empty(fixture.OnDevice);
    }

    [Fact]
    public async Task ASecondPageOfARemovedProgramClosesWhenItIsShownAgain()
    {
        await ImportedAsync();
        var fixture = await ShowFrameAsync();
        var first = await TapAsync(fixture, FrameTabKind.Library);
        var library = fixture.Frame.SelectedPages;
        await RemoveAsync(await TapAsync(fixture, FrameTabKind.Search));

        await fixture.SelectAsync(FrameTabKind.Library);
        await first.Reload;

        Assert.IsType<ShelfViewModel>(library.Top);
    }

    [Fact]
    public async Task APageShownAgainFollowsAProgramThatWasChangedElsewhere()
    {
        var id = await ImportedAsync();
        _games.Workspace.AddProgram(id, "other.exe");
        var fixture = await ShowFrameAsync();
        var first = await TapAsync(fixture, FrameTabKind.Library);
        var second = await TapAsync(fixture, FrameTabKind.Search);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)second.Program.Menu[0][1].Command).ExecuteAsync(null);

        await fixture.SelectAsync(FrameTabKind.Library);
        await first.Reload;

        Assert.Equal("other.exe", first.Program.Value);
        await first.ActCommand.ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        Assert.EndsWith("other.exe", _games.Session.Config!.Program, StringComparison.Ordinal);
    }

    // A folder in place of the entry's file, which no read can open.
    // Keeps what lies in a folder from being deleted: Windows by an open file, the others by the folder's mode.
    private static IDisposable KeepFilesOf(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(
                Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).First(), FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Release(folder);
    }

    private void BreakEntry(TitleId id)
    {
        var file = Path.Combine(_games.Workspace.Storage.PathOf(StorageLayout.Compat), id + ".json");
        File.Delete(file);
        Directory.CreateDirectory(file);
    }

    // The frame over the real importer and launch flow.
    private async Task<ShelfFixture> ShowFrameAsync()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Games = _games.Games;
        fixture.Fakes.ImportedTitles = _games.Workspace.Library;
        await fixture.ShowAsync();
        return fixture;
    }

    // Opens the program's page from its row, which the tab's stack then holds.
    private static async Task<TitlePageViewModel> TapAsync(ShelfFixture fixture, FrameTabKind tab)
    {
        await fixture.SelectAsync(tab);
        await fixture.Row(Name).OpenCommand.ExecuteAsync(null);
        return (TitlePageViewModel)fixture.Frame.SelectedPages.Top;
    }

    // Takes the menu's entry and says yes.
    private static Task RemoveAsync(TitlePageViewModel page)
    {
        page.Menu.Single().Single().Command.Execute(null);
        return ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Question!.Yes).ExecuteAsync(null);
    }

    private static Task RunAsync(System.Windows.Input.ICommand command) =>
        ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command).ExecuteAsync(null);

    private Task<TitleId> ImportedAsync() => _games.Workspace.ImportAsync(Name, "clean");

    private Task<TitlePageViewModel> OpenAsync(TitleId id) => OpenAsync(id, _games.Games, installed: true);

    // Shows the page as its stack does: shown first, then loaded.
    private async Task<TitlePageViewModel> OpenAsync(TitleId id, GameServices? games, bool installed)
    {
        var log = _games.Fakes.Log;
        var title = new Title(
            id, Name, installed ? InstallState.Installed : InstallState.NotInstalled, LaunchPath.Unclassified)
        {
            IsBuiltIn = id == GameCheck.Id,
        };
        var side = new AddedTitleSide(new TitleDetailsViewModel(
            new TitleViewModel(title), log, games, _navigator));
        CompatDatabase? compat = games?.Compat;
        var settings = compat is null
            ? null
            : new TitleSettingsViewModel(id, Name, compat, 60, null, _navigator, log);
        var developer = new DeveloperMode(_games.Fakes.Settings, log);
        var page = new TitlePageViewModel(id, Name, side, settings, developer, _navigator, log);
        page.NotifyShown();
        await page.LoadAsync(Token);
        return page;
    }

    private sealed class Release(string folder) : IDisposable
    {
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }
}
