// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The first start over the whole frame, while the frame's view model has it (native-pages.md section 18). It lies over
// the shelf and does not take its place, so that the shelf's sheet for adding a program can come over both.
internal sealed class FirstStartCover(FrameViewModel frame, ILog log)
{
    // How long to wait before it looks again whether a sheet or an alert is gone.
    private const long LookAgainNanoseconds = 500_000_000;

    private PageNavigation? _cover;
    private PageStack? _pages;
    private UIViewController? _below;
    private bool _waits;

    // below is the frame's controller, or null while it is not in a window, where the pages can only be taken away.
    public void Show(UIViewController? below)
    {
        _below = below;
        var pages = frame.FirstStart;
        if (_cover is not null && !ReferenceEquals(pages, _pages))
        {
            if (_cover is { IsBeingDismissed: false, PresentingViewController: { } presenting })
            {
                presenting.DismissViewController(true, null);
            }

            _cover = null;
        }

        if (pages is null || _cover is not null || below is null)
        {
            return;
        }

        // Over a sheet or an alert it would go away together with that, so it waits.
        if (below.PresentedViewController is not null)
        {
            LookAgain();
            return;
        }

        _pages = pages;
        _cover = Create(pages, log);
        below.PresentViewController(_cover, true, null);
    }

    private static PageNavigation Create(PageStack pages, ILog log)
    {
        var cover = new PageNavigation(pages, log, firstPage: null)
        {
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen,
            ModalTransitionStyle = UIModalTransitionStyle.CrossDissolve,
        };
        var view = cover.View!;
        view.AccessibilityViewIsModal = true;
        view.BackgroundColor = UIColor.SystemGroupedBackground;
        view.TintColor = UIColor.Label;
        return cover;
    }

    private void LookAgain()
    {
        if (_waits)
        {
            return;
        }

        _waits = true;
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookAgainNanoseconds), () =>
        {
            _waits = false;
            Show(_below);
        });
    }
}
