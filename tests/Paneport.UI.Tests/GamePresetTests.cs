// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Xunit;

namespace Paneport.UI.Tests;

// S8.5.16: another preset in a running game, and the question about a changed preset that all titles share. S8.5.27: a
// preset that leaves a game through the phone's clipboard and gets into one from there.
// The view models work on one thread, as in the app, and so these tests run on that of the headless app.
public sealed class GamePresetTests
{
    private const string Shared = "own-shared";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [AvaloniaFact]
    public async Task ThePresetChosenInTheMenuAppliesAtOnceAndIsKept()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var row = await OpenPresetsAsync(overlay);
        Assert.Equal(("Preset", "Full screen", true), (row.Name, row.ButtonText, row.OpensPage));
        Assert.Equal(["gamepad", "keys"], overlay.Menu.PresetGroups.Select(group => group.Key));
        Assert.All(overlay.Menu.PresetGroups, group => Assert.Empty(group.Footer));
        Assert.Equal("Full screen", Assert.Single(Cards(overlay), card => card.IsChosen).Name);

        Assert.Equal("Keyboard and mouse controls", overlay.Menu.PresetGroups[1].Header);
        Card(overlay, "Trackpad").Choose.Execute(null);

        var controls = overlay.Controls;
        Assert.Equal((ControlPresetKind.KeyboardMouse, "Trackpad"), (controls.Preset.Kind, row.ButtonText));
        Assert.Equal(GameMenuPage.Presets, overlay.Menu.Page);
        await UntilAsync(async () => await OwnAsync(game, id) is
        {
            Kind: ControlPresetKind.KeyboardMouse, KeyboardMouse.Preset: "trackpad",
        });
        Assert.Equal("Trackpad", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
    }

    [AvaloniaFact]
    public async Task WithAControllerTheMenuChangesThePresetThatTheControllerWorksBy()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var row = await OpenPresetsAsync(overlay);
        Card(overlay, "Trackpad").Choose.Execute(null);
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: ControlPresetKind.KeyboardMouse });

        // It connects while the menu is open.
        game.Input.HasOnScreenGamepad = false;

        Assert.Same(row, overlay.Menu.Rows[0]);
        await UntilAsync(() => row.IsEnabled && overlay.Menu.PresetGroups.Count == 1);
        Assert.Equal("Full screen", row.ButtonText);
        var group = Assert.Single(overlay.Menu.PresetGroups);
        Assert.Equal(("gamepad", ControlPresetTexts.ControllerExplained), (group.Key, group.Footer));
        Card(overlay, ControlPresetTexts.ToKeyboardMouse).Choose.Execute(null);

        Assert.Equal(ControlPresetTexts.ToKeyboardMouse, row.ButtonText);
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
        Assert.Equal("Trackpad", row.ButtonText);
        await UntilAsync(() => row.IsEnabled && overlay.Menu.PresetGroups.Count == 2);
        Assert.Equal("Trackpad", row.ButtonText);
        Assert.Equal("Trackpad", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
    }

    [AvaloniaFact]
    public async Task AControllerAndTheScreenShareAPresetOfTheGamepad()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.Input.HasOnScreenGamepad = false;
        await OpenPresetsAsync(overlay);

        Card(overlay, "Beside the picture").Choose.Execute(null);

        Assert.Equal("Beside the picture", game.Input.ControllerPreset?.Name);
        Assert.Equal("Beside the picture", overlay.Controls.Preset.Name);
        await UntilAsync(async () => await OwnAsync(game, id) is { Gamepad.Preset: ShippedPresets.BesidePicture });
    }

    [AvaloniaFact]
    public async Task TheMenuOpensWithItsMainPageEachTime()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        Assert.Equal("Presets", overlay.Menu.PresetsTitle);

        overlay.Menu.Resume.Command.Execute(null);
        Assert.False(overlay.IsMenuOpen);
        overlay.OpenMenuCommand.Execute(null);
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);

        await OpenPresetsAsync(overlay);
        game.Input.RequestMenu();
        game.Input.RequestMenu();
        Assert.True(overlay.IsMenuOpen);
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);
    }

    [AvaloniaFact]
    public async Task BackGoesToTheMainPageAndAdjustThisOpensThePanel()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        Assert.Equal(("Back", "Adjust this one"), (overlay.Menu.Back.Text, overlay.Menu.AdjustThis.Text));

        overlay.Menu.Back.Command.Execute(null);
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);
        Assert.True(overlay.IsMenuOpen);

        await OpenPresetsAsync(overlay);
        overlay.Menu.AdjustThis.Command.Execute(null);
        Assert.True(overlay.Controls.IsAdjusting);
        Assert.False(overlay.IsMenuOpen);
    }

    [AvaloniaFact]
    public async Task TheRowOfThePresetIsDisabledUntilTheListIsRead()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var gate = Hold(game);
        overlay.OpenMenuCommand.Execute(null);
        var row = PresetRow(overlay);

        Assert.False(row.IsEnabled);
        row.Command.Execute(null);
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);
        Assert.Empty(overlay.Menu.PresetGroups);

        gate.SetResult();
        await UntilAsync(() => row.IsEnabled);
    }

    // One card has the ring, right after the tap too, when the list is not read again yet.
    [AvaloniaFact]
    public async Task ExactlyOneCardIsChosenBeforeAndAfterATap()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        Assert.Equal("Full screen", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
        var gate = Hold(game);

        Card(overlay, "Trackpad").Choose.Execute(null);

        Assert.Equal("Trackpad", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
        gate.SetResult();
        await UntilAsync(async () => await OwnAsync(game, id) is { KeyboardMouse.Preset: ShippedPresets.Trackpad });
        Assert.Equal("Trackpad", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
    }

    // The picture of a card is drawn from its object, so a preset that stays must keep it.
    [AvaloniaFact]
    public async Task ACardKeepsItsObjectAfterAnotherChoiceAndANewReading()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        var before = Cards(overlay).ToList();
        var presets = before.Select(card => card.Preset).ToList();

        Card(overlay, "Trackpad").Choose.Execute(null);
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: ControlPresetKind.KeyboardMouse });
        overlay.Menu.Resume.Command.Execute(null);

        // One more preset shows that the list has been read again.
        var more = ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = "Pear" };
        await game.Workspace.Presets.SaveAsync(new OwnPreset("own-pear", id, more), Token);
        await OpenPresetsAsync(overlay);
        await UntilAsync(() => Cards(overlay).Any(card => card.Name == "Pear"));

        foreach (var (card, preset) in before.Zip(presets))
        {
            Assert.Same(card, Card(overlay, card.Name));
            Assert.Same(preset, card.Preset);
        }
    }

    // A change could not be saved where the file cannot be written, and would then be said.
    [AvaloniaFact]
    public async Task ATapOnTheCardInUseWritesNothing()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        var file = Assert.Single(Directory.GetFiles(
            game.Workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");
        var preset = overlay.Controls.Preset;

        Card(overlay, "Full screen").Choose.Execute(null);
        await Task.Delay(200, Token);

        Assert.Same(preset, overlay.Controls.Preset);
        Assert.Empty(overlay.Menu.Note);
        Assert.Null(await OwnAsync(game, id));
    }

    [AvaloniaFact]
    public async Task OfTwoQuickTapsTheLaterOneCounts()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        var row = await OpenPresetsAsync(overlay);
        var gate = Hold(game);

        Card(overlay, "Trackpad").Choose.Execute(null);
        Card(overlay, "Beside the picture").Choose.Execute(null);
        gate.SetResult();

        await UntilAsync(async () => await OwnAsync(game, id) is
        {
            Kind: null, Gamepad.Preset: ShippedPresets.BesidePicture, KeyboardMouse.Preset: ShippedPresets.Trackpad,
        });
        await Task.Delay(100, Token);
        Assert.Equal("Beside the picture", overlay.Controls.Preset.Name);
        Assert.Equal("Beside the picture", row.ButtonText);
        Assert.Equal("Beside the picture", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
    }

    [AvaloniaFact]
    public async Task AControllerThatConnectsWhileThePageIsOpenLeavesTheGamepadsCards()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        var old = Card(overlay, "Trackpad");
        var screen = overlay.Controls.Preset;
        var gate = Hold(game);

        game.Input.HasOnScreenGamepad = false;
        var controller = game.Input.ControllerPreset;
        old.Choose.Execute(null);

        Assert.Equal(GameMenuPage.Presets, overlay.Menu.Page);
        Assert.Same(screen, overlay.Controls.Preset);
        Assert.Same(controller, game.Input.ControllerPreset);
        gate.SetResult();
        await UntilAsync(() => overlay.Menu.PresetGroups.Count == 1);
        Assert.Equal("gamepad", overlay.Menu.PresetGroups[0].Key);
        Assert.Equal(GameMenuPage.Presets, overlay.Menu.Page);
        Assert.Null(await OwnAsync(game, id));
    }

    // With the on-screen controls hidden, only a controller has a preset to choose.
    [AvaloniaFact]
    public async Task ThePageGoesBackWhenTheRowOfThePresetGoes()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        overlay.OpenMenuCommand.Execute(null);
        overlay.Menu.Controls().Change(false);
        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Preset");
        game.Input.HasOnScreenGamepad = false;
        await OpenPresetsAsync(overlay);

        game.Input.HasOnScreenGamepad = true;

        Assert.DoesNotContain(overlay.Menu.Rows, row => row.Name == "Preset");
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);
    }

    [AvaloniaFact]
    public async Task PresetsOfThePlayersOwnSayWhoseTheyAre()
    {
        using var game = new GameFixture();
        var (id, _) = await ShareAsync(game, otherUses: false);
        var own = ShippedPresets.Find(ShippedPresets.BesidePicture)! with { Name = "Pear" };
        await game.Workspace.Presets.SaveAsync(new OwnPreset("own-pear", id, own), Token);
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);

        await OpenPresetsAsync(overlay);

        Assert.Equal(ControlPresetTexts.OnlyForThisTitle, Card(overlay, "Pear").Detail);
        Assert.Equal(ControlPresetTexts.Shared, Card(overlay, "Plum").Detail);
        Assert.Equal(ControlPresetTexts.BuiltIn, Card(overlay, "Full screen").Detail);
        Assert.Equal("Plum", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
    }

    [AvaloniaFact]
    public async Task TheMenuOfACardPutsTheCodeOfItsPresetIntoTheClipboard()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        var clipboard = new Clipboard();
        using var overlay = Overlay(game, clipboard);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);

        Copy(Card(overlay, "Trackpad"));

        Assert.Equal(ControlPresetCode.Write(ShippedPresets.Find(ShippedPresets.Trackpad)!), clipboard.Text);
        Assert.Equal("Copied", Card(overlay, "Trackpad").Said);
        Assert.Equal("Full screen", Assert.Single(Cards(overlay), card => card.IsChosen).Name);

        Copy(Card(overlay, "Full screen"));

        Assert.Equal("Full screen", Assert.Single(Cards(overlay), card => card.Said.Length > 0).Name);
        overlay.Menu.Resume.Command.Execute(null);
        await OpenPresetsAsync(overlay);
        Assert.All(Cards(overlay), card => Assert.Empty(card.Said));
    }

    [AvaloniaFact]
    public async Task WithoutAClipboardACardHasNoMenu()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);

        Assert.All(Cards(overlay), card => Assert.Empty(card.Menu));
    }

    // The code of one game is pasted in the next, which another run of the app starts.
    [AvaloniaFact]
    public async Task APastedPresetShowsFirstAndIsPlayedWithAfterAYes()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        var menu = overlay.Menu;

        menu.Paste(Plum(ShippedPresets.Trackpad));

        Assert.Equal((GameMenuPage.Pasted, "Pasted preset"), (menu.Page, menu.PastedTitle));
        var pasted = menu.Pasted!;
        Assert.Equal(("Plum", "", "Use this one", "Only keep it"),
            (pasted.Name, pasted.Problem, pasted.Use?.Text, pasted.Keep?.Text));
        Assert.Empty(await game.Workspace.Presets.ListAsync(id, Token));

        pasted.Use!.Command.Execute(null);

        Assert.Equal((GameMenuPage.Presets, null), (menu.Page, menu.Pasted));
        await UntilAsync(() => Cards(overlay).Any(card => card is { Name: "Plum", IsChosen: true }));
        Assert.Same(Card(overlay, "Plum"), menu.Added);
        Assert.Equal(("Plum", ControlPresetTexts.OnlyForThisTitle), (overlay.Controls.Preset.Name, menu.Added!.Detail));
        var own = Assert.Single(await game.Workspace.Presets.ListAsync(id, Token)).Id;
        await UntilAsync(async () => await OwnAsync(game, id) is { Kind: ControlPresetKind.KeyboardMouse } settings
            && settings.KeyboardMouse?.Preset == own);
    }

    [AvaloniaFact]
    public async Task APastedPresetThatIsOnlyKeptLeavesTheOneInUse()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);

        overlay.Menu.Paste(Plum(ShippedPresets.FullScreen));
        overlay.Menu.Pasted!.Keep!.Command.Execute(null);

        await UntilAsync(() => overlay.Menu.Added is not null);
        Assert.Equal(("Plum", false), (overlay.Menu.Added!.Name, overlay.Menu.Added.IsChosen));
        Assert.Equal("Full screen", Assert.Single(Cards(overlay), card => card.IsChosen).Name);
        Assert.Null((await OwnAsync(game, id))?.Gamepad?.Preset);
    }

    [AvaloniaTheory]
    [InlineData(null, "There is no code of a preset in this text.")]
    [InlineData(" ", "There is no code of a preset in this text.")]
    [InlineData("See you at eight.", "There is no code of a preset in this text.")]
    [InlineData("PP2-", "A part of the code is missing or changed. Copy the whole code again.")]
    public async Task APastedTextWithoutAPresetSaysWhy(string? text, string problem)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);

        overlay.Menu.Paste(text);

        var pasted = overlay.Menu.Pasted!;
        Assert.Equal((problem, null, null, null), (pasted.Problem, pasted.Preset, pasted.Use, pasted.Keep));
        overlay.Menu.Back.Command.Execute(null);
        Assert.Equal((GameMenuPage.Presets, null), (overlay.Menu.Page, overlay.Menu.Pasted));
        overlay.Menu.Back.Command.Execute(null);
        Assert.Equal(GameMenuPage.Main, overlay.Menu.Page);
    }

    // The clipboard answers later than the tap on its button.
    [AvaloniaFact]
    public async Task ATextThatComesAfterThePageWasLeftIsNotShown()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        overlay.Menu.Back.Command.Execute(null);

        overlay.Menu.Paste(Plum(ShippedPresets.FullScreen));

        Assert.Equal((GameMenuPage.Main, null), (overlay.Menu.Page, overlay.Menu.Pasted));
        await OpenPresetsAsync(overlay);
        overlay.Menu.Resume.Command.Execute(null);
        overlay.Menu.Paste(Plum(ShippedPresets.FullScreen));
        Assert.Null(overlay.Menu.Pasted);
    }

    [AvaloniaFact]
    public async Task WithAControllerAPastedPresetOfKeysCanOnlyBeKept()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        game.Input.HasOnScreenGamepad = false;
        await OpenPresetsAsync(overlay);

        overlay.Menu.Paste(Plum(ShippedPresets.Trackpad));
        Assert.Equal((null, "Only keep it"), (overlay.Menu.Pasted!.Use, overlay.Menu.Pasted.Keep?.Text));
        overlay.Menu.Back.Command.Execute(null);
        overlay.Menu.Paste(Plum(ShippedPresets.FullScreen));
        overlay.Menu.Pasted!.Use!.Command.Execute(null);

        await UntilAsync(() => game.Input.ControllerPreset?.Name == "Plum");
        Assert.True(Card(overlay, "Plum").IsChosen);
    }

    // The page says what a tap would do now, not when the text was pasted.
    [AvaloniaFact]
    public async Task AControllerThatComesOrGoesChangesWhetherAPastedPresetCanBeUsed()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        overlay.Menu.Paste(Plum(ShippedPresets.Trackpad));
        var pasted = overlay.Menu.Pasted!;
        Assert.Equal("Use this one", pasted.Use?.Text);

        game.Input.HasOnScreenGamepad = false;
        Assert.Equal((null, "Only keep it"), (pasted.Use, pasted.Keep?.Text));
        game.Input.HasOnScreenGamepad = true;

        Assert.Equal("Use this one", pasted.Use?.Text);
        Assert.Same(pasted, overlay.Menu.Pasted);
    }

    [AvaloniaFact]
    public async Task APastedPresetThatCannotBeSavedSaysSo()
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        BlockThePresets(game);

        overlay.Menu.Paste(Plum(ShippedPresets.FullScreen));
        overlay.Menu.Pasted!.Use!.Command.Execute(null);

        await UntilAsync(() => overlay.Menu.Note == ControlPresetTexts.NotSaved);
        Assert.Equal((GameMenuPage.Presets, null), (overlay.Menu.Page, overlay.Menu.Added));
        Assert.Equal("Full screen", overlay.Controls.Preset.Name);
    }

    [AvaloniaFact]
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
    [AvaloniaFact]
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
    [AvaloniaFact]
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
    [AvaloniaTheory]
    [InlineData("Beside the picture")]
    [InlineData("Trackpad", "Full screen")]
    public async Task AnotherPresetLeavesTheSwitchOfTheTouchMouseAsItIs(params string[] names)
    {
        using var game = new GameFixture();
        var id = await game.PlayableAsync();
        using var overlay = Overlay(game);
        await game.Controller.LaunchAsync(id, Token);
        await OpenPresetsAsync(overlay);
        var cards = Cards(overlay).ToList();

        overlay.Menu.NoMouse().Change(false);
        foreach (var name in names)
        {
            cards.Single(card => card.Name == name).Choose.Execute(null);
        }

        Assert.Equal(names[^1], overlay.Controls.Preset.Name);
        Assert.False(overlay.Menu.NoMouse().IsOn);
        Assert.Equal(MouseMovement.Direct, game.Input.TouchMouse.Movement);
        await UntilAsync(async () => await OwnAsync(game, id) is { Gamepad.TouchMouse: true });
    }

    [AvaloniaFact]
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
    [AvaloniaFact]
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

    [AvaloniaTheory]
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
    [AvaloniaFact]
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
    [AvaloniaFact]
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

    [AvaloniaTheory]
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
    [AvaloniaFact]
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

    private static GameOverlayViewModel Overlay(GameFixture game, ITextClipboard? clipboard = null) => new(
        game.Controller, game.Monitor, game.Input,
        kept: new TitlePlaySettings(game.Workspace.Compat, game.Fakes.Log, game.Workspace.Presets, game.Fakes.Settings),
        clipboard: clipboard);

    private static void Copy(PresetRowViewModel card) =>
        Assert.Single(Assert.Single(card.Menu), item => item.Text == ControlPresetTexts.Copy).Command.Execute(null);

    // The code of a shipped preset under a name of its own.
    private static string Plum(string name) =>
        ControlPresetCode.Write(ShippedPresets.Find(name)! with { Name = "Plum" });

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

    // Chooses a preset on the menu's page of them, which is opened first where it does not show.
    private static async Task ChooseAsync(GameOverlayViewModel overlay, string name)
    {
        if (!overlay.IsMenuOpen || overlay.Menu.Page != GameMenuPage.Presets)
        {
            await OpenPresetsAsync(overlay);
        }

        Card(overlay, name).Choose.Execute(null);
        Assert.True(Card(overlay, name).IsChosen);
    }

    // Opens the page of the presets by its row, which can be pressed once the list is read.
    private static async Task<ButtonRowViewModel> OpenPresetsAsync(GameOverlayViewModel overlay)
    {
        if (!overlay.IsMenuOpen)
        {
            overlay.OpenMenuCommand.Execute(null);
        }

        var row = PresetRow(overlay);
        await UntilAsync(() => row.IsEnabled);
        row.Command.Execute(null);
        Assert.Equal(GameMenuPage.Presets, overlay.Menu.Page);
        return row;
    }

    private static ButtonRowViewModel PresetRow(GameOverlayViewModel overlay) =>
        Assert.IsType<ButtonRowViewModel>(overlay.Menu.Rows[0]);

    private static IEnumerable<PresetRowViewModel> Cards(GameOverlayViewModel overlay) =>
        overlay.Menu.PresetGroups.SelectMany(group => group.Rows).Cast<PresetRowViewModel>();

    private static PresetRowViewModel Card(GameOverlayViewModel overlay, string name) =>
        Cards(overlay).Single(card => card.Name == name);

    // Holds back what reads the user's defaults, which a reading of the presets does, until the gate is opened.
    private static TaskCompletionSource Hold(GameFixture game) =>
        game.Workspace.UserDefaults.LoadGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // A file in the place of the folder of the presets, so that none can be written.
    private static void BlockThePresets(GameFixture game)
    {
        var folder = game.Workspace.Storage.PathOf(StorageLayout.Controls);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        File.WriteAllText(folder, string.Empty);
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

    private sealed class Clipboard : ITextClipboard
    {
        public string? Text { get; private set; }

        public void Copy(string text) => Text = text;
    }
}
