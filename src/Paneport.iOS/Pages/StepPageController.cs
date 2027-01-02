// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// A page over the list of the sheet that adds a program: the one that receives from a computer, and the one that
// unpacks a zip. The way back goes through the view model, which may ask first.
internal abstract class StepPageController : UIViewController
{
    private readonly PageViewModel _model;
    private readonly ICommand _leave;
    private readonly ICommand _closed;
    private readonly ModelFollower _follower;

    // closed tells the sheet's view model that the page is gone. It does nothing when that knows already.
    protected StepPageController(PageViewModel model, ICommand leave, ICommand closed)
    {
        _model = model;
        _leave = leave;
        _closed = closed;
        _follower = new ModelFollower(Redraw);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
        NavigationItem.BackAction = UIAction.Create(string.Empty, null, null, _ => leave.Run());
    }

    protected StepView Page { get; } = new();

    protected bool HasLargestTexts => Styles.AreLargest(TraitCollection);

    // What the way back does, also for a swipe that the sheet does not follow.
    public void Leave() => _leave.Run();

    public override void LoadView() => View = Page;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory), typeof(UITraitVerticalSizeClass)],
            static (environment, _) => (environment as StepPageController)?.Redraw());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    // An alert that was asked for before the page was there.
    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        Redraw();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        if (IsMovingFromParentViewController)
        {
            _closed.Run();
        }
    }

    protected abstract void Draw();

    private void Redraw()
    {
        Page.ButtonsScroll =
            HasLargestTexts || TraitCollection.VerticalSizeClass == UIUserInterfaceSizeClass.Compact;
        Draw();
    }

    // While something is under way, neither a swipe down nor one to the side takes the page away.
    protected void Hold(bool isHeld)
    {
        if (NavigationController is not { } sheet || !Equals(sheet.TopViewController))
        {
            return;
        }

        sheet.ModalInPresentation = isHeld;
        sheet.InteractivePopGestureRecognizer?.Enabled = !isHeld;
        sheet.InteractiveContentPopGestureRecognizer?.Enabled = !isHeld;
    }

    // VoiceOver goes to what is new.
    protected static void Say(UIView what) =>
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, what);
}
