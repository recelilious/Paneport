// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Paneport.Core;
using Paneport.Core.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The pictures of the native pages: a launch with --native-page <name>,<name> shows these pages over invented
// titles instead of the app's own, one after the other. It says in Library/Caches/Paneport/native-page.txt when one is
// ready to be taken, and shows the next one when that file is gone (docs/design/native-pages.md section 8). No
// launch from the home screen can pass the argument.
internal static class NativePageShow
{
    private const string Argument = "--native-page";
    private const string FileName = "native-page.txt";
    private const string SamplesFolderName = "native-pages";
    private const string OnItsSide = "-landscape";

    // How far the scrolled picture is moved, which brings a header under the bar.
    private const int Scrolled = 220;

    // The script may take as long for a picture.
    private const int SecondsForAPicture = 120;

    private static AppServices? s_services;
    private static string? s_folder;

    // Called at launch, which also removes what an earlier launch said.
    public static void Remember(AppServices services, string cachesFolder)
    {
        s_services = services;
        s_folder = cachesFolder;
        Directory.CreateDirectory(cachesFolder);
        File.Delete(SignalFile);
    }

    // The frame that the launch asked for, or null when it asked for none.
    public static UIViewController? Create()
    {
        var arguments = NSProcessInfo.ProcessInfo.Arguments;
        var option = Array.IndexOf(arguments, Argument);
        if (option < 0)
        {
            return null;
        }

        try
        {
            var names = (option + 1 < arguments.Length ? arguments[option + 1] : string.Empty).Split(',');
            if (names.FirstOrDefault(name => !IsPage(name)) is { } unknown)
            {
                throw new ArgumentException($"There is no page called \"{unknown}\".");
            }

            var first = Make(names[0]);
            _ = ShowAllAsync(first, names);
            return first.Root;
        }
        catch (Exception exception)
        {
            Failed(exception);
            return new UIViewController();
        }
    }

    private static string SignalFile => Path.Combine(
        s_folder ?? Path.Combine(
            NSSearchPath.GetDirectories(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)[0],
            "Paneport"),
        FileName);

    private static bool IsPage(string name) => TitlePictures.Has(Upright(name)) || SettingsPictures.Has(Upright(name))
        || StartPictures.Has(Upright(name)) || PlayPictures.Has(Upright(name)) || FilePictures.Has(Upright(name))
        || GamePictures.Has(Upright(name)) || PresetPictures.Has(Upright(name)) || DownloadPictures.Has(Upright(name))
        || Upright(name) is "shelf" or "scrolled" or "covers" or "covers-end" or "empty" or "search" or "nothing-found"
            or "walk";

    // A page's name with this ending shows it on a phone that lies on its side.
    private static string Upright(string name) =>
        name.EndsWith(OnItsSide, StringComparison.Ordinal) ? name[..^OnItsSide.Length] : name;

    private static Shown Make(string name)
    {
        var running = s_services ?? throw new InvalidOperationException("The app did not start.");
        var dispatcher = new MainQueueDispatcher();
        var samples = Path.Combine(Path.GetDirectoryName(SignalFile)!, SamplesFolderName);
        var hasAGame = GamePictures.Has(Upright(name));
        RootViewController? screen = null;
        var services = SampleServices.For(
            running, Upright(name), samples, dispatcher, hasAGame ? () => screen : null);

        // The picture of the developer mode has the row of the test programs, whose page no picture opens.
        Func<INavigator, PageViewModel>? tests = name == "developer" ? _ => throw new NotSupportedException() : null;
        var frame = new FrameViewModel(services, dispatcher, (SamplePhone)services.Host, tests);
        if (hasAGame)
        {
            screen = new RootViewController(
                AppComposition.Running(frame, start: null, prefixInstall: null, running.Log, new AppLifecycle()));
        }

        return new Shown(
            name,
            services,
            frame,
            screen ?? (UIViewController)new FrameController(frame, running.Log),
            (SampleSteamLibrary)services.SteamLibrary!.Library);
    }

    private static async Task ShowAllAsync(Shown page, string[] names)
    {
        try
        {
            await ShowAsync(page);
            foreach (var name in names.Skip(1))
            {
                await UntilAsync(() => !File.Exists(SignalFile), "The script", SecondsForAPicture);
                var window = page.Root.View!.Window!;
                if (page.Root is RootViewController screen)
                {
                    await GamePictures.EndAsync(page.Services, screen);
                }

                // UIKit leaves a menu, a sheet or an alert in the window when only the page under it goes.
                TitlePictures.CloseTheMenu(page.Pages!);
                if (page.Root.PresentedViewController is not null)
                {
                    await page.Root.DismissViewControllerAsync(false);
                }

                page = Make(name);
                window.RootViewController = page.Root;
                await ShowAsync(page);
            }
        }
        catch (Exception exception)
        {
            Failed(exception);
        }
    }

    private static async Task ShowAsync(Shown page)
    {
        var (fullName, services, frame, root, steam) = page;
        var name = Upright(fullName);
        await UntilAsync(() => page.Pages?.ViewIfLoaded?.Window is not null, "The window");
        var controller = page.Pages!;

        // For a game the app turns the phone itself.
        if (root is not RootViewController)
        {
            await TurnAsync(controller.View!.Window!, onItsSide: name != fullName);
        }

        if (name is "search" or "nothing-found")
        {
            await frame.SelectAsync(FrameTabKind.Search);
            frame.Search.Text = name == "search" ? SampleTitles.FoundText : SampleTitles.MissingText;
        }

        await UntilAsync(
            () => name switch
            {
                "search" => frame.Search.Results.Count > 0,
                "nothing-found" => frame.Search.NoResultText.Length > 0,
                "empty" => frame.Shelf.Empty is not null,
                _ when StartPictures.IsOnANewPhone(name) => frame.Shelf.Empty is not null,
                _ => frame.Shelf.Groups.Count > 0,
            },
            "The page's state");

        // The controllers draw a turn of the main loop after their view models changed.
        await Task.Delay(200);
        if (name == "scrolled")
        {
            var list = ListIn(controller.View!) ?? throw new InvalidOperationException("No list shows.");
            list.LayoutIfNeeded();
            var offset = list.ContentOffset;
            list.SetContentOffset(new CGPoint(offset.X, offset.Y + Scrolled), false);
        }

        // The titles that download, whose covers bear a bar.
        if (name == "covers-end")
        {
            ListIn(controller.View!)!.ScrollToItem(
                NSIndexPath.FromRowSection(0, 1), UICollectionViewScrollPosition.CenteredVertically, false);
        }

        if (name == TitlePictures.WithoutSteamWalk)
        {
            await MeasureAsync(root.View!.Window!);
            await new NativePageWalk(services, frame, controller, steam, Append).RunWithoutSteamAsync();
        }
        else if (TitlePictures.Has(name))
        {
            await TitlePictures.OpenAsync(name, frame, controller);
        }

        if (DownloadPictures.Has(name))
        {
            await DownloadPictures.OpenAsync(name, frame, controller);
        }

        if (SettingsPictures.Has(name))
        {
            await SettingsPictures.OpenAsync(name, services, frame, controller);
        }

        if (name == StartPictures.Walk)
        {
            await new NativePageWalk(services, frame, controller, steam, Append).RunFirstStartAsync();
        }
        else if (StartPictures.Has(name))
        {
            await StartPictures.OpenAsync(name, services, frame, controller);
        }

        if (name == "walk")
        {
            await new NativePageWalk(services, frame, controller, steam, Append).RunAsync();
        }

        if (name == PlayPictures.Walk)
        {
            await new NativePageWalk(services, frame, controller, steam, Append).RunPlayAsync();
        }
        else if (PlayPictures.Has(name))
        {
            await PlayPictures.OpenAsync(name, services, frame, controller);
        }

        if (name == FilePictures.Walk)
        {
            await new NativePageWalk(services, frame, controller, steam, Append).RunFilesAsync();
        }
        else if (FilePictures.Has(name))
        {
            await FilePictures.OpenAsync(name, frame, controller);
        }

        if (name == PresetPictures.Walk)
        {
            await new NativePageWalk(services, frame, controller, steam, Append).RunPresetsAsync();
        }
        else if (PresetPictures.Has(name))
        {
            await PresetPictures.OpenAsync(name, frame, controller);
        }

        if (root is RootViewController screen)
        {
            await (name == GamePictures.Walk
                ? new NativePageWalk(services, frame, controller, steam, Append).RunGameAsync(screen)
                : GamePictures.OpenAsync(name, services, screen));
        }

        await UntilAsync(() => !SampleCovers.AreComing, "The covers");
        await SayReadyAsync(fullName, root.TraitCollection);
    }

    // Never merged: the picture "title-connecting" again and again, on a phone that is calm or has much to do.
    private static async Task MeasureAsync(UIWindow window)
    {
        const int Rounds = 12;
        const string Name = "title-connecting";
        Shown? last = null;
        var told = 0;
        foreach (var kind in (string[])["calm", "stalls", "threads", "both"])
        {
            var wrong = 0;
            for (var round = 0; round < Rounds; round++)
            {
                using var stop = new CancellationTokenSource();
                OwnCover.Forget();
                var page = Make(Name);
                if (kind is "threads" or "both")
                {
                    Burn(stop.Token);
                }

                if (kind is "stalls" or "both")
                {
                    _ = StallAsync(round, stop.Token);
                }

                window.RootViewController = page.Root;
                await UntilAsync(() => page.Pages?.ViewIfLoaded?.Window is not null, "The window");
                await UntilAsync(() => page.Frame.Shelf.Groups.Count > 0, "The page's state");
                await Task.Delay(200, CancellationToken.None);
                HeadTrace.Start();
                await DownloadPictures.OpenAsync(Name, page.Frame, page.Pages!);
                HeadTrace.Note("tapped");
                await Task.Delay(1500, CancellationToken.None);
                await stop.CancelAsync();
                await Task.Delay(100, CancellationToken.None);
                var trace = HeadTrace.Text;
                var (text, isWrong) = HeightsIn(page.Root.View!);
                wrong += isWrong ? 1 : 0;
                Append($"{kind} {round}: {text}");
                if (round == 0 || (isWrong && told++ < 6))
                {
                    Append($"  trace: {trace}");
                }

                last = page;
            }

            Append($"{kind}: {wrong} of {Rounds} are wrong");
        }

        await ChangeTwiceAsync(last!);
        throw new InvalidOperationException("That was the measurement.");
    }

    // The line comes, and then the bar of a download with its own.
    private static async Task ChangeTwiceAsync(Shown shown)
    {
        var session = (SampleSteamService)shown.Services.Steam;
        var page = (TitlePageViewModel)shown.Frame.SelectedPages.Top;
        var list = shown.Steam.State;
        foreach (var gap in (int[])[-1, 0, 1, 4, 8, 16, 32, 64, 100, 150, 200, 300])
        {
            session.Say(SampleSteamService.LoggedOn);
            shown.Steam.Publish(list);
            await Task.Delay(500);
            session.Say(SampleSteamService.OutOfReach);
            await Task.Delay(100);
            HeadTrace.Start();
            page.ActCommand.Run();
            if (gap == 0)
            {
                var turn = new TaskCompletionSource();
                DispatchQueue.MainQueue.DispatchAsync(turn.SetResult);
                await turn.Task;
            }
            else if (gap > 0)
            {
                await Task.Delay(gap);
            }

            shown.Steam.Publish(Grown(list));
            await Task.Delay(900);
            var trace = HeadTrace.Text;
            var (text, isWrong) = HeightsIn(shown.Root.View!);
            Append($"twice {gap}: {text}");
            if (isWrong || gap == 0)
            {
                Append($"  trace: {trace}");
            }
        }
    }

    private static SteamLibraryState Grown(SteamLibraryState list)
    {
        var waiting = list.Titles.First(title => title.Name == SampleTitles.NotDownloaded);
        var state = InstallState.Queued(0.2);
        return list with
        {
            Titles = [.. list.Titles.Select(title => title == waiting ? title with { Install = state } : title)],
            Downloads =
            [
                .. list.Downloads,
                new SteamDownload(waiting.AppId, waiting.Name, InstallStatus.Queued) { WrittenBytes = 1, TotalBytes = 5 },
            ],
        };
    }

    private static (string Text, bool IsWrong) HeightsIn(UIView view)
    {
        if (HeadIn(view) is not { } head)
        {
            return ("no head", false);
        }

        double high = head.Bounds.Height;
        var content = head.ContentView;
        double needed = content.SystemLayoutSizeFittingSize(new CGSize(content.Bounds.Width, 0), 1000, 50).Height;
        var isWrong = Math.Abs(high - needed) > 1;
        return ($"{(isWrong ? "WRONG " : string.Empty)}{high:0} high, needs {needed:0}", isWrong);
    }

    private static TitleHeadCell? HeadIn(UIView view) =>
        view as TitleHeadCell ?? view.Subviews.Select(HeadIn).FirstOrDefault(found => found is not null);

    private static void Burn(CancellationToken stop)
    {
        for (var count = 0; count < Environment.ProcessorCount * 3; count++)
        {
            var thread = new Thread(() => Spin(stop)) { IsBackground = true, Priority = ThreadPriority.Highest };
            thread.Start();
        }
    }

    private static void Spin(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Thread.SpinWait(5000);
        }
    }

    // The main thread has other work again and again.
    private static async Task StallAsync(int round, CancellationToken stop)
    {
        for (var step = round * 7; !stop.IsCancellationRequested; step++)
        {
            await Task.Delay(1 + (step * 5 % 11), CancellationToken.None);
            Thread.Sleep(2 + (step * 13 % 43));
        }
    }

    // For the walk as well.
    internal static async Task TurnAsync(UIWindow window, bool onItsSide)
    {
        if (window.Bounds.Width > window.Bounds.Height == onItsSide)
        {
            return;
        }

        var mask = onItsSide ? UIInterfaceOrientationMask.LandscapeRight : UIInterfaceOrientationMask.Portrait;

        // iOS refuses while a sheet comes or goes, so it is asked more than once.
        for (var attempt = 1; ; attempt++)
        {
            string? refused = null;
            window.WindowScene!.RequestGeometryUpdate(
                new UIWindowSceneGeometryPreferencesIOS(mask), error => refused = error.LocalizedDescription);
            await UntilAsync(
                () => refused is not null || window.Bounds.Width > window.Bounds.Height == onItsSide,
                "The turned window");
            if (refused is null)
            {
                return;
            }

            if (attempt == 6)
            {
                throw new InvalidOperationException($"iOS did not turn the window: {refused}");
            }

            await Task.Delay(500);
        }
    }

    private static async Task SayReadyAsync(string name, UITraitCollection traits)
    {
        await Task.Delay(1500);
        var language = NSBundle.MainBundle.PreferredLocalizations[0];
        var dark = traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark;
        var version = UIDevice.CurrentDevice.SystemVersion;
        var culture = CultureInfo.CurrentUICulture.Name;
        if (UiLanguage.IsChinese != language.StartsWith("zh", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"iOS chose {language}, and the texts are in {culture}.");
        }

        Append($"ready {name} {language} {(dark ? "dark" : "light")} {version} culture={culture}");
    }

    public static async Task UntilAsync(Func<bool> met, string what, int seconds = 30)
    {
        for (var attempt = 0; attempt < seconds * 10; attempt++)
        {
            if (met())
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"{what} did not come.");
    }

    public static ShelfList? ListIn(UIView view) =>
        view as ShelfList ?? view.Subviews.Select(ListIn).FirstOrDefault(found => found is not null);

    // The script waits for the first line, and then prints them all.
    private static void Failed(Exception exception)
    {
        var message = exception.Message.ReplaceLineEndings(" ");
        Append($"failed {exception.GetType().Name}: {message}\n{exception.StackTrace}");
    }

    private static void Append(string line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SignalFile)!);
        File.AppendAllText(SignalFile, line + "\n");
    }

    private sealed record Shown(
        string Name,
        AppServices Services,
        FrameViewModel Frame,
        UIViewController Root,
        SampleSteamLibrary Steam)
    {
        // The pages, which lie over the screen of a game where there is one, and come once that shows.
        public FrameController? Pages => Root as FrameController ?? (Root as RootViewController)?.Pages;
    }
}
