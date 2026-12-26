// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.iOS;
using Paneport.Core.ViewModels;
using Paneport.UI.Views;
using UIKit;

namespace Paneport.IOS.Pages;

// A page that Avalonia draws, inside the native frame, as the pages of the developer mode are (native-pages.md
// section 15). iOS's bar has its heading and the way back.
internal sealed class HostedPageController : UIViewController
{
    private readonly PageViewModel _page;
    private AvaloniaView? _drawn;

    public HostedPageController(PageViewModel page)
    {
        _page = page;
        NavigationItem.Title = page.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemBackground;
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        if (_drawn is not null)
        {
            return;
        }

        var view = View!;
        _drawn = new AvaloniaView
        {
            Content = new HostedPage { DataContext = _page },
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        view.AddSubview(_drawn);

        // Avalonia makes no room for the keyboard. This guide ends where the safe area does until a keyboard comes.
        var safe = view.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _drawn.TopAnchor.ConstraintEqualTo(safe.TopAnchor),
            _drawn.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor),
            _drawn.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
            _drawn.BottomAnchor.ConstraintEqualTo(view.KeyboardLayoutGuide.TopAnchor),
        ]);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        SwipeBackFromTheContent(enabled: false);
    }

    public override void ViewWillDisappear(bool animated)
    {
        base.ViewWillDisappear(animated);
        SwipeBackFromTheContent(enabled: true);
    }

    // From iOS 26 on a drag to the right anywhere on a page goes back. Where a finger drags for the page's own sake,
    // across the touch check or along typed text, only the swipe from the edge and the back button do.
    private void SwipeBackFromTheContent(bool enabled)
    {
        if (_page is InputCheckViewModel or SignInViewModel
            && NavigationController?.InteractiveContentPopGestureRecognizer is { } swipe)
        {
            swipe.Enabled = enabled;
        }
    }

    // The page left the stack. Avalonia keeps the view's top level and its layer until the view is disposed, and
    // nothing else does that.
    public override void DidMoveToParentViewController(UIViewController? parent)
    {
        base.DidMoveToParentViewController(parent);
        if (parent is null && _drawn is { } drawn)
        {
            _drawn = null;
            drawn.RemoveFromSuperview();
            drawn.Content = null;
            drawn.Dispose();
        }
    }
}
