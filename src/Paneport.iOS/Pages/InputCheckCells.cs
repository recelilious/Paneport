// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using ObjCRuntime;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// A cell of the input check: parts below each other, drawn again with each change of what it shows.
internal abstract class InputCheckCell(NativeHandle handle) : FollowingCell(handle)
{
    private UIStackView? _all;

    protected void Arrange(params UIView[] parts)
    {
        if (_all is not null)
        {
            return;
        }

        _all = new UIStackView(parts)
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 14),
            _all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -14).Yielding(),
        ]);
    }
}

// What the page says about itself, the keyboard and the mouse.
internal sealed class InputCheckTextCell(NativeHandle handle) : InputCheckCell(handle)
{
    private readonly SteadyText _text = new(UIFontTextStyle.Body, UIColor.Label);
    private InputCheckTextRow? _row;

    public void Show(InputCheckTextRow row)
    {
        if (!ReferenceEquals(row, _row))
        {
            _text.Begin();
        }

        _row = row;
        Arrange(_text);
        Follow(row);
    }

    protected override void Render() => _text.Text = _row?.Text ?? string.Empty;
}

// A controller: its name, a drawing of it, and the same in words.
internal sealed class PadCell(NativeHandle handle) : InputCheckCell(handle)
{
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.Label);
    private readonly PadView _drawing = new();
    private readonly SteadyText _words = new(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private InputCheckPadViewModel? _pad;

    public void Show(InputCheckPadViewModel pad)
    {
        if (!ReferenceEquals(pad, _pad))
        {
            _words.Begin();
        }

        _pad = pad;
        Arrange(_name, _drawing, _words);
        Follow(pad);
    }

    protected override void Render()
    {
        if (_pad is not { } pad)
        {
            return;
        }

        _name.Text = pad.Title;
        _drawing.Show(pad.State);
        _words.Text = pad.StateText;
        IsAccessibilityElement = true;
        AccessibilityLabel = pad.Title;
        AccessibilityValue = pad.StateText;
        AccessibilityTraits = UIAccessibilityTrait.UpdatesFrequently;
    }
}

// The area for the fingers, and in words where they are.
internal sealed class TouchCell(NativeHandle handle) : InputCheckCell(handle)
{
    private readonly TouchArea _area = new();
    private readonly SteadyText _places = new(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private InputCheckTouchRow? _row;

    public void Show(InputCheckTouchRow row)
    {
        _row = row;
        _area.Touched = row.Touch;
        Arrange(_area, _places);
        Follow(row);
    }

    protected override void Render() => _places.Text = _row?.Text ?? string.Empty;
}

// Reports fingers by their place in it. A mouse has a line of its own on the page, so its pointer is no finger here.
internal sealed class TouchArea : UIView, ITouchObserver
{
    private const int Side = 180;

    private readonly TouchReporter _reporter = new() { DropsIndirectPointer = true };

    public TouchArea()
    {
        _reporter.Observer = this;
        MultipleTouchEnabled = true;

        // VoiceOver leaves the fingers in it to the area.
        IsAccessibilityElement = true;
        AccessibilityLabel = InputCheckTexts.TouchHere;
        AccessibilityTraits = UIAccessibilityTrait.AllowsDirectInteraction;
        BackgroundColor = UIColor.TertiarySystemFill;
        Layer.CornerRadius = 16;
        var hint = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel, UITextAlignment.Center);
        hint.Text = InputCheckTexts.TouchHere;
        AddSubview(hint);
        NSLayoutConstraint.ActivateConstraints(
        [
            HeightAnchor.ConstraintGreaterThanOrEqualTo(Side),
            HeightAnchor.ConstraintGreaterThanOrEqualTo(hint.HeightAnchor, 1, 24),
            hint.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            hint.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 16),
            hint.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -16),
        ]);
    }

    public Action<uint, Paneport.Core.Input.TouchPhase, double, double>? Touched { get; set; }

    // No gesture of the views around it takes a finger away: not the scrolling and not the swipe back.
    public override bool GestureRecognizerShouldBegin(UIGestureRecognizer gestureRecognizer) => false;

    public override void TouchesBegan(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesMoved(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesEnded(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public void OnTouch(in TouchSample sample) =>
        Touched?.Invoke((uint)sample.Id, sample.Phase, sample.X / Bounds.Width, sample.Y / Bounds.Height);

    public void OnOpenTouches(IReadOnlyCollection<long> ids)
    {
    }

    private void Report(NSSet touches, UIEvent? evt) =>
        _reporter.Report(touches, evt, TouchOwner.Overlay, this, belongsToGameView: null);
}
