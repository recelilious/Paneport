// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The menu over a running game, on the app's own screen of a game (docs/design/native-pages.md section 26). What it
// changes reaches the input at once, and the next start of the title finds it.
internal sealed partial class NativePageWalk
{
    // What WCAG asks of a text (1.4.3). The game shines through the glass, so that most titles on it stand out less
    // than black on white.
    private const double LeastContrastOnGlass = 4.5;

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
        await HideTheControlsAsync(over);
        await ChooseTheTouchesAsync(over);
        Tap(over.Beside);
        await UntilAsync(() => GameDiffers(root, over), "The game after a touch beside the menu");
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

    private async Task HideTheControlsAsync(OverGameView over)
    {
        Flip(over, over.Model.Menu.Rows.OfType<SwitchRowViewModel>().First());
        await UntilAsync(
            () => Router.IsOnScreenGamepadVisible || over.Model.IsGamepadShown || GamePictures.HasDrawnControls(over)
                ? "they still show"
                : MenuDiffers(over),
            "The game without the on-screen controls");
        await LookForItsOwnAsync(
            play => play?.Controls == ControlsMode.TouchOnly, "The hidden controls in the title's settings");
    }

    private async Task ChooseTheTouchesAsync(OverGameView over)
    {
        const TouchMouseMode Wanted = TouchMouseMode.Trackpad;
        var row = over.Model.Menu.Rows.OfType<ChoiceRowViewModel>().Single();
        var segments = AllIn<UISegmentedControl>(over.Menu).Single();
        segments.SelectedSegment = row.Chosen + 1;
        segments.SendActionForControlEvents(UIControlEvent.ValueChanged);
        await UntilAsync(
            () => Router.TouchMode != Wanted ? $"the input has {Router.TouchMode}" : MenuDiffers(over),
            "The other way of the touches");
        await LookForItsOwnAsync(play => play?.Touch == Wanted, "The way of the touches in the title's settings");
    }

    // View and Menu held together open the menu and close it, which a player with a controller alone needs.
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
        Router.Disconnected(pad);
    }

    // With the phone's keyboard open, which the question closes for good.
    private async Task EndTheGameAsync(RootViewController root, OverGameView over)
    {
        await GamePictures.OpenTheKeyboardAsync(over);
        over.Button.PerformPrimaryAction();
        await UntilAsync(
            () => over.Menu.Hidden ? "the menu does not show"
                : GamePictures.HasKeyboard(over) ? null
                : "the phone's keyboard is gone",
            "The menu above the phone's keyboard");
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

                // iOS gives the keyboard back only once the question is gone.
                await Task.Delay(500);
                await UntilAsync(
                    () => GamePictures.HasKeyboard(over) ? "the phone's keyboard is back" : MenuDiffers(over),
                    "The menu without the phone's keyboard");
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

    // The pages are gone, the button stands where the on-screen controls leave room for it, and every other touch
    // goes to them and the game.
    private string? GameDiffers(RootViewController root, OverGameView over)
    {
        var (view, button) = (root.View!, over.Button);
        var safe = view.SafeAreaInsets;
        var wanted = OverGamePlaces.MenuButton((double)view.Bounds.Width, (double)safe.Top, (double)safe.Right);
        return controller.ViewIfLoaded?.Window is not null ? "the pages still show"
            : root.GameView.Hidden || over.Frame != view.Bounds ? "the screen of the game does not fill the phone"
            : button.Hidden || !over.Beside.Hidden || !over.Menu.Hidden ? "the menu shows, or its button does not"
            : !IsAt(button, wanted) ? $"the button is at {button.Frame}, and its place is {wanted}"
            : over.HitTest(over.Center, null) is not null ? "a touch in the middle does not reach the game"
            : over.HitTest(button.Center, null) is null ? "a touch on the button goes through it"
            : Router.IsBlocked ? "the input is held back"
            : over.Model.IsGamepadShown != Router.IsOnScreenGamepadVisible
                || GamePictures.HasDrawnControls(over) != over.Model.IsGamepadShown
                ? $"the on-screen controls {(over.Model.IsGamepadShown ? "do not show" : "still show")}"
            : null;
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
        var right = over.Bounds.Width - (nfloat)OverGamePlaces.RightOfTheMenu((double)over.SafeAreaInsets.Right);
        string[] texts = [model.Resume.Text, model.End.Text, model.Note, .. model.Rows.SelectMany(TextsOf)];
        return !NearlySame(menu.Frame.Right, right) || !NearlySame(menu.Frame.Top, button.Frame.Top)
                ? $"the menu is at {menu.Frame}, and should end at {right}, as high as its button at {button.Frame}"
            : !over.SafeAreaLayoutGuide.LayoutFrame.Inset(-1, -1).Contains(menu.Frame) ? $"it is at {menu.Frame}"
            : !ReferenceEquals(over.HitTest(new CGPoint(30, 200), null), over.Beside)
                ? "a touch beside the menu goes through"
            : rows.Count != model.Rows.Count ? $"it has {rows.Count} rows"
            : wrong is not null ? $"the switch of \"{wrong.Name}\" is wrong"
            : AllIn<UISegmentedControl>(menu).Single().SelectedSegment
                != model.Rows.OfType<ChoiceRowViewModel>().Single().Chosen ? "another way of the touches shows"
            : TextsDiffer(menu, texts)
                ?? ButtonsDiffer(menu)
                ?? OutOfReach(over, rows.SelectMany(row => LabelsIn(row.ArrangedSubviews[0])))
                ?? TitlesAreFaint(menu, LeastContrastOnGlass);
    }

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
    private async Task LookForItsOwnAsync(Func<PlaySettings?, bool> isKept, string what)
    {
        PlaySettings? play = null;
        for (var attempt = 0; attempt < 40 && !isKept(play); attempt++)
        {
            await Task.Delay(50);
            var title = await services.Games!.Compat.LoadAsync(SampleTitles.AddedId, CancellationToken.None);
            play = title.Device.Entry?.Play;
        }

        await UntilAsync(() => isKept(play) ? null : $"it has {play}", what);
    }
}
