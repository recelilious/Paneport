// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// A controller can present only one other. The way up starts at the window's root: iOS lets the root present
// the alerts of every page below it, and a page whose search is open knows only of its search field.
internal static class Presenting
{
    public static UIViewController Topmost(UIViewController root)
    {
        while (root.PresentedViewController is { IsBeingDismissed: false } presented)
        {
            root = presented;
        }

        return root;
    }
}
