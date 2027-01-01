// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.UI.Tests;

// S8.5.14: the on-screen controls of a title's preset over a running game, the panel that adjusts them, and whether
// a touch on the picture is the mouse.
// The view models work on one thread, as in the app, and so these tests run on that of the headless app.
public sealed class GameControlsViewModelTests
{
    private const string Explained =
        "Touching the picture is not the mouse now. To use it, turn off “Disable the touch mouse” in the menu.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [AvaloniaFact]
    public async Task ALaunchTakesThePresetOfTheKindInUse()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await UseKeysAsync(game, id);
        using var overlay = Overlay(game);

        await game.Controller.LaunchAsync(id, Token);

        var controls = overlay.Controls;
        Assert.Equal(ControlPresetKind.KeyboardMouse, controls.Preset.Kind);
        var editor = controls.Editor;
        Assert.Equal((100, 100), (editor.Size.Number, editor.Opacity.Number));
        Assert.Equal(("100%", 50, 150), (editor.Size.Value, editor.Size.Minimum, editor.Size.Maximum));
        Assert.Equal((0, 100), (editor.Opacity.Minimum, editor.Opacity.Maximum));
        Assert.Same(controls.Preset, editor.Controls.Preset);
    }

    [AvaloniaFact]
    public async Task TheControlsShowWhileTheGameRunsAndNothingTakesTheirPlace()
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        var controls = overlay.Controls;
        Assert.False(controls.AreShown);

        await game.Controller.LaunchAsync(id, Token);
        Assert.True(controls.AreShown);
        Assert.False(overlay.IsGamepadShown);

        game.Input.HasOnScreenGamepad = false;
        Assert.False(controls.AreShown);
        game.Input.HasOnScreenGamepad = true;
        game.Input.ShowsOnScreenGamepad = false;
        Assert.False(controls.AreShown);
        game.Input.ShowsOnScreenGamepad = true;

        // While the panel is open the input is held back, and they show all the same.
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Adjust.Command.Execute(null);
        Assert.True(game.Input.IsBlocked);
        Assert.True(controls.AreShown);
        controls.Editor.Done.Command.Execute(null);

        overlay.UseOldGamepad();
        Assert.False(controls.AreShown);
        Assert.True(overlay.IsGamepadShown);
        Assert.False(overlay.Menu.CanAdjust);
    }

    [AvaloniaFact]
    public async Task TheKeyboardTakesTheirPlaceAndClosesBeforeThePanelOpens()
    {
        using var game = new GameFixture();
        var (router, keyboard) = Keyboard(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        keyboard.Open();
        Assert.False(overlay.Controls.AreShown);
        overlay.OpenMenuCommand.Execute(null);

        overlay.Menu.Adjust.Command.Execute(null);

        Assert.False(keyboard.IsOpen);
        Assert.False(overlay.IsMenuOpen);
        Assert.True(overlay.Controls.IsAdjusting);
        Assert.True(overlay.Controls.AreShown);
        Assert.True(router.IsBlocked);
    }

    [AvaloniaFact]
    public async Task BetweenTheMenuAndThePanelTheInputIsNeverFree()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        overlay.OpenMenuCommand.Execute(null);

        overlay.Menu.Adjust.Command.Execute(null);

        Assert.True(overlay.Controls.IsAdjusting);
        Assert.False(overlay.IsMenuOpen);
        Assert.Equal([true], game.Input.Blocks);

        overlay.Controls.Editor.Done.Command.Execute(null);
        Assert.False(overlay.Controls.IsAdjusting);
        Assert.Equal([true, false], game.Input.Blocks);
    }

    [AvaloniaFact]
    public async Task AChangeShowsAtOnceAndIsKeptWhenThePanelCloses()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        Adjust(overlay);

        controls.Editor.Size.Change(80);
        controls.Editor.Opacity.Change(40);

        Assert.Equal((80, 40), (controls.Preset.Size, controls.Preset.Strength));
        Assert.Equal(("80%", "40%"), (controls.Editor.Size.Value, controls.Editor.Opacity.Value));
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));

        controls.Editor.Done.Command.Execute(null);

        var own = await KeptAsync(game, id, preset => preset.Preset.Size == 80);
        Assert.Equal(40, own.Preset.Strength);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.Gamepad?.Preset == own.Id);

        // The next change goes into the same file.
        Adjust(overlay);
        controls.Editor.Size.Change(120);
        controls.Editor.Done.Command.Execute(null);

        Assert.Equal(own.Id, (await KeptAsync(game, id, preset => preset.Preset.Size == 120)).Id);
    }

    // iOS may end an app that the player has left, and the panel with it.
    [AvaloniaFact]
    public async Task WhoeverLeavesTheAppHasKeptTheChangeOfTheOpenPanel()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        controls.KeepChange();
        Adjust(overlay);
        controls.KeepChange();
        controls.Editor.Size.Change(80);

        controls.KeepChange();
        controls.KeepChange();

        var own = await KeptAsync(game, id, preset => preset.Preset.Size == 80);
        Assert.True(controls.IsAdjusting);

        // Back at the size of the start, which has to be written now.
        controls.Editor.Size.Change(100);
        controls.Editor.Done.Command.Execute(null);
        Assert.Equal(own.Id, (await KeptAsync(game, id, preset => preset.Preset.Size == 100)).Id);
    }

    [AvaloniaFact]
    public async Task AChangeThatEndsWhereItBeganWritesNothing()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        Adjust(overlay);
        controls.Editor.Size.Change(80);
        controls.Editor.Opacity.Change(40);

        controls.Editor.Undo.Command.Execute(null);
        controls.Editor.Undo.Command.Execute(null);

        Assert.Equal((100, 100), (controls.Editor.Size.Number, controls.Editor.Opacity.Number));
        Assert.False(controls.Editor.Undo.Command.CanExecute(null));
        controls.Editor.Done.Command.Execute(null);

        // What is kept is kept one after another, so this would come after a preset.
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.NoMouse().Change(false);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.Gamepad?.TouchMouse == true);
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));
    }

    [AvaloniaTheory]
    [InlineData("done")]
    [InlineData("controller's chord")]
    [InlineData("controller connected")]
    [InlineData("the game ends")]
    [InlineData("disposed")]
    public async Task EveryWayOfClosingThePanelKeepsTheChange(string way)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        Adjust(overlay);
        overlay.Controls.Editor.Size.Change(80);

        switch (way)
        {
            case "done":
                overlay.Controls.Editor.Done.Command.Execute(null);
                break;
            case "controller's chord":
                game.Input.RequestMenu();
                Assert.False(overlay.IsMenuOpen);
                break;
            case "controller connected":
                game.Input.HasOnScreenGamepad = false;
                break;
            case "the game ends":
                game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
                game.Dispatcher.RunPending();
                break;
            default:
                overlay.Dispose();
                break;
        }

        Assert.False(overlay.Controls.IsAdjusting);
        Assert.False(game.Input.IsBlocked);
        await KeptAsync(game, id, preset => preset.Preset.Size == 80);
        overlay.Dispose();
    }

    [AvaloniaFact]
    public async Task AChangeThatCannotBeKeptHoldsAndIsSaidForSomeSeconds()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var file = Assert.Single(Directory.GetFiles(
            game.Workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");
        Adjust(overlay);
        overlay.Controls.Editor.Size.Change(80);

        overlay.Controls.Editor.Done.Command.Execute(null);
        await UntilAsync(() => Task.FromResult(overlay.NoticeText.Length > 0));

        const string NotKept = "The change could not be saved. It holds until the game ends.";
        Assert.Equal(NotKept, overlay.NoticeText);
        Assert.Equal(80, overlay.Controls.Preset.Size);
        // Nothing names the preset that was made for it, so it is gone again.
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));


        // Memory that is nearly full goes before it.
        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Critical, 0, 0));
        Tick(game, 2);
        Assert.Contains("Save your game now", overlay.NoticeText, StringComparison.Ordinal);
        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Normal, 0, 0));
        Tick(game, 2);
        Assert.Equal(NotKept, overlay.NoticeText);

        Tick(game, 40);
        Assert.Empty(overlay.NoticeText);
    }

    [AvaloniaFact]
    public async Task TheSwitchTurnsTheMouseOffExceptWhileTheKeyboardIsOpenAndIsKept()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        var (router, keyboard) = Keyboard(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard, Kept(game));
        await game.Controller.LaunchAsync(id, Token);
        game.ShowPicture();
        Assert.Equal(MouseMovement.Off, router.TouchMouse.Movement);

        keyboard.Open();
        Assert.Equal(MouseMovement.Direct, router.TouchMouse.Movement);
        keyboard.Close();
        Assert.Equal(MouseMovement.Off, router.TouchMouse.Movement);

        overlay.OpenMenuCommand.Execute(null);
        Assert.True(overlay.Menu.NoMouse().IsOn);
        overlay.Menu.NoMouse().Change(false);

        Assert.Equal(MouseMovement.Direct, router.TouchMouse.Movement);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.Gamepad?.TouchMouse == true);

        overlay.Menu.NoMouse().Change(true);
        Assert.Equal(MouseMovement.Off, router.TouchMouse.Movement);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets is null);

        // Without the controls there is no switch, and the mouse of the preset counts as it is.
        overlay.Menu.Controls().Change(false);
        Assert.Equal(MouseMovement.Direct, router.TouchMouse.Movement);
    }

    // C-0008 section 7: with the keyboard open, and with the controls turned off, a touch is the mouse, also where the
    // preset's own mouse is off.
    [AvaloniaTheory]
    [InlineData(ControlPresetKind.Gamepad, ShippedPresets.ToKeyboardMouse)]
    [InlineData(ControlPresetKind.KeyboardMouse, ShippedPresets.Direct)]
    public async Task AMouseThatThePresetHasOffIsTheMouseWithTheKeyboardOpenOrWithoutTheControls(
        ControlPresetKind kind, string shipped)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        var off = new PresetMouse { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly };
        await UseOwnAsync(game, id, kind, shipped, off);
        var (router, keyboard) = Keyboard(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard, Kept(game));
        await game.Controller.LaunchAsync(id, Token);
        game.ShowPicture();
        (MouseMovement, MouseClicks) reaching() => (router.TouchMouse.Movement, router.TouchMouse.Clicks);
        var (none, mouse) = ((MouseMovement.Off, MouseClicks.ControlsOnly), (MouseMovement.Direct, MouseClicks.TapAndHold));
        Assert.Equal(none, reaching());

        keyboard.Open();
        Assert.Equal(mouse, reaching());
        keyboard.Close();
        Assert.Equal(none, reaching());

        router.ShowsOnScreenGamepad = false;
        Assert.Equal(mouse, reaching());
    }

    // A game that fails at its start shows a message box, which a finger has to be able to answer. The switch is
    // the player's all along, and the one notice of it is not used up meanwhile.
    [AvaloniaFact]
    public async Task UntilTheFirstPictureAFingerIsTheMouseWhateverTheSwitchSays()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        (MouseMovement, MouseClicks) reaching() => (game.Input.TouchMouse.Movement, game.Input.TouchMouse.Clicks);
        Tick(game, 120);
        Assert.Equal((MouseMovement.Direct, MouseClicks.TapAndHold), reaching());
        overlay.OpenMenuCommand.Execute(null);
        Assert.True(overlay.Menu.NoMouse().IsOn);
        overlay.Menu.Resume.Command.Execute(null);

        game.Input.TouchThePictureWithoutEffect();

        Assert.Empty(overlay.NoticeText);
        Assert.NotEqual(true, game.Fakes.Settings.Saved?.TouchMouseExplained);

        game.ShowPicture();

        Assert.Equal((MouseMovement.Off, MouseClicks.ControlsOnly), reaching());
        game.Input.TouchThePictureWithoutEffect();
        Assert.Equal(Explained, overlay.NoticeText);
    }

    // Where the presents cannot be read, nobody knows whether there was a picture, and the switch counts as it
    // does after one.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhereNobodyCanTellWhetherAPictureCameTheSwitchCounts(bool fromTheStart)
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        game.Frames.Failure = fromTheStart ? "SystemFailure" : null;
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        Assert.Equal(fromTheStart ? MouseMovement.Off : MouseMovement.Direct, game.Input.TouchMouse.Movement);

        game.Frames.Failure = "SystemFailure";
        Tick(game, 1);

        Assert.Equal(MouseMovement.Off, game.Input.TouchMouse.Movement);
    }

    // The press of a finger that is down when the first picture comes: its next report, however it reads, finds the
    // picture's mouse off and lets the button go.
    [AvaloniaTheory]
    [InlineData(TouchPhase.Moved)]
    [InlineData(TouchPhase.Ended)]
    [InlineData(TouchPhase.Cancelled)]
    public async Task AButtonThatAFingerHoldsAsTheFirstPictureComesIsNotLeftDown(TouchPhase next)
    {
        using var game = new GameFixture();
        var sink = new Sink();
        var (router, keyboard) = Keyboard(game, sink);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard, Kept(game));
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        var view = new PadRect(0, 0, 800, 400);
        var touches = new TouchToMouse(
            router, view, view, router.TouchMouse, game.Fakes.Time, (_, _) => new GameOverlayKeyboardTests.NoTimer());

        // As the head does it: each report is taken with what the router has then.
        void touch(long finger, TouchPhase phase, double x)
        {
            touches.Mouse = router.TouchMouse;
            touches.OnTouch(new TouchSample(finger, TouchOwner.GameView, phase, x, 200, 0));
        }

        uint[] buttons() =>
            [.. sink.Events.Where(one => one.Kind == InputEventKind.MouseButton).Select(one => one.State)];

        // A drag, which holds the left button.
        touch(1, TouchPhase.Began, 100);
        touch(1, TouchPhase.Moved, 200);
        Assert.Equal([1u], buttons());

        game.ShowPicture();
        touch(1, next, 220);

        Assert.Equal([1u, 0u], buttons());
        touch(1, TouchPhase.Ended, 220);
        touch(2, TouchPhase.Began, 300);
        touch(2, TouchPhase.Ended, 300);
        Assert.Equal([1u, 0u], buttons());
    }

    // What the controls send says whether there is the switch, and not their kind.
    [AvaloniaFact]
    public async Task ButtonsOfAGamepadThatSendKeysHaveNoSwitch()
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                ControlPresets = new() { Gamepad = new() { Preset = ShippedPresets.ToKeyboardMouse } },
            },
            Token);
        using var overlay = Overlay(game);

        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);

        Assert.Equal(MouseMovement.Trackpad, game.Input.TouchMouse.Movement);
        Assert.DoesNotContain(
            overlay.Menu.Rows, row => row.Name is "Disable the touch mouse" or "Old on-screen controls");
        overlay.Menu.Resume.Command.Execute(null);
        game.Input.TouchThePictureWithoutEffect();
        Assert.Empty(overlay.NoticeText);
    }

    // Until the user changes it the touches are the mouse beside keys, and what they choose is kept for this kind.
    [AvaloniaFact]
    public async Task KeysThatSendAGamepadAloneHaveTheSwitchOfTheirKind()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        var key = new PresetControl(
            ControlFace.Key, ControlAnchor.BottomLeft, 100, 100, ControlAction.Pad(PadPart.A));
        var preset = new OwnPreset(
            ControlPresetNames.NewOwn(),
            id,
            new ControlPreset("Lantern", ControlPresetKind.KeyboardMouse) { Controls = [key] });
        await game.Workspace.Presets.SaveAsync(preset, Token);
        await game.Workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                ControlPresets = new()
                {
                    Kind = ControlPresetKind.KeyboardMouse,
                    KeyboardMouse = new() { Preset = preset.Id },
                },
            },
            Token);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.ShowPicture();
        Assert.Equal(MouseMovement.Direct, game.Input.TouchMouse.Movement);
        overlay.OpenMenuCommand.Execute(null);
        Assert.False(overlay.Menu.NoMouse().IsOn);

        overlay.Menu.NoMouse().Change(true);

        Assert.Equal(MouseMovement.Off, game.Input.TouchMouse.Movement);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.KeyboardMouse?.TouchMouse == false);
        Assert.Null((await EntryAsync(game, id)).ControlPresets!.Gamepad);
    }

    // A controller needs no room beside the picture. The app's keyboard takes the controls away for a while only.
    [AvaloniaFact]
    public async Task ThePictureLeavesRoomForTheControlsWhileTheyAreUsed()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(
            id,
            entry => entry! with { ControlPresets = new() { Gamepad = new() { Preset = ShippedPresets.BesidePicture } } },
            Token);
        var (router, keyboard) = Keyboard(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard, Kept(game));
        var controls = overlay.Controls;
        Assert.False(controls.Picture.IsBesideControls);

        await game.Controller.LaunchAsync(id, Token);
        Assert.Equal(controls.Preset.Picture, controls.Picture);
        Assert.True(controls.Picture.IsBesideControls);

        keyboard.Open();
        Assert.Equal((false, true), (controls.AreShown, controls.Picture.IsBesideControls));
        keyboard.Close();

        var controller = new object();
        router.Connected(controller);
        Assert.Equal((false, false), (controls.AreShown, controls.Picture.IsBesideControls));
        router.Disconnected(controller);
        Assert.Equal((true, true), (controls.AreShown, controls.Picture.IsBesideControls));

        Adjust(overlay);
        controls.Editor.Controls.Fit(874, 402, 62, 0, 62, 21);
        controls.Editor.PictureSize.Change(60);
        Assert.Equal(60, controls.Picture.Frame?.Size);
    }

    [AvaloniaFact]
    public async Task APresetWithoutTheSwitchTakesItsOwnMouse()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                ControlPresets = new()
                {
                    Kind = ControlPresetKind.KeyboardMouse,
                    KeyboardMouse = new() { Preset = ShippedPresets.Halves },
                },
            },
            Token);
        using var overlay = Overlay(game);

        await game.Controller.LaunchAsync(id, Token);

        Assert.Equal(ShippedPresets.Find(ShippedPresets.Halves)!.Mouse, game.Input.TouchMouse);
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Disable the touch mouse");
    }

    [AvaloniaFact]
    public async Task TheFirstTouchThatDoesNothingSaysOnceWhereTheSwitchIs()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        game.ShowPicture();

        game.Input.TouchThePictureWithoutEffect();

        Assert.Equal(Explained, overlay.NoticeText);
        await UntilAsync(() => Task.FromResult(game.Fakes.Settings.Saved?.TouchMouseExplained == true));
        Tick(game, 40);
        Assert.Empty(overlay.NoticeText);
        game.Input.TouchThePictureWithoutEffect();
        Assert.Empty(overlay.NoticeText);
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task NothingIsSaidToOneWhoKnowsOrWhoseMouseIsOffByThePreset(bool explained, bool isOffByThePreset)
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { TouchMouseExplained = explained };
        var id = await game.PlayableAsync();
        if (isOffByThePreset)
        {
            var off = new PresetMouse { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly };
            await UseOwnAsync(game, id, ControlPresetKind.KeyboardMouse, ShippedPresets.Direct, off);
        }

        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);

        game.Input.TouchThePictureWithoutEffect();

        Assert.Empty(overlay.NoticeText);
    }

    [AvaloniaFact]
    public async Task AControlCanAskForTheKeyboardAndTheMenu()
    {
        using var game = new GameFixture();
        var (router, keyboard) = Keyboard(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard);
        var controls = overlay.Controls;
        controls.Ask(AppControl.Keyboard);
        Assert.False(keyboard.IsOpen);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);

        controls.Ask(AppControl.Keyboard);
        Assert.True(keyboard.IsOpen);
        controls.Ask(AppControl.Keyboard);
        Assert.False(keyboard.IsOpen);

        controls.Ask(AppControl.ChangePreset);
        Assert.False(overlay.IsMenuOpen);
        Assert.False(router.IsBlocked);

        controls.Ask(AppControl.Menu);
        Assert.True(overlay.IsMenuOpen);

        // Nothing while the menu or the panel is open.
        controls.Ask(AppControl.Keyboard);
        Assert.True(overlay.IsMenuOpen);
        overlay.Menu.Adjust.Command.Execute(null);
        controls.Ask(AppControl.Menu);
        controls.Ask(AppControl.Keyboard);
        Assert.False(overlay.IsMenuOpen);
        Assert.True(controls.IsAdjusting);
        Assert.False(keyboard.IsOpen);
    }

    [AvaloniaFact]
    public async Task ControllersWorkByTheGamepadPresetFromTheStartToTheEndWhateverIsOnTheScreen()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await UseKeysAsync(game, id);
        using var overlay = Overlay(game);
        Assert.Null(game.Input.ControllerPreset);

        await game.Controller.LaunchAsync(id, Token);

        var given = game.Input.ControllerPreset;
        Assert.Equal(ControlPresetKind.Gamepad, given?.Kind);
        Assert.Equal(ControlPresetKind.KeyboardMouse, overlay.Controls.Preset.Kind);

        // Another preset of keys on the screen leaves it alone, one of the gamepad is taken.
        overlay.OpenMenuCommand.Execute(null);
        await ChooseAsync(overlay, "Trackpad");
        Assert.Same(given, game.Input.ControllerPreset);
        await ChooseAsync(overlay, "Beside the picture");
        var beside = game.Input.ControllerPreset;
        Assert.Equal("Beside the picture", beside?.Name);
        await ChooseAsync(overlay, "Left and right half");
        Assert.Same(beside, game.Input.ControllerPreset);

        game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        game.Dispatcher.RunPending();

        Assert.Null(game.Input.ControllerPreset);
    }

    [AvaloniaFact]
    public async Task ControllersFollowAChangeWhileThePanelIsOpen()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        Adjust(overlay);

        overlay.Controls.Editor.Size.Change(80);

        Assert.Equal(80, game.Input.ControllerPreset?.Size);
    }

    [AvaloniaFact]
    public async Task TheTouchMouseFollowsTheGamepadPresetWhileAControllerIsConnected()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        await UseKeysAsync(game, id);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.ShowPicture();
        overlay.OpenMenuCommand.Execute(null);
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Disable the touch mouse");
        Assert.Equal(MouseMovement.Direct, game.Input.TouchMouse.Movement);

        game.Input.HasOnScreenGamepad = false;

        Assert.True(overlay.Menu.NoMouse().IsOn);
        Assert.Equal(MouseMovement.Off, game.Input.TouchMouse.Movement);
        overlay.Menu.NoMouse().Change(false);
        Assert.Equal(MouseMovement.Direct, game.Input.TouchMouse.Movement);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.Gamepad?.TouchMouse == true);

        game.Input.HasOnScreenGamepad = true;
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Disable the touch mouse");
    }

    [AvaloniaFact]
    public async Task AControllersPartCanAskForWhatAControlCan()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        game.Input.HasOnScreenGamepad = false;

        game.Input.AskFromController(AppControl.Menu);

        Assert.True(overlay.IsMenuOpen);
    }

    [AvaloniaFact]
    public async Task WithoutAPhonesKeyboardTheControlOfItDoesNothing()
    {
        using var game = new GameFixture();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);

        overlay.Controls.Ask(AppControl.Keyboard);

        Assert.False(overlay.IsMenuOpen);
        Assert.False(game.Input.IsBlocked);
    }

    [AvaloniaFact]
    public async Task ATryClosesThePanelKeepsTheChangeAndContinuingBringsItBackWithItsSteps()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        Assert.False(controls.Continue.Command.CanExecute(null));
        Adjust(overlay);
        controls.Editor.Size.Change(80);

        controls.Editor.Try.Command.Execute(null);

        Assert.Equal((true, false, false), (controls.IsTrying, controls.IsAdjusting, game.Input.IsBlocked));
        Assert.False(controls.Editor.Undo.Command.CanExecute(null));
        await KeptAsync(game, id, preset => preset.Preset.Size == 80);

        controls.Continue.Command.Execute(null);

        Assert.Equal((false, true, true), (controls.IsTrying, controls.IsAdjusting, game.Input.IsBlocked));
        Assert.False(controls.Continue.Command.CanExecute(null));
        Assert.True(controls.Editor.Undo.Command.CanExecute(null));
        controls.Editor.Undo.Command.Execute(null);
        Assert.Equal(100, controls.Preset.Size);
        controls.Editor.Done.Command.Execute(null);
        await KeptAsync(game, id, preset => preset.Preset.Size == 100);
    }

    [AvaloniaFact]
    public async Task WhatWasKeptForATryIsNotKeptAgain()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        Adjust(overlay);
        controls.Editor.Size.Change(80);
        controls.Editor.Try.Command.Execute(null);
        var own = await KeptAsync(game, id, preset => preset.Preset.Size == 80);
        await UntilAsync(async () => (await EntryAsync(game, id)).ControlPresets?.Gamepad?.Preset == own.Id);

        // Another keeping of the preset would fail now, and be said.
        var file = Assert.Single(Directory.GetFiles(
            game.Workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");
        controls.Continue.Command.Execute(null);
        controls.Editor.Done.Command.Execute(null);
        await Task.Delay(200, Token);

        Assert.Empty(overlay.NoticeText);
    }

    [AvaloniaTheory]
    [InlineData("the menu")]
    [InlineData("controller's chord")]
    [InlineData("controller connected")]
    [InlineData("switched off")]
    [InlineData("old controls")]
    [InlineData("keyboard")]
    [InlineData("the game ends")]
    public async Task ATryEndsWhereThePanelCannotComeBack(string way)
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        var (router, keyboard) = Keyboard(game);
        var input = way == "keyboard" ? (IGameInput)router : game.Input;
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, input, keyboard, Kept(game));
        await game.Controller.LaunchAsync(await game.PlayableAsync(), Token);
        Adjust(overlay);
        overlay.Controls.Editor.Try.Command.Execute(null);
        Assert.True(overlay.Controls.IsTrying);

        switch (way)
        {
            case "the menu":
                overlay.OpenMenuCommand.Execute(null);
                break;
            case "controller's chord":
                game.Input.RequestMenu();
                Assert.True(overlay.IsMenuOpen);
                break;
            case "controller connected":
                game.Input.HasOnScreenGamepad = false;
                break;
            case "switched off":
                game.Input.ShowsOnScreenGamepad = false;
                break;
            case "old controls":
                overlay.UseOldGamepad();
                break;
            case "keyboard":
                keyboard.Open();
                break;
            default:
                game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
                game.Dispatcher.RunPending();
                break;
        }

        Assert.False(overlay.Controls.IsTrying);
        Assert.False(overlay.Controls.Continue.Command.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task ThePanelBeginsAnewFromTheMenuAndKeepsADragThatItsClosingEnds()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        var editor = controls.Editor.Controls;
        editor.Fit(874, 402, 62, 0, 62, 21);
        Adjust(overlay);
        var place = editor.Places.All[0];
        editor.Began(1, place.X, place.Y);
        editor.Moved(1, place.X + 40, place.Y - 40);
        var dragged = controls.Preset.Controls[0];

        game.Input.RequestMenu();
        Adjust(overlay);

        Assert.Equal(dragged, controls.Preset.Controls[0]);
        Assert.Equal((-1, false), (editor.Chosen, editor.CanUndo));
        Assert.Empty(editor.Guides);
        await KeptAsync(game, id, preset => preset.Preset.Controls[0] == dragged);
    }

    private static TitlePlaySettings Kept(GameFixture game) =>
        new(game.Workspace.Compat, game.Fakes.Log, game.Workspace.Presets, game.Fakes.Settings);

    // By a card of the menu's page of the presets, which the row opens once the list is read.
    private static async Task ChooseAsync(GameOverlayViewModel overlay, string preset)
    {
        var row = Assert.IsType<ButtonRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => Task.FromResult(row.IsEnabled));
        row.Command.Execute(null);
        overlay.Menu.PresetGroups.SelectMany(group => group.Rows).Cast<PresetRowViewModel>()
            .Single(card => card.Name == preset).Choose.Execute(null);
    }

    private static GameOverlayViewModel Overlay(GameFixture game) =>
        new(game.Controller, game.Monitor, game.Input, kept: Kept(game));

    // The app's keyboard needs the router, which then is the overlay's input too.
    private static (GameInputRouter Router, GameKeyboard Keyboard) Keyboard(GameFixture game, IInputSink? sink = null)
    {
        static IDisposable never(TimeSpan delay, Action action) => new GameOverlayKeyboardTests.NoTimer();
        sink ??= new GameOverlayKeyboardTests.NoSink();
        var router = new GameInputRouter(sink, game.Fakes.Time, never) { IsActive = true };
        return (router, new GameKeyboard(router, game.Fakes.Time, never));
    }

    private static async Task UseKeysAsync(GameFixture game, TitleId id) => await game.Workspace.Device.UpdateAsync(
        id, entry => entry! with { ControlPresets = new() { Kind = ControlPresetKind.KeyboardMouse } }, Token);

    // Gives the title a preset of its own: a shipped one with another mouse.
    private static async Task UseOwnAsync(
        GameFixture game, TitleId id, ControlPresetKind kind, string shipped, PresetMouse mouse)
    {
        var own = new OwnPreset(ControlPresetNames.NewOwn(), id, ShippedPresets.Find(shipped)! with { Mouse = mouse });
        await game.Workspace.Presets.SaveAsync(own, Token);
        var choice = new ControlPresetChoice { Preset = own.Id };
        var presets = kind == ControlPresetKind.Gamepad
            ? new ControlPresetSettings { Kind = kind, Gamepad = choice }
            : new ControlPresetSettings { Kind = kind, KeyboardMouse = choice };
        await game.Workspace.Device.UpdateAsync(id, entry => entry! with { ControlPresets = presets }, Token);
    }

    private static void Adjust(GameOverlayViewModel overlay)
    {
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Adjust.Command.Execute(null);
    }

    private static void Tick(GameFixture game, int times)
    {
        for (var index = 0; index < times; index++)
        {
            game.Monitor.Tick();
        }
    }

    private static async Task<TitleEntry> EntryAsync(GameFixture game, TitleId id) =>
        (await game.Workspace.Compat.LoadAsync(id, Token)).Device.Entry!;

    // The title's one preset, once it is as wanted: it is written after the call returns.
    private static async Task<OwnPreset> KeptAsync(GameFixture game, TitleId id, Func<OwnPreset, bool> reached)
    {
        await UntilAsync(async () => (await game.Workspace.Presets.ListAsync(id, Token)).Any(reached));
        return Assert.Single(await game.Workspace.Presets.ListAsync(id, Token));
    }

    private static async Task UntilAsync(Func<Task<bool>> reached)
    {
        for (var tries = 0; !await reached(); tries++)
        {
            Assert.True(tries < 3000, "The change never arrived.");
            await Task.Delay(10, Token);
        }
    }

    private sealed class Sink : IInputSink
    {
        public List<InputEvent> Events { get; } = [];

        public void Submit(ReadOnlySpan<InputEvent> events) => Events.AddRange(events.ToArray());
    }
}
