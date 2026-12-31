// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Xunit;

namespace Paneport.UI.Tests;

// S8.5.16: another preset in a running game, and the question about a changed preset that all titles share.
public sealed class GamePresetTests
{
    private const string Shared = "own-shared";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePresetChosenInTheMenuAppliesAtOnceAndIsKept()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        var row = Assert.IsType<SettingRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);
        Assert.Equal(("Preset", "Full screen", 2), (row.Name, row.Value, row.Menu.Count));
        Assert.Equal("Full screen", Assert.Single(row.Menu.SelectMany(s => s), item => item.IsChecked).Text);

        var trackpad = row.Menu[1].Single(item => item.Text == "Trackpad");
        Assert.Equal("Keyboard and mouse controls", trackpad.Detail);
        trackpad.Command.Execute(null);

        var controls = overlay.Controls;
        Assert.Equal((ControlPresetKind.KeyboardMouse, "Trackpad"), (controls.Preset.Kind, row.Value));
        await UntilAsync(async () => await OwnAsync(game, id) is
        {
            Kind: ControlPresetKind.KeyboardMouse, KeyboardMouse.Preset: "trackpad",
        });
        await UntilAsync(() => row.Menu.SelectMany(s => s).Single(item => item.IsChecked).Text == "Trackpad");
    }

    [Fact]
    public async Task WithAControllerTheMenuChangesThePresetThatTheControllerWorksBy()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        var row = Assert.IsType<SettingRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);
        row.Menu[1].Single(item => item.Text == "Trackpad").Command.Execute(null);
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: ControlPresetKind.KeyboardMouse });

        // It connects while the menu is open.
        game.Input.HasOnScreenGamepad = false;

        Assert.Same(row, overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);
        Assert.Equal(("Full screen", 1), (row.Value, row.Menu.Count));
        row.Menu[0].Single(item => item.Text == ControlPresetTexts.ToKeyboardMouse).Command.Execute(null);

        Assert.Equal(ControlPresetTexts.ToKeyboardMouse, row.Value);
        Assert.Equal(ControlPresetTexts.ToKeyboardMouse, game.Input.ControllerPreset?.Name);
        Assert.Equal("Trackpad", overlay.Controls.Preset.Name);
        await UntilAsync(async () => await OwnAsync(game, id) is
        {
            Kind: ControlPresetKind.KeyboardMouse,
            KeyboardMouse.Preset: ShippedPresets.Trackpad,
            Gamepad.Preset: ShippedPresets.ToKeyboardMouse,
        });

        // It goes while the menu is closed.
        overlay.Menu.Resume.Command.Execute(null);
        game.Input.HasOnScreenGamepad = true;
        overlay.OpenMenuCommand.Execute(null);
        Assert.Equal("Trackpad", row.Value);
        await UntilAsync(() => row.CanChange);
        Assert.Equal(("Trackpad", 2), (row.Value, row.Menu.Count));
    }

    [Fact]
    public async Task AControllerAndTheScreenShareAPresetOfTheGamepad()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.Input.HasOnScreenGamepad = false;
        overlay.OpenMenuCommand.Execute(null);
        var row = Assert.IsType<SettingRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);

        row.Menu[0].Single(item => item.Text == "Beside the picture").Command.Execute(null);

        Assert.Equal("Beside the picture", game.Input.ControllerPreset?.Name);
        Assert.Equal("Beside the picture", overlay.Controls.Preset.Name);
        await UntilAsync(async () => await OwnAsync(game, id) is { Gamepad.Preset: ShippedPresets.BesidePicture });
    }

    [Fact]
    public async Task AControlChangesToTheOtherKindAndBack()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;

        controls.Ask(AppControl.ChangePreset);

        await UntilAsync(() => controls.Preset.Kind == ControlPresetKind.KeyboardMouse);
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: ControlPresetKind.KeyboardMouse });
        await Task.Delay(50, Token);
        controls.Ask(AppControl.ChangePreset);
        await UntilAsync(() => controls.Preset.Kind == ControlPresetKind.Gamepad);
        await UntilAsync(async () => await OwnAsync(game, id) is null);
    }

    // The kind on the screen would change without a sign, and show only once the controller has gone.
    [Fact]
    public async Task AButtonOfAControllerDoesNotChangeTheKindAndSaysWhy()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.Input.HasOnScreenGamepad = false;
        var (screen, controller) = (overlay.Controls.Preset, game.Input.ControllerPreset);

        game.Input.AskFromController(AppControl.ChangePreset);
        await Task.Delay(50, Token);

        Assert.Same(screen, overlay.Controls.Preset);
        Assert.Same(controller, game.Input.ControllerPreset);
        Assert.Null(await OwnAsync(game, id));
        Assert.StartsWith("A controller always works by", overlay.NoticeText, StringComparison.Ordinal);
    }

    // The other kind is asked for anew each time, because the player may have chosen another one of it in the menu.
    [Fact]
    public async Task AControlChangesToWhatTheTitleUsesNowOfTheOtherKind()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        await ChooseAsync(overlay, "Trackpad");
        await ChooseAsync(overlay, "Full screen");
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: null, KeyboardMouse.Preset: "trackpad" });
        overlay.Menu.Resume.Command.Execute(null);

        controls.Ask(AppControl.ChangePreset);

        await UntilAsync(() => controls.Preset.Kind == ControlPresetKind.KeyboardMouse);
        Assert.Equal("Trackpad", controls.Preset.Name);
    }

    // The menu holds the presets as they were when it opened, and the switch in it may have been turned since.
    [Theory]
    [InlineData("Beside the picture")]
    [InlineData("Trackpad", "Full screen")]
    public async Task AnotherPresetLeavesTheSwitchOfTheTouchMouseAsItIs(params string[] names)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        var row = Assert.IsType<SettingRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);
        var menu = row.Menu;

        overlay.Menu.NoMouse().Change(false);
        foreach (var name in names)
        {
            menu.SelectMany(section => section).Single(item => item.Text == name).Command.Execute(null);
        }

        Assert.Equal(names[^1], overlay.Controls.Preset.Name);
        Assert.False(overlay.Menu.NoMouse().IsOn);
        Assert.Equal(MouseMovement.Direct, game.Input.TouchMouse.Movement);
        await UntilAsync(async () => await OwnAsync(game, id) is { Gamepad.TouchMouse: true });
    }

    [Fact]
    public async Task ASharedPresetThatNoOtherPlaceUsesIsChangedInPlace()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: false);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);

        Change(overlay);

        await UntilAsync(async () => (await SharedAsync(game)).Size == 120);
        Assert.Null(overlay.Menu.Question);
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));
    }

    // The defaults count for every title without a choice of its own, so they are asked about without a title too.
    [Fact]
    public async Task ASharedPresetThatOnlyTheDefaultsUseAsWellAsks()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: false);
        await game.Workspace.UserDefaults.UpdateAsync(
            defaults => defaults with { ControlPresets = new() { Gamepad = new() { Preset = Shared } } }, Token);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);

        Change(overlay);

        await UntilAsync(() => overlay.Menu.Question is not null);
        Assert.Equal(
            "“Plum” is shared. Besides this title, the defaults use it.", overlay.Menu.Question!.Text);
        Assert.Equal(100, (await SharedAsync(game)).Size);
    }

    [Theory]
    [InlineData("the menu")]
    [InlineData("a control that changes the preset")]
    public async Task TheQuestionWaitsForTheEndOfATry(string end)
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: true);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var controls = overlay.Controls;
        Change(overlay, tries: true);
        await Task.Delay(200, Token);
        Assert.Equal((true, null, false), (controls.IsTrying, overlay.Menu.Question, game.Input.IsBlocked));
        Assert.Equal(100, (await SharedAsync(game)).Size);

        if (end == "the menu")
        {
            overlay.OpenMenuCommand.Execute(null);
        }
        else
        {
            controls.Ask(AppControl.ChangePreset);
        }

        await UntilAsync(() => overlay.Menu.Question is not null);
        Assert.False(controls.IsTrying);
        Assert.Equal(ControlPresetKind.Gamepad, controls.Preset.Kind);
        overlay.Menu.Question!.Yes.Execute(null);
        await UntilAsync(async () => (await SharedAsync(game)).Size == 120);

        // What the control asked for comes after the answer.
        var kind = end == "the menu" ? ControlPresetKind.Gamepad : ControlPresetKind.KeyboardMouse;
        await UntilAsync(() => controls.Preset.Kind == kind);
    }

    // The panel that comes back takes over what the try has not kept yet.
    [Fact]
    public async Task AChangeFromBeforeATryAsksAlsoWhereNothingFollows()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: true);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        Change(overlay, tries: true);
        overlay.Controls.Continue.Command.Execute(null);

        overlay.Controls.Editor.Done.Command.Execute(null);

        await UntilAsync(() => overlay.Menu.Question is not null);
        overlay.Menu.Question!.Yes.Execute(null);
        await UntilAsync(async () => (await SharedAsync(game)).Size == 120);
    }

    // Nobody could answer beside a controller that has just been taken up.
    [Fact]
    public async Task AControllerThatConnectsGivesTheCopyWithoutAQuestion()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: true);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Adjust.Command.Execute(null);
        overlay.Controls.Editor.Size.Change(120);

        game.Input.HasOnScreenGamepad = false;

        await UntilAsync(async () => (await OwnAsync(game, id))?.Gamepad?.Preset is { } name && name != Shared);
        Assert.Null(overlay.Menu.Question);
        Assert.Equal(120, Assert.Single(await game.Workspace.Presets.ListAsync(id, Token)).Preset.Size);
        Assert.Equal(100, (await SharedAsync(game)).Size);
    }

    [Theory]
    [InlineData("all")]
    [InlineData("this")]
    [InlineData("menu button")]
    [InlineData("end")]
    [InlineData("disposed")]
    public async Task ASharedPresetThatAnotherPlaceUsesAsks(string answer)
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: true);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);

        Change(overlay);
        await UntilAsync(() => overlay.Menu.Question is not null);
        var question = overlay.Menu.Question!;
        Assert.Equal(
            ("Change it for all?", "“Plum” is shared. Besides this title, 1 title uses it.",
                "Change it for all", "Only for this title"),
            (question.Title, question.Text, question.YesText, question.NoText));
        Assert.Equal(100, (await SharedAsync(game)).Size);
        Assert.Equal(120, overlay.Controls.Preset.Size);

        switch (answer)
        {
            case "all":
                question.Yes.Execute(null);
                break;
            case "this":
                question.No.Execute(null);
                break;
            case "menu button":
                game.Input.RequestMenu();
                break;
            case "end":
                game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
                game.Dispatcher.RunPending();
                break;
            default:
                overlay.Dispose();
                break;
        }

        Assert.Null(overlay.Menu.Question);
        if (answer == "all")
        {
            await UntilAsync(async () => (await SharedAsync(game)).Size == 120);
            Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));
            return;
        }

        await UntilAsync(async () => (await OwnAsync(game, id))?.Gamepad?.Preset is { } name && name != Shared);
        var copy = Assert.Single(await game.Workspace.Presets.ListAsync(id, Token));
        Assert.Equal(("Plum 2", 120), (copy.Preset.Name, copy.Preset.Size));
        Assert.Equal(100, (await SharedAsync(game)).Size);
    }

    // Nobody can answer a question in an app that is left, so a change that needs one waits for the panel's close.
    [Fact]
    public async Task ASharedPresetThatAnotherPlaceUsesIsNotWrittenWhenTheAppIsLeft()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: true);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Adjust.Command.Execute(null);
        overlay.Controls.Editor.Size.Change(120);

        overlay.Controls.KeepChange();
        await Task.Delay(200, Token);

        Assert.Null(overlay.Menu.Question);
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));
        Assert.Equal(100, (await SharedAsync(game)).Size);
        overlay.Controls.Editor.Done.Command.Execute(null);
        await UntilAsync(() => overlay.Menu.Question is not null);
    }

    private static GameOverlayViewModel Overlay(GameFixture game) => new(
        game.Controller, game.Monitor, game.Input,
        kept: new TitlePlaySettings(game.Workspace.Compat, game.Fakes.Log, game.Workspace.Presets, game.Fakes.Settings));

    // A title that uses a shared preset, and where wanted a second title that names it too.
    private static async Task<(TitleId Id, TitleId? Other)> ShareAsync(GameFixture game, bool otherUses)
    {
        var preset = ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = "Plum" };
        await game.Workspace.Presets.SaveAsync(new OwnPreset(Shared, null, preset), Token);
        var id = await game.PlayableAsync();
        TitleId? other = otherUses ? await game.PlayableAsync("Harbor") : null;
        foreach (var title in new[] { id, other }.OfType<TitleId>())
        {
            await game.Workspace.Device.UpdateAsync(
                title, entry => entry! with { ControlPresets = new() { Gamepad = new() { Preset = Shared } } }, Token);
        }

        return (id, other);
    }

    // Makes the controls larger and closes the panel, for good or for a try.
    private static void Change(GameOverlayViewModel overlay, bool tries = false)
    {
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Adjust.Command.Execute(null);
        var editor = overlay.Controls.Editor;
        editor.Size.Change(120);
        (tries ? editor.Try : editor.Done).Command.Execute(null);
    }

    // Chooses a preset in the menu, which holds the new ones once it has been read again.
    private static async Task ChooseAsync(GameOverlayViewModel overlay, string name)
    {
        if (!overlay.IsMenuOpen)
        {
            overlay.OpenMenuCommand.Execute(null);
        }

        var row = Assert.IsType<SettingRowViewModel>(overlay.Menu.Rows[0]);
        await UntilAsync(() => row.CanChange);
        row.Menu.SelectMany(section => section).Single(item => item.Text == name).Command.Execute(null);
        await UntilAsync(() => row.Menu.SelectMany(section => section).Single(item => item.IsChecked).Text == name);
    }

    private static async Task<ControlPreset> SharedAsync(GameFixture game) =>
        Assert.Single(await game.Workspace.Presets.ListAsync(null, Token)).Preset;

    private static async Task<ControlPresetSettings?> OwnAsync(GameFixture game, TitleId id) =>
        (await game.Workspace.Device.LoadAsync(id, Token)).Entry?.ControlPresets;

    private static Task UntilAsync(Func<bool> reached) => UntilAsync(() => Task.FromResult(reached()));

    private static async Task UntilAsync(Func<Task<bool>> reached)
    {
        for (var tries = 0; !await reached(); tries++)
        {
            Assert.True(tries < 3000, "The change never arrived.");
            await Task.Delay(10, Token);
        }
    }
}
