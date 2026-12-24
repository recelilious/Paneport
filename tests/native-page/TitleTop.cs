// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.NativePage;

// The cover, the name and the main button, in the first cell of the title's page.
internal static class TitleTop
{
    public static void Fill(UIView parent, SampleProgram program)
    {
        var cover = new UIImageView(PlainCover.Draw(program, 120, 160))
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var name = Styles.Label(program.Name, Styles.Bold(UIFontTextStyle.Title1), UIColor.Label);
        name.Lines = 0;
        var source = Styles.Label(
            Texts.Get("title.source") + " · " + program.Size,
            Styles.Font(UIFontTextStyle.Subheadline),
            UIColor.SecondaryLabel);
        source.Lines = 0;

        var dot = new UIImageView(UIImage.GetSystemImage("circle.fill"))
        {
            TintColor = UIColor.SystemGreen,
            ContentMode = UIViewContentMode.ScaleAspectFit,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var runs = Styles.Label(Texts.Get("title.runs"), Styles.Font(UIFontTextStyle.Subheadline), UIColor.Label);
        var rating = Stack(UILayoutConstraintAxis.Horizontal, 6, dot, runs);
        rating.Alignment = UIStackViewAlignment.Center;

        var texts = Stack(UILayoutConstraintAxis.Vertical, 6, name, source, rating);
        texts.Alignment = UIStackViewAlignment.Leading;
        var top = Stack(UILayoutConstraintAxis.Horizontal, 16, cover, texts);
        top.Alignment = UIStackViewAlignment.Center;
        var start = Styles.ProminentButton(Texts.Get("action.start"), "play.fill");
        var all = Stack(UILayoutConstraintAxis.Vertical, 16, top, start);

        parent.AddSubview(all);
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            cover.WidthAnchor.ConstraintEqualTo(120),
            cover.HeightAnchor.ConstraintEqualTo(160),
            dot.WidthAnchor.ConstraintEqualTo(10),
            dot.HeightAnchor.ConstraintEqualTo(10),
            start.HeightAnchor.ConstraintGreaterThanOrEqualTo(54),
            all.LeadingAnchor.ConstraintEqualTo(parent.LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(parent.TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(parent.TopAnchor),
            all.BottomAnchor.ConstraintEqualTo(parent.BottomAnchor),
        });
    }

    private static UIStackView Stack(UILayoutConstraintAxis axis, nfloat spacing, params UIView[] views)
    {
        return new UIStackView(views)
        {
            Axis = axis,
            Spacing = spacing,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
    }
}
