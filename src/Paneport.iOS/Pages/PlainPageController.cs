// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// A page that is not made of iOS's controls yet, which says that it comes later.
internal sealed class PlainPageController : UIViewController
{
    public PlainPageController(PageViewModel page)
    {
        NavigationItem.Title = page.Header;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        ContentUnavailableConfiguration = MissingContent.Of(ShelfTexts.ComesLater);
    }
}
