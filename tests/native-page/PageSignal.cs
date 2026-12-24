// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreFoundation;
using Foundation;
using UIKit;

namespace Paneport.NativePage;

// Which page the launch asked for, and the file in the data container that tells the script when
// the page is on the screen, or what failed.
internal static class PageSignal
{
    private static readonly string s_file = Path.Combine(
        NSSearchPath.GetDirectories(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)[0],
        "native-page.txt");

    private static bool s_scheduled;

    public static string Page { get; private set; } = "shelf";

    public static void Start()
    {
        var arguments = NSProcessInfo.ProcessInfo.Arguments;
        var option = Array.IndexOf(arguments, "--page");
        if (option >= 0 && option + 1 < arguments.Length)
        {
            Page = arguments[option + 1];
        }

        Directory.CreateDirectory(Path.GetDirectoryName(s_file)!);
        File.Delete(s_file);
    }

    public static void Appeared(string page, UIViewController controller)
    {
        if (s_scheduled || page != Page)
        {
            return;
        }

        s_scheduled = true;
        var when = new DispatchTime(DispatchTime.Now, TimeSpan.FromSeconds(1.5));
        DispatchQueue.MainQueue.DispatchAfter(when, () =>
        {
            var language = NSBundle.MainBundle.PreferredLocalizations[0];
            var dark = controller.TraitCollection.UserInterfaceStyle == UIUserInterfaceStyle.Dark;
            var version = UIDevice.CurrentDevice.SystemVersion;
            // The culture that .NET takes from iOS, which chooses the texts of the app (S8.5.1).
            var culture = CultureInfo.CurrentUICulture.Name;
            Append($"ready {page} {language} {(dark ? "dark" : "light")} {version} culture={culture}");
        });
    }

    public static void Failed(Exception exception)
    {
        Console.WriteLine(exception.ToString());
        Append($"failed {exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")}");
    }

    private static void Append(string line) => File.AppendAllText(s_file, line + "\n");
}
