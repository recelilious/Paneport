// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The app's own keyboard over the sample game, and what the panel lets a control send. The walk cannot touch, so it
// tells the models of a finger as the views do.
internal sealed partial class NativePageWalk
{
    // By their numbers in USB's list of keys.
    private const int KeyA = 0x04, KeyB = 0x05, KeySpace = 0x2c, KeyLeftShift = 0xe1, KeyNumLock = 0x53, KeyPad7 = 0x5f;

    private SampleInput Input => ((SamplePhone)services.Host).Input!;

    private async Task TypeOnTheKeyboardAsync(RootViewController root, OverGameView over)
    {
        await GamePictures.OpenTheKeyboardAsync(over);
        var (model, view) = (over.Model.Keyboard!, over.Keyboard!);
        await UntilAsync(() => KeyboardDiffers(over), "The app's keyboard");

        // A tap on Shift stays for the next key.
        Press(over, 1, KeyLeftShift);
        await UntilAsync(
            () => HeldDiffer(KeyLeftShift) ?? SaidDiffers(over, KeyLeftShift), "Shift that waits for a key");
        model.Keys.Began(1, KeyOf(over, KeyA));
        await UntilAsync(() => HeldDiffer(KeyLeftShift, KeyA), "A key with Shift");
        model.Keys.Ended(1);
        await UntilAsync(() => HeldDiffer(), "The keyboard without a finger");
        Press(over, 1, KeyLeftShift);
        Press(over, 1, KeyLeftShift);
        await UntilAsync(
            () => HeldDiffer(KeyLeftShift) ?? SaidDiffers(over, KeyLeftShift, KeyboardTexts.Locked),
            "Shift that is locked");
        Press(over, 1, KeyLeftShift);
        await UntilAsync(() => HeldDiffer(), "Shift that is let go");

        model.Turn.Command.Run();
        await UntilAsync(
            () => model.Page != KeyboardPage.More ? "the first page still shows" : KeyboardDiffers(over),
            "The number pad");
        Press(over, 1, KeyPad7);
        await UntilAsync(
            () => Input.Pressed.TakeLast(2).SequenceEqual(new uint[] { KeyNumLock, KeyPad7 })
                ? HeldDiffer()
                : $"the last keys were {string.Join(' ', Input.Pressed.TakeLast(3))}",
            "A digit of the number pad, with NumLock before it");

        model.Move.Command.Run();
        GamePictures.Set(view.Opacity, 40);
        await UntilAsync(
            () => !model.IsAtTheTop ? "it is still below"
                : Math.Abs((double)view.Board.Alpha - 0.4) > 0.01 ? $"the keys are drawn at {view.Board.Alpha}"
                : KeyboardDiffers(over),
            "The keyboard at the top, hardly seen");

        var before = Input.Pressed.Count;
        model.Paste("ba");
        await UntilAsync(
            () => Input.Pressed.Skip(before).SequenceEqual(new uint[] { KeyB, KeyA })
                ? HeldDiffer()
                : "the keys did not come",
            "The pasted text");
        model.Paste("\u00e9");
        await UntilAsync(
            () => over.Model.KeyboardNoticeText.Length == 0 ? "there is no notice" : KeyboardDiffers(over),
            "The notice of a text that cannot be typed");

        // Below again, so that the next pictures of the walk find it where it was.
        model.Move.Command.Run();
        model.Close.Command.Run();
        await UntilAsync(
            () => !view.Hidden ? "the keyboard still shows" : HeldDiffer() ?? GameDiffers(root, over),
            "The game without the keyboard");
    }

    // A button that sends a key of the player's choice, and an empty one, for which the page comes by itself.
    private async Task ChangeWhatAControlSendsAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        GamePictures.Drag(over, ControlFace.A, 0, 0);
        await UntilAsync(() => PageDiffers(over), "The panel for one button");
        editor.Sends.Command.Run();
        await UntilAsync(() => ChoicesDiffer(over), "What a button can send");
        for (var group = 0; group < editor.Choice.Group.Choices.Count; group++)
        {
            editor.Choice.Group.Choose(group);
            await UntilAsync(
                () => editor.Choice.Group.Chosen != group ? "another group shows" : ChoicesDiffer(over),
                $"The choices of group {group + 1}");
        }

        const int Keys = 1;
        editor.Choice.Group.Choose(Keys);
        editor.Choice.Choose(KeyboardLayout.KeysToChoose(KeyboardPage.Main).First(key => key.Usages[0] == KeySpace));
        await UntilAsync(
            () => ActionOf(over, ControlFace.A) != ControlAction.Key(KeySpace) ? "the button does not send it"
                : editor.Page != ControlsPage.One ? $"the panel shows {editor.Page}"
                : PageDiffers(over),
            "The button that sends a key");
        PressOn(over, editor.Undo);
        await UntilAsync(
            () => ActionOf(over, ControlFace.A) != ControlAction.Pad(PadPart.A) ? "it still sends the key" : null,
            "The button that sends itself again");

        GamePictures.Drag(over, ControlFace.LeftStick, 0, 0);
        editor.Sends.Command.Run();
        await UntilAsync(
            () => editor.Choice.HasGroups ? "a stick has groups" : ChoicesDiffer(over), "What a stick can send");
        PressOn(over, editor.Back);
        await UntilAsync(() => PageDiffers(over), "The panel for one stick");
    }

    private static void Press(OverGameView over, long finger, int usage)
    {
        var keys = over.Model.Keyboard!.Keys;
        keys.Began(finger, KeyOf(over, usage));
        keys.Ended(finger);
    }

    // VoiceOver has only this to tell that a key is down.
    private static string? SaidDiffers(OverGameView over, int usage, string? word = null)
    {
        var said = over.Keyboard!.Board.SaidOf(KeyOf(over, usage));
        return said == (true, word) ? null : $"VoiceOver has {said} for a key that is down";
    }

    private static BoardKey KeyOf(OverGameView over, int usage) =>
        over.Keyboard!.Board.Keys.First(key => !key.IsCombination && key.Usages[0] == usage);

    private static ControlAction ActionOf(OverGameView over, ControlFace face) =>
        over.Model.Controls.Preset.Controls[IndexOf(over, face)].Action;

    private static UIPasteControl? PasteOf(UIView view) =>
        view as UIPasteControl ?? view.Subviews.Select(PasteOf).FirstOrDefault(found => found is not null);

    private string? HeldDiffer(params int[] wanted) =>
        Input.Held.Order().SequenceEqual(wanted.Select(usage => (uint)usage).Order())
            ? null
            : $"the game holds {string.Join(' ', Input.Held)}";

    // It stands where its place says, every key can be hit, and the menu's button, the game beside it and the buttons
    // of its bar can be reached.
    private static string? KeyboardDiffers(OverGameView over)
    {
        var (view, button) = (over.Keyboard!, over.Button);
        var place = view.Place;
        if (view.Hidden || view.Window is null)
        {
            return "the keyboard does not show";
        }

        var board = view.Board;
        var missed = board.Keys.FirstOrDefault(key =>
        {
            var middle = new CGPoint(
                (key.X + (key.Width / 2)) * place.UnitWidth, (key.Y + (key.Height / 2)) * place.UnitHeight);
            return !ReferenceEquals(over.HitTest(board.ConvertPointToView(middle, over), null), board);
        });
        var beside = new CGPoint(over.Bounds.GetMidX(), over.Model.Keyboard!.IsAtTheTop
            ? over.Bounds.Height - over.SafeAreaInsets.Bottom - 8
            : place.Whole.Top - 8);
        return !IsAt(view, place.Whole) ? $"the keyboard is at {view.Frame}, and its place is {place.Whole}"
            : !board.Keys.SequenceEqual(over.Model.Keyboard!.Layout) ? "it has the keys of another page"
            : missed is not null ? $"a touch misses the key {missed.Name}"
            : !over.Controls.Hidden ? "the on-screen controls still show"
            : button.Hidden || button.Frame.IntersectsWith(view.Frame) ? $"the menu's button is at {button.Frame}"
            : !ReferenceEquals(over.HitTest(button.Center, null), button) ? "a touch on the menu's button misses it"
            : over.HitTest(beside, null) is not null ? "a touch beside the keyboard does not reach the game"
            : PasteOf(view) is not { } paste ? "no button to paste shows"
            : paste.Bounds.Height < paste.IntrinsicContentSize.Height ? "the button to paste is too low for its word"
            : ButtonsDiffer(view);
    }

    // The page of the panel for what a control sends: the keys, or a button for each choice, all in sight.
    private static string? ChoicesDiffer(OverGameView over)
    {
        var (panel, choice) = (over.Panel, over.Model.Controls.Editor.Choice);
        if (panel.Shown is not ChoicePage page)
        {
            return $"the panel shows {panel.Shown.GetType().Name}";
        }

        var board = page.Board;
        return choice.Keys.Count == 0 && choice.Choices.Count == 0 ? "there is nothing to choose"
            : choice.Keys.Count > 0 != board.Window is not null ? "the keys show where they should not, or do not"
            : choice.Keys.Count > 0 && board.Bounds.Width < 16 * 38 ? $"the keys are {board.Bounds.Width} wide"
            : ButtonsIn(page).Count(button => !button.Hidden) < choice.Choices.Count ? "a choice has no button"
            : PageDiffers(over);
    }
}
