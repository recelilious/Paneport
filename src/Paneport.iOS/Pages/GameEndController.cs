// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The page after a game (native-pages.md section 21): the cover, how the game ended, and the one way on, which closes
// the app. The parts stand below each other, and on a phone that is held sideways the cover stands beside the rest.
internal sealed class GameEndController : UIViewController
{
    private const int Edge = 24;
    private const int WidthOfTheTexts = 420;

    private readonly GameEndViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _page = new()
    {
        Spacing = 32,
        Alignment = UIStackViewAlignment.Center,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private readonly UILabel _heading = Styles.Text(UIFontTextStyle.Title1, UIColor.Label);
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel);

    public GameEndController(GameEndViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        if (_model.Colors is { } colors)
        {
            var cover = new UIImageView(PlainCover.Draw(_model.CoverInitial, colors, 150, 200, 18))
            {
                ContentMode = UIViewContentMode.Center,
            };
            cover.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
            cover.SetContentCompressionResistancePriority(
                (float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
            _page.AddArrangedSubview(cover);
        }

        _heading.Text = _model.Heading;
        _heading.AccessibilityTraits = UIAccessibilityTrait.Header;
        var button = WideButton.For(_model.Close, isMain: true);
        var texts = new UIStackView([_heading, _text, button])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 10,
        };
        texts.SetCustomSpacing(28, _text);
        _page.AddArrangedSubview(texts);
        _scroll.AddSubview(_page);

        // Also when there is nothing to scroll, or the page would stand in the middle of the whole screen and not of
        // what is free of it.
        _scroll.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
        View!.AddSubview(_scroll);
        var (content, screen) = (_scroll.ContentLayoutGuide, _scroll.SafeAreaLayoutGuide);
        var width = texts.WidthAnchor.ConstraintEqualTo(WidthOfTheTexts);
        var height = content.HeightAnchor.ConstraintEqualTo(screen.HeightAnchor);
        width.Priority = (float)UILayoutPriority.DefaultHigh;
        height.Priority = (float)UILayoutPriority.DefaultLow;
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _scroll.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            _scroll.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
            texts.WidthAnchor.ConstraintLessThanOrEqualTo(WidthOfTheTexts),
            width,
            height,

            // In the middle of the screen, or as tall as it needs to be.
            content.WidthAnchor.ConstraintEqualTo(screen.WidthAnchor),
            content.HeightAnchor.ConstraintGreaterThanOrEqualTo(screen.HeightAnchor),
            _page.CenterXAnchor.ConstraintEqualTo(content.CenterXAnchor),
            _page.WidthAnchor.ConstraintLessThanOrEqualTo(content.WidthAnchor, 1, -2 * Edge),
            _page.CenterYAnchor.ConstraintEqualTo(content.CenterYAnchor),
            _page.TopAnchor.ConstraintGreaterThanOrEqualTo(content.TopAnchor, Edge),
        ]);
        RegisterForTraitChanges(
            [typeof(UITraitVerticalSizeClass)],
            static (environment, _) => (environment as GameEndController)?.Arrange());
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as GameEndController)?.SetTheHeadingsFont());
        Arrange();
        SetTheHeadingsFont();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    // The cause of an end can come after the page.
    private void Draw()
    {
        var isAnother = _text.Text is { Length: > 0 } before && before != _model.Text;
        _text.Text = _model.Text;
        if (isAnother)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, _text);
        }
    }

    private void SetTheHeadingsFont() => _heading.Font = Styles.Bold(UIFontTextStyle.Title1);

    private void Arrange()
    {
        var isSideways = TraitCollection.VerticalSizeClass == UIUserInterfaceSizeClass.Compact;
        _page.Axis = isSideways ? UILayoutConstraintAxis.Horizontal : UILayoutConstraintAxis.Vertical;
        _heading.TextAlignment = isSideways ? UITextAlignment.Natural : UITextAlignment.Center;
        _text.TextAlignment = _heading.TextAlignment;
    }
}
