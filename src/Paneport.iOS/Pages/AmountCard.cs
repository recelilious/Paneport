// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// How much of something is there: its name, the bar, and the amounts in words.
internal sealed class AmountCard : UIView
{
    private const int Edge = 16;

    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.Label);
    private readonly UIProgressView _bar = new(UIProgressViewStyle.Default);
    private readonly UILabel _amounts = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SecondaryLabel);

    public AmountCard()
    {
        this.MakeCard();
        var all = PresetParts.Column([_name, _bar, _amounts]);
        all.Spacing = 12;
        AddSubview(all);
        NSLayoutConstraint.ActivateConstraints(
        [
            all.TopAnchor.ConstraintEqualTo(TopAnchor, Edge),
            all.BottomAnchor.ConstraintEqualTo(BottomAnchor, -Edge),
            all.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Edge),
            all.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Edge),
        ]);
    }

    public void Show(string name, double progress, string amounts)
    {
        _name.LineBreakMode = Styles.WrapOf(name);
        _name.Text = name;
        _bar.Progress = (float)progress;
        _amounts.Text = amounts;
    }
}
