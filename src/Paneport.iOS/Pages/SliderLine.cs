// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A number that a finger drags: its name, iOS's slider and the number with its unit.
internal sealed class SliderLine : UIStackView
{
    private readonly StepperRowViewModel _row;
    private readonly bool _byShare;

    // By share, the same way of the slider always multiplies the number by the same, for a range whose low numbers
    // matter most.
    public SliderLine(StepperRowViewModel row, bool byShare = false)
    {
        (_row, _byShare) = (row, byShare);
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
        Number.Text = row.Widest;
        Number.WidthAnchor.ConstraintGreaterThanOrEqualTo(Number.IntrinsicContentSize.Width).Active = true;

        Slider.MinValue = PlaceOf(row.Minimum);
        Slider.MaxValue = PlaceOf(row.Maximum);
        Slider.MinimumTrackTintColor = UIColor.White;
        Slider.AccessibilityLabel = row.Name;
        // The slider keeps its handlers, which must not hold this view.
        Slider.ValueChanged += (sender, _) => row.Change(NumberAt(((UISlider)sender!).Value, byShare));
        Slider.TouchUpInside += OnLifted;
        Slider.TouchUpOutside += OnLifted;
        Slider.TouchCancel += OnLifted;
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
            Slider.SetValue(PlaceOf(_row.Number), false);
        }
    }

    // What a finger does that moves the slider and leaves it, for the walk, which has none.
    public void MoveTo(int number)
    {
        Slider.SetValue(PlaceOf(number), false);
        Slider.SendActionForControlEvents(UIControlEvent.ValueChanged);
        Slider.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    // The number under the finger may be one that was not taken.
    private static void OnLifted(object? sender, EventArgs e)
    {
        if (sender is UISlider { Superview: SliderLine line })
        {
            line.Slider.SetValue(line.PlaceOf(line._row.Number), false);
        }
    }

    private float PlaceOf(int number) => _byShare ? MathF.Log(number) : number;

    private static int NumberAt(float place, bool byShare) => (int)Math.Round(byShare ? Math.Exp(place) : place);
}
