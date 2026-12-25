// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using UIKit;

namespace Paneport.IOS.Pages;

// A controller can present only one other. The way up starts at the window's root: iOS lets the root present
// the alerts of every page below it, and a page whose search is open knows only of its search field.
internal static class Presenting
{
    // How long an alert may take to come before it counts as left out.
    private const long LongestWaitNanoseconds = 3_000_000_000;

    public static UIViewController Topmost(UIViewController root)
    {
        while (root.PresentedViewController is { IsBeingDismissed: false } presented)
        {
            root = presented;
        }

        return root;
    }

    // While something else comes or goes, iOS holds an alert back and shows it afterwards. It leaves the alert out
    // when what should have shown it goes away in that time, and says so only in its log.
    public static void Show(UIAlertController alert, UIViewController root, Action shown, Action leftOut)
    {
        var came = false;
        Topmost(root).PresentViewController(alert, true, () =>
        {
            came = true;
            shown();
        });
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LongestWaitNanoseconds), () =>
        {
            if (!came && alert.PresentingViewController is null)
            {
                leftOut();
            }
        });
    }
}
