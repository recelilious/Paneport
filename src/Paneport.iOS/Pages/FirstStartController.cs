// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The page of the first start (native-pages.md section 18): what Paneport is for, three steps on a card, and the
// buttons of the step that comes now.
internal sealed class FirstStartController : UIViewController
{
    private const int Edge = 16;

    private readonly FirstStartViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _steps = Column(20);
    private readonly UIStackView _buttons = Column(8);
    private ShelfMenuItem? _main;

    public FirstStartController(FirstStartViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);

        // The heading stands on the page, so the bar has none. The button that leads back here does not show it: it is
        // so long that the title beside it would leave the middle.
        NavigationItem.BackButtonTitle = model.Header;
        NavigationItem.BackButtonDisplayMode = UINavigationItemBackButtonDisplayMode.Minimal;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
        var later = model.Later;
        NavigationItem.RightBarButtonItem = new UIBarButtonItem(
            later.Text, UIBarButtonItemStyle.Plain, (_, _) => later.Command.Run());
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        View.AddSubview(_scroll);
        var heading = Styles.Text(UIFontTextStyle.LargeTitle, UIColor.Label);
        heading.Font = Styles.Bold(UIFontTextStyle.LargeTitle);
        heading.Text = _model.Header;
        heading.AccessibilityTraits = UIAccessibilityTrait.Header;
        var introduction = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel);
        introduction.Text = _model.Introduction;
        _steps.MakeCard();
        _steps.LayoutMarginsRelativeArrangement = true;
        _steps.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(20, Edge, 20, Edge);

        // The empty view takes what is left of the screen, so that the buttons stand at its end.
        var page = Column(0);
        page.AddArrangedSubview(heading);
        page.AddArrangedSubview(introduction);
        page.AddArrangedSubview(_steps);
        var rest = new UIView();
        page.AddArrangedSubview(rest);
        page.AddArrangedSubview(_buttons);
        page.SetCustomSpacing(12, heading);
        page.SetCustomSpacing(28, introduction);
        page.SetCustomSpacing(28, _steps);
        page.TranslatesAutoresizingMaskIntoConstraints = false;
        _scroll.AddSubview(page);
        var content = _scroll.ContentLayoutGuide;
        var width = View.ReadableContentGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _scroll.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            _scroll.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
            content.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
            page.LeadingAnchor.ConstraintEqualTo(width.LeadingAnchor),
            page.TrailingAnchor.ConstraintEqualTo(width.TrailingAnchor),
            page.TopAnchor.ConstraintEqualTo(content.TopAnchor, Edge),
            page.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Edge),
            page.HeightAnchor.ConstraintGreaterThanOrEqualTo(_scroll.SafeAreaLayoutGuide.HeightAnchor, 1, -2 * Edge),
        ]);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    // On a phone that is held sideways the buttons lie below the end of the screen.
    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        _scroll.FlashScrollIndicators();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    private void Draw()
    {
        foreach (var (index, step) in _model.Steps.Index())
        {
            if (index == _steps.ArrangedSubviews.Length)
            {
                _steps.AddArrangedSubview(new FirstStartStepView());
            }

            ((FirstStartStepView)_steps.ArrangedSubviews[index]).Show(step);
        }

        if (_model.MainButton == _main)
        {
            return;
        }

        var isFirst = _main is null;
        _main = _model.MainButton;
        foreach (var old in _buttons.ArrangedSubviews)
        {
            old.RemoveFromSuperview();
        }

        _buttons.AddArrangedSubview(WideButton.For(_main, isMain: true));
        if (_model.SecondButton is { } second)
        {
            _buttons.AddArrangedSubview(WideButton.For(second, isMain: false));
        }

        // VoiceOver stood on a button that is gone.
        if (!isFirst)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, _steps);
        }
    }

    private static UIStackView Column(nfloat spacing) =>
        new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = spacing };
}

// A step: its number, which becomes a check mark when it is done, what it is, and what it asks for.
internal sealed class FirstStartStepView : UIStackView
{
    private readonly UIImageView _sign = new()
    {
        ContentMode = UIViewContentMode.Center,
        PreferredSymbolConfiguration = UIImageSymbolConfiguration.Create(UIFontTextStyle.Title1),
    };

    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.Label);
    private readonly UILabel _detail = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SecondaryLabel);

    public FirstStartStepView()
    {
        Spacing = 14;
        Alignment = UIStackViewAlignment.Center;
        _sign.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        _sign.SetContentCompressionResistancePriority(
            (float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        AddArrangedSubview(_sign);
        AddArrangedSubview(new UIStackView([_name, _detail]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 2 });
        IsAccessibilityElement = true;
    }

    public void Show(FirstStartStep step)
    {
        var isDone = step.State == FirstStartStepState.Done;
        var isCurrent = step.State == FirstStartStepState.Current;
        _sign.Image = UIImage.GetSystemImage(
            isDone ? "checkmark.circle.fill" : isCurrent ? $"{step.Number}.circle.fill" : $"{step.Number}.circle");
        _sign.TintColor = isDone ? UIColor.SystemGreen : isCurrent ? UIColor.Label : UIColor.SecondaryLabel;
        _name.Text = step.Name;
        _name.TextColor = isCurrent ? UIColor.Label : UIColor.SecondaryLabel;
        _detail.Text = step.Detail;
        AccessibilityLabel = $"{step.Number}. {step.Name}";
        AccessibilityValue = step.SpokenDetail;
        AccessibilityTraits = isCurrent ? UIAccessibilityTrait.Selected : UIAccessibilityTrait.StaticText;
    }
}
