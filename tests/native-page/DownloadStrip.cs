// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.NativePage;

// The download in progress, shown above the tab bar as its bottom accessory.
internal sealed class DownloadStrip : UIView
{
    public DownloadStrip(SampleProgram program)
    {
        // The system gives the strip a fixed height, which two lines of the largest texts do not fit in.
        MaximumContentSizeCategory = UIContentSizeCategory.ExtraExtraLarge;

        var cover = new UIImageView(PlainCover.Draw(program, 32, 32))
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var name = Styles.Label(program.Name, Styles.Bold(UIFontTextStyle.Subheadline), UIColor.Label);
        var left = Styles.Label(
            Texts.Get("strip.left"), Styles.Font(UIFontTextStyle.Caption1), UIColor.SecondaryLabel);
        var texts = new UIStackView(new UIView[] { name, left })
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var percent = Styles.Label("62%", Styles.Font(UIFontTextStyle.Subheadline), UIColor.Label);
        percent.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);

        AddSubview(cover);
        AddSubview(texts);
        AddSubview(percent);
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            cover.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 12),
            cover.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            cover.WidthAnchor.ConstraintEqualTo(32),
            cover.HeightAnchor.ConstraintEqualTo(32),
            texts.LeadingAnchor.ConstraintEqualTo(cover.TrailingAnchor, 10),
            texts.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            texts.TrailingAnchor.ConstraintLessThanOrEqualTo(percent.LeadingAnchor, -8),
            percent.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -12),
            percent.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
        });
    }
}
