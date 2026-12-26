// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// A text that changes many times a second. It keeps the most lines that it had, so that what stands below it stays in
// its place.
internal sealed class SteadyText : UIView
{
    private readonly UILabel _label;
    private readonly NSLayoutConstraint _least;
    private nfloat _width;

    public SteadyText(UIFontTextStyle style, UIColor color)
    {
        _label = Styles.Text(style, color);
        _least = HeightAnchor.ConstraintGreaterThanOrEqualTo(0);
        var smallest = HeightAnchor.ConstraintEqualTo(0);
        smallest.Priority = 1;
        AddSubview(_label);
        NSLayoutConstraint.ActivateConstraints(
        [
            _least,
            smallest,
            _label.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _label.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _label.TopAnchor.ConstraintEqualTo(TopAnchor),
            _label.BottomAnchor.ConstraintLessThanOrEqualTo(BottomAnchor),
        ]);
    }

    public string Text
    {
        set => _label.Text = value;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (Bounds.Width != _width)
        {
            _width = Bounds.Width;
            _least.Constant = 0;
        }

        if (_label.Frame.Height > _least.Constant)
        {
            _least.Constant = _label.Frame.Height;
        }
    }
}
