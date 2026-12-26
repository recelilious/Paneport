// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using CoreGraphics;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the sheet that gets the phone ready shows: a heading, what happens now, and what can be done. The sheet is as
// tall as this page, and full height for the help that opens over it.
internal sealed class PreparationController : UIViewController
{
    private const int Edge = 24;
    private const int Above = 32;
    private const int Below = 12;

    // On a phone that is held sideways, where a sheet would be as wide as the screen. The navigation takes this from
    // the page on top of it, so the help gets it too.
    private const int WidthOfTheSheet = 430;

    // The height of a wide button, so that nothing moves when the sign of waiting takes its place.
    private const int HeightOfAButton = 50;

    private readonly PreparationViewModel _model;
    private readonly ModelFollower _follower;

    // UIKit keeps the function that reads it as long as the sheet, so the function reaches this and never the page,
    // which would then stay with the sheet.
    private readonly StrongBox<nfloat> _height = new(300);
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _page = Column(10);
    private readonly UIStackView _buttons = Column(4);
    private readonly UILabel _heading = Styles.Text(UIFontTextStyle.Title1, UIColor.Label);
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel);
    private PreparationStep? _step;

    public PreparationController(PreparationViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);

        // The heading stands on the page, and the bar is there only for the help, whose way back shows no text.
        NavigationItem.BackButtonTitle = model.Header;
        NavigationItem.BackButtonDisplayMode = UINavigationItemBackButtonDisplayMode.Minimal;
        PreferredContentSize = new CGSize(WidthOfTheSheet, _height.Value);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        _heading.Font = Styles.Bold(UIFontTextStyle.Title1);
        _heading.AccessibilityTraits = UIAccessibilityTrait.Header;
        _page.AddArrangedSubview(_heading);
        _page.AddArrangedSubview(_text);
        _page.AddArrangedSubview(_buttons);
        _page.SetCustomSpacing(24, _text);
        _page.TranslatesAutoresizingMaskIntoConstraints = false;
        _scroll.AddSubview(_page);
        View!.AddSubview(_scroll);
        var content = _scroll.ContentLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _scroll.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            _scroll.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
            content.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
            _page.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, Edge),
            _page.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -Edge),
            _page.TopAnchor.ConstraintEqualTo(content.TopAnchor, Above),
            _page.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Below),
        ]);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as PreparationController)?.TextSizeChanged());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        NavigationController?.SetNavigationBarHidden(true, animated);
        _follower.Start(_model);
        var height = _height;
        SetDetents(UISheetPresentationControllerDetent.Create(
            "page", context => nfloat.Min(height.Value, context.MaximumDetentValue)));
    }

    public override void ViewWillDisappear(bool animated)
    {
        base.ViewWillDisappear(animated);
        if (NavigationController is { TopViewController: { } help } pages && !Equals(help, this))
        {
            help.PreferredContentSize = PreferredContentSize;
            pages.SetNavigationBarHidden(false, animated);
            SetDetents(UISheetPresentationControllerDetent.CreateLargeDetent());
        }
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    // The width is known now.
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        if (Measure())
        {
            SheetPresentationController?.InvalidateDetents();
        }
    }

    // The labels get their new fonts only after this.
    private void TextSizeChanged()
    {
        _heading.Font = Styles.Bold(UIFontTextStyle.Title1);
        BeginInvokeOnMainThread(Fit);
    }

    private void Draw()
    {
        if (_model.Step == _step)
        {
            return;
        }

        var isFirst = _step is null;
        var isSameHeading = _heading.Text == _model.Heading;
        _step = _model.Step;
        _heading.Text = _model.Heading;
        _text.Text = _model.Text;
        foreach (var old in _buttons.ArrangedSubviews)
        {
            old.RemoveFromSuperview();
        }

        if (_model.IsWaiting)
        {
            _buttons.AddArrangedSubview(CreateSign());
        }

        if (_model.MainButton is { } main)
        {
            _buttons.AddArrangedSubview(WideButton.For(main, isMain: true));
        }

        if (_model.SecondButton is { } second)
        {
            _buttons.AddArrangedSubview(WideButton.For(second, isMain: false));
        }

        _buttons.AddArrangedSubview(WideButton.For(_model.Later, isMain: false));
        Fit();

        // VoiceOver goes to what is new.
        if (!isFirst)
        {
            UIAccessibility.PostNotification(
                UIAccessibilityPostNotification.LayoutChanged, isSameHeading ? _text : _heading);
        }
    }

    // The sheet takes the height that the page needs.
    private void Fit()
    {
        if (Measure())
        {
            Change(sheet => sheet.InvalidateDetents());
        }
    }

    // Says whether the page needs another height than before.
    private bool Measure()
    {
        var needed = _page.SystemLayoutSizeFittingSize(
            new CGSize(View!.Bounds.Width - (2 * Edge), 0),
            (float)UILayoutPriority.Required,
            (float)UILayoutPriority.FittingSizeLevel).Height;
        var height = nfloat.Ceiling(Above + needed + Below);
        if (height == _height.Value)
        {
            return false;
        }

        _height.Value = height;

        // A form sheet takes a size only with both numbers.
        PreferredContentSize = new CGSize(WidthOfTheSheet, height);
        return true;
    }

    private void SetDetents(UISheetPresentationControllerDetent detent) => Change(sheet => sheet.Detents = [detent]);

    // A sheet that only comes in now takes its height without a movement of its own.
    private void Change(Action<UISheetPresentationController> change)
    {
        if (SheetPresentationController is not { } sheet)
        {
            return;
        }

        if (NavigationController?.ViewIfLoaded?.Window is null)
        {
            change(sheet);
        }
        else
        {
            sheet.AnimateChanges(() => change(sheet));
        }
    }

    private static UIActivityIndicatorView CreateSign()
    {
        var sign = new UIActivityIndicatorView(UIActivityIndicatorViewStyle.Medium);
        sign.HeightAnchor.ConstraintGreaterThanOrEqualTo(HeightOfAButton).Active = true;
        sign.StartAnimating();
        return sign;
    }

    private static UIStackView Column(nfloat spacing) =>
        new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = spacing };
}
