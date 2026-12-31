// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// What lies over a running game, on the app's own screen of a game (docs/design/native-pages.md section 26). What its
// menu and its panel change reaches the input and the controls at once, and the next start of the title finds it.
internal sealed partial class NativePageWalk
{
    // What WCAG asks of a text (1.4.3). The game shines through the glass, so that most titles on it stand out less
    // than black on white.
    private const double LeastContrastOnGlass = 4.5;

    // The sheet with the page of the presets, for which the phones of the walk have room.
    private const int WidthOfThePresets = 680;

    private GameInputRouter Router => (GameInputRouter)services.Games!.Input;

    public async Task RunGameAsync(RootViewController root)
    {
        var phone = (SamplePhone)services.Host;
        phone.Starting = new TaskCompletionSource();
        var over = await GamePictures.StartAsync(services, root);
        await UntilAsync(() => StartDiffers(over), "The start of the game");
        phone.Starting.SetResult();
        await UntilAsync(() => GameDiffers(root, over), "The game");
        await OpenTheMenuAsync(over);
        await ShowTheNumbersAsync(over);
        await TurnTheTouchMouseOnAsync(over);
        await HideTheControlsAsync(over);
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game after a touch beside the menu");
        await AdjustTheControlsAsync(root, over);
        await ChangeThePresetAsync(root, over);
        await CarryAPresetAsync(root, over);
        await ChangeASharedPresetAsync(root, over);
        await TypeOnTheKeyboardAsync(root, over);
        await UseAControllerAsync(root, over);
        await EndTheGameAsync(root, over);
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    private async Task OpenTheMenuAsync(OverGameView over)
    {
        over.Button.PerformPrimaryAction();
        await UntilAsync(() => MenuDiffers(over), "The menu");
    }

    private async Task ShowTheNumbersAsync(OverGameView over)
    {
        Flip(over, over.Model.Menu.Rows.OfType<SwitchRowViewModel>().Last());
        GamePictures.PlayOn(services);
        await UntilAsync(
            () => MenuDiffers(over) ?? NumbersDiffer(over), "The numbers beside the menu");
    }

    // A gamepad alone leaves the touches on the picture without a mouse until the player wants one.
    private async Task TurnTheTouchMouseOnAsync(OverGameView over)
    {
        await UntilAsync(
            () => MouseDiffers(MouseMovement.Off),
            "The touches without a mouse");
        Flip(over, GamePictures.SwitchOf(over.Model.Menu, OverlayTexts.DisableTouchMouse));
        await UntilAsync(
            () => MouseDiffers(MouseMovement.Direct) ?? MenuDiffers(over),
            "The touches with a mouse");
        await LookForItsOwnAsync(
            entry => entry?.ControlPresets?.Gamepad?.TouchMouse == true, "The touch mouse in the title's settings");
    }

    private async Task HideTheControlsAsync(OverGameView over)
    {
        Flip(over, over.Model.Menu.Rows.OfType<SwitchRowViewModel>().First());
        await UntilAsync(
            () => Router.IsOnScreenGamepadVisible || !over.Controls.Hidden || GamePictures.HasDrawnControls(over)
                ? "they still show"
                : MenuDiffers(over),
            "The game without the on-screen controls");
        await LookForItsOwnAsync(
            entry => entry?.Play?.Controls == ControlsMode.TouchOnly, "The hidden controls in the title's settings");
    }

    // The controls come back, and grow and fade as the sliders move. The preset that the app ships stays as it is, so
    // the title gets one of its own.
    private async Task AdjustTheControlsAsync(RootViewController root, OverGameView over)
    {
        const int Size = 130, Opacity = 70;
        await OpenTheMenuAsync(over);
        Flip(over, over.Model.Menu.Rows.OfType<SwitchRowViewModel>().First());
        await UntilAsync(
            () => MouseDiffers(MouseMovement.Direct) ?? MenuDiffers(over),
            "The menu with the on-screen controls");
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game with the on-screen controls");
        await UntilAsync(() => TouchesDiffer(over.Controls), "A finger on each of the on-screen controls");
        await GamePictures.AdjustAsync(over, Size, Opacity);
        await UntilAsync(() => PanelDiffers(over, Size, Opacity), "The panel of the on-screen controls");
        await AdjustOneControlAsync(over);
        await AdjustAStickAsync(over);
        await AddAControlAsync(over);
        await ChangeWhatAControlSendsAsync(over);
        await WriteOnAControlAsync(root, over);
        await MakeThePictureSmallerAsync(root, over);
        await ChangeTheMouseAsync(over);

        // Its keys take the switch of the touch mouse away, which the page of the mouse needs.
        await MakeAMacroAsync(over);
        await TryTheControlsAsync(over);
        PressOn(over, over.Model.Controls.Editor.Done);
        await UntilAsync(
            () => !over.Panel.Hidden ? "the panel still shows" : GameDiffers(root, over), "The game after the panel");
        await RunTheMacroAsync(over);
        await LookForItsOwnAsync(
            entry => entry?.ControlPresets?.Gamepad?.Preset is { } preset && !ShippedPresets.Names.Contains(preset),
            "The preset of the title's own");
    }

    // View and Menu held together open the menu and close it, which a player with a controller alone needs. A preset
    // that is chosen in that menu counts for the controller: its button holds a key of the game.
    private async Task UseAControllerAsync(RootViewController root, OverGameView over)
    {
        var controls = over.Model.Menu.Rows.OfType<SwitchRowViewModel>().First();
        var pad = new object();
        Router.Connected(pad);
        Router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));
        await UntilAsync(
            () => MenuDiffers(over) ?? (controls.CanChange || SwitchOf(over, controls).Enabled
                ? "the switch of the controls can be moved"
                : null),
            "The menu that a controller opened");
        Router.Update(pad, PadState.Neutral);
        Router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));
        await UntilAsync(() => GameDiffers(root, over), "The game after the controller closed the menu");
        Router.Update(pad, PadState.Neutral);
        await OpenTheMenuAsync(over);
        await ChooseInTheMenuAsync(over, ShippedPresets.Find(ShippedPresets.ToKeyboardMouse)!.Name, () => null);
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game with a controller that sends keys");
        Router.Update(pad, new PadState(PadButtons.A));
        await UntilAsync(() => HeldDiffer(KeySpace), "The key that the controller holds");
        Router.Disconnected(pad);
        await UntilAsync(() => HeldDiffer() ?? GameDiffers(root, over), "The game after the controller has gone");
    }

    // With the app's keyboard open, which the question closes for good.
    private async Task EndTheGameAsync(RootViewController root, OverGameView over)
    {
        await GamePictures.OpenTheKeyboardAsync(over);
        over.Button.PerformPrimaryAction();
        await UntilAsync(
            () => over.Menu.Hidden ? "the menu does not show"
                : !GamePictures.HasKeyboard(over) ? "the keyboard is gone"
                : ButtonsIn(over.Menu).Any(button => button.Configuration?.Title == OverlayTexts.CloseKeyboard) ? null
                : "its button does not say that it hides the keyboard",
            "The menu above the keyboard");
        foreach (var yes in (bool[])[false, true])
        {
            ButtonOf(over, over.Model.Menu.End).PerformPrimaryAction();
            await UntilAsync(
                () => root.PresentedViewController is not UIAlertController { ViewIfLoaded.Window: not null } alert
                    ? "no question shows"
                    : alert.GetTransitionCoordinator() is not null ? "the question still comes"
                    : QuestionDiffers(alert, over.Model.Menu.Question),
                $"The question whose answer is {(yes ? "yes" : "no")}");
            root.PresentedViewController?.DismissViewController(true, () => over.Menu.Answer(yes));
            if (!yes)
            {
                await UntilAsync(
                    () => root.PresentedViewController is not null ? "it still shows"
                        : Launches.Phase != GameLaunchPhase.Running ? $"the launch is at {Launches.Phase}"
                        : MenuDiffers(over),
                    "The menu after \"no\"");

                await UntilAsync(
                    () => GamePictures.HasKeyboard(over) ? "the keyboard is back" : MenuDiffers(over),
                    "The menu without the keyboard");
            }
        }

        await UntilAsync(
            () => over.Window is not null || !root.GameView.Hidden ? "the game still shows" : EndDiffers(),
            "The page after the game that the player ended");
    }

    // Its text needs two lines at the most, and there is no menu yet.
    private static string? StartDiffers(OverGameView over)
    {
        var text = over.Model.StatusText;
        var label = LabelsIn(over).FirstOrDefault(label => label.Text == text);
        return text.Length == 0 || label is null ? $"the text is \"{text}\""
            : !over.Button.Hidden ? "the button of the menu shows"
            : label.Bounds.Height > 3 * label.Font.LineHeight ? $"the text is squeezed into {label.Bounds.Size}"
            : null;
    }

    // A finger takes A along, which shows where it stood, and undo brings it back.
    private async Task AdjustOneControlAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        ControlPlace placeOf() => over.Controls.Touches.Places.All[IndexOf(over, ControlFace.A)];
        var before = placeOf();
        GamePictures.Drag(over, ControlFace.A, across: -70, down: -60);
        await UntilAsync(
            () => editor.Page != ControlsPage.One ? $"the panel shows {editor.Page}"
                : Math.Abs(before.X - 70 - placeOf().X) > 6 || Math.Abs(before.Y - 60 - placeOf().Y) > 6
                    ? $"it went from {before} to {placeOf()}"
                : PageDiffers(over),
            "The control that a finger moved");
        GamePictures.Set(((OneControlPage)over.Panel.Shown).Size, 150);
        await UntilAsync(
            () => Math.Abs((placeOf().Width / before.Width) - 1.5) > 0.01 ? $"it is {placeOf().Width} wide"
                : PageDiffers(over),
            "The larger control");
        PressOn(over, editor.Undo);
        PressOn(over, editor.Undo);
        await UntilAsync(
            () => placeOf() != before ? $"it stands at {placeOf()} and not at {before}" : PageDiffers(over),
            "The control after both steps back");

        // To the middle at the top, where the panel stands.
        GamePictures.Drag(over, ControlFace.A, ((double)over.Bounds.Width / 2) - before.X, 60 - before.Y);
        await UntilAsync(
            () => over.Panel.Frame.Contains(new CGPoint(placeOf().X, placeOf().Y)) ? "the panel covers it"
                : PageDiffers(over),
            "The panel beside the control");
        PressOn(over, editor.Undo);
    }

    private async Task AdjustAStickAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        GamePictures.Drag(over, ControlFace.LeftStick, 0, 0);
        editor.Feel.Command.Run();
        editor.Curve.Choose(2);
        await UntilAsync(
            () => editor.Page != ControlsPage.Stick ? $"the panel shows {editor.Page}"
                : over.Model.Controls.Preset.LeftStick.Curve != StickCurve.Fine ? "the curve is not the fine one"
                : PageDiffers(over),
            "The feel of a stick");
        editor.DeadZone.Choose(4);
        await UntilAsync(() => PageDiffers(over), "The dead zone of the player's own");
        PressOn(over, editor.Back);
        await UntilAsync(
            () => editor.Page != ControlsPage.One ? $"the panel shows {editor.Page}" : PageDiffers(over),
            "The stick after the way back");
    }

    // One more of a kind, which goes again.
    private async Task AddAControlAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        var before = over.Model.Controls.Preset.Controls.Count;
        editor.Controls.Choose(-1);
        await UntilAsync(() => PageDiffers(over), "The panel for all controls");
        PressOn(over, editor.Add);
        await UntilAsync(
            () => editor.Page != ControlsPage.Add ? $"the panel shows {editor.Page}" : PageDiffers(over),
            "The controls that can be added");
        editor.Faces[0].Command.Run();
        await UntilAsync(
            () => over.Model.Controls.Preset.Controls.Count != before + 1 ? "it is not there"
                : over.Controls.Touches.Places.All.Count != before + 1 ? "the screen does not show it"
                : PageDiffers(over),
            "The added control");
        PressOn(over, editor.Remove);
        await UntilAsync(
            () => over.Model.Controls.Preset.Controls.Count != before ? "it is still there" : PageDiffers(over),
            "The controls without it");
    }

    // A word of the player's own, which iOS's alert asks for over the game.
    private async Task WriteOnAControlAsync(RootViewController root, OverGameView over)
    {
        const string Word = "Jump";
        var editor = over.Model.Controls.Editor;
        GamePictures.Drag(over, ControlFace.A, 0, 0);
        editor.Word.Command.Run();
        await UntilAsync(
            () => root.PresentedViewController is not UIAlertController { ViewIfLoaded.Window: not null } alert
                ? "no question shows"
                : alert.GetTransitionCoordinator() is not null ? "the question still comes"
                : alert.Title != editor.Word.Name ? $"it asks for {alert.Title}"
                : null,
            "The question for the word on a control");
        root.PresentedViewController?.DismissViewController(true, () => over.Panel.AnswerWord(Word));
        await UntilAsync(
            () => root.PresentedViewController is not null ? "the question still shows"
                : editor.Title != Word ? $"the control is called {editor.Title}"
                : editor.Word.ButtonText != Word ? $"its word is {editor.Word.ButtonText}"
                : PageDiffers(over),
            "The control with the player's word");
        PressOn(over, editor.Undo);
    }

    // The picture makes room for the controls, and the menu's button goes above it. Then it has the screen again.
    private async Task MakeThePictureSmallerAsync(RootViewController root, OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        var view = root.GameView;
        var (whole, size) = (view.Bounds, view.MetalLayer.Bounds.Size);
        string? layerDiffers(CGRect frame) =>
            !GameView.SameFrame(view.MetalLayer.Frame, frame, view.ContentScaleFactor)
                ? $"the picture is at {view.MetalLayer.Frame}"
                : view.MetalLayer.Bounds.Size != size ? $"its layer is {view.MetalLayer.Bounds.Size} large"
                : PageDiffers(over);
        editor.Controls.Choose(-1);
        editor.Picture.Command.Run();
        editor.PictureWay.Choose(1);
        await UntilAsync(
            () => editor.Page != ControlsPage.Picture ? $"the panel shows {editor.Page}"
                : view.PictureFrame.Width > whole.Width * 0.7f ? $"it is {view.PictureFrame.Width} wide"
                : NearlySame(over.Panel.Center.X, view.PictureFrame.GetMidX()) ? "the panel covers its middle"
                : layerDiffers(view.PictureFrame),
            "The smaller picture");
        await UntilAsync(
            () => !NearlySame(over.Button.Center.X, over.SafeAreaLayoutGuide.LayoutFrame.GetMidX())
                    ? "it is not in the middle"
                : IsAt(over.Button, PlaceOfTheButton(over)) ? null
                : $"the button of the menu is at {over.Button.Frame}",
            "The button of the menu above the picture");
        await GiveThePictureAShapeAsync(root, over, () => layerDiffers(view.PictureFrame));
        editor.PictureWay.Choose(0);
        await UntilAsync(
            () => layerDiffers(whole),
            "The picture on the whole screen");
        PressOn(over, editor.Back);
        await UntilAsync(
            () => editor.Page != ControlsPage.All ? $"the panel shows {editor.Page}" : PageDiffers(over),
            "The panel after the way back from the picture");
        await PutAControlUnderTheButtonAsync(over);
        await MoveTheButtonAsync(over);
    }

    // As large as the screen has room, then square, then somewhere else, and back in the middle. The game goes on with
    // the monitor that it began with, so its picture is never stretched and stands inside of its room.
    private async Task GiveThePictureAShapeAsync(RootViewController root, OverGameView over, Func<string?> layerDiffers)
    {
        var editor = over.Model.Controls.Editor;
        var (view, page) = (root.GameView, (PicturePage)over.Panel.Shown);
        var whole = view.Bounds;
        static double shapeOf(CGRect frame) => (double)(frame.Width / frame.Height);
        string? pictureDiffers() =>
            Math.Abs(shapeOf(view.PictureFrame) - shapeOf(whole)) > 0.02
                ? $"the picture is stretched to {view.PictureFrame}"
                : !view.RoomFrame.Inset(-1, -1).Contains(view.PictureFrame)
                    ? $"the picture is at {view.PictureFrame}, and its room at {view.RoomFrame}"
                : layerDiffers();
        GamePictures.Set(page.Size, 100);
        await UntilAsync(
            () => !NearlySame(view.RoomFrame.Height, whole.Height) ? $"its room is {view.RoomFrame}" : pictureDiffers(),
            "The largest picture beside the controls");
        page.ButtonOf(PictureShape.Square).PerformPrimaryAction();
        await UntilAsync(
            () => !NearlySame(view.RoomFrame.Width, view.RoomFrame.Height) ? $"its room is {view.RoomFrame}"
                : editor.PictureNote.Length == 0 ? "nothing says when the game takes the shape"
                : pictureDiffers(),
            "The square picture");
        GamePictures.Set(page.Size, 60);
        await UntilAsync(
            () => !NearlySame(view.RoomFrame.Width, whole.Height * 0.6f) ? $"its room is {view.RoomFrame}"
                : pictureDiffers(),
            "The smaller square picture");
        var before = view.RoomFrame;
        GamePictures.DragFrom(over, before.GetMidX(), before.GetMidY(), across: -80, down: -30);
        await UntilAsync(
            () => editor.Page != ControlsPage.Picture ? $"the panel shows {editor.Page}"
                : !NearlySame(view.RoomFrame.X, before.X - 80) || !NearlySame(view.RoomFrame.Y, before.Y - 30)
                    ? $"its room was {before} and is {view.RoomFrame}"
                : pictureDiffers(),
            "The picture at another place");
        page.PutBack.PerformPrimaryAction();
        await UntilAsync(
            () => view.RoomFrame != before ? $"its room was {before} and is {view.RoomFrame}" : pictureDiffers(),
            "The picture in the middle again");
    }

    // The button of the menu is chosen like a control while the controls are adjusted, and opens nothing then.
    private async Task MoveTheButtonAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        var at = over.Button.Frame;
        GamePictures.DragFrom(over, at.GetMidX(), at.GetMidY(), across: 0, down: 0);
        await UntilAsync(
            () => over.Panel.Shown is not MenuButtonPage { Window: not null } ? $"the panel shows {editor.Page}"
                : over.Button.UserInteractionEnabled ? "the button would open the menu"
                : PageDiffers(over),
            "The page of the menu's button");
        var page = (MenuButtonPage)over.Panel.Shown;
        GamePictures.Set(page.Size, 150);
        GamePictures.Set(page.Opacity, 30);
        await UntilAsync(
            () => !IsAt(over.Button, PlaceOfTheButton(over)) ? $"the button is at {over.Button.Frame}"
                : !NearlySame(over.Button.Frame.Width, 72) ? $"it is {over.Button.Frame.Width} wide"
                : Math.Abs((double)over.Button.Alpha - 0.3) > 0.01 ? $"it is drawn with {over.Button.Alpha}"
                : null,
            "The larger and fainter button of the menu");
        GamePictures.DragFrom(
            over, over.Button.Center.X, over.Button.Center.Y, across: -260, down: 160);
        await UntilAsync(
            () => !IsAt(over.Button, PlaceOfTheButton(over)) || over.Button.Frame.Y < at.Y + 100
                ? $"the button is at {over.Button.Frame}"
                : PageDiffers(over),
            "The button of the menu at another place");
        page.PutBack.PerformPrimaryAction();
        await UntilAsync(
            () => !IsAt(over.Button, PlaceOfTheButton(over)) || over.Button.Frame.Y > at.Y
                ? $"the button is at {over.Button.Frame}"
                : null,
            "The button of the menu where it usually stands");

        // Its size, its strength, its place and the way back.
        for (var step = 0; step < 4; step++)
        {
            PressOn(over, editor.Undo);
        }

        editor.Controls.Choose(-1);
        await UntilAsync(
            () => over.Button.Frame != at ? $"the button was at {at} and is at {over.Button.Frame}"
                : over.Button.Alpha != 1 ? $"it is drawn with {over.Button.Alpha}"
                : editor.Page != ControlsPage.All ? $"the panel shows {editor.Page}"
                : PageDiffers(over),
            "The button of the menu as it was");
    }

    // The button of the menu gives way to a control that is moved to where it stands.
    private async Task PutAControlUnderTheButtonAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        var at = PlaceOfTheButton(over);
        var control = over.Controls.Touches.Places.All[IndexOf(over, ControlFace.A)];
        GamePictures.Drag(
            over, ControlFace.A, ((at.Left + at.Right) / 2) - control.X, ((at.Top + at.Bottom) / 2) - control.Y);
        await UntilAsync(
            () => PlaceOfTheButton(over) == at ? "its place is still under the control"
                : !IsAt(over.Button, PlaceOfTheButton(over)) ? $"the button of the menu is at {over.Button.Frame}"
                : null,
            "The button of the menu beside a control that took its place");
        PressOn(over, editor.Undo);
        editor.Controls.Choose(-1);
        await UntilAsync(
            () => editor.Page != ControlsPage.All ? $"the panel shows {editor.Page}"
                : !IsAt(over.Button, at) ? $"the button of the menu is at {over.Button.Frame}"
                : PageDiffers(over),
            "The button of the menu at its own place again");
    }

    // Where the rule puts the button of the menu among the controls that show now.
    private static PadRect PlaceOfTheButton(OverGameView over)
    {
        var controls = over.Model.Controls;
        return MenuButtonPlaces.Of(
            controls.Editor.Controls.Places, controls.AreShown, controls.Picture.IsBesideControls);
    }

    // What a finger on the picture does reaches the input at once. The ways to click go by the movement, and the switch
    // takes the rest of the page away and gives it back.
    private async Task ChangeTheMouseAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        editor.Mouse.Command.Run();
        await UntilAsync(
            () => editor.Page != ControlsPage.Mouse ? $"the panel shows {editor.Page}" : PageDiffers(over),
            "The page for the mouse");
        foreach (var (at, movement) in new[]
        {
            (2, MouseMovement.Look), (0, MouseMovement.Direct), (1, MouseMovement.Trackpad),
        })
        {
            Choose(((MousePage)over.Panel.Shown).Movement, at);
            await UntilAsync(() => MouseDiffers(movement) ?? PageDiffers(over), $"The mouse that is {movement}");
        }

        GamePictures.Set(((MousePage)over.Panel.Shown).Speed, 80);
        Choose(((MousePage)over.Panel.Shown).Clicks, 2);
        await UntilAsync(
            () => Router.TouchMouse is not { Speed: 80, Clicks: MouseClicks.Halves }
                ? $"the input has {Router.TouchMouse}"
                : PageDiffers(over),
            "The speed and the way to click");
        foreach (var disabled in (bool[])[true, false])
        {
            var control = AllIn<UISwitch>(over.Panel)
                .First(control => control.AccessibilityLabel == editor.NoMouse.Name);
            control.SetState(disabled, false);
            control.SendActionForControlEvents(UIControlEvent.ValueChanged);
            await UntilAsync(
                () => MouseDiffers(disabled ? MouseMovement.Off : MouseMovement.Trackpad) ?? PageDiffers(over),
                $"The page {(disabled ? "without" : "with")} the mouse");
        }

        PressOn(over, editor.Back);
        await UntilAsync(
            () => editor.Page != ControlsPage.All ? $"the panel shows {editor.Page}" : PageDiffers(over),
            "The panel after the way back from the mouse");
    }

    private string? MouseDiffers(MouseMovement movement) =>
        Router.TouchMouse.Movement == movement ? null : $"the input has {Router.TouchMouse}";

    private static void Choose(ChoiceView view, int at)
    {
        var segments = AllIn<UISegmentedControl>(view).Single();
        segments.SelectedSegment = at;
        segments.SendActionForControlEvents(UIControlEvent.ValueChanged);
    }

    // The game gets the touches while the player tries, and the panel comes back with its steps.
    private async Task TryTheControlsAsync(OverGameView over)
    {
        var editor = over.Model.Controls.Editor;
        PressOn(over, editor.Try);
        await UntilAsync(
            () => !over.Panel.Hidden || !over.Adjusting.Hidden ? "the panel still shows"
                : over.Continue.Hidden || !over.Button.Hidden ? "there is no way back to the panel"
                : Router.IsBlocked ? "the input is held back"
                : over.HitTest(over.Continue.Center, null) is { } hit && hit.IsDescendantOfView(over.Continue) ? null
                : "a touch on the way back misses it",
            "The trial of the controls");
        over.Continue.PerformPrimaryAction();
        await UntilAsync(
            () => over.Panel.Hidden || !over.Continue.Hidden ? "the panel does not show"
                : !editor.Undo.Command.CanExecute(null) ? "the steps are gone"
                : PageDiffers(over),
            "The panel after the trial");
    }

    // Every text of the page can be read and reached. A wide page needs nothing on the screen, so it stands in the
    // middle.
    private static string? PageDiffers(OverGameView over)
    {
        var (panel, page) = (over.Panel, over.Panel.Shown);
        var middle = over.SafeAreaLayoutGuide.LayoutFrame.GetMidX();
        return panel.Hidden || page.Window is null ? "the page does not show"
            : panel.Frame.Bottom > over.Bounds.Height || panel.Frame.Y < 0 ? $"the panel is at {panel.Frame}"
            : Math.Abs((double)panel.Frame.Width - page.Width) > 1
                ? $"the panel is {panel.Frame.Width} wide and not {page.Width}"
            : !panel.LeavesTheChosenInSight && Math.Abs((double)(panel.Center.X - middle)) > 1
                ? $"the middle of the panel is at {panel.Center.X} and not at {middle}"
            : ButtonsDiffer(panel) ?? OutOfReach(over, LabelsBesideChoices(panel));
    }

    // The parts of iOS's segments are its own.
    private static IEnumerable<UILabel> LabelsBesideChoices(UIView view) =>
        view.Hidden || view is UISegmentedControl ? []
        : view is UILabel label ? [label]
        : view.Subviews.SelectMany(LabelsBesideChoices);

    private static int IndexOf(OverGameView over, ControlFace face) =>
        over.Controls.Touches.Places.Preset.Controls.ToList().FindIndex(control => control.Face == face);

    // A button of the panel, by its words or, for a sign, by what VoiceOver says.
    private static void PressOn(OverGameView over, ShelfMenuItem item) => ButtonsIn(over.Panel)
        .First(button => button.Configuration?.Title == item.Text || button.AccessibilityLabel == item.Text)
        .PerformPrimaryAction();

    // The pages are gone, the button stands where the on-screen controls leave room for it, and every other touch
    // goes to them or to the game.
    private string? GameDiffers(RootViewController root, OverGameView over)
    {
        var (view, button) = (root.View!, over.Button);
        var wanted = PlaceOfTheButton(over);
        return controller.ViewIfLoaded?.Window is not null ? "the pages still show"
            : root.GameView.Hidden || over.Frame != view.Bounds ? "the screen of the game does not fill the phone"
            : button.Hidden || !over.Beside.Hidden || !over.Menu.Hidden ? "the menu shows, or its button does not"
            : !IsAt(button, wanted) ? $"the button is at {button.Frame}, and its place is {wanted}"
            : over.HitTest(over.Center, null) is not null ? "a touch in the middle does not reach the game"
            : !ReferenceEquals(over.HitTest(button.Center, null), button) ? "a touch on the button misses it"
            : Router.IsBlocked ? "the input is held back"
            : over.Controls.Hidden == Router.IsOnScreenGamepadVisible
                || GamePictures.HasDrawnControls(over) == over.Controls.Hidden
                ? $"the on-screen controls {(over.Controls.Hidden ? "still show" : "do not show")}"
            : over.Controls.Hidden ? null
            : TextsDiffer(over) ?? over.Controls.Touches.Places.All
                .Where(place => !ReferenceEquals(over.HitTest(new CGPoint(place.X, place.Y), null), over.Controls))
                .Select(place => $"a touch at {place.X}, {place.Y} misses its control")
                .FirstOrDefault();
    }

    // The numbers and the notices stand on no control and not on the button of the menu.
    private static string? TextsDiffer(OverGameView over) => over.Texts.Hidden ? null
        : over.Texts.Frame.IntersectsWith(over.Button.Frame)
            ? $"the texts at {over.Texts.Frame} lie on the button of the menu at {over.Button.Frame}"
        : over.Controls.Touches.Places.All
            .Where(place => over.Texts.Frame.IntersectsWith(new CGRect(
                place.X - (place.Width / 2), place.Y - (place.Height / 2), place.Width, place.Height)))
            .Select(place => $"the texts at {over.Texts.Frame} lie on the control at {place.X}, {place.Y}")
            .FirstOrDefault();

    // The view passes a finger on a control on, its end above all: a control that stayed held would stay down in the
    // game. iOS hands out its touches itself, so the walk makes one of its own.
    private static string? TouchesDiffer(GameControlsView view)
    {
        var touches = view.Touches;
        for (var at = 0; at < touches.Places.All.Count; at++)
        {
            var (control, place) = (touches.Places.Preset.Controls[at], touches.Places.All[at]);
            if (control.Action.Kind == ControlActionKind.App)
            {
                continue;
            }

            var isStick = control.Face is ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick;
            foreach (var isCancelled in (bool[])[false, true])
            {
                using var finger = new Finger { Place = new CGPoint(place.X, place.Y) };
                using var set = new NSSet(finger);
                view.TouchesBegan(set, null);
                var isHeld = touches.ShownBy(at).IsHeld;
                finger.Place = new CGPoint(place.X + 20, place.Y);
                view.TouchesMoved(set, null);
                var push = touches.ShownBy(at).PushX;
                if (isCancelled)
                {
                    view.TouchesCancelled(set, null);
                }
                else
                {
                    view.TouchesEnded(set, null);
                }

                if (!isHeld)
                {
                    return $"a finger does not hold the {control.Face}";
                }

                if (isStick && !(push > 0))
                {
                    return $"a finger does not push the {control.Face}";
                }

                if (touches.ShownBy(at).IsHeld)
                {
                    return $"the {control.Face} stays held after {(isCancelled ? "a cancelled" : "an ended")} touch";
                }
            }
        }

        return null;
    }

    // It leaves the lower part of the screen free, and the controls have changed already.
    private string? PanelDiffers(OverGameView over, int size, int opacity)
    {
        var (panel, editor) = (over.Panel, over.Model.Controls.Editor);
        var preset = over.Controls.Touches.Places.Preset;
        return panel.Hidden || !over.Menu.Hidden || !Router.IsBlocked ? "the panel does not show"
            : over.Button.Hidden || over.Button.UserInteractionEnabled ? "the button of the menu cannot be moved"
            : panel.Frame.Bottom > over.Bounds.Height * 0.9f ? $"it is at {panel.Frame}"
            : (preset.Size, preset.Strength) != (size, opacity)
                ? $"the controls have {preset.Size} and {preset.Strength}"
            : TextsDiffer(
                panel,
                [editor.Title, editor.Detail, editor.Try.Text, editor.Done.Text, editor.Size.Name, editor.Size.Value,
                    editor.Opacity.Name, editor.Opacity.Value, editor.Add.Text, editor.Mirror.Text,
                    ControlsEditorViewModel.RestoreText])
                ?? PageDiffers(over);
    }

    // It hangs from the place of its button and covers the controls behind it up to their edge, all of it can be
    // reached, and no touch beside it reaches the game.
    private string? MenuDiffers(OverGameView over)
    {
        var (menu, model, button) = (over.Menu, over.Model.Menu, over.Button);
        if (menu.Hidden || !button.Hidden || over.Beside.Hidden || !Router.IsBlocked)
        {
            return "the menu does not show";
        }

        var switches = model.Rows.OfType<SwitchRowViewModel>();
        var wrong = switches.FirstOrDefault(row => SwitchOf(over, row).On != row.IsOn);
        var rows = AllIn<GameMenuRow>(menu).ToList();
        string[] texts =
        [
            model.Resume.Text, model.End.Text, model.Note, model.CanAdjust ? model.Adjust.ButtonText : string.Empty,
            model.Keys!.ButtonText, .. model.Rows.SelectMany(TextsOf),
        ];
        return IsElsewhere(over) is { } elsewhere ? elsewhere
            : !ReferenceEquals(over.HitTest(new CGPoint(30, 200), null), over.Beside)
                ? "a touch beside the menu goes through"
            : rows.Count != model.Rows.Count ? $"it has {rows.Count} rows"
            : wrong is not null ? $"the switch of \"{wrong.Name}\" is wrong"
            : AllIn<UISegmentedControl>(menu).SingleOrDefault()?.SelectedSegment
                != model.Rows.OfType<ChoiceRowViewModel>().SingleOrDefault()?.Chosen
                ? "another way of the touches shows"
            : TextsDiffer(menu, texts)
                ?? ButtonsDiffer(menu)
                ?? OutOfReach(over, rows.SelectMany(row => LabelsIn(row.ArrangedSubviews[0])))
                ?? TitlesAreFaint(menu, LeastContrastOnGlass);
    }

    // The page of the presets is a wider sheet, which leaves the texts beside it no room. Each preset has a card with
    // its picture, and the one in use alone has the ring, which VoiceOver hears as selected.
    private string? PresetsDiffer(OverGameView over)
    {
        var (menu, model, button) = (over.Menu, over.Model.Menu, over.Button);
        var page = menu.Presets;
        if (menu.Hidden || model.Page != GameMenuPage.Presets || page.Window is null || !button.Hidden
            || over.Beside.Hidden || !Router.IsBlocked)
        {
            return "the page of the presets does not show";
        }

        var rows = model.PresetGroups.SelectMany(group => group.Rows).OfType<PresetRowViewModel>().ToList();
        var cards = page.Cards.ToList();
        var chosen = cards.Where(card => card.Row.IsChosen).ToList();
        var ringed = cards.Where(card => card.Button.Configuration?.Background.StrokeWidth > 0);
        var selected = cards.Where(
            card => card.Button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Selected));
        var places = cards.Select(card => card.ConvertRectToView(card.Bounds, page)).ToList();
        string[] texts =
        [
            model.PresetsTitle, model.Resume.Text, model.CanAdjust ? model.AdjustThis.Text : string.Empty, model.Note,
            .. model.PresetGroups.SelectMany(group => (string[])[group.Header, group.Footer]),
            .. rows.SelectMany(row => (string[])[row.Name, row.Said.Length > 0 ? row.Said : row.Detail]),
        ];
        return IsElsewhere(over) is { } elsewhere ? elsewhere
            : !NearlySame(menu.Frame.Width, WidthOfThePresets) ? $"the sheet is {menu.Frame.Width} wide"
            : !over.Texts.Hidden ? "the texts still show"
            : PasteOf(page) is not { } paste || paste.Bounds.Height < Smallest ? "no button to paste shows"
            : cards.FirstOrDefault(card => card.More.Hidden || card.More.Menu is null) is { } bare
                ? $"{bare.Row.Name} has no menu"
            : cards.Count != rows.Count || !rows.All(row => cards.Any(card => ReferenceEquals(card.Row, row)))
                ? $"it has {cards.Count} cards for {rows.Count} presets"
            : chosen.Count != 1 ? $"{chosen.Count} presets are in use"
            : !ringed.SequenceEqual(chosen) ? "the ring is around another card"
            : !selected.SequenceEqual(chosen) ? "VoiceOver hears another card as selected"
            : cards.FirstOrDefault(card => card.Picture is null) is { } blank ? $"{blank.Row.Name} has no picture"
            : places.Where((place, at) => places.Skip(at + 1).Any(other => other.IntersectsWith(place))).Any()
                ? "one card lies on another"
            : TextsDiffer(menu, texts)
                ?? ButtonsDiffer(menu)
                ?? OutOfReach(over, LabelsIn(page))
                ?? TitlesAreFaint(menu, LeastContrastOnGlass);
    }

    // The sheet of the menu hangs from the upper edge, whatever its button's own place is.
    private static string? IsElsewhere(OverGameView over)
    {
        var (sheet, safe) = (over.Menu.Frame, over.SafeAreaLayoutGuide.LayoutFrame);
        var right = over.Bounds.Width - (nfloat)OverGamePlaces.RightOfTheMenu((double)over.SafeAreaInsets.Right);
        return !NearlySame(sheet.Right, right) || !NearlySame(sheet.Top, safe.Top + 8)
            || !safe.Inset(-1, -1).Contains(sheet)
                ? $"the sheet is at {sheet}, and should end at {right}, 8 points below the edge of {safe}"
                : null;
    }

    // The row of the preset in the menu, whose button opens the page of the presets.
    private static ButtonRowViewModel PresetRowOf(OverGameView over) =>
        over.Model.Menu.Rows.OfType<ButtonRowViewModel>().Single(row => row.OpensPage);

    private async Task OpenThePresetsInTheMenuAsync(OverGameView over)
    {
        await UntilAsync(
            () => PresetRowOf(over).IsEnabled ? MenuDiffers(over) : "the presets are not read",
            "The menu before its presets");
        var row = PresetRowOf(over);
        ButtonsIn(over.Menu)
            .First(button => button.AccessibilityLabel == $"{row.ButtonText}, {row.Name}")
            .PerformPrimaryAction();
        await UntilAsync(() => PresetsDiffer(over), "The page of the presets");
    }

    // A button of the menu's sheet, by its words or, for a sign, by what VoiceOver says.
    private static void PressInTheMenu(OverGameView over, ShelfMenuItem item) => ButtonsIn(over.Menu)
        .First(button => button.Configuration?.Title == item.Text || button.AccessibilityLabel == item.Text)
        .PerformPrimaryAction();

    private static string? NumbersDiffer(OverGameView over)
    {
        var text = over.Model.HudText;
        var label = LabelsIn(over).FirstOrDefault(label => label.Text == text);
        if (label is null || !text.Contains("60", StringComparison.Ordinal))
        {
            return $"the numbers are \"{text}\"";
        }

        var place = label.ConvertRectToView(label.Bounds, over);
        return place.Right > over.Menu.Frame.Left ? $"they are at {place}, and the menu at {over.Menu.Frame}" : null;
    }

    // As a finger does it: UIKit moves the switch, and then says so.
    private static void Flip(OverGameView over, SwitchRowViewModel row)
    {
        var control = SwitchOf(over, row);
        control.SetState(!control.On, false);
        control.SendActionForControlEvents(UIControlEvent.ValueChanged);
    }

    private static UISwitch SwitchOf(OverGameView over, SwitchRowViewModel row) =>
        AllIn<UISwitch>(over.Menu).First(control => control.AccessibilityLabel == row.Name);

    private static UIButton ButtonOf(OverGameView over, ShelfMenuItem item) =>
        ButtonsIn(over.Menu).First(button => button.Configuration?.Title == item.Text);

    private static void Tap(UIControl control) => control.SendActionForControlEvents(UIControlEvent.TouchUpInside);

    private static bool IsAt(UIView view, PadRect place) =>
        NearlySame(view.Frame.Left, (nfloat)place.Left) && NearlySame(view.Frame.Top, (nfloat)place.Top)
        && NearlySame(view.Frame.Width, (nfloat)place.Width) && NearlySame(view.Frame.Height, (nfloat)place.Height);

    private static bool NearlySame(nfloat first, nfloat second) => Math.Abs((double)(first - second)) < 1;

    // What the next start of the title would find.
    private Task LookForItsOwnAsync(Func<TitleEntry?, bool> isKept, string what) =>
        LookForItsOwnAsync(SampleTitles.AddedId, isKept, what);

    private async Task LookForItsOwnAsync(TitleId title, Func<TitleEntry?, bool> isKept, string what)
    {
        TitleEntry? entry = null;
        for (var attempt = 0; attempt < 40 && !isKept(entry); attempt++)
        {
            await Task.Delay(50);
            entry = (await services.Games!.Compat.LoadAsync(title, CancellationToken.None)).Device.Entry;
        }

        await UntilAsync(() => isKept(entry) ? null : $"it has {entry?.Play} and {entry?.ControlPresets}", what);
    }

    // A finger of the walk's own, which says where it is.
    private sealed class Finger : UITouch
    {
        public CGPoint Place { get; set; }

        public override CGPoint LocationInView(UIView? view) => Place;
    }
}
