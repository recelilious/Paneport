// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/native-pages.md section 26: the menu over a running game, whose rules the view models hold.
public sealed class GameMenuViewModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task TheRowsStandInTheirOrder(bool hasKeyboard, bool developer)
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = developer };
        var router = new GameInputRouter(new GameOverlayKeyboardTests.NoSink(), game.Fakes.Time, NeverLater);
        var keyboard = hasKeyboard ? new GameKeyboard(router, new FakeKeyboardPanel(), NeverLater) : null;
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input, keyboard);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);

        // The title's preset sends the gamepad alone, so the switch of the touch mouse stands for the touches.
        List<string> expected = ["On-screen controls", "Disable the touch mouse", "Performance numbers"];
        if (developer)
        {
            expected.AddRange(["Measure for 10 minutes", "Old on-screen controls"]);
        }

        Assert.Equal(expected, overlay.Menu.Rows.Select(row => row.Name));
        Assert.Equal(("Adjust controls", "Adjust controls"), (overlay.Menu.Adjust.Name, overlay.Menu.Adjust.ButtonText));
        Assert.Equal(
            hasKeyboard ? ("Keyboard", "Open keyboard") : (null, null),
            (overlay.Menu.Keys?.Name, overlay.Menu.Keys?.ButtonText));
        Assert.Equal(("Resume", "End", true), (overlay.Menu.Resume.Text, overlay.Menu.End.Text, overlay.Menu.End.IsDestructive));
    }

    [Fact]
    public async Task TheSwitchOfTheControlsChangesTheInputAndIsKeptForTheTitle()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        var controls = overlay.Menu.Controls();
        Assert.Equal((true, true, string.Empty), (controls.IsOn, controls.CanChange, controls.Detail));

        controls.Change(false);

        Assert.False(game.Input.ShowsOnScreenGamepad);
        Assert.False(controls.IsOn);
        await StoredAsync(game, id, play => play?.Controls == ControlsMode.TouchOnly);

        controls.Change(true);

        Assert.True(game.Input.ShowsOnScreenGamepad);
        await StoredAsync(game, id, play => play is null);
        Assert.Empty(overlay.Menu.Note);
    }

    [Fact]
    public async Task TheControlsCannotBeChangedWhileAControllerIsConnected()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.Input.HasOnScreenGamepad = false;
        overlay.OpenMenuCommand.Execute(null);
        var controls = overlay.Menu.Controls();
        Assert.Equal((false, "Away while a controller is connected"), (controls.CanChange, controls.Detail));
        var moved = 0;
        controls.PropertyChanged += (_, change) => moved += change.PropertyName == nameof(SwitchRowViewModel.IsOn) ? 1 : 0;

        controls.Change(false);

        // The switch on the screen has moved, so it is told where it stands.
        Assert.Equal(1, moved);
        Assert.True(game.Input.ShowsOnScreenGamepad);
        Assert.True(controls.IsOn);

        // One change is kept after another, so one of the controls would be in the file before that of the touches.
        overlay.Menu.NoMouse().Change(false);
        overlay.Menu.Touches().Choose(overlay.Menu.Touches().Choices.ToList().IndexOf("Trackpad"));
        await StoredAsync(game, id, play => play?.Touch == TouchMouseMode.Trackpad);
        Assert.Null((await game.Workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Play!.Controls);

        game.Input.HasOnScreenGamepad = true;
        Assert.Equal((true, string.Empty), (controls.CanChange, controls.Detail));
    }

    [Fact]
    public async Task TheTouchesChangeTheInputAndAreKeptForTheTitle()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(
            id, entry => entry! with { ControlPresets = new() { Kind = ControlPresetKind.KeyboardMouse } }, Token);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        var touches = overlay.Menu.Touches();
        var trackpad = touches.Choices.ToList().IndexOf("Trackpad");
        var direct = touches.Choices.ToList().IndexOf("Direct");
        Assert.Equal(direct, touches.Chosen);
        Assert.Equal(["Direct", "Trackpad", "Off"], touches.Choices);

        touches.Choose(trackpad);

        Assert.Equal(TouchMouseMode.Trackpad, game.Input.TouchMode);
        Assert.Equal(trackpad, touches.Chosen);
        await StoredAsync(game, id, play => play?.Touch == TouchMouseMode.Trackpad);

        touches.Choose(direct);

        Assert.Equal(TouchMouseMode.Direct, game.Input.TouchMode);
        await StoredAsync(game, id, play => play is null);
    }

    [Fact]
    public async Task TheTouchesStandBesideTheSwitchOnlyWhileItIsOffAndAreTwo()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Touches on the game");

        overlay.Menu.NoMouse().Change(false);

        Assert.Equal(
            ["On-screen controls", "Disable the touch mouse", "Touches on the game", "Performance numbers"],
            overlay.Menu.Rows.Select(row => row.Name));
        var touches = overlay.Menu.Touches();
        Assert.Equal(["Direct", "Trackpad"], touches.Choices);

        // Without the controls there is no switch, and the touches have their three ways again.
        overlay.Menu.Controls().Change(false);
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Disable the touch mouse");
        Assert.Equal(3, overlay.Menu.Touches().Choices.Count);
    }

    [Fact]
    public async Task TheButtonOfTheAdjustingIsThereWhileTheControlsAreVisible()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);
        Assert.True(overlay.Menu.CanAdjust);

        game.Input.HasOnScreenGamepad = false;
        Assert.False(overlay.Menu.CanAdjust);

        // Nothing happens with it then.
        overlay.Menu.Adjust.Command.Execute(null);
        Assert.False(overlay.Controls.IsAdjusting);
        Assert.True(overlay.IsMenuOpen);
    }

    [Fact]
    public async Task TheSwitchOfTheNumbersShowsAndHidesThem()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);
        var numbers = overlay.Menu.Numbers();
        Assert.False(numbers.IsOn);
        Assert.Empty(overlay.HudText);

        numbers.Change(true);

        Assert.True(numbers.IsOn);
        Assert.NotEmpty(overlay.HudText);
        Assert.True(overlay.IsTopPanelShown);

        // They stay when the menu is closed.
        overlay.Menu.Resume.Command.Execute(null);
        Assert.NotEmpty(overlay.HudText);

        numbers.Change(false);

        Assert.False(numbers.IsOn);
        Assert.Empty(overlay.HudText);
    }

    [Fact]
    public async Task AChangeThatCannotBeSavedIsSaidUntilTheMenuCloses()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var file = Assert.Single(Directory.GetFiles(
            game.Workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");
        overlay.OpenMenuCommand.Execute(null);

        overlay.Menu.Controls().Change(false);
        await UntilAsync(() => Task.FromResult(overlay.Menu.Note.Length > 0));

        Assert.Equal("The change could not be saved. It holds until the game ends.", overlay.Menu.Note);
        Assert.False(game.Input.ShowsOnScreenGamepad);

        overlay.Menu.Resume.Command.Execute(null);
        Assert.Empty(overlay.Menu.Note);
    }

    [Fact]
    public async Task TheEndAsksFirstAndNoKeepsTheGameRunning()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);
        Assert.Null(overlay.Menu.Question);

        overlay.Menu.End.Command.Execute(null);

        var question = Assert.IsType<TitleQuestion>(overlay.Menu.Question);
        Assert.Equal(
            ("End the game?", "Progress that you have not saved is lost.", "End", true),
            (question.Title, question.Text, question.YesText, question.IsDestructive));
        question.No.Execute(null);
        Assert.Null(overlay.Menu.Question);
        Assert.True(overlay.IsMenuOpen);
        Assert.True(game.Input.IsBlocked);
        Assert.Equal(GameLaunchPhase.Running, game.Controller.Phase);
        Assert.DoesNotContain("Terminate(7)", game.Session.Calls);

        // Closing the menu drops a question that nobody answered.
        overlay.Menu.End.Command.Execute(null);
        overlay.Menu.Resume.Command.Execute(null);
        Assert.Null(overlay.Menu.Question);
    }

    // session-flow.md section 3, Quit: the menu closes before the game is asked, so that the keys pass, and
    // while the game is asked the menu can be opened to end it at once, without a second question.
    [Fact]
    public async Task ASecondEndFromTheMenuEndsAGameThatWasAskedToClose()
    {
        var closer = new FakeCloseRequest();
        using var game = new GameFixture(closer: closer);
        closer.Passes = () => !game.Input.IsBlocked;
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);

        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.End.Command.Execute(null);
        Assert.Equal(0, closer.Asked);
        overlay.Menu.Question!.Yes.Execute(null);

        Assert.Equal(1, closer.Asked);
        Assert.False(overlay.IsMenuOpen);
        Assert.Null(overlay.Menu.Question);
        Assert.Equal(GameLaunchPhase.Running, game.Controller.Phase);
        Assert.DoesNotContain("Terminate(7)", game.Session.Calls);

        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.End.Command.Execute(null);
        Assert.Null(overlay.Menu.Question);
        game.Dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], game.Session.Calls);
        Assert.Equal(GameQuit.Again, game.Controller.QuitEnding);
        Assert.False(game.Input.IsBlocked);
    }

    [Fact]
    public async Task TheQuestionGoesWhenTheGameEndsByItself()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.End.Command.Execute(null);

        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        game.Dispatcher.RunPending();

        Assert.Null(overlay.Menu.Question);
        Assert.False(overlay.IsMenuOpen);
        Assert.False(game.Input.IsBlocked);
    }

    [Fact]
    public async Task TheControllersChordOpensAndClosesTheMenu()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        game.Input.RequestMenu();
        Assert.False(overlay.IsMenuOpen);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);

        game.Input.RequestMenu();
        Assert.True(overlay.IsMenuOpen);
        Assert.True(game.Input.IsBlocked);

        game.Input.RequestMenu();
        Assert.False(overlay.IsMenuOpen);
        Assert.False(game.Input.IsBlocked);
    }

    // The title's setting decides at the launch, whatever the input showed before.
    [Theory]
    [InlineData(null, false, true)]
    [InlineData(ControlsMode.Auto, false, true)]
    [InlineData(ControlsMode.OnScreen, false, true)]
    [InlineData(ControlsMode.Controller, true, false)]
    [InlineData(ControlsMode.TouchOnly, true, false)]
    public async Task ALaunchTakesTheTitlesControlsForTheGamepad(ControlsMode? controls, bool before, bool shown)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(id, entry => entry! with { Play = new() { Controls = controls } }, Token);
        game.Input.ShowsOnScreenGamepad = before;
        using var overlay = Overlay(game);
        Assert.Equal(before, game.Input.ShowsOnScreenGamepad);

        await game.Controller.LaunchAsync(id, Token);

        Assert.Equal(shown, game.Input.ShowsOnScreenGamepad);
        Assert.Equal(shown, overlay.Controls.AreShown);

        // Once for a launch: a later change stays.
        game.Input.ShowsOnScreenGamepad = !shown;
        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        game.Dispatcher.RunPending();
        Assert.Equal(!shown, game.Input.ShowsOnScreenGamepad);
    }

    [Fact]
    public async Task TheMeasurementRowStartsAndStopsTheMeasurement()
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);
        var row = overlay.Menu.Measurement();
        Assert.Equal(("Start", string.Empty), (row.ButtonText, row.Detail));

        row.Command.Execute(null);

        Assert.True(game.Monitor.IsMeasuring);
        Assert.False(overlay.IsMenuOpen);
        Assert.False(game.Input.IsBlocked);

        game.Fakes.Time.Advance(TimeSpan.FromSeconds(65));
        game.Monitor.Tick();
        overlay.OpenMenuCommand.Execute(null);
        Assert.Equal(("Stop", "1:05 of 10:00"), (row.ButtonText, row.Detail));

        row.Command.Execute(null);

        Assert.False(game.Monitor.IsMeasuring);
        Assert.True(overlay.IsMenuOpen);
        Assert.Equal(("Start", string.Empty), (row.ButtonText, row.Detail));
    }

    private static GameOverlayViewModel Overlay(GameFixture game) => new(
        game.Controller,
        game.Monitor,
        game.Input,
        kept: new TitlePlaySettings(game.Workspace.Compat, game.Fakes.Log));

    // The change is written after the call returns.
    private static Task StoredAsync(GameFixture game, TitleId id, Func<PlaySettings?, bool> reached) =>
        UntilAsync(async () => reached((await game.Workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Play));

    private static async Task UntilAsync(Func<Task<bool>> reached)
    {
        for (var tries = 0; !await reached(); tries++)
        {
            Assert.True(tries < 3000, "The change never arrived.");
            await Task.Delay(10, Token);
        }
    }

    // The times are tested in Paneport.Core.Tests.
    private static GameOverlayKeyboardTests.NoTimer NeverLater(TimeSpan delay, Action action) => new();
}

// The rows of the menu, by their names.
internal static class MenuRowsOfTheGame
{
    public static SwitchRowViewModel NoMouse(this GameMenuViewModel menu) =>
        Row<SwitchRowViewModel>(menu, "Disable the touch mouse");

    // The old on-screen gamepad stands behind a switch of the developer mode, which the test turns on before.
    public static void UseOldGamepad(this GameOverlayViewModel overlay) =>
        Row<SwitchRowViewModel>(overlay.Menu, "Old on-screen controls").Change(true);

    public static SwitchRowViewModel Controls(this GameMenuViewModel menu) => Row<SwitchRowViewModel>(menu, "On-screen controls");

    public static ChoiceRowViewModel Touches(this GameMenuViewModel menu) => Row<ChoiceRowViewModel>(menu, "Touches on the game");

    public static SwitchRowViewModel Numbers(this GameMenuViewModel menu) => Row<SwitchRowViewModel>(menu, "Performance numbers");

    public static ButtonRowViewModel Measurement(this GameMenuViewModel menu) =>
        Row<ButtonRowViewModel>(menu, "Measure for 10 minutes");

    private static T Row<T>(GameMenuViewModel menu, string name)
        where T : RowViewModel => Assert.IsType<T>(menu.Rows.Single(row => row.Name == name));
}
