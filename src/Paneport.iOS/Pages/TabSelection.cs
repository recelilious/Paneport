// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The player's choice of a tab. UIKit reports no choice that the app made itself, so nothing loops.
internal sealed class TabSelection(FrameViewModel frame, UITab[] tabs) : UITabBarControllerDelegate
{
    public override void DidSelectTab(UITabBarController tabBarController, UITab tab, UITab? previousTab)
    {
        var index = Array.FindIndex(tabs, made => made.Equals(tab));
        if (index >= 0)
        {
            _ = frame.SelectAsync(frame.Tabs[index].Kind);
        }
    }
}
