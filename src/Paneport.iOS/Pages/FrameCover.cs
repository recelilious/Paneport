// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using UIKit;

namespace Paneport.IOS.Pages;

// What the frame's view model has only for a while and shows over the whole frame: the first start, the sheet that
// gets the phone ready for a game, and the page after a game (native-pages.md sections 18, 20 and 21). It lies over
// the pages and does not take their place, so that the shelf's sheet for adding a program can come over both.
internal sealed class FrameCover<TModel>(Func<TModel?> wanted, Func<TModel, UIViewController> create)
    where TModel : class
{
    // How long to wait before it looks again whether a sheet or an alert is gone, or the cover has come.
    private const long LookAgainNanoseconds = 500_000_000;

    private UIViewController? _cover;
    private TModel? _shown;
    private UIViewController? _below;
    private bool _waits;

    // below is the frame's controller, or null while it is not in a window, where a cover can only be taken away.
    // isBack says that the frame has just come: a cover that lay over it went with it, and one that is wanted now,
    // such as the page after a game, is simply there.
    public void Show(UIViewController? below, bool isBack = false)
    {
        _below = below;
        var model = wanted();
        if (isBack && _cover is { PresentingViewController: null })
        {
            _cover = null;
        }

        if (_cover is not null && !ReferenceEquals(model, _shown))
        {
            // UIKit leaves out what is asked for while the cover still comes. One that goes is in the player's hand,
            // who may also let it come back.
            if (_cover.IsBeingPresented || _cover.IsBeingDismissed)
            {
                LookAgain();
                return;
            }

            // UIKit can leave this out too, such as while a page of the cover still goes back, so it is asked again
            // until the cover has gone.
            if (_cover.PresentingViewController is { } presenter)
            {
                presenter.DismissViewController(true, null);
                LookAgain();
                return;
            }

            // It has gone, or the player has taken it away.
            _cover = null;
        }

        if (model is null || _cover is not null || below is null)
        {
            return;
        }

        // Over a sheet or an alert it would go away together with that, so it waits.
        if (below.PresentedViewController is not null)
        {
            LookAgain();
            return;
        }

        _shown = model;
        _cover = create(model);
        below.PresentViewController(_cover, !isBack, null);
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

// How a cover fills the screen. The frame stays in the window below it.
internal static class FullCover
{
    public static UIViewController Of(UIViewController page)
    {
        page.ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
        page.ModalTransitionStyle = UIModalTransitionStyle.CrossDissolve;
        var view = page.View!;
        view.AccessibilityViewIsModal = true;
        view.BackgroundColor = UIColor.SystemGroupedBackground;
        view.TintColor = UIColor.Label;
        return page;
    }
}
