// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.ExceptionServices;
using CoreGraphics;
using Paneport.Core;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of a running game show, on the app's own screen of a game: its picture with the on-screen
// controls, the panel that adjusts them, the menu, what the menu asks, and what is said while a game starts or the
// phone gets hot (docs/design/native-pages.md section 26).
internal static class GamePictures
{
    public const string Walk = "game-walk";

    // The menu as the developer mode has it.
    public const string Developer = "game-menu-developer";

    // The menu on its page of the presets, with one of the title's own and a shared one among them.
    private const string Presets = "game-menu-presets";

    // What the player pasted there, before it is taken.
    private const string Pasted = "game-menu-pasted";

    // The check program, which starts with a notice over it.
    private const string Check = "game-check";

    // The on-screen gamepad from before the control presets, for a comparison that the developer mode offers.
    public const string Old = "game-old";

    private const ulong Megabyte = 1024 * 1024;

    // A word on a control differs from the shadow around it by more than this, also on the bright sky, and the sky of
    // the harbour differs less from place to place.
    private const double LeastContrastOfAControl = 1.8;

    public static bool Has(string name) => name is Walk or Developer or Old or Check or Presets or Pasted
        or "game" or "game-bright" or "game-held" or "game-beside" or "game-keys"
        or "game-adjust" or "game-adjust-one" or "game-adjust-crowd" or "game-adjust-stick"
        or "game-adjust-add" or "game-adjust-picture" or "game-adjust-mouse" or "game-try"
        or "game-adjust-shape" or "game-adjust-button" or "game-tall"
        or "game-starting" or "game-hot" or "game-menu" or "game-menu-bright" or "game-menu-controller"
        or "game-menu-keyboard" or "game-question" or "game-keyboard" or "game-keyboard-more" or "game-keyboard-top"
        or "game-adjust-keys" or "game-adjust-sends" or "game-adjust-macro" or "game-adjust-record" or "game-point";

    public static async Task OpenAsync(string name, AppServices services, RootViewController root)
    {
        var (phone, games) = ((SamplePhone)services.Host, services.Games!);
        phone.Starting = name == "game-starting" ? new TaskCompletionSource() : null;
        var preset = name switch
        {
            "game-keys" or "game-adjust-keys" or "game-adjust-macro" or "game-adjust-record" => ShippedPresets.Shooter,
            "game-beside" => ShippedPresets.BesidePicture,
            "game-point" => ShippedPresets.Direct,
            _ => null,
        };
        if (preset is not null)
        {
            await UseAsync(games.Compat, preset);
        }

        if (name == "game-adjust-shape")
        {
            // 16:10 is a shape of titles alone, so the page of the picture offers one shape more.
            await games.Compat.Device.UpdateAsync(
                SampleTitles.AddedId,
                entry => entry! with { Graphics = new() { AspectRatio = AspectRatio.Ratio16x10 } },
                CancellationToken.None);
        }

        if (name == "game-tall")
        {
            // As high as the screen, for a program that draws upright.
            var beside = ShippedPresets.Find(ShippedPresets.BesidePicture)!;
            var library = new ControlPresetLibrary(games.Compat, phone.Presets!, services.Log);
            await library.AddAsync(
                SampleTitles.AddedId,
                beside with { Picture = beside.Picture with { Frame = new(PictureShape.Ratio3x4, 100, 500, 500) } },
                choose: true);
        }

        if (name is Presets or Pasted)
        {
            // iOS's paste button is gray without a text to paste.
            UIPasteboard.General.String = ControlPresetCode.Write(PresetPictures.Friends);
            var library = new ControlPresetLibrary(games.Compat, phone.Presets!, services.Log);
            await library.AddAsync(SampleTitles.AddedId, PresetPictures.Own, choose: false);
            await library.AddAsync(null, PresetPictures.Shared, choose: false);
        }

        var over = await StartAsync(
            services, root, day: name is "game-bright" or "game-menu-bright", isTheCheck: name == Check);
        var menu = over.Model.Menu;
        switch (name)
        {
            case "game" or "game-bright" or "game-point" or "game-beside" or "game-starting" or "game-tall":
                return;
            case Check:
                await NativePageShow.UntilAsync(
                    () => over.Model.NoticeText == GameCheckTexts.AtTheStart, "The notice over the check program");
                return;
            case "game-keys":
                SwitchOf(menu, OverlayTexts.PerformanceNumbers).Change(true);
                PlayOn(services);
                return;
            case "game-held":
                Hold(over.Controls.Touches);
                return;
            case "game-adjust" or "game-try":
                await AdjustAsync(over, size: 80, opacity: 60);
                if (name == "game-try")
                {
                    over.Model.Controls.Editor.Try.Command.Run();
                }

                return;
            case "game-adjust-one":
                // The finger is still down at the end, so the line shows on which the control stands.
                await OpenThePanelAsync(over);
                Drag(over, ControlFace.RightTrigger, across: -152, down: 58);
                Set(((OneControlPage)over.Panel.Shown).Size, 130);
                Set(((OneControlPage)over.Panel.Shown).Opacity, 60);
                Drag(over, ControlFace.RightTrigger, across: 4.5, down: 0, letsGo: false);
                return;
            case "game-adjust-crowd":
                await OpenThePanelAsync(over);
                Drag(over, ControlFace.RightTrigger, across: -50, down: 24);
                return;
            case "game-adjust-stick":
                await OpenThePanelAsync(over);
                Drag(over, ControlFace.LeftStick, 0, 0);
                over.Model.Controls.Editor.Feel.Command.Run();
                over.Model.Controls.Editor.Curve.Choose(4);
                over.Model.Controls.Editor.MovePoint(0, 0.5, 0.16);
                over.Model.Controls.Editor.EndMove();
                return;
            case "game-adjust-picture":
                await OpenThePanelAsync(over);
                over.Model.Controls.Editor.Picture.Command.Run();
                over.Model.Controls.Editor.PictureWay.Choose(1);
                over.Model.Controls.Editor.Borders[3].Command.Execute(null);
                return;
            case "game-adjust-shape":
                // The game goes on in the shape that it began with, and black stands above and below it.
                await OpenThePanelAsync(over);
                over.Model.Controls.Editor.Picture.Command.Run();
                over.Model.Controls.Editor.PictureWay.Choose(1);
                ((PicturePage)over.Panel.Shown).ButtonOf(PictureShape.Square).PerformPrimaryAction();
                return;
            case "game-adjust-button":
                await OpenThePanelAsync(over);
                DragFrom(over, over.Button.Center.X, over.Button.Center.Y, across: -330, down: 250);
                Set(((MenuButtonPage)over.Panel.Shown).Size, 130);
                return;
            case "game-adjust-mouse":
                await OpenThePanelAsync(over);
                over.Model.Controls.Editor.Mouse.Command.Run();
                over.Model.Controls.Editor.NoMouse.Change(false);
                over.Model.Controls.Editor.Movement.Choose(1);
                return;
            case "game-adjust-sends":
                await OpenThePanelAsync(over);
                Drag(over, ControlFace.RightTrigger, 0, 0);
                over.Model.Controls.Editor.Sends.Command.Run();
                return;
            case "game-keyboard" or "game-keyboard-more" or "game-keyboard-top":
                await OpenTheKeyboardAsync(over);
                Type(over.Model.Keyboard!, name);
                return;
            case "game-adjust-macro" or "game-adjust-record":
                await OpenThePanelAsync(over);
                Drag(over, ControlFace.Blank, 0, 0);
                over.Model.Controls.Editor.EditMacro.Command.Run();
                await ShowTheMacroAsync(over, isRecording: name == "game-adjust-record");
                return;
            case "game-adjust-add" or "game-adjust-keys":
                await OpenThePanelAsync(over);
                over.Model.Controls.Editor.Add.Command.Run();
                return;
            case Old:
                over.Button.PerformPrimaryAction();
                SwitchOf(menu, OverlayTexts.OldControls).Change(true);
                menu.Resume.Command.Run();
                await NativePageShow.UntilAsync(
                    () => over.Controls.Hidden && HasTheOldControls(over), "The old on-screen gamepad");
                return;
            case "game-hot":
                phone.Heat(ThermalState.Critical);
                break;
            case "game-menu-controller":
                ((GameInputRouter)games.Input).Connected(new object());
                break;
            case Developer:
                games.Monitor.StartMeasurement();
                phone.Skip(TimeSpan.FromSeconds(200));
                break;
        }

        SwitchOf(menu, OverlayTexts.PerformanceNumbers).Change(true);
        PlayOn(services);
        if (name == "game-menu-keyboard")
        {
            await OpenTheKeyboardAsync(over);
        }

        if (name == "game-hot")
        {
            return;
        }

        over.Button.PerformPrimaryAction();
        await NativePageShow.UntilAsync(() => over.Model.IsMenuOpen, "The menu");
        if (name is Presets or Pasted)
        {
            var row = menu.Rows.OfType<ButtonRowViewModel>().Single(row => row.OpensPage);
            await NativePageShow.UntilAsync(() => row.IsEnabled, "The list of the presets");
            row.Command.Run();
            await NativePageShow.UntilAsync(
                () => over.Menu.Presets.Cards.Any(card => card.Row.Name == PresetPictures.SharedName),
                "The page of the presets");
        }

        if (name == Pasted)
        {
            menu.Paste(ControlPresetCode.Write(PresetPictures.Friends));
            await NativePageShow.UntilAsync(() => over.Menu.Pasted?.Window is not null, "The pasted preset");
        }

        if (name == "game-question")
        {
            menu.End.Command.Run();
            await NativePageShow.UntilAsync(
                () => root.PresentedViewController is UIAlertController { ViewIfLoaded.Window: not null },
                "The question");
        }
    }

    // Starts the program that the player added, or the check program. Once it runs, a harbour stands in the place of
    // its picture.
    public static async Task<OverGameView> StartAsync(
        AppServices services, RootViewController root, bool day = false, bool isTheCheck = false)
    {
        var (phone, games) = ((SamplePhone)services.Host, services.Games!);
        await games.Importer.DeclareNoCegAsync(SampleTitles.AddedId, declared: true, CancellationToken.None);
        phone.GoTo(JitState.Ready);
        _ = games.Controller.LaunchAsync(isTheCheck ? GameCheck.Id : SampleTitles.AddedId, CancellationToken.None);
        var wanted = phone.Starting is null ? GameLaunchPhase.Running : GameLaunchPhase.Launching;
        await NativePageShow.UntilAsync(
            () =>
            {
                if (phone.Failure is { } failure)
                {
                    ExceptionDispatchInfo.Throw(failure);
                }

                return games.Controller.Phase == wanted && root.PresentedViewController is null;
            },
            "The game");

        // The app turns the phone for it, as on an iPhone.
        await NativePageShow.UntilAsync(
            () => root.View!.Bounds.Width > root.View.Bounds.Height, "The phone on its side");
        if (wanted == GameLaunchPhase.Running)
        {
            phone.Memory = MemoryOfTheGame();
            var harbour = new SampleGamePicture(day) { Frame = root.GameView.PictureFrame };
            root.GameView.AddSubview(harbour);

            // A real picture is a layer that the view moves.
            root.GameView.PictureMoved += (_, _) => harbour.Frame = root.GameView.PictureFrame;
        }

        var over = root.View!.Subviews.OfType<OverGameView>().Single();
        await NativePageShow.UntilAsync(
            () => HasDrawnControls(over) == over.Model.Controls.AreShown, "The picture of the on-screen controls");
        return over;
    }

    public static SwitchRowViewModel SwitchOf(GameMenuViewModel menu, string name) =>
        menu.Rows.OfType<SwitchRowViewModel>().Single(row => row.Name == name);

    // Shift waits for the next key, and a finger is on W.
    private static void Type(KeyboardViewModel keyboard, string name)
    {
        if (name == "game-keyboard-more")
        {
            keyboard.Turn.Command.Run();
            return;
        }

        if (name == "game-keyboard-top")
        {
            keyboard.Move.Command.Run();
            keyboard.Opacity.Change(45);
            return;
        }

        var keys = KeyboardLayout.KeysOf(KeyboardPage.Main);
        keyboard.Keys.Began(1, keys.First(key => key.Word == "Shift"));
        keyboard.Keys.Ended(1);
        keyboard.Keys.Began(2, keys.First(key => key.Word == "W"));
    }

    // The app's own keyboard, by its button in the menu.
    public static async Task OpenTheKeyboardAsync(OverGameView over)
    {
        over.Model.Menu.Keys!.Command.Run();
        await NativePageShow.UntilAsync(() => HasKeyboard(over), "The app's keyboard");
    }

    public static async Task OpenThePanelAsync(OverGameView over)
    {
        over.Button.PerformPrimaryAction();
        over.Model.Menu.Adjust.Command.Run();
        await NativePageShow.UntilAsync(
            () => !over.Panel.Hidden && over.Panel.Shown is AllControlsPage { Window: not null },
            "The panel of the on-screen controls");
    }

    // The panel of the controls, whose sliders then stand where a finger would leave them.
    public static async Task AdjustAsync(OverGameView over, int size, int opacity)
    {
        await OpenThePanelAsync(over);
        var page = (AllControlsPage)over.Panel.Shown;
        Set(page.Size, size);
        Set(page.Opacity, opacity);
    }

    public static void Set(UISlider slider, int value)
    {
        slider.SetValue(value, false);
        slider.SendActionForControlEvents(UIControlEvent.ValueChanged);
    }

    // A finger goes down in the middle of a control, which chooses it, and takes it along.
    public static void Drag(OverGameView over, ControlFace face, double across, double down, bool letsGo = true)
    {
        var editor = over.Model.Controls.Editor.Controls;
        var place = editor.Places.All[editor.Preset.Controls.ToList().FindIndex(control => control.Face == face)];
        DragFrom(over, place.X, place.Y, across, down, letsGo);
    }

    // The same for a finger anywhere on the screen.
    public static void DragFrom(
        OverGameView over, double x, double y, double across, double down, bool letsGo = true)
    {
        const long Finger = 1;
        var editor = over.Model.Controls.Editor.Controls;
        editor.Began(Finger, x, y);
        editor.Moved(Finger, x + (across / 2), y + (down / 2));
        editor.Moved(Finger, x + across, y + down);
        if (letsGo)
        {
            editor.Ended(Finger);
        }
    }

    public static bool HasKeyboard(OverGameView over) => over.Keyboard is { Hidden: false, Window: not null };

    // Whether the on-screen controls are on the screen, by the highest one, which lies on the sky of the harbour.
    public static bool HasDrawnControls(OverGameView over)
    {
        var place = over.Controls.Touches.Places.All.MinBy(place => place.Y);
        var frame = new CGRect(
            place.X - (place.Width / 2), place.Y - (place.Height / 2), place.Width, place.Height);
        return SeenPixels.ContrastIn(over.Window!, frame) > LeastContrastOfAControl;
    }

    // The old gamepad by its left trigger. Avalonia draws it after its model says that it shows.
    private static bool HasTheOldControls(OverGameView over)
    {
        var (size, safe) = (over.Bounds.Size, over.SafeAreaInsets);
        var frame = new PadLayoutFrame(
            PadLayout.Standard,
            (double)size.Width,
            (double)size.Height,
            (double)safe.Left,
            (double)safe.Top,
            (double)safe.Right,
            (double)safe.Bottom);
        var trigger = frame.Elements.First(place => place.Element.Id == "lt").Drawn;
        var place = new CGRect(trigger.Left, trigger.Top, trigger.Width, trigger.Height);
        return SeenPixels.ContrastIn(over.Window!, place) > LeastContrastOfAControl;
    }

    // A thumb pushes the left stick, the other one is on A, and a finger pulls the right trigger.
    private static void Hold(ControlTouches touches)
    {
        var finger = 0;
        foreach (var (face, x, y) in new[]
        {
            (ControlFace.LeftStick, 34, -24), (ControlFace.A, 0, 0), (ControlFace.RightTrigger, 0, 0),
        })
        {
            var controls = touches.Places.Preset.Controls;
            var place = touches.Places.All[controls.ToList().FindIndex(control => control.Face == face)];
            finger++;
            if (!touches.Began(finger, place.X, place.Y))
            {
                throw new InvalidOperationException($"No touch reaches {face}.");
            }

            touches.Moved(finger, place.X + x, place.Y + y);
        }
    }

    // A key of the page that takes the steps of a macro, down and up.
    public static void Record(OverGameView over, int usage, bool letsGo = true)
    {
        var editor = over.Model.Controls.Editor;
        var macro = editor.Macro;
        macro.Began(usage, editor.Choice.Keys.First(key => key.Usages[0] == usage));
        if (letsGo)
        {
            macro.Ended(usage);
        }
    }

    // The shipped macro with its pause chosen, or its keys pressed anew, with the last one still down.
    private static async Task ShowTheMacroAsync(OverGameView over, bool isRecording)
    {
        var macro = over.Model.Controls.Editor.Macro;
        if (!isRecording)
        {
            macro.Steps[1].Choose.Execute(null);
            return;
        }

        const int KeyW = 0x1a, KeyShift = 0xe1, KeySpace = 0x2c;
        macro.Record.Command.Run();

        // The first key takes so long on a slow Mac that it counts as held. After an undo the recording begins anew.
        Record(over, KeyW);
        over.Model.Controls.Editor.Controls.Undo();
        await Task.Delay(120);
        foreach (var usage in (int[])[KeyW, KeyW, KeySpace])
        {
            Record(over, usage);
            await Task.Delay(120);
        }

        Record(over, KeyShift, letsGo: false);
        over.Panel.Shown.Draw();
    }

    // One of the shipped presets, as if the player had chosen it for this title.
    private static async Task UseAsync(CompatDatabase compat, string preset) => await compat.Device.UpdateAsync(
        SampleTitles.AddedId,
        entry => entry! with
        {
            ControlPresets = ShippedPresets.Find(preset)!.Kind == ControlPresetKind.Gamepad
                ? new ControlPresetSettings { Gamepad = new ControlPresetChoice { Preset = preset } }
                : new ControlPresetSettings
                {
                    Kind = ControlPresetKind.KeyboardMouse,
                    KeyboardMouse = new ControlPresetChoice { Preset = preset },
                },
        },
        CancellationToken.None);

    // Two seconds of the game, as the monitor reads them.
    public static void PlayOn(AppServices services)
    {
        for (var reading = 0; reading < 4; reading++)
        {
            ((SamplePhone)services.Host).Skip(SessionMonitor.TickPeriod);
            services.Games!.Monitor.Tick();
        }
    }

    // The game ends by itself, whatever lies over it, and the pages come back with the page after the game.
    public static async Task EndAsync(AppServices services, RootViewController root)
    {
        var (phone, controller) = ((SamplePhone)services.Host, services.Games!.Controller);
        phone.Starting?.TrySetResult();
        await NativePageShow.UntilAsync(
            () => controller.Phase is GameLaunchPhase.Running or GameLaunchPhase.Ended, "The started game");
        phone.EndTheGame(0);
        await PlayPictures.OnTheScreenAsync<GameEndController>(root.Pages!);
    }

    private static MemoryStatus MemoryOfTheGame()
    {
        const ulong Limit = 6144 * Megabyte;
        const ulong Used = 2765 * Megabyte;
        return new MemoryStatus(
            new MemoryBudget(Limit, Limit - Used, Used, gameModeLevelReached: true),
            PeakFootprintBytes: Used,
            HighestLimitBytes: Limit,
            JitPoolBytes: JitPool.DefaultMiB * Megabyte,
            PhysicalMemoryBytes: 4096 * Megabyte,
            MemoryPressure.Normal,
            ThermalState.Nominal);
    }
}
