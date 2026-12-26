// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The first start over the whole frame, while the frame's view model has it (native-pages.md section 18). It lies over
// the shelf and does not take its place, so that the shelf's sheet for adding a program can come over both.
internal sealed class FirstStartCover(FrameViewModel frame, ILog log)
{
    private PageNavigation? _cover;
    private PageStack? _pages;

    // root is the window's, or null while the frame is not in a window, where the pages can only be taken away.
    public void Show(UIViewController? root)
    {
        var pages = frame.FirstStart;
        if (_cover is not null && !ReferenceEquals(pages, _pages))
        {
            if (_cover is { IsBeingDismissed: false, PresentingViewController: { } below })
            {
                below.DismissViewController(true, null);
            }

            _cover = null;
        }

        if (pages is null || _cover is not null || root is null)
        {
            return;
        }

        _pages = pages;
        _cover = new PageNavigation(pages, log, firstPage: null)
        {
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen,
            ModalTransitionStyle = UIModalTransitionStyle.CrossDissolve,
        };
        var view = _cover.View!;
        view.AccessibilityViewIsModal = true;
        view.BackgroundColor = UIColor.SystemGroupedBackground;
        view.TintColor = UIColor.Label;
        Presenting.Topmost(root).PresentViewController(_cover, true, null);
    }
}
