// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// A controller can present only one other, and a search that is active already presents its field.
internal static class Presenting
{
    public static UIViewController Topmost(UIViewController controller)
    {
        while (controller.PresentedViewController is { IsBeingDismissed: false } presented)
        {
            controller = presented;
        }

        return controller;
    }
}
