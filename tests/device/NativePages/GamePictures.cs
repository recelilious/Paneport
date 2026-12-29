// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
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

    // The on-screen gamepad from before the control presets, for a comparison that the developer mode offers.
    public const string Old = "game-old";

    private const ulong Megabyte = 1024 * 1024;

    // More than iOS keeps free at the bottom of a phone without a keyboard.
    private const int LeastHeightOfAKeyboard = 100;

    // A word on a control differs from the shadow around it by more than this, also on the bright sky, and the sky of
    // the harbour differs less from place to place.
    private const double LeastContrastOfAControl = 1.8;

    public static bool Has(string name) => name is Walk or Developer or Old or "game" or "game-bright" or "game-held"
        or "game-keys" or "game-adjust" or "game-starting" or "game-hot" or "game-menu" or "game-menu-bright"
        or "game-menu-controller" or "game-menu-keyboard" or "game-question";

    public static async Task OpenAsync(string name, AppServices services, RootViewController root)
    {
        var (phone, games) = ((SamplePhone)services.Host, services.Games!);
        phone.Starting = name == "game-starting" ? new TaskCompletionSource() : null;
        if (name == "game-keys")
        {
            await UseTheShooterAsync(games.Compat);
        }

        var over = await StartAsync(services, root, day: name is "game-bright" or "game-menu-bright");
        var menu = over.Model.Menu;
        switch (name)
        {
            case "game" or "game-bright" or "game-keys" or "game-starting":
                return;
            case "game-held":
                Hold(over.Controls.Touches);
                return;
            case "game-adjust":
                await AdjustAsync(over, size: 80, opacity: 60);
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
        if (name == "game-question")
        {
            menu.End.Command.Run();
            await NativePageShow.UntilAsync(
                () => root.PresentedViewController is UIAlertController { ViewIfLoaded.Window: not null },
                "The question");
        }
    }

    // Starts the program that the player added. Once it runs, a harbour stands in the place of its picture.
    public static async Task<OverGameView> StartAsync(AppServices services, RootViewController root, bool day = false)
    {
        var (phone, games) = ((SamplePhone)services.Host, services.Games!);
        await games.Importer.DeclareNoCegAsync(SampleTitles.AddedId, declared: true, CancellationToken.None);
        phone.GoTo(JitState.Ready);
        _ = games.Controller.LaunchAsync(SampleTitles.AddedId, CancellationToken.None);
        var wanted = phone.Starting is null ? GameLaunchPhase.Running : GameLaunchPhase.Launching;
        await NativePageShow.UntilAsync(
            () => games.Controller.Phase == wanted && root.PresentedViewController is null, "The game");

        // The app turns the phone for it, as on an iPhone.
        await NativePageShow.UntilAsync(
            () => root.View!.Bounds.Width > root.View.Bounds.Height, "The phone on its side");
        if (wanted == GameLaunchPhase.Running)
        {
            phone.Memory = MemoryOfTheGame();
            root.GameView.AddSubview(new SampleGamePicture(day) { Frame = root.GameView.Bounds });
        }

        var over = root.View!.Subviews.OfType<OverGameView>().Single();
        await NativePageShow.UntilAsync(
            () => HasDrawnControls(over) == over.Model.Controls.AreShown, "The picture of the on-screen controls");
        return over;
    }

    public static SwitchRowViewModel SwitchOf(GameMenuViewModel menu, string name) =>
        menu.Rows.OfType<SwitchRowViewModel>().Single(row => row.Name == name);

    // The phone's keyboard, by its button in the menu.
    public static async Task OpenTheKeyboardAsync(OverGameView over)
    {
        over.Model.Menu.Keys!.Command.Run();
        await NativePageShow.UntilAsync(() => HasKeyboard(over), "The phone's keyboard");
    }

    // The panel of the controls, whose sliders then stand where a finger would leave them.
    public static async Task AdjustAsync(OverGameView over, int size, int opacity)
    {
        over.Button.PerformPrimaryAction();
        over.Model.Menu.Adjust.Command.Run();
        await NativePageShow.UntilAsync(
            () => !over.Panel.Hidden && over.Panel.Size.Enabled, "The panel of the on-screen controls");
        foreach (var (slider, value) in new[] { (over.Panel.Size, size), (over.Panel.Opacity, opacity) })
        {
            slider.SetValue(value, false);
            slider.SendActionForControlEvents(UIControlEvent.ValueChanged);
        }
    }

    public static bool HasKeyboard(OverGameView over) =>
        over.KeyboardLayoutGuide.LayoutFrame.Height > LeastHeightOfAKeyboard;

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

    // The keys and mouse buttons of a shooter, as if the player had chosen them for this title.
    private static async Task UseTheShooterAsync(CompatDatabase compat) => await compat.Device.UpdateAsync(
        SampleTitles.AddedId,
        entry => entry! with
        {
            ControlPresets = new ControlPresetSettings
            {
                Kind = ControlPresetKind.KeyboardMouse,
                KeyboardMouse = new ControlPresetChoice { Preset = ShippedPresets.Shooter },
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
