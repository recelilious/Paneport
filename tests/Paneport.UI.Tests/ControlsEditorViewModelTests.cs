// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.UI.Tests;

// S8.5.15: what the panel that adjusts the on-screen controls shows, over the shipped gamepad.
// The view models work on one thread, as in the app, and so these tests run on that of the headless app.
public sealed class ControlsEditorViewModelTests
{
    // The places of controls in the preset "Full screen".
    private const int LeftStick = 0;
    private const int DPad = 1;
    private const int RightStick = 5;
    private const int A = 6;
    private const int View = 13;

    [AvaloniaFact]
    public async Task WithNothingChosenThePageShowsWhatBelongsToAllControls()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;

        Assert.Equal(
            (ControlsPage.All, "Full screen", "Tap a control to change it alone, or drag it"),
            (editor.Page, editor.Title, editor.Detail));
        Assert.True(editor.Add.Command.CanExecute(null));
        Assert.False(editor.Undo.Command.CanExecute(null));
        Assert.False(editor.Back.Command.CanExecute(null));
        editor.Size.Change(120);
        editor.Opacity.Change(30);
        Assert.Equal((120, 30), (panel.Preset.Size, panel.Preset.Strength));
    }

    [AvaloniaTheory]
    [InlineData(A, "A", "Sends A")]
    [InlineData(View, "View button", "Sends View")]
    [InlineData(LeftStick, "Left stick", "Sends LS")]
    [InlineData(DPad, "D-pad", "Sends D-pad")]
    public async Task AChosenControlHasAPageWithItsNameAndWhatItSends(int control, string name, string sends)
    {
        using var panel = await Panel.OpenAsync();

        panel.Editor.Controls.Choose(control);

        Assert.Equal((ControlsPage.One, name, sends), (panel.Editor.Page, panel.Editor.Title, panel.Editor.Detail));
    }

    [AvaloniaTheory]
    [InlineData(A, true, true, false, false)]
    [InlineData(DPad, false, false, false, false)]
    [InlineData(LeftStick, false, false, true, true)]
    public async Task APageHasTheRowsThatFitItsControl(
        int control, bool press, bool word, bool stick, bool doubleTap)
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;

        editor.Controls.Choose(control);

        Assert.Equal(
            (press, word, stick, doubleTap), (editor.HasPress, editor.HasWord, editor.IsStick, editor.HasDoubleTap));
        Assert.Equal(word, editor.Word.Command.CanExecute(null));
        Assert.Equal(stick, editor.Feel.Command.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task TheOwnValuesFollowTheChosenControlAndUndo()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Opacity.Change(60);
        editor.Controls.Choose(A);
        Assert.Equal((100, 60, false), (editor.OwnSize.Number, editor.OwnOpacity.Number, editor.HasOwnOpacity));
        Assert.False(editor.FollowOpacity.Command.CanExecute(null));

        editor.OwnSize.Change(150);
        editor.OwnOpacity.Change(20);
        editor.Press.Choose(1);

        Assert.Equal((150, 20, true), (editor.OwnSize.Number, editor.OwnOpacity.Number, editor.HasOwnOpacity));
        Assert.Equal(PressMode.Lock, panel.Preset.Controls[A].Press);
        editor.FollowOpacity.Command.Execute(null);
        Assert.Equal((60, false), (editor.OwnOpacity.Number, editor.HasOwnOpacity));
        editor.Undo.Command.Execute(null);
        Assert.Equal((20, true), (editor.OwnOpacity.Number, editor.HasOwnOpacity));
        Assert.True(editor.Redo.Command.CanExecute(null));
        editor.Undo.Command.Execute(null);
        Assert.Equal(0, editor.Press.Chosen);
    }

    [AvaloniaTheory]
    [InlineData("  Hit  ", "Hit")]
    [InlineData("abcdefg", "abcde")]
    [InlineData("abcd😀", "abcd")]
    [InlineData("ab👨‍👩‍👧c", "ab")]
    [InlineData("a\u200B\tb", "ab")]
    [InlineData("   ", null)]
    [InlineData("👨‍👩‍👧", null)]
    public async Task ATypedWordIsCutToWhatFitsOnAControl(string typed, string? label)
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(A);

        editor.Word.Command.Execute(null);
        editor.WordQuestion!.Ok.Execute(typed);

        Assert.Null(editor.WordQuestion);
        Assert.Equal(label, panel.Preset.Controls[A].Label);
        Assert.Equal(label ?? "Automatic", editor.Word.ButtonText);
    }

    [AvaloniaFact]
    public async Task TheWordIsAskedForWithWhatStandsThereSelected()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(A);
        editor.Word.Command.Execute(null);
        editor.WordQuestion!.Ok.Execute("Hit");

        editor.Word.Command.Execute(null);

        var question = editor.WordQuestion!;
        Assert.Equal(
            ("Word on the control", "Hit", 3, "OK", "Cancel"),
            (question.Title, question.Text, question.Selected, question.OkText, question.CancelText));
        question.Cancel.Execute(null);
        Assert.Null(editor.WordQuestion);
        Assert.Equal("Hit", editor.Title);
    }

    [AvaloniaFact]
    public async Task FeelAndAddOpenTheirPagesAndBackGoesWhereTheyCameFrom()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;

        editor.Add.Command.Execute(null);
        Assert.Equal((ControlsPage.Add, "Add a control", ""), (editor.Page, editor.Title, editor.Detail));
        editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.All, editor.Page);

        editor.Controls.Choose(LeftStick);
        editor.Feel.Command.Execute(null);
        Assert.Equal((ControlsPage.Stick, "Left stick · feel", ""), (editor.Page, editor.Title, editor.Detail));
        editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.One, editor.Page);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePageFollowsAChoiceByAFinger(bool stick)
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        if (stick)
        {
            editor.Controls.Choose(LeftStick);
            editor.Feel.Command.Execute(null);
        }
        else
        {
            editor.Add.Command.Execute(null);
        }

        var place = editor.Controls.Places.All[A];
        editor.Controls.Began(1, place.X, place.Y);

        Assert.Equal((ControlsPage.One, "A"), (editor.Page, editor.Title));
    }

    [AvaloniaFact]
    public async Task AnAddedControlIsChosenAndHasItsPage()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Add.Command.Execute(null);
        Assert.Equal(16, editor.Faces.Count);
        var view = editor.Faces.Single(face => face.Face == ControlFace.View);
        Assert.Equal(("View button", ControlAction.Pad(PadPart.View)), (view.Name, view.Control.Action));

        view.Command.Execute(null);

        Assert.Equal((ControlsPage.One, "View button", 15), (editor.Page, editor.Title, editor.Controls.Chosen));
    }

    [AvaloniaFact]
    public async Task APresetOfKeysAddsKeysRatherThanFacesAndRestoresItsOwnKind()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse);

        Assert.True(panel.Editor.Add.Command.CanExecute(null));
        Assert.Empty(panel.Editor.Faces);
        Assert.Equal(
            ["Tap to point", "Trackpad", "Left and right half", "Shooter"],
            panel.Editor.Restore.Select(entry => entry.Text));
    }

    [AvaloniaFact]
    public async Task AKeyOrAButtonOfTheMouseIsAddedFromTheGroups()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse);
        var editor = panel.Editor;
        var choice = editor.Choice;
        var count = panel.Preset.Controls.Count;

        editor.Add.Command.Execute(null);
        Assert.Equal((ControlsPage.Add, true, ControlChoiceGroup.Keys), (editor.Page, choice.HasGroups, choice.Shown));
        Assert.Equal(["Keyboard", "More keys", "Mouse and more", "Macros"], choice.Group.Choices);
        Assert.Same(KeyboardLayout.KeysToChoose(KeyboardPage.Main), choice.Keys);
        Assert.Empty(choice.Choices);
        Assert.Null(choice.ChosenUsage);

        choice.Group.Choose(1);
        Assert.Same(KeyboardLayout.KeysToChoose(KeyboardPage.More), choice.Keys);
        choice.Group.Choose(2);
        Assert.Empty(choice.Keys);
        Assert.Equal(
            [
                MousePart.Left, MousePart.Right, MousePart.Middle, MousePart.Extra1, MousePart.Extra2,
                MousePart.NotchUp, MousePart.NotchDown, MousePart.Wheel,
            ],
            choice.Choices.Where(one => one.Action.Kind == ControlActionKind.Mouse).Select(one => (MousePart)one.Action.Value));
        Assert.Equal(
            [ControlFace.Wheel, ControlFace.Stick, ControlFace.Blank], choice.Choices.TakeLast(3).Select(one => one.Face));
        Assert.Equal("Empty button", choice.Choices[^1].Name);

        choice.Group.Choose(0);
        choice.Choose(choice.Keys.Single(key => key.Word == "R"));
        Assert.Equal((ControlsPage.One, count + 1), (editor.Page, panel.Preset.Controls.Count));
        var added = panel.Preset.Controls[^1];
        Assert.Equal((ControlFace.Key, ControlAction.Key(0x15)), (added.Face, added.Action));

        editor.Undo.Command.Execute(null);
        Assert.Equal(count, panel.Preset.Controls.Count);
    }

    [AvaloniaTheory]
    [InlineData(ControlPresetKind.Gamepad)]
    [InlineData(ControlPresetKind.KeyboardMouse)]
    public async Task AnEmptyButtonOpensThePageOfWhatItSends(ControlPresetKind kind)
    {
        using var panel = await Panel.OpenAsync(kind);
        var editor = panel.Editor;
        editor.Add.Command.Execute(null);
        if (kind == ControlPresetKind.Gamepad)
        {
            editor.Faces[^1].Command.Execute(null);
        }
        else
        {
            editor.Choice.Group.Choose(2);
            editor.Choice.Choices[^1].Command.Execute(null);
        }

        Assert.Equal((ControlsPage.Sends, "What it sends"), (editor.Page, editor.Title));
        Assert.Equal(
            kind == ControlPresetKind.Gamepad ? ControlChoiceGroup.Gamepad : ControlChoiceGroup.Keys, editor.Choice.Shown);
        editor.Back.Command.Execute(null);
        Assert.Equal((ControlsPage.One, "Empty button"), (editor.Page, editor.Title));
    }

    [AvaloniaFact]
    public async Task WhatAButtonSendsIsChosenInOneStepAndTheSameAgainOnlyGoesBack()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        var choice = editor.Choice;
        editor.Controls.Choose(A);
        Assert.True(editor.HasSends);

        editor.Sends.Command.Execute(null);
        Assert.Equal(["Gamepad", "Keyboard", "More keys", "Mouse and app", "Macros"], choice.Group.Choices);
        Assert.Equal(ControlChoiceGroup.Gamepad, choice.Shown);
        Assert.Equal(ControlAction.Pad(PadPart.A), Assert.Single(choice.Choices, one => one.IsChosen).Action);
        Assert.All(
            [PadPart.B, PadPart.DPadUp, PadPart.DPadDown, PadPart.DPadLeft, PadPart.DPadRight],
            part => Assert.Contains(choice.Choices, one => one.Action == ControlAction.Pad(part)));
        var listed = choice.Choices;

        listed.Single(one => one.IsChosen).Command.Execute(null);
        Assert.Equal((ControlsPage.One, false), (editor.Page, editor.Undo.Command.CanExecute(null)));

        editor.Sends.Command.Execute(null);
        choice.Group.Choose(1);
        choice.Choose(choice.Keys.Single(key => key.Word == "R"));
        Assert.Equal((ControlsPage.One, ControlAction.Key(0x15)), (editor.Page, panel.Preset.Controls[A].Action));

        editor.Sends.Command.Execute(null);
        Assert.Equal((ControlChoiceGroup.Keys, 0x15), (choice.Shown, choice.ChosenUsage));
        choice.Group.Choose(3);
        Assert.Equal(
            (ControlFace.MouseButton, ControlFace.Blank),
            (choice.Choices[0].Face, choice.Choices[^1].Face));
        Assert.Contains(choice.Choices, one => one.Action == ControlAction.App(AppControl.Keyboard));
        choice.Choices[^1].Command.Execute(null);
        Assert.Equal(ControlAction.None, panel.Preset.Controls[A].Action);

        editor.Undo.Command.Execute(null);
        editor.Undo.Command.Execute(null);
        Assert.Equal(ControlAction.Pad(PadPart.A), panel.Preset.Controls[A].Action);
    }

    [AvaloniaFact]
    public async Task AStickHasOneShortListAndAtItsEdgeHoldsAKeyWhileItSendsKeys()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(LeftStick);
        Assert.False(editor.HasEdge);

        editor.Sends.Command.Execute(null);
        Assert.False(editor.Choice.HasGroups);
        Assert.Equal(
            [
                ControlAction.Pad(PadPart.LeftStick), ControlAction.Pad(PadPart.RightStick),
                ControlAction.Pad(PadPart.DPad), ControlAction.Directions(DirectionKeys.Wasd),
                ControlAction.Directions(DirectionKeys.Arrows), ControlAction.Directions(DirectionKeys.Digits),
                ControlAction.Mouse(MousePart.Move), ControlAction.None,
            ],
            editor.Choice.Choices.Select(one => one.Action));
        editor.Choice.Choices[3].Command.Execute(null);

        Assert.True(editor.HasEdge);
        var menu = editor.Edge.Menu[0];
        Assert.Equal((6, true), (menu.Count, menu[0].IsChecked));
        menu[1].Command.Execute(null);
        Assert.Equal(ControlAction.Key(0xe1), panel.Preset.Controls[LeftStick].EdgeAction);
        Assert.True(editor.Edge.Menu[0][1].IsChecked);

        // What no longer fits goes with what the stick sent.
        editor.Sends.Command.Execute(null);
        editor.Choice.Choices[0].Command.Execute(null);
        Assert.Equal((false, ControlAction.None), (editor.HasEdge, panel.Preset.Controls[LeftStick].EdgeAction));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APresetThatComesToSendAGamepadAloneGetsItsMouseBackInTheSameStep(bool byRemoving)
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse);
        var editor = panel.Editor;
        editor.Controls.Change("setup", preset => preset with
        {
            Mouse = preset.Mouse with { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly },
            Controls =
            [
                new(ControlFace.Key, ControlAnchor.BottomMiddle, -100, 100, ControlAction.Key(0x15)),
                new(ControlFace.Blank, ControlAnchor.BottomMiddle, 100, 100, ControlAction.Pad(PadPart.A)),
            ],
        });
        Assert.Equal(MouseMovement.Off, panel.Preset.Mouse.Movement);
        editor.Controls.Choose(0);

        if (byRemoving)
        {
            editor.Remove.Command.Execute(null);
        }
        else
        {
            editor.Sends.Command.Execute(null);
            editor.Choice.Group.Choose(0);
            editor.Choice.Choices[1].Command.Execute(null);
        }

        Assert.Equal(MouseMovement.Direct, panel.Preset.Mouse.Movement);
        editor.Undo.Command.Execute(null);
        Assert.Equal(MouseMovement.Off, panel.Preset.Mouse.Movement);
    }

    [AvaloniaFact]
    public async Task RestoreTakesAllOfAShippedPresetButTheNameAndCanBeUndone()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Change("name", preset => preset with { Name = "Mine", Size = 80 });

        editor.Restore.Single(entry => entry.Text == "Beside the picture").Command.Execute(null);

        Assert.Equal(("Mine", 100, true), (
            panel.Preset.Name, panel.Preset.Size, panel.Preset.Picture.IsBesideControls));
        editor.Undo.Command.Execute(null);
        Assert.Equal((80, false), (panel.Preset.Size, panel.Preset.Picture.IsBesideControls));
    }

    [AvaloniaFact]
    public async Task AControlIsCopiedAndTakenAway()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        Assert.False(editor.Remove.Command.CanExecute(null));
        editor.Controls.Choose(A);

        editor.Duplicate.Command.Execute(null);
        Assert.Equal(16, panel.Preset.Controls.Count);
        editor.Remove.Command.Execute(null);

        Assert.Equal((15, ControlsPage.All), (panel.Preset.Controls.Count, editor.Page));
    }

    [AvaloniaFact]
    public async Task CurveAndDeadZoneShowByNameAndCustomOpensThemWithoutAChange()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(LeftStick);
        Assert.Equal("Linear · dead zone normal", editor.Feel.ButtonText);

        editor.Curve.Choose(4);
        editor.DeadZone.Choose(4);

        Assert.Equal((4, true, 4, true), (
            editor.Curve.Chosen, editor.HasOwnCurve, editor.DeadZone.Chosen, editor.HasOwnDeadZone));
        Assert.False(editor.Undo.Command.CanExecute(null));

        // It stays through a choice of nothing, and ends with another stick.
        editor.Controls.Choose(-1);
        editor.Controls.Choose(LeftStick);
        Assert.True(editor.HasOwnCurve && editor.HasOwnDeadZone);
        editor.Controls.Choose(RightStick);
        Assert.False(editor.HasOwnCurve || editor.HasOwnDeadZone);

        editor.Curve.Choose(2);
        editor.DeadZone.Choose(0);
        Assert.Equal((StickCurve.Fine, StickDeadZone.None), (panel.Preset.RightStick.Curve, editor.StickFeel.DeadZone));
        Assert.Equal(StickCurve.Line, panel.Preset.LeftStick.Curve);
    }

    [AvaloniaFact]
    public async Task TheRowsOfTheDeadZoneChangeIt()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(LeftStick);
        editor.DeadZone.Choose(4);

        editor.Inner.Change(90);
        editor.Outer.Change(10);
        editor.Start.Change(15);

        Assert.Equal(new StickDeadZone(40, 60, 15), panel.Preset.LeftStick.DeadZone);
        Assert.Equal((40, 60, 15), (editor.Inner.Number, editor.Outer.Number, editor.Start.Number));
    }

    [AvaloniaFact]
    public async Task OneDragOfAPointIsOneStep()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(LeftStick);
        editor.MovePoint(0, 0.2, 0.1);
        Assert.Equal(StickCurve.Line, panel.Preset.LeftStick.Curve);
        editor.Curve.Choose(4);

        editor.MovePoint(0, 0.3, 0.2);
        editor.MovePoint(0, 0.95, 0.2);
        editor.EndMove();
        var first = panel.Preset.LeftStick.Curve;
        editor.MovePoint(1, 0.9, 0.9);

        Assert.Equal((57, 20), (first.X1, first.Y1));
        editor.Undo.Command.Execute(null);
        Assert.Equal(first, panel.Preset.LeftStick.Curve);
        editor.Undo.Command.Execute(null);
        Assert.Equal(StickCurve.Line, panel.Preset.LeftStick.Curve);
    }

    [AvaloniaTheory]
    [InlineData(LeftStick, "Double tap presses L3")]
    [InlineData(RightStick, "Double tap presses R3")]
    public async Task TheMiddleAndTheDoubleTapBelongToTheFeelOfTheStick(int stick, string name)
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(stick);

        editor.Middle.Choose(1);
        editor.DoubleTap.Change(false);

        var feel = stick == RightStick ? panel.Preset.RightStick : panel.Preset.LeftStick;
        Assert.Equal((true, false), (feel.FollowsFinger, feel.DoubleTapPresses));
        Assert.Equal((name, false, 1), (editor.DoubleTap.Name, editor.DoubleTap.IsOn, editor.Middle.Chosen));
    }

    [AvaloniaFact]
    public async Task NothingCanBeChangedOnceThePanelIsClosed()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(A);
        var told = 0;
        editor.Duplicate.Command.CanExecuteChanged += (_, _) => told++;

        editor.Done.Command.Execute(null);

        Assert.True(told > 0);
        Assert.False(editor.Duplicate.Command.CanExecute(null));
        Assert.False(editor.Done.Command.CanExecute(null));
        editor.OwnSize.Change(150);
        editor.Press.Choose(1);
        Assert.Equal((100, PressMode.Hold), (panel.Preset.Controls[A].Size, panel.Preset.Controls[A].Press));
    }

    [AvaloniaFact]
    public async Task TheMenuButtonHasAPageOfItsOwnWithoutCopyAndDelete()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;

        editor.Controls.ChooseMenuButton();

        Assert.Equal((ControlsPage.MenuButton, "Paneport menu button"), (editor.Page, editor.Title));
        Assert.Equal(
            ("Size", 70, 150, 100, "100%"),
            (editor.MenuButtonSize.Name, editor.MenuButtonSize.Minimum, editor.MenuButtonSize.Maximum,
                editor.MenuButtonSize.Number, editor.MenuButtonSize.Value));
        Assert.Equal(
            ("Opacity", 30, 100, 100),
            (editor.MenuButtonOpacity.Name, editor.MenuButtonOpacity.Minimum, editor.MenuButtonOpacity.Maximum,
                editor.MenuButtonOpacity.Number));
        Assert.Equal(
            "It makes way for the controls by itself and cannot be deleted.", ControlsEditorViewModel.MenuButtonText);
        Assert.False(editor.Duplicate.Command.CanExecute(null));
        Assert.False(editor.Remove.Command.CanExecute(null));

        editor.MenuButtonSize.Change(400);
        editor.MenuButtonOpacity.Change(0);
        Assert.Equal(new() { Size = 150, Strength = 30 }, panel.Preset.MenuButton);
        editor.Undo.Command.Execute(null);
        Assert.Equal((150, 100), (editor.MenuButtonSize.Number, editor.MenuButtonOpacity.Number));
        Assert.Equal(ControlsPage.MenuButton, editor.Page);

        editor.Controls.Choose(A);
        Assert.Equal(ControlsPage.One, editor.Page);
        editor.Controls.ChooseMenuButton();
        editor.Controls.Choose(-1);
        Assert.Equal(ControlsPage.All, editor.Page);
    }

    // The panel can lie over that button, as it does above a smaller picture, and then no finger finds it.
    [AvaloniaFact]
    public async Task TheFirstPageChoosesTheMenuButtonToo()
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture);
        var editor = panel.Editor;
        Assert.Equal("Menu button", editor.MenuButton.Text);

        editor.MenuButton.Command.Execute(null);

        Assert.Equal((ControlsPage.MenuButton, true), (editor.Page, editor.Controls.IsMenuButtonChosen));
        Assert.False(editor.Undo.Command.CanExecute(null));
    }

    // 16:10 is the shape of a title and none of a preset's.
    [AvaloniaTheory]
    [InlineData(AspectRatio.Screen, false, PictureShape.Ratio16x9)]
    [InlineData(AspectRatio.Ratio4x3, false, PictureShape.Ratio4x3)]
    [InlineData(AspectRatio.Ratio16x10, true, PictureShape.OfTheTitle)]
    public async Task ATitleWhoseShapeNoPresetNamesHasItAsAChoice(AspectRatio title, bool shows, PictureShape shape)
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture, shape: title);
        var editor = panel.Editor;
        editor.Picture.Command.Execute(null);
        Assert.Equal((shows, shape, "16:10"), (editor.HasTitleShape, editor.Shape, editor.TitleShape.Name));

        editor.Shapes[3].Command.Execute(null);
        Assert.Equal((PictureShape.Square, shows), (editor.Shape, editor.TitleShape.Command.CanExecute(null)));
        (shows ? editor.TitleShape : editor.Shapes.Single(choice => choice.Shape == shape)).Command.Execute(null);

        Assert.Equal((shape, PictureShape.OfTheTitle), (editor.Shape, panel.Preset.Picture.Frame!.Shape));
    }

    [AvaloniaFact]
    public async Task AMenuButtonThatWasPutGoesBackToItsUsualPlaceInAStepOfItsOwn()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.ChooseMenuButton();
        Assert.Equal("Put it back", editor.PutMenuButtonBack.Text);
        Assert.False(editor.PutMenuButtonBack.Command.CanExecute(null));

        var (x, y) = (editor.Controls.MenuButton.Center.X, editor.Controls.MenuButton.Center.Y);
        editor.Controls.Began(1, x, y);
        editor.Controls.Moved(1, 437, 200);
        editor.Controls.Ended(1);
        editor.MenuButtonSize.Change(120);
        Assert.True(editor.PutMenuButtonBack.Command.CanExecute(null));
        editor.PutMenuButtonBack.Command.Execute(null);

        Assert.Equal(new() { Size = 120 }, panel.Preset.MenuButton);
        Assert.False(editor.PutMenuButtonBack.Command.CanExecute(null));
        editor.Undo.Command.Execute(null);
        Assert.Equal((120, true), (panel.Preset.MenuButton.Size, panel.Preset.MenuButton.Spot is not null));
    }

    // A page that is about the preset stays when the choice ends, and another choice opens its own page.
    [AvaloniaFact]
    public async Task ThePageOfTheMenuButtonFollowsTheChoice()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Picture.Command.Execute(null);

        editor.Controls.ChooseMenuButton();
        Assert.Equal(ControlsPage.MenuButton, editor.Page);
        Assert.False(editor.Back.Command.CanExecute(null));
        editor.Controls.Choose(-1);

        Assert.Equal(ControlsPage.All, editor.Page);
    }

    [AvaloniaFact]
    public async Task ThePageOfThePictureShowsWhatThePresetHasAndBackLeavesIt()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        Assert.Equal(("Picture", "Full screen"), (editor.Picture.Name, editor.Picture.ButtonText));

        editor.Picture.Command.Execute(null);

        Assert.Equal((ControlsPage.Picture, "Picture", ""), (editor.Page, editor.Title, editor.Detail));
        Assert.Equal(["Full screen", "Beside the picture"], editor.PictureWay.Choices);
        Assert.Equal((0, false, PictureBorder.Graphite), (
            editor.PictureWay.Chosen, editor.IsPictureSmaller, editor.Border));
        Assert.Equal(("Size", 30, 100), (
            editor.PictureSize.Name, editor.PictureSize.Minimum, editor.PictureSize.Maximum));
        Assert.Equal(
            ["Screen", "16:9", "4:3", "1:1", "3:4", "9:16", "Upright"], editor.Shapes.Select(choice => choice.Name));
        Assert.All(editor.Shapes, choice => Assert.False(choice.Command.CanExecute(null)));
        Assert.Equal("Put it in the middle", editor.PutPictureBack.Text);
        Assert.Equal("Border", ControlsEditorViewModel.BorderText);
        Assert.Equal(
            ["Black", "Graphite", "Tomato", "Sea blue", "Matcha"], editor.Borders.Select(choice => choice.Name));
        Assert.Equal(Enum.GetValues<PictureBorder>(), editor.Borders.Select(choice => choice.Border));
        editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.All, editor.Page);
    }

    [AvaloniaFact]
    public async Task ThePageOfThePictureStaysUntilAControlIsChosen()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Controls.Choose(A);
        editor.Picture.Command.Execute(null);

        editor.Controls.Choose(-1);
        Assert.Equal(ControlsPage.Picture, editor.Page);
        editor.Controls.Choose(View);

        Assert.Equal((ControlsPage.One, "View button"), (editor.Page, editor.Title));
    }

    [AvaloniaFact]
    public async Task TheOtherWayBringsTheShippedControlsAlongInOneStep()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        var full = ShippedPresets.Find(ShippedPresets.FullScreen)!.Controls;
        var beside = ShippedPresets.Find(ShippedPresets.BesidePicture)!.Controls;
        editor.Size.Change(90);
        editor.Picture.Command.Execute(null);

        editor.PictureWay.Choose(1);

        Assert.Equal(beside, panel.Preset.Controls);
        Assert.Equal((90, "Full screen", true), (panel.Preset.Size, panel.Preset.Name, editor.IsPictureSmaller));
        Assert.Equal("Beside the picture", editor.Picture.ButtonText);
        editor.PictureWay.Choose(0);
        Assert.Equal(full, panel.Preset.Controls);
        editor.Undo.Command.Execute(null);
        Assert.Equal(beside, panel.Preset.Controls);
        editor.Undo.Command.Execute(null);
        Assert.Equal((false, 90), (panel.Preset.Picture.IsBesideControls, panel.Preset.Size));
        Assert.Equal(full, panel.Preset.Controls);
        Assert.Equal(ControlsPage.Picture, editor.Page);
    }

    [AvaloniaFact]
    public async Task MovedControlsAndAPresetOfKeysChangeTheirPictureAlone()
    {
        foreach (var kind in Enum.GetValues<ControlPresetKind>())
        {
            using var panel = await Panel.OpenAsync(kind);
            var editor = panel.Editor;
            editor.Controls.Choose(0);
            editor.OwnSize.Change(110);
            editor.Controls.Choose(-1);
            var moved = panel.Preset.Controls;

            editor.PictureWay.Choose(1);

            Assert.True(panel.Preset.Picture.IsBesideControls);
            Assert.Equal(moved, panel.Preset.Controls);
        }
    }

    [AvaloniaFact]
    public async Task SlidingTheSizeIsOneStepAndEachColorIsItsOwn()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.PictureWay.Choose(1);

        editor.PictureSize.Change(50);
        editor.PictureSize.Change(200);
        editor.Borders[2].Command.Execute(null);
        editor.Borders[4].Command.Execute(null);

        Assert.Equal((100, "100%", PictureBorder.Green), (
            editor.PictureSize.Number, editor.PictureSize.Value, editor.Border));
        editor.Undo.Command.Execute(null);
        Assert.Equal(PictureBorder.Red, editor.Border);
        editor.Undo.Command.Execute(null);
        Assert.Equal((100, PictureBorder.Graphite), (editor.PictureSize.Number, editor.Border));
        editor.Undo.Command.Execute(null);
        Assert.Equal((81, true, null), (editor.PictureSize.Number, editor.IsPictureSmaller, panel.Preset.Picture.Frame));
    }

    // A tap on the picture opens its page, and its page chooses the picture, so that the fingers find it.
    [AvaloniaFact]
    public async Task ThePictureBesideTheControlsAndItsPageGoTogether()
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture);
        var editor = panel.Editor;

        editor.Controls.Began(1, 437, 240);
        editor.Controls.Ended(1);
        Assert.Equal((ControlsPage.Picture, "Picture", true), (editor.Page, editor.Title, editor.Controls.IsPictureChosen));
        editor.Back.Command.Execute(null);
        Assert.Equal((ControlsPage.All, false), (editor.Page, editor.Controls.IsPictureChosen));

        editor.Picture.Command.Execute(null);
        Assert.Equal((ControlsPage.Picture, true), (editor.Page, editor.Controls.IsPictureChosen));
        editor.Controls.Choose(-1);
        Assert.Equal(ControlsPage.All, editor.Page);

        editor.Picture.Command.Execute(null);
        editor.Controls.Choose(A);
        Assert.Equal(ControlsPage.One, editor.Page);
        editor.Mouse.Command.Execute(null);
        editor.Controls.ChoosePicture();
        Assert.Equal(ControlsPage.Picture, editor.Page);
    }

    [AvaloniaFact]
    public async Task ThePageOfThePictureStaysWhileTheWayChanges()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        editor.Picture.Command.Execute(null);
        Assert.False(editor.Controls.IsPictureChosen);

        editor.PictureWay.Choose(1);
        Assert.Equal((ControlsPage.Picture, true), (editor.Page, editor.Controls.IsPictureChosen));
        editor.PictureWay.Choose(0);
        Assert.Equal((ControlsPage.Picture, false), (editor.Page, editor.Controls.IsPictureChosen));
        editor.Undo.Command.Execute(null);
        Assert.Equal((ControlsPage.Picture, true), (editor.Page, editor.Controls.IsPictureChosen));
    }

    [AvaloniaFact]
    public async Task AShapeIsChosenAndThePictureGoesBackToTheMiddle()
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture);
        var editor = panel.Editor;
        editor.Picture.Command.Execute(null);
        Assert.Equal(PictureShape.Ratio16x9, editor.Shape);
        Assert.False(editor.PutPictureBack.Command.CanExecute(null));

        editor.Shapes[4].Command.Execute(null);
        Assert.Equal((PictureShape.Ratio3x4, 81), (editor.Shape, editor.PictureSize.Number));
        Assert.Equal("The game draws in this shape from its next start", editor.PictureNote);

        editor.Controls.Began(1, 437, 240);
        editor.Controls.Moved(1, 300, 240);
        editor.Controls.Ended(1);
        Assert.True(editor.PutPictureBack.Command.CanExecute(null));
        editor.PutPictureBack.Command.Execute(null);
        Assert.Equal(new(PictureShape.Ratio3x4, 81, 500, 1000), panel.Preset.Picture.Frame);

        editor.Shapes[1].Command.Execute(null);
        Assert.Equal((PictureShape.Ratio16x9, ""), (editor.Shape, editor.PictureNote));
        Assert.Equal(PictureShape.OfTheTitle, panel.Preset.Picture.Frame!.Shape);
    }

    // Beside the controls it began at 16:9, and over the whole screen it is drawn in the screen's shape.
    [AvaloniaFact]
    public async Task TheWholeScreenAfterASmallerPictureIsAnotherShapeAtTheNextStart()
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture);
        var editor = panel.Editor;
        editor.Picture.Command.Execute(null);

        editor.PictureWay.Choose(0);

        Assert.Equal("The game draws in this shape from its next start", editor.PictureNote);
    }

    // The game's monitor was made for the picture of its start.
    [AvaloniaFact]
    public async Task ANoteSaysThatAnotherSizeCountsFromTheNextStart()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;

        editor.PictureSize.Change(80);
        Assert.Equal("", editor.PictureNote);
        editor.PictureWay.Choose(1);
        Assert.Equal("The game draws in this shape from its next start", editor.PictureNote);
        editor.PictureWay.Choose(0);
        Assert.Equal("", editor.PictureNote);
    }

    [AvaloniaFact]
    public async Task ABorderCountsAtOnceAndASizeAtTheNextStart()
    {
        using var panel = await Panel.OpenAsync(preset: ShippedPresets.BesidePicture);
        var editor = panel.Editor;

        editor.Borders[0].Command.Execute(null);
        Assert.Equal("", editor.PictureNote);
        editor.PictureSize.Change(70);
        Assert.Equal("The game draws in the new size from its next start", editor.PictureNote);
        editor.PictureSize.Change(81);
        Assert.Equal("", editor.PictureNote);

        // Its place counts at once too.
        editor.Controls.Began(1, 437, 240);
        editor.Controls.Moved(1, 300, 140);
        editor.Controls.Ended(1);
        Assert.Equal((81, ""), (editor.PictureSize.Number, editor.PictureNote));
    }

    // The switches in the order: staying clicks right, fast goes further, pointer above, wheel follows.
    [AvaloniaTheory]
    [InlineData(MouseMovement.Direct, true, false, true, false, true, true)]
    [InlineData(MouseMovement.Trackpad, true, true, true, true, false, true)]
    [InlineData(MouseMovement.Look, true, true, true, false, false, true)]
    [InlineData(MouseMovement.Off, false, false, false, false, false, true)]
    public async Task TheMousePageHasTheRowsThatFitTheMouse(
        MouseMovement movement, bool clicks, bool speed, bool staying, bool fast, bool above, bool wheel)
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse);
        var editor = panel.Editor;
        editor.Mouse.Command.Execute(null);
        Assert.Equal((ControlsPage.Mouse, "Mouse", false, true), (editor.Page, editor.Title, editor.HasNoMouse, editor.HasMouse));

        editor.Movement.Choose((int)movement);

        Assert.Equal(
            (clicks, speed, staying, fast, above, wheel),
            (editor.HasClicks, editor.HasMouseSpeed, editor.HasLongPressRight, editor.HasFastGoesFurther,
                editor.HasPointerAbove, editor.HasWheelFollows));
        Assert.Equal(movement, panel.Preset.Mouse.Movement);
        Assert.Equal(panel.Preset.Mouse, panel.Reaching);
        editor.Back.Command.Execute(null);
        Assert.Equal(ControlsPage.All, editor.Page);
    }

    [AvaloniaTheory]
    [InlineData(ShippedPresets.Trackpad, MouseMovement.Direct, MouseClicks.Fingers)]
    [InlineData(ShippedPresets.Trackpad, MouseMovement.Look, MouseClicks.ControlsOnly)]
    [InlineData(ShippedPresets.Halves, MouseMovement.Direct, MouseClicks.TapAndHold)]
    [InlineData(ShippedPresets.Shooter, MouseMovement.Direct, MouseClicks.ControlsOnly)]
    [InlineData(ShippedPresets.Shooter, MouseMovement.Trackpad, MouseClicks.ControlsOnly)]
    public async Task AnotherMovementKeepsTheClicksOrTakesItsOwnAndUndoneIsOneStep(
        string preset, MouseMovement movement, MouseClicks clicks)
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse, preset);
        var editor = panel.Editor;
        var before = panel.Preset.Mouse;
        editor.Mouse.Command.Execute(null);

        editor.Movement.Choose((int)movement);

        Assert.Equal((movement, clicks), (panel.Preset.Mouse.Movement, panel.Preset.Mouse.Clicks));
        Assert.Equal(ControlPresetTexts.OfTheClicks(clicks), editor.Clicks.Choices[editor.Clicks.Chosen]);
        editor.Undo.Command.Execute(null);
        Assert.Equal(before, panel.Preset.Mouse);
        Assert.Equal(before, panel.Reaching);
        Assert.False(editor.Undo.Command.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task TheValuesOfTheMouseReachTheInputAtOnce()
    {
        using var panel = await Panel.OpenAsync(ControlPresetKind.KeyboardMouse, ShippedPresets.Trackpad);
        var editor = panel.Editor;
        editor.Mouse.Command.Execute(null);

        editor.MouseSpeed.Change(80);
        editor.FastGoesFurther.Change(false);
        editor.WheelFollows.Change(false);
        editor.Clicks.Choose(0);
        editor.LongPressRight.Change(true);

        var expected = new PresetMouse
        {
            Movement = MouseMovement.Trackpad,
            Clicks = MouseClicks.TapAndHold,
            Speed = 80,
            FastGoesFurther = false,
            WheelFollowsFinger = false,
            LongPressClicksRight = true,
        };
        Assert.Equal(expected, panel.Preset.Mouse);
        Assert.Equal(expected, panel.Reaching);
    }

    [AvaloniaFact]
    public async Task ThePageOfAGamepadHasTheSwitchOfTheMenuAndNothingElseWhileItIsOn()
    {
        using var panel = await Panel.OpenAsync();
        var editor = panel.Editor;
        var before = panel.Preset;
        Assert.Equal("Off", editor.Mouse.ButtonText);
        editor.Mouse.Command.Execute(null);
        Assert.Equal((true, true, false), (editor.HasNoMouse, editor.NoMouse.IsOn, editor.HasMouse));
        Assert.Equal((false, false, false), (editor.HasClicks, editor.HasPointerAbove, editor.HasWheelFollows));

        editor.NoMouse.Change(false);

        Assert.True(editor.HasMouse);
        Assert.Equal(before.Mouse, panel.Reaching);
        Assert.Same(before, panel.Preset);
        Assert.False(editor.Undo.Command.CanExecute(null));
        Assert.Equal(["Point", "Trackpad", "Turn the view"], editor.Movement.Choices);
        editor.Done.Command.Execute(null);
        panel.Overlay.OpenMenuCommand.Execute(null);
        Assert.False(panel.Overlay.Menu.NoMouse().IsOn);

        panel.Overlay.Menu.NoMouse().Change(true);
        panel.Overlay.Menu.Adjust.Command.Execute(null);
        editor.Mouse.Command.Execute(null);
        Assert.Equal((true, false), (editor.NoMouse.IsOn, editor.HasMouse));
        Assert.Equal(MouseMovement.Off, panel.Reaching.Movement);
    }

    private sealed class Panel(GameFixture game, GameOverlayViewModel overlay) : IDisposable
    {
        public ControlsEditorViewModel Editor => overlay.Controls.Editor;

        public GameOverlayViewModel Overlay => overlay;

        // The mouse that the input has.
        public PresetMouse Reaching => game.Input.TouchMouse;

        public ControlPreset Preset => overlay.Controls.Preset;

        public static async Task<Panel> OpenAsync(
            ControlPresetKind kind = ControlPresetKind.Gamepad, string? preset = null, AspectRatio? shape = null)
        {
            var token = TestContext.Current.CancellationToken;
            var game = new GameFixture();
            var id = await game.PlayableAsync();
            await game.Workspace.Device.UpdateAsync(
                id,
                entry => entry! with
                {
                    Graphics = shape is null ? entry.Graphics : new() { AspectRatio = shape },
                    ControlPresets = kind == ControlPresetKind.Gamepad
                        ? new() { Kind = kind, Gamepad = new() { Preset = preset } }
                        : new() { Kind = kind, KeyboardMouse = new() { Preset = preset } },
                },
                token);
            var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
            await game.Controller.LaunchAsync(id, token);

            // From the first picture on, the switch of the touch mouse counts.
            game.ShowPicture();
            overlay.Controls.Editor.Controls.Fit(874, 402, 62, 0, 62, 21);
            overlay.OpenMenuCommand.Execute(null);
            overlay.Menu.Adjust.Command.Execute(null);
            return new Panel(game, overlay);
        }

        public void Dispose()
        {
            overlay.Dispose();
            game.Dispose();
        }
    }
}
