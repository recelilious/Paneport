// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A number that a finger drags: its name, iOS's slider and the number with its unit.
internal sealed class SliderLine : UIStackView
{
    private readonly StepperRowViewModel _row;

    public SliderLine(StepperRowViewModel row)
    {
        _row = row;
        Alignment = UIStackViewAlignment.Center;
        Spacing = 14;
        Name.Text = row.Name;
        Number.TextAlignment = UITextAlignment.Right;
        foreach (var label in (UILabel[])[Name, Number])
        {
            label.Lines = 1;
            label.SetContentHuggingPriority(999, UILayoutConstraintAxis.Horizontal);
            label.SetContentCompressionResistancePriority(999, UILayoutConstraintAxis.Horizontal);
            label.IsAccessibilityElement = false;
        }

        // Room for the widest number, so that the slider keeps its length while it moves.
        Number.Text = "100%";
        Number.WidthAnchor.ConstraintGreaterThanOrEqualTo(Number.IntrinsicContentSize.Width).Active = true;

        Slider.MinValue = row.Minimum;
        Slider.MaxValue = row.Maximum;
        Slider.MinimumTrackTintColor = UIColor.White;
        Slider.AccessibilityLabel = row.Name;
        Slider.ValueChanged += (sender, _) => row.Change((int)Math.Round(((UISlider)sender!).Value));
        AddArrangedSubview(Name);
        AddArrangedSubview(Slider);
        AddArrangedSubview(Number);
        HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
    }

    public UILabel Name { get; } = Styles.Text(UIFontTextStyle.Body, UIColor.White);

    public UISlider Slider { get; } = new();

    public UILabel Number { get; } = Styles.Text(UIFontTextStyle.Body, UIColor.White);

    // A number that is that of all controls is fainter than one of the control's own.
    public void Draw(bool isFaint = false)
    {
        Slider.Enabled = _row.CanChange;
        Slider.AccessibilityValue = _row.Value;
        Number.Text = _row.Value;
        Number.Alpha = isFaint ? 0.6f : 1;

        // The finger has a place between two numbers, from which the slider must not jump.
        if (!Slider.Tracking)
        {
            Slider.SetValue(_row.Number, false);
        }
    }
}
