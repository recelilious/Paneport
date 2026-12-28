// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of a running game show, on the app's own screen of a game: its picture with the on-screen
// controls, the menu, what the menu asks, and what is said while a game starts or the phone gets hot
// (docs/design/native-pages.md section 26).
internal static class GamePictures
{
    public const string Walk = "game-walk";

    public static long DrawnAfter { get; private set; }

    // The menu as the developer mode has it.
    public const string Developer = "game-menu-developer";

    private const ulong Megabyte = 1024 * 1024;

    // More than iOS keeps free at the bottom of a phone without a keyboard.
    private const int LeastHeightOfAKeyboard = 100;

    // The light signs and lines of an on-screen control differ from their dark ground by 5 and more, and the sky of the
    // harbour by less than 2.
    private const double LeastContrastOfAControl = 3;

    public static bool Has(string name) => name is Walk or Developer or "game" or "game-starting" or "game-hot"
        or "game-menu" or "game-menu-bright" or "game-menu-controller" or "game-menu-keyboard" or "game-question";

    public static async Task OpenAsync(string name, AppServices services, RootViewController root)
    {
        var (phone, games) = ((SamplePhone)services.Host, services.Games!);
        phone.Starting = name == "game-starting" ? new TaskCompletionSource() : null;
        var over = await StartAsync(services, root, day: name == "game-menu-bright");
        if (name is "game" or "game-starting")
        {
            return;
        }

        switch (name)
        {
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

        // The last switch is that of the numbers.
        var menu = over.Model.Menu;
        menu.Rows.OfType<SwitchRowViewModel>().Last().Change(true);
        PlayOn(services);
        if (name == "game-menu-keyboard")
        {
            menu.Rows.OfType<ButtonRowViewModel>().First().Command.Run();
            await NativePageShow.UntilAsync(
                () => over.KeyboardLayoutGuide.LayoutFrame.Height > LeastHeightOfAKeyboard, "The phone's keyboard");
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
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await NativePageShow.UntilAsync(
                () => HasDrawnControls(over) == over.Model.IsGamepadShown, "The picture of the on-screen controls");
            DrawnAfter = watch.ElapsedMilliseconds;
        }
        catch (TimeoutException)
        {
            DrawnAfter = -1;
        }

        return over;
    }

    // Whether the on-screen controls are on the screen, by the left trigger, which lies on the sky of the harbour.
    // Avalonia draws them after their model says that they show, and the first ones of a launch take it seconds.
    public static bool HasDrawnControls(OverGameView over)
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
