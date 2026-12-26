// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;
using TouchMouseMode = Paneport.Core.Input.TouchMouseMode;

namespace Paneport.UI.Tests;

// S6.5.1, S6.5.5 and S6.5.6: the import page, the relaunch prompt and the crash notice, and the
// overlay of a running game with its menu.
public sealed class GamePageTests
{
    [AvaloniaFact]
    public async Task AFolderFromTheImportFolderBecomesATitle()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        game.Workspace.InImport("Orchard", "clean");
        using var harness = ShellHarness.Show(game.Fakes);

        harness.Click(Find<Button>(harness.View, "AddGame"));
        var page = harness.Page<ImportPage>();
        var folder = Find<ItemsControl>(page, "Folders").GetVisualDescendants().OfType<Button>().Single();
        Assert.Equal("Orchard", folder.Content);
        Press(folder);
        await WaitAsync(harness, () => Find<Control>(page, "Candidate").IsVisible);

        Assert.Equal("Orchard", Find<TextBox>(page, "GameName").Text);
        Press(Find<Button>(page, "ImportButton"));
        await WaitAsync(harness, () => Find<Button>(page, "OpenImported").IsVisible);

        Assert.Single(game.Workspace.Installed());
        Assert.Equal("Orchard is in the library.", Find<TextBlock>(page, "Message").Text);

        harness.Click(Find<Button>(harness.View, "BackButton"));
        await WaitAsync(harness, () => ShellHarness.TextsIn(harness.Page<LibraryPage>()).Contains("Orchard"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATitleOpenedFromItsImportShowsItsLaunchPathAsTheDeclarationChangesIt()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        game.Workspace.InImport("Orchard", "clean");
        using var harness = ShellHarness.Show(game.Fakes);
        harness.Click(Find<Button>(harness.View, "AddGame"));
        var import = harness.Page<ImportPage>();
        Press(Find<ItemsControl>(import, "Folders").GetVisualDescendants().OfType<Button>().Single());
        await WaitAsync(harness, () => Find<Control>(import, "Candidate").IsVisible);
        Press(Find<Button>(import, "ImportButton"));
        await WaitAsync(harness, () => Find<Button>(import, "OpenImported").IsVisible);

        Press(Find<Button>(import, "OpenImported"));
        await WaitAsync(harness, () => harness.Shell.CurrentPage is TitleDetailsViewModel);
        var page = harness.Page<TitleDetailsPage>();
        await WaitAsync(harness, () => ShellHarness.TextsIn(page).Contains("Cannot start"));

        Press(Find<Button>(page, "Declare"));
        await WaitAsync(harness, () => ShellHarness.TextsIn(page).Contains("Direct"));
        Assert.DoesNotContain("Cannot start", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task APickedFolderWithoutRoomIsNotImportedAndIsGivenBack()
    {
        using var game = new GameFixture();
        game.Picker.Folder = game.Workspace.Outside("Meadow", "clean");
        game.Workspace.FreeBytes = 0;
        using var harness = ShellHarness.Show(game.Fakes);

        harness.Click(Find<Button>(harness.View, "AddGame"));
        var page = harness.Page<ImportPage>();
        Press(Find<Button>(page, "PickButton"));
        await WaitAsync(harness, () => Find<Control>(page, "Candidate").IsVisible);

        Assert.Equal("There is not enough free space for this game.", Find<TextBlock>(page, "Message").Text);
        Assert.False(Find<Button>(page, "ImportButton").IsEffectivelyEnabled);
        Assert.Equal(0, game.Picker.Released);

        harness.Click(Find<Button>(harness.View, "BackButton"));
        Assert.Equal(1, game.Picker.Released);
        Assert.Empty(game.Workspace.Installed());
    }

    [AvaloniaFact]
    public async Task ATitleStartsOnlyAfterTheUsersDeclaration()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        await game.Workspace.ImportAsync("Orchard", "clean");
        using var harness = ShellHarness.Show(game.Fakes);

        var page = await OpenTitleAsync(harness);
        Assert.Contains("ceg is unknown", Find<TextBlock>(page, "Refusal").Text, StringComparison.Ordinal);
        Assert.False(Find<Button>(page, "Launch").IsEffectivelyEnabled);

        Press(Find<Button>(page, "Declare"));
        await WaitAsync(harness, () => Find<Button>(page, "Launch").IsEffectivelyEnabled);
        Assert.True(Find<Button>(page, "Revoke").IsVisible);
        Assert.False(Find<Control>(page, "Declaration").IsVisible);

        Press(Find<Button>(page, "Revoke"));
        await WaitAsync(harness, () => Find<Control>(page, "Declaration").IsVisible);
        Assert.False(Find<Button>(page, "Launch").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AWronglyChosenProgramIsChangedOnTheTitlesPage()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        game.Workspace.AddProgram(id, "bin/orchard.exe");
        using var harness = ShellHarness.Show(game.Fakes);
        var page = await OpenTitleAsync(harness);
        var programs = Find<ComboBox>(page, "Programs");
        var change = Find<Button>(page, "ChangeProgram");
        Assert.True(Find<Control>(page, "ProgramChoice").IsVisible);
        Assert.Equal("game.exe", programs.SelectedItem);
        Assert.False(change.IsEffectivelyEnabled);

        programs.SelectedItem = "bin/orchard.exe";
        harness.Settle();
        Press(change);
        await WaitAsync(harness, () => Find<Control>(page, "Declaration").IsVisible);
        await WaitAsync(harness, () => Find<TextBlock>(page, "LaunchStatus").Text?.StartsWith("The program was changed.", StringComparison.Ordinal) == true);

        Assert.Equal("bin/orchard.exe", programs.SelectedItem);
        Assert.False(change.IsEffectivelyEnabled);
        Assert.False(Find<Button>(page, "Launch").IsEffectivelyEnabled);
        Assert.Single(game.Workspace.Installed());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AfterTheSessionThePromptCoversTheShellAndNothingStartsAgain()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var harness = ShellHarness.Show(game.Fakes);
        var page = await OpenTitleAsync(harness);
        Assert.False(Find<Control>(harness.View, "Relaunch").IsVisible);

        Press(Find<Button>(page, "Launch"));
        await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);
        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        game.Dispatcher.RunPending();
        harness.Settle();

        var prompt = Find<Control>(harness.View, "Relaunch");
        Assert.True(prompt.IsVisible);
        Assert.Equal("The Windows session ended.", Find<TextBlock>(prompt, "RelaunchMessage").Text);
        Assert.False(Find<TextBlock>(prompt, "RelaunchNotice").IsVisible);
        Assert.False(game.Controller.CanLaunch);
        Assert.False(Find<Button>(page, "Launch").IsEffectivelyEnabled);
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        Assert.Single(game.Session.Calls, "Start");

        harness.Click(Find<Button>(prompt, "ClosePaneport"));
        Assert.Equal("EndApp", game.Session.Calls[^1]);
        Assert.Empty(warnings.Entries);
    }

    // recelilious read the hint as the reason of the end (2026-12-24), so the two stand apart.
    [AvaloniaFact]
    public async Task ThePromptSaysWhatHappenedFirstAndSetsTheHintApart()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        _ = await game.PlayableAsync();
        using var harness = ShellHarness.Show(game.Fakes);
        var page = await OpenTitleAsync(harness);
        Press(Find<Button>(page, "Launch"));
        await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);
        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0xC0000005, 7, 0));
        game.Dispatcher.RunPending();
        harness.Settle();

        var prompt = Find<Control>(harness.View, "Relaunch");
        string[] texts = [.. prompt.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.FindAncestorOfType<Button>() is null)
            .Select(text => text.Text ?? string.Empty)];
        Assert.Equal(
            [
                "The game crashed (exit code 0xC0000005).",
                "To play again",
                "Close Paneport and open it again. It needs this after every game, also when nothing went wrong. The last session can then be exported from the Library.",
            ],
            texts);
        Assert.Empty(warnings.Entries);
    }

    // C-0005 section 2, processes left behind: with the session's end, or after the app has stopped it.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePromptSaysThatAProcessWasLeftBehindAlsoWhenThatIsKnownLater(bool later)
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        _ = await game.PlayableAsync();
        using var harness = ShellHarness.Show(game.Fakes);
        var page = await OpenTitleAsync(harness);
        Press(Find<Button>(page, "Launch"));
        await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);

        var end = new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1);
        game.Fakes.Host.Raise(later ? new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0) : end);
        game.Dispatcher.RunPending();
        harness.Settle();
        var prompt = Find<Control>(harness.View, "Relaunch");
        var notice = Find<TextBlock>(prompt, "RelaunchNotice");
        Assert.True(prompt.IsVisible);
        Assert.Equal(!later, notice.IsVisible);
        if (later)
        {
            game.Fakes.Host.Raise(end);
            harness.Settle();
        }

        Assert.True(notice.IsVisible);
        Assert.Equal("A program of this game did not end cleanly. Restarting Paneport frees its memory.", notice.Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ACrashRecordOfThePreviousLaunchIsSaidOnce()
    {
        using var game = new GameFixture();
        var files = new FakeFileSystem();
        var path = Path.Combine("crash", CrashRecordStore.FileName);
        await files.WriteAllBytesAsync(path, CrashRecordBytes.Build(), CancellationToken.None);
        game.Fakes.CrashRecords = await LaunchAsync(files, game);

        // The notice comes from the library page's load, which ends after Show returns where the
        // library reads through real file IO, so each look at the notice waits for the page's load.
        using (var harness = ShellHarness.Show(game.Fakes))
        {
            await harness.StartedAsync();
            var notice = Find<TextBlock>(harness.Page<LibraryPage>(), "CrashNotice");
            Assert.True(notice.IsVisible);
            Assert.Contains("ended in a crash", notice.Text, StringComparison.Ordinal);

            harness.OpenSection(ShellSection.Library);
            await harness.SectionOpenedAsync();
            Assert.False(Find<TextBlock>(harness.Page<LibraryPage>(), "CrashNotice").IsVisible);
        }

        // The next launch finds the same record, which was already said.
        game.Fakes.CrashRecords = await LaunchAsync(files, game);
        using var next = ShellHarness.Show(game.Fakes);
        await next.StartedAsync();
        Assert.False(Find<TextBlock>(next.Page<LibraryPage>(), "CrashNotice").IsVisible);
        Assert.NotEqual(CrashRecordStatus.None, game.Fakes.CrashRecords.Current.Status);
    }

    // The session of an earlier run whose record stops while the app was in front. Closing the prompt of a
    // session that ended leaves nothing to say.
    [AvaloniaFact]
    public async Task ASessionThatStoppedWithoutAnEndIsSaidOnce()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        var sessions = await WriteCutOffSessionAsync(game);

        using (var harness = ShellHarness.Show(game.Fakes))
        {
            await harness.StartedAsync();
            var notice = Find<TextBlock>(harness.Page<LibraryPage>(), "SessionNotice");
            Assert.True(notice.IsVisible);
            Assert.Equal(
                "The last game session stopped without an end. At the last reading Paneport used 5812 of 6144 MB of memory. \"Export the last session\" holds more.",
                notice.Text);
            Assert.True(Find<Button>(harness.Page<LibraryPage>(), "ExportSession").IsVisible);

            harness.OpenSection(ShellSection.Library);
            await harness.SectionOpenedAsync();
            Assert.False(Find<TextBlock>(harness.Page<LibraryPage>(), "SessionNotice").IsVisible);
        }

        Assert.Null(await new SessionRecordStore(sessions, game.Fakes.Log).TakeUnfinishedAsync(CancellationToken.None));
        Assert.Empty(warnings.Entries);
    }

    // The crash record says more, and its notice is also the word on the session that the crash ended.
    [AvaloniaFact]
    public async Task ANewCrashRecordsNoticeTakesThePlaceOfTheSessionsNotice()
    {
        using var game = new GameFixture();
        await WriteCutOffSessionAsync(game);
        var files = new FakeFileSystem();
        await files.WriteAllBytesAsync(
            Path.Combine("crash", CrashRecordStore.FileName), CrashRecordBytes.Build(), CancellationToken.None);
        game.Fakes.CrashRecords = await LaunchAsync(files, game);

        using (var harness = ShellHarness.Show(game.Fakes))
        {
            await harness.StartedAsync();
            assertNotices(harness, crash: true);

            harness.OpenSection(ShellSection.Library);
            await harness.SectionOpenedAsync();
            assertNotices(harness, crash: false);
        }

        game.Fakes.CrashRecords = await LaunchAsync(files, game);
        game.ForgetTheLookAtTheRecords();
        using var next = ShellHarness.Show(game.Fakes);
        await next.StartedAsync();
        assertNotices(next, crash: false);

        static void assertNotices(ShellHarness harness, bool crash)
        {
            var page = harness.Page<LibraryPage>();
            Assert.Equal(crash, Find<TextBlock>(page, "CrashNotice").IsVisible);
            Assert.False(Find<TextBlock>(page, "SessionNotice").IsVisible);
        }
    }

    // The host reports no end for a session whose stop failed, so the record still waits for one.
    [AvaloniaFact]
    public async Task ClosingPaneportFromThePromptEndsTheRecord()
    {
        using var game = new GameFixture();
        using var harness = ShellHarness.Show(game.Fakes);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        game.Controller.Quit();
        game.Dispatcher.RunPending();
        harness.Settle();
        harness.Click(Find<Button>(Find<Control>(harness.View, "Relaunch"), "ClosePaneport"));

        Assert.Equal("EndApp", game.Session.Calls[^1]);
        var record = Assert.Single(game.Games.Records.List());
        Assert.Contains("\"type\":\"end\"", await File.ReadAllTextAsync(record, CancellationToken.None), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TheRemovalQuestionSaysWhatGoesWithTheFiles()
    {
        using var game = new GameFixture();
        await game.Workspace.ImportAsync("Orchard", "clean");
        using var harness = ShellHarness.Show(game.Fakes);
        var title = await OpenTitleAsync(harness);

        Press(Find<Button>(title, "Remove"));

        Assert.Contains("Saves inside the game's folder go with it.", Find<TextBlock>(title, "RemovalQuestion").Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TheMenuButtonAndTheControllerOpenTheMenuWhichHoldsInputBack()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        using var overlay = new OverlayWindow(game);
        var menu = Find<Control>(overlay.View, "MenuScreen");
        Assert.False(menu.IsVisible);
        game.Input.Send("a");

        // A touch beside the overlay's controls goes to the game.
        Assert.False(TouchPassThrough.Keeps(overlay.Window, new Point(400, 300)));

        overlay.Click(Find<Button>(overlay.View, "MenuButton"));
        Assert.True(menu.IsVisible);
        Assert.True(TouchPassThrough.Keeps(overlay.Window, new Point(40, 300)));
        game.Input.Send("b");
        overlay.Click(Find<Button>(overlay.View, "Resume"));
        Assert.False(menu.IsVisible);
        game.Input.Send("c");

        game.Input.RequestMenu();
        overlay.Settle();
        Assert.True(menu.IsVisible);
        game.Input.Send("d");

        Assert.Equal(["a", "c"], game.Input.Delivered);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheHudShowsTheRatesAndTheMenuQuitsTheGame()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        using var overlay = new OverlayWindow(game);

        overlay.Click(Find<Button>(overlay.View, "MenuButton"));
        overlay.Click(Find<Button>(overlay.View, "HudToggle"));
        overlay.Click(Find<Button>(overlay.View, "GamepadToggle"));
        Assert.True(game.Input.ShowsOnScreenGamepad);
        overlay.Click(Find<Button>(overlay.View, "Measurement"));
        Assert.True(game.Monitor.IsMeasuring);
        Assert.False(game.Input.IsBlocked);

        game.Frames.PresentMany(101, 20);
        game.Fakes.Time.Advance(SessionMonitor.TickPeriod);
        game.Monitor.Tick();
        overlay.Settle();
        var hud = Find<TextBlock>(overlay.View, "HudText").Text!;
        Assert.Contains("Now: 50.0 fps, 1% low 50.0", hud, StringComparison.Ordinal);
        Assert.Contains("Memory: 1024 of 6144 MB", hud, StringComparison.Ordinal);
        Assert.Contains("thermal: nominal", hud, StringComparison.Ordinal);
        Assert.DoesNotContain("Interrupted", hud, StringComparison.Ordinal);

        game.Monitor.NotePresence(AppPresence.Inactive);
        game.Monitor.NotePresence(AppPresence.Active);
        overlay.Settle();
        Assert.Contains(
            "Interrupted once: the time out of Paneport does not count",
            Find<TextBlock>(overlay.View, "HudText").Text,
            StringComparison.Ordinal);

        overlay.Click(Find<Button>(overlay.View, "MenuButton"));
        overlay.Click(Find<Button>(overlay.View, "Quit"));
        game.Dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], game.Session.Calls);
        Assert.False(game.Input.IsBlocked);
        Assert.Empty(warnings.Entries);
    }

    // session-flow.md section 3, Quit: the menu closes before the game is asked, so that the keys pass, and
    // while the game is asked the menu can be opened to end it at once.
    [AvaloniaFact]
    public async Task ASecondQuitFromTheMenuEndsAGameThatWasAskedToClose()
    {
        using var warnings = AvaloniaWarnings.Record();
        var closer = new FakeCloseRequest();
        using var game = new GameFixture(closer: closer);
        closer.Passes = () => !game.Input.IsBlocked;
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        using var overlay = new OverlayWindow(game);

        overlay.Click(Find<Button>(overlay.View, "MenuButton"));
        overlay.Click(Find<Button>(overlay.View, "Quit"));
        Assert.Equal(1, closer.Asked);
        Assert.False(Find<Control>(overlay.View, "MenuScreen").IsVisible);
        Assert.Equal(GameLaunchPhase.Running, game.Controller.Phase);
        Assert.DoesNotContain("Terminate(7)", game.Session.Calls);

        overlay.Click(Find<Button>(overlay.View, "MenuButton"));
        Assert.True(Find<Button>(overlay.View, "Quit").IsEffectivelyVisible);
        overlay.Click(Find<Button>(overlay.View, "Quit"));
        game.Dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], game.Session.Calls);
        Assert.Equal(GameQuit.Again, game.Controller.QuitEnding);
        Assert.Empty(warnings.Entries);
    }

    // The record of a session of an earlier run that stops while the app was in front. Gives its folder.
    internal static async Task<string> WriteCutOffSessionAsync(GameFixture game)
    {
        var sessions = Path.Combine(game.Workspace.Root, "sessions");
        Directory.CreateDirectory(sessions);
        await File.WriteAllLinesAsync(
            Path.Combine(sessions, "20250101T000000Z-local-orchard" + SessionRecordStore.Extension),
            [
                """{"type":"session","format":1}""",
                """{"type":"app","s":0,"state":"active"}""",
                """{"type":"memory","s":1,"footprintMiB":5812,"limitMiB":6144}""",
            ],
            CancellationToken.None);
        return sessions;
    }

    internal static async Task<CrashRecordStore> LaunchAsync(FakeFileSystem files, GameFixture game)
    {
        var store = new CrashRecordStore("crash", files, game.Fakes.Log);
        await store.ReadAtLaunchAsync(CancellationToken.None);
        return store;
    }

    // S8.4.1 and S8.4.2: the title's page leads to its graphics settings, whose lists and switch save a
    // change at once.
    [AvaloniaFact]
    public async Task TheGraphicsSettingsOfATitleAreChangedOnTheirPage()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        game.Session.RefreshRate = 120;
        var id = await game.Workspace.ImportAsync("Orchard", "clean");
        using var harness = ShellHarness.Show(game.Fakes);
        var title = await OpenTitleAsync(harness);

        Press(Find<Button>(title, "Graphics"));
        await WaitAsync(harness, () => harness.Shell.CurrentPage is GameGraphicsViewModel { CanChange: true });
        var page = harness.Page<GameGraphicsPage>();
        var model = (GameGraphicsViewModel)harness.Shell.CurrentPage;
        var resolutions = Find<ListBox>(page, "ResolutionChoice");
        Assert.Equal(0, resolutions.SelectedIndex);
        Assert.Equal("No limit", ((GraphicsOption)Find<ListBox>(page, "FrameRateChoice").SelectedItem!).Name);
        Assert.False(Find<Button>(page, "Reset").IsEffectivelyEnabled);

        resolutions.SelectedIndex = 5;
        await model.Saved;
        Find<ToggleSwitch>(page, "UpscalingChoice").IsChecked = true;
        await model.Saved;
        Find<ListBox>(page, "FrameRateChoice").SelectedIndex = 1;
        await model.Saved;
        var presets = Find<ListBox>(page, "HeatPresetChoice");
        Assert.Equal(0, presets.SelectedIndex);
        presets.SelectedIndex = 1;
        await model.Saved;
        var shapes = Find<ListBox>(page, "AspectRatioChoice");
        Assert.Equal(0, shapes.SelectedIndex);
        shapes.SelectedIndex = 1;
        await model.Saved;
        harness.Settle();

        var saved = await game.Workspace.Compat.LoadAsync(id, TestContext.Current.CancellationToken);
        Assert.Equal(
            new GraphicsSettings
            {
                RenderScale = 0.5,
                MetalFx = MetalFxMode.Spatial,
                FrameRateCap = 60,
                HeatPreset = HeatPreset.Saving,
                AspectRatio = AspectRatio.Ratio16x9,
            },
            saved.Device.Entry!.Graphics);
        Assert.Equal(5, resolutions.SelectedIndex);
        Assert.True(Find<Button>(page, "Reset").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    // A tester fills in an evidence record from the export, so what was chosen on the pages is in it.
    [AvaloniaFact]
    public async Task TheExportOfASessionHoldsTheSettingsThatThePagesSet()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        game.Session.RefreshRate = 120;
        await game.PlayableAsync();
        game.Fakes.Settings.Saved = AppSettings.Default with { TouchMouseMode = TouchMouseMode.Trackpad };
        using var harness = ShellHarness.Show(game.Fakes);
        var title = await OpenTitleAsync(harness);
        Press(Find<Button>(title, "Graphics"));
        await WaitAsync(harness, () => harness.Shell.CurrentPage is GameGraphicsViewModel { CanChange: true });
        Find<ListBox>(harness.Page<GameGraphicsPage>(), "ResolutionChoice").SelectedIndex = 2;
        await ((GameGraphicsViewModel)harness.Shell.CurrentPage).Saved;
        harness.Click(Find<Button>(harness.View, "BackButton"));
        Press(Find<Button>(harness.Page<TitleDetailsPage>(), "Launch"));
        await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);
        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        game.Dispatcher.RunPending();
        harness.Settle();

        // The next start of the app offers the export on its Library page.
        using var next = ShellHarness.Show(game.Fakes);
        await WaitAsync(next, () => Find<Button>(next.Page<LibraryPage>(), "ExportSession").IsVisible);
        Press(Find<Button>(next.Page<LibraryPage>(), "ExportSession"));
        await WaitAsync(next, () => game.Share.Shared.Count == 1);

        var text = await File.ReadAllTextAsync(game.Share.Shared[0], TestContext.Current.CancellationToken);
        Assert.Contains("""
            "graphics":{"renderScale":0.8,"metalFx":"off","aspectRatio":"screen","heatPreset":"balanced"},"touchMode":"trackpad"
            """, text, StringComparison.Ordinal);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task BeforeAnySessionTheButtonExportsWhatTheAppKnows()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var harness = ShellHarness.Show(game.Fakes);
        var page = (LibraryViewModel)harness.Shell.CurrentPage;
        await WaitAsync(harness, () => Find<Button>(harness.Page<LibraryPage>(), "ExportSession").IsVisible);

        Press(Find<Button>(harness.Page<LibraryPage>(), "ExportSession"));
        await page.ExportSessionCommand.ExecutionTask!;
        harness.Settle();

        Assert.Equal(
            "No session has been recorded yet. The export holds the app's log. Read it before you send it anywhere.",
            Find<TextBlock>(harness.Page<LibraryPage>(), "ExportStatus").Text);
        var export = Assert.Single(game.Share.Shared);
        Assert.StartsWith("paneport-app-", Path.GetFileName(export), StringComparison.Ordinal);
        Assert.StartsWith(
            "{\"type\":\"export\"", await File.ReadAllTextAsync(export, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AfterASessionTheButtonExportsItsRecordWithWhatTheAppKnows()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        await game.PlayableAsync();
        using var harness = ShellHarness.Show(game.Fakes);
        var title = await OpenTitleAsync(harness);
        Press(Find<Button>(title, "Launch"));
        await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);
        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        game.Dispatcher.RunPending();
        harness.Settle();

        using var next = ShellHarness.Show(game.Fakes);
        var page = (LibraryViewModel)next.Shell.CurrentPage;
        await WaitAsync(next, () => Find<Button>(next.Page<LibraryPage>(), "ExportSession").IsVisible);
        Press(Find<Button>(next.Page<LibraryPage>(), "ExportSession"));
        await page.ExportSessionCommand.ExecutionTask!;
        next.Settle();

        Assert.Equal(
            "The export of the last session is ready. Read it before you send it anywhere.",
            Find<TextBlock>(next.Page<LibraryPage>(), "ExportStatus").Text);
        var export = Assert.Single(game.Share.Shared);
        Assert.StartsWith("paneport-session-", Path.GetFileName(export), StringComparison.Ordinal);
        var text = await File.ReadAllTextAsync(export, TestContext.Current.CancellationToken);
        Assert.StartsWith("{\"type\":\"session\"", text, StringComparison.Ordinal);
        Assert.Contains("\"session\":true}", text, StringComparison.Ordinal);
        Assert.Empty(warnings.Entries);
    }

    private static async Task<TitleDetailsPage> OpenTitleAsync(ShellHarness harness)
    {
        // The library reads the device layer off the UI thread.
        IEnumerable<Button> titles() => harness.Page<LibraryPage>().GetVisualDescendants().OfType<Button>()
            .Where(button => button.Classes.Contains("title"));
        await WaitAsync(harness, () => titles().Any());
        harness.Click(titles().Single());
        var page = harness.Page<TitleDetailsPage>();
        await WaitAsync(harness, () => !harness.Shell.CurrentPage.IsLoading);
        return page;
    }

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    // Runs a button's command, as a click would; a button below the fold takes no mouse click.
    private static void Press(Button button)
    {
        Assert.True(button.IsEffectivelyEnabled, button.Name);
        button.Command!.Execute(button.CommandParameter);
    }

    // The importer works off the UI thread, so a test waits for what it leads to.
    private static async Task WaitAsync(ShellHarness harness, Func<bool> done)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            harness.Settle();
            if (done())
            {
                return;
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail("The page did not get there in time.");
    }

    // The overlay alone in a window with a transparent background, as it lies over the game view.
    private sealed class OverlayWindow : IDisposable
    {
        private readonly GameOverlayViewModel _viewModel;

        public OverlayWindow(GameFixture game)
        {
            _viewModel = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
            View = new GameOverlayView { DataContext = _viewModel };
            Window = new Window { Width = 800, Height = 600, Background = null, Content = View };
            Window.Show();
            Settle();
        }

        public GameOverlayView View { get; }

        public Window Window { get; }

        public void Click(Control control)
        {
            var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)
                ?? throw new InvalidOperationException("The control is not in the window.");
            Window.MouseDown(middle, MouseButton.Left);
            Window.MouseUp(middle, MouseButton.Left);
            Settle();
        }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            _viewModel.Dispose();
        }
    }
}
