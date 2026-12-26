// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// A few grey words in a capsule, as the mark of a setting. VoiceOver hears them with the setting's value.
internal sealed class PillView : UIView
{
    private readonly UILabel _label = Styles.Label(Styles.Font(UIFontTextStyle.Caption1), UIColor.SecondaryLabel);

    public PillView()
    {
        BackgroundColor = UIColor.TertiarySystemFill;
        TranslatesAutoresizingMaskIntoConstraints = false;
        SetContentHuggingPriority(1000, UILayoutConstraintAxis.Horizontal);
        _label.SetContentHuggingPriority(1000, UILayoutConstraintAxis.Horizontal);
        _label.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);
        _label.IsAccessibilityElement = false;
        AddSubview(_label);
        NSLayoutConstraint.ActivateConstraints(
        [
            _label.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 8),
            _label.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -8).Yielding(),
            _label.TopAnchor.ConstraintEqualTo(TopAnchor, 3),
            _label.BottomAnchor.ConstraintEqualTo(BottomAnchor, -3).Yielding(),
        ]);
    }

    public string? Text
    {
        get => _label.Text;
        set => _label.Text = value;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Layer.CornerRadius = Bounds.Height / 2;
    }
}
