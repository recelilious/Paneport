// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreGraphics;
using Foundation;
using Paneport.Core;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The pictures of the native pages: a launch with --native-page <name>,<name> shows these pages over invented
// titles instead of the shell, one after the other. It says in Library/Caches/Paneport/native-page.txt when one is
// ready to be taken, and shows the next one when that file is gone (docs/design/native-pages.md section 8). No
// launch from the home screen can pass the argument.
internal static class NativePageShow
{
    private const string Argument = "--native-page";
    private const string FileName = "native-page.txt";
    private const string SamplesFolderName = "native-pages";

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

    // The frame that the launch asked for, or null when the shell shows as usual.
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
            if (names is ["avalonia-settings"])
            {
                _ = ShowTodaysSettingsAsync();
                return null;
            }

            if (names.FirstOrDefault(name => !IsPage(name)) is { } unknown)
            {
                throw new ArgumentException($"There is no page called \"{unknown}\".");
            }

            var first = Make(names[0]);
            _ = ShowAllAsync(first, names);
            return first.Controller;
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

    private static bool IsPage(string name) => TitlePictures.Has(name)
        || name is "shelf" or "scrolled" or "covers" or "empty" or "search" or "nothing-found" or "walk";

    private static Shown Make(string name)
    {
        var running = s_services ?? throw new InvalidOperationException("The app did not start.");
        var dispatcher = new MainQueueDispatcher();
        var samples = Path.Combine(Path.GetDirectoryName(SignalFile)!, SamplesFolderName);
        var services = SampleServices.For(running, name, samples, dispatcher);
        var frame = new FrameViewModel(services, dispatcher, TimeProvider.System);
        return new Shown(
            name,
            frame,
            new FrameController(frame, running.Log),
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
                var window = page.Controller.View!.Window!;

                // UIKit leaves a sheet or an alert in the window when only the page under it goes.
                if (page.Controller.PresentedViewController is not null)
                {
                    await page.Controller.DismissViewControllerAsync(false);
                }

                page = Make(name);
                window.RootViewController = page.Controller;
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
        var (name, frame, controller, steam) = page;
        await UntilAsync(() => controller.ViewIfLoaded?.Window is not null, "The window");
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

        if (TitlePictures.Has(name))
        {
            await TitlePictures.OpenAsync(name, frame, controller);
        }

        if (name == "walk")
        {
            await new NativePageWalk(frame, controller, steam, Append).RunAsync();
        }

        await SayReadyAsync(name, controller.TraitCollection, string.Empty);
    }

    // The one page here that is not native, in the shell's own place.
    private static async Task ShowTodaysSettingsAsync()
    {
        try
        {
            var letters = await TodaysSettings.OpenAsync();
            var scene = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().First();
            await SayReadyAsync("avalonia-settings", scene.TraitCollection, $" {letters}");
        }
        catch (Exception exception)
        {
            Failed(exception);
        }
    }

    private static async Task SayReadyAsync(string name, UITraitCollection traits, string more)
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

        Append($"ready {name} {language} {(dark ? "dark" : "light")} {version} culture={culture}{more}");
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
        string Name, FrameViewModel Frame, FrameController Controller, SampleSteamLibrary Steam);
}
