// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The download in progress, shown above the tab bar as its bottom accessory.
internal sealed class DownloadStrip : UIView
{
    private readonly DownloadStripViewModel _model;
    private readonly UIImageView _cover = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UILabel _name = Styles.Label(Styles.Bold(UIFontTextStyle.Subheadline), UIColor.Label);
    private readonly UILabel _line = Styles.Label(Styles.Font(UIFontTextStyle.Caption1), UIColor.SecondaryLabel);
    private readonly UILabel _percent = Styles.Label(Styles.Font(UIFontTextStyle.Subheadline), UIColor.Label);

    public DownloadStrip(DownloadStripViewModel model)
    {
        _model = model;

        // The system gives the strip a fixed height, which two lines of the largest texts do not fit in.
        MaximumContentSizeCategory = UIContentSizeCategory.ExtraExtraLarge;

        var texts = new UIStackView([_name, _line])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _percent.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);
        AddSubview(_cover);
        AddSubview(texts);
        AddSubview(_percent);
        NSLayoutConstraint.ActivateConstraints(
        [
            _cover.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 12),
            _cover.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            _cover.WidthAnchor.ConstraintEqualTo(32),
            _cover.HeightAnchor.ConstraintEqualTo(32),
            texts.LeadingAnchor.ConstraintEqualTo(_cover.TrailingAnchor, 10),
            texts.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            texts.TrailingAnchor.ConstraintLessThanOrEqualTo(_percent.LeadingAnchor, -8),
            _percent.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -12),
            _percent.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
        ]);

        AddGestureRecognizer(new UITapGestureRecognizer(() => model.OpenCommand.Run()));
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public void Render()
    {
        // Without a download the strip is taken away, and keeps what it showed while it leaves.
        if (_model.Colors is not { } colors)
        {
            return;
        }

        _cover.Image = PlainCover.Draw(_model.CoverInitial, colors, 32, 32, 6);
        _name.Text = _model.Name;
        _line.Text = _model.Line;
        _percent.Text = _model.PercentText;
        AccessibilityLabel = _model.Label;
        AccessibilityValue = _model.Line;
    }
}
