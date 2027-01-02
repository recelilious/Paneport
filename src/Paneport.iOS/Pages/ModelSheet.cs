// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using UIKit;

namespace Paneport.IOS.Pages;

// A sheet that is there while a page's view model has something to show in it, such as the program that is added.
internal sealed class ModelSheet(
    Func<object?> shown, Func<object, UIViewController> pageOf, Action close, Action? gone = null)
    : UIAdaptivePresentationControllerDelegate
{
    // iOS tells of the player's swipe in the moment in which the sheet is gone. A sheet that is still missing after
    // this time was taken away by something else.
    private const long LookAgainNanoseconds = 500_000_000;

    private UINavigationController? _sheet;
    private object? _model;
    private UIViewController? _root;

    // root is the window's, or null while the page is not in a window, where a sheet can only be taken away.
    public void Show(UIViewController? root)
    {
        var model = shown();
        if (_sheet is not null && !ReferenceEquals(model, _model))
        {
            // Asked of the controller below, so that what lies over the sheet goes with it. iOS may have
            // taken the sheet away already.
            if (_sheet is { IsBeingDismissed: false, PresentingViewController: { } below })
            {
                below.DismissViewController(true, gone);
            }

            _sheet = null;
        }

        if (model is null || _sheet is not null || root is null)
        {
            return;
        }

        _model = model;
        _root = root;
        _sheet = new Sheet(pageOf(model), this) { ModalPresentationStyle = UIModalPresentationStyle.PageSheet };

        // On a phone that lies on its side the sheet would else take the page below it off the screen, and with it what
        // it shows.
        _sheet.SheetPresentationController!.PrefersEdgeAttachedInCompactHeight = true;
        _sheet.PresentationController!.Delegate = this;
        Presenting.Topmost(root).PresentViewController(_sheet, true, null);
    }

    // The player swiped down a sheet that its page holds, which may ask about that.
    public override void DidAttemptToDismiss(UIPresentationController presentationController) =>
        (_sheet?.TopViewController as StepPageController)?.Leave();

    // The player swiped the sheet down.
    public override void DidDismiss(UIPresentationController presentationController)
    {
        _sheet = null;
        close();

        // A close that was refused leaves the sheet to be shown again.
        Show(_root);
    }

    // Two quick taps in iOS's picker can take away the sheet under it as well, and iOS tells nobody. The page would
    // go on without its sheet, and could not begin again. So the sheet comes back, with what was chosen.
    private void LookAfter(Sheet sheet)
    {
        if (!ReferenceEquals(sheet, _sheet))
        {
            return;
        }

        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookAgainNanoseconds), () =>
        {
            if (ReferenceEquals(sheet, _sheet) && sheet.PresentingViewController is null)
            {
                _sheet = null;
                Show(_root);
            }
        });
    }

    private sealed class Sheet(UIViewController page, ModelSheet owner) : UINavigationController(page)
    {
        public override void ViewDidDisappear(bool animated)
        {
            base.ViewDidDisappear(animated);
            owner.LookAfter(this);
        }
    }
}
