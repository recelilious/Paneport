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
    private nfloat _line;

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

    // A cell that is used again for another row begins with no lines.
    public void Begin() => _least.Constant = 0;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var line = _label.Font.LineHeight;
        if (Bounds.Width != _width || line != _line)
        {
            _width = Bounds.Width;
            _line = line;
            Begin();
        }

        if (_label.Frame.Height > _least.Constant)
        {
            _least.Constant = _label.Frame.Height;
        }
    }
}
