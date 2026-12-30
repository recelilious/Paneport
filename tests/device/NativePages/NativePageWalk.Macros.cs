// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// A macro of the player's own (docs/design/control-presets.md section 17): it is recorded on the app's keyboard,
// changed on its page, and runs in the game by one touch.
internal sealed partial class NativePageWalk
{
    private const int KeyQ = 0x14;

    private async Task MakeAMacroAsync(OverGameView over)
    {
        // In tens of milliseconds.
        const int Pause = 12;
        var editor = over.Model.Controls.Editor;
        var macro = editor.Macro;
        GamePictures.Drag(over, ControlFace.A, 0, 0);
        editor.Sends.Command.Run();
        editor.Choice.Group.Choose(editor.Choice.Group.Choices.Count - 1);
        await UntilAsync(() => ChoicesDiffer(over), "The macros that a button can send");
        editor.Choice.Choices[^1].Command.Run();
        await UntilAsync(() => MacroDiffers(over), "A new macro");

        // Beside a gamepad its parts show first, and the keys come after them.
        PressOn(over, macro.Record);
        editor.Choice.Group.Choose(1);
        await UntilAsync(() => ChoicesDiffer(over), "The keys that are recorded");
        foreach (var usage in (int[])[KeyQ, KeySpace])
        {
            GamePictures.Record(over, usage);
            await Task.Delay(100);
        }

        PressOn(over, editor.Back);
        await UntilAsync(() => MacroDiffers(over, KeyQ, KeySpace), "The recorded steps");
        macro.Steps.First(step => step.Kind == MacroStepKind.Wait).Choose.Execute(null);
        await UntilAsync(
            () => !macro.HasWait ? "the pause is not chosen" : MacroDiffers(over, KeyQ, KeySpace),
            "The pause that is chosen");
        ((MacroPage)over.Panel.Shown).Wait.MoveTo(Pause);
        await UntilAsync(
            () => macro.Wait.Number != Pause ? $"the pause is {macro.Wait.Number}"
                : MacroDiffers(over, KeyQ, KeySpace),
            "The pause that was changed");
        await FillTheMacroAsync(over);
        PressOn(over, editor.Back);
        await UntilAsync(
            () => ActionOf(over, ControlFace.A).Kind != ControlActionKind.Macro ? "the button sends no macro"
                : PageDiffers(over),
            "The button with the macro");
    }

    // A pause that a macro has no time for is not taken, and a long macro shows what its step is changed with.
    private async Task FillTheMacroAsync(OverGameView over)
    {
        const int Longest = 500;
        var editor = over.Model.Controls.Editor;
        var macro = editor.Macro;
        var page = (MacroPage)over.Panel.Shown;
        var before = macro.Steps.Count;
        for (var added = 0; added < 8; added++)
        {
            macro.AddWait.Command.Run();
        }

        page.Wait.MoveTo(Longest);
        macro.AddWait.Command.Run();
        page.Wait.MoveTo(Longest);
        await UntilAsync(
            () => macro.Wait.Number == Longest ? "the macro is longer than it can be"
                : !macro.Length.EndsWith(ControlPresetTexts.MacroIsFull, StringComparison.Ordinal)
                    ? $"it says {macro.Length}"
                : Math.Abs(page.Wait.Slider.Value - MathF.Log(macro.Wait.Number)) > 0.01
                    ? $"the slider is at {page.Wait.Slider.Value}, and the pause is {macro.Wait.Number}"
                : PlaceDiffers(page.Wait),
            "A pause that is too long");
        macro.Steps[^1].Choose.Execute(null);
        await UntilAsync(
            () => !macro.HasKind ? "the last step presses nothing" : PlaceDiffers(page.Kind),
            "The last step of a long macro");

        for (var undone = 0; undone < 20 && macro.Steps.Count > before; undone++)
        {
            editor.Undo.Command.Run();
        }

        await UntilAsync(() => MacroDiffers(over, KeyQ, KeySpace), "The macro as it was");
    }

    // What a step is changed with stands in the part of the list that shows.
    private static string? PlaceDiffers(UIView view)
    {
        var above = view.Superview;
        while (above is not null and not UIScrollView)
        {
            above = above.Superview;
        }

        if (above is not UIScrollView list)
        {
            return "it is in no list";
        }

        var (place, seen) = (list.ConvertRectFromView(view.Bounds, view), list.Bounds);
        return view.Hidden || place.Height < 1 || place.Top < seen.Top - 1 || place.Bottom > seen.Bottom + 1
            ? $"it is at {place} of {seen}"
            : null;
    }

    // One touch on the button presses both keys one after the other, and leaves nothing down.
    private async Task RunTheMacroAsync(OverGameView over)
    {
        var before = Input.Pressed.Count;
        var touches = over.Controls.Touches;
        var place = touches.Places.All[IndexOf(over, ControlFace.A)];
        touches.Began(1, place.X, place.Y);
        touches.Ended(1);
        await UntilAsync(
            () => Input.Pressed.Skip(before).SequenceEqual((uint[])[KeyQ, KeySpace])
                ? HeldDiffer()
                : $"the game got {string.Join(' ', Input.Pressed.Skip(before))}",
            "The keys of the macro in the game");
    }

    // It presses these keys in their order, and every step has a line with its words. How many steps there are is for
    // the clock: on a slow Mac a key that is pressed shortly becomes one that is held.
    private static string? MacroDiffers(OverGameView over, params int[] keys)
    {
        var macro = over.Model.Controls.Editor.Macro;
        var pressed = over.Model.Controls.Editor.Controls.Preset.Macros[^1].Steps
            .Where(step => step.Kind is MacroStepKind.Tap or MacroStepKind.Down)
            .Select(step => step.Action);
        if (over.Panel.Shown is not MacroPage page)
        {
            return $"the panel shows {over.Panel.Shown.GetType().Name}";
        }

        var titles = ButtonsIn(page).Select(button => button.Configuration?.Title).ToList();
        return !pressed.SequenceEqual(keys.Select(ControlAction.Key))
                ? $"it says {string.Join(' ', macro.Steps.Select(step => step.Text))}"
            : macro.Steps.FirstOrDefault(step => !titles.Contains(step.Text)) is { } missing
                ? $"no line says {missing.Text}"
            : page.Play.Window is null || page.Kind.Window is not null && !macro.HasKind && !page.Kind.Hidden
                ? "the ways to run do not show, or a kind that no step has"
            : PageDiffers(over);
    }
}
