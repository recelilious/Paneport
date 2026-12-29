// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Controls;
using UIKit;

namespace Paneport.IOS.Pages;

// A stick on the panel that sends nothing. A finger pushes it as the one on the screen, and the chart beside it shows
// where the push lands.
internal sealed class TestStick : UIView
{
    private const int Side = 108;

    private readonly Action<double> _pushed;
    private readonly DrawnControl _drawn;

    public TestStick(Action<double> pushed)
    {
        _pushed = pushed;
        TranslatesAutoresizingMaskIntoConstraints = false;
        NSLayoutConstraint.ActivateConstraints(
        [
            WidthAnchor.ConstraintEqualTo(Side), HeightAnchor.ConstraintEqualTo(Side),
        ]);
        var stick = new PresetControl(
            ControlFace.LeftStick, ControlAnchor.BottomLeft, 0, 0, ControlAction.Pad(PadPart.LeftStick));
        _drawn = DrawnControl.Of(
            stick,
            new ControlPlace(Side / 2.0, Side / 2.0, Side, Side, IsRound: true),
            new ControlPreset(string.Empty, ControlPresetKind.Gamepad) { Size = 84 });
        Layer.AddSublayer(_drawn.Layer);
    }

    public override bool GestureRecognizerShouldBegin(UIGestureRecognizer gestureRecognizer) => false;

    public override void TouchesBegan(NSSet touches, UIEvent? evt) => Push(touches);

    public override void TouchesMoved(NSSet touches, UIEvent? evt) => Push(touches);

    public override void TouchesEnded(NSSet touches, UIEvent? evt) => Rest();

    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => Rest();

    public void Leave() => _drawn.Dispose();

    // As far as ControlTouches counts it.
    private void Push(NSSet touches)
    {
        var finger = ((UITouch)touches.AnyObject!).LocationInView(this);
        var (x, y) = ((double)finger.X - (Side / 2.0), (double)finger.Y - (Side / 2.0));
        var length = Math.Sqrt((x * x) + (y * y));
        var push = Math.Min(1, length / (Side * ControlTouches.WayOfAStick));
        var part = length > 0 ? push / length : 0;
        _drawn.Show(new ControlShown(IsHeld: true, PushX: x * part, PushY: -y * part));
        _pushed(push);
    }

    private void Rest()
    {
        _drawn.Show(default);
        _pushed(0);
    }
}
