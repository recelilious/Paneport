// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Paneport.Core.Controls;
using UIKit;

namespace Paneport.IOS.Pages;

// An on-screen control as layers: its picture, which is drawn once, and over it what shows only while it is held. A
// touch then moves layers and changes how strong they are, and draws nothing.
//
// The pictures are megabytes, of which the runtime sees only small objects. So they are given back at once, and not
// when it comes to that: a finger that drags the size makes new ones again and again.
internal class DrawnControl : IDisposable
{
    // A light goes on at once and fades, so that a short tap is seen.
    private const double SecondsToFade = 0.12;

    private readonly CALayer? _lit;
    private PresetControl _control;
    private ControlLook _look;

    protected DrawnControl(PresetControl control, ControlPlace place)
    {
        _control = control;
        Place = place;
        Layer.Position = new CGPoint(place.X, place.Y);
    }

    private DrawnControl(PresetControl control, ControlPlace place, ControlLook look, double scale)
        : this(control, place)
    {
        _lit = Dark(ControlPictures.Of(control, look, place, scale, isLit: true));
        Add(Picture(ControlPictures.Of(control, look, place, scale, isLit: false)), _lit);
    }

    // It has no size of its own, so what lies in it counts from its middle. Its strength is that of every part, which
    // costs the phone less than to put them together first.
    public CALayer Layer { get; } = new() { AllowsGroupOpacity = false };

    protected ControlPlace Place { get; private set; }

    public static DrawnControl Of(PresetControl control, ControlPlace place, ControlPreset preset)
    {
        var look = ControlLook.Of(control, preset);
        var scale = preset.Size / 100.0 * control.Size / 100;
        DrawnControl drawn = control.Face switch
        {
            ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick =>
                new DrawnStick(control, place, look.Word, scale),
            ControlFace.DPad => new DrawnCross(control, place, look, scale),
            ControlFace.Wheel => new DrawnWheel(control, place, look, scale),
            _ => new DrawnControl(control, place, look, scale),
        };
        drawn._look = look;
        return drawn;
    }

    // Whether its pictures are those of this control, which may only stand elsewhere, or have another size.
    public bool Fits(PresetControl control, ControlLook look) => control.Face == _control.Face && look == _look;

    public bool HasTheSizeOf(ControlPlace place) => (place.Width, place.Height) == (Place.Width, Place.Height);

    // In another size its pictures are stretched. Its place keeps the size in which they were drawn, by which the parts
    // that a finger moves go.
    public void Take(PresetControl control, ControlPlace place)
    {
        _control = control;
        Place = Place with { X = place.X, Y = place.Y };
        Show(default);
        Layer.Position = new CGPoint(place.X, place.Y);
        Layer.AffineTransform = CGAffineTransform.MakeScale(
            (nfloat)(place.Width / Place.Width), (nfloat)(place.Height / Place.Height));
    }

    // How strongly it is drawn: as its preset says, or as it says itself, but never less than the least.
    public void SetStrength(int ofThePreset, int least) =>
        Layer.Opacity = Math.Max(least, _control.Strength ?? ofThePreset) / 100f;

    public virtual void Show(in ControlShown shown)
    {
        if (_lit is { } lit)
        {
            Light(lit, shown.IsHeld || shown.IsLocked);
        }
    }

    public void Dispose()
    {
        Layer.RemoveFromSuperLayer();
        Release(Layer);
        GC.SuppressFinalize(this);
    }

    protected static void Light(CALayer layer, bool isOn)
    {
        if (isOn == (layer.Opacity > 0))
        {
            return;
        }

        CATransaction.Begin();
        CATransaction.DisableActions = isOn;
        CATransaction.AnimationDuration = SecondsToFade;
        layer.Opacity = isOn ? 1 : 0;
        CATransaction.Commit();
    }

    protected static CALayer Picture(UIImage image)
    {
        using (image)
        using (var drawn = image.CGImage)
        {
            return new CALayer
            {
                Contents = drawn,
                ContentsScale = image.CurrentScale,
                Bounds = new CGRect(CGPoint.Empty, image.Size),
            };
        }
    }

    // A picture that waits for its light.
    protected static CALayer Dark(UIImage image)
    {
        var picture = Picture(image);
        picture.Opacity = 0;
        return picture;
    }

    protected static CGColor White(double strength) => UIColor.FromWhiteAlpha(1, (nfloat)strength).CGColor;

    protected void Add(params CALayer[] layers)
    {
        foreach (var layer in layers)
        {
            Layer.AddSublayer(layer);
        }
    }

    private static void Release(CALayer layer)
    {
        foreach (var part in layer.Sublayers ?? [])
        {
            Release(part);
        }

        layer.Dispose();
    }
}

// A stick: a faint ring, and in it the knob, which goes with the finger. A bright arc shows the way that it is pushed.
internal sealed class DrawnStick : DrawnControl
{
    private const double RadiusOfTheKnob = 27;

    // The knob ends its way a little over the ring.
    private const double PartInside = 0.55;

    private const double LeastPushWithAnArc = 0.12;

    private readonly double _way;
    private readonly CAShapeLayer _ring;
    private readonly CAShapeLayer _arc;
    private readonly CALayer _knob = new();
    private readonly CALayer _lit;
    private bool? _isHeld;

    public DrawnStick(PresetControl control, ControlPlace place, string word, double scale)
        : base(control, place)
    {
        var (radius, knob) = (place.Width / 2, RadiusOfTheKnob * scale);
        _way = radius - (knob * PartInside);
        _ring = new CAShapeLayer
        {
            Path = CGPath.EllipseFromRect(new CGRect(-radius, -radius, 2 * radius, 2 * radius)),
            LineWidth = 1,
        };
        var arc = new CGPath();
        arc.AddArc(0, 0, (nfloat)radius, (nfloat)(-Math.PI / 6), (nfloat)(Math.PI / 6), false);
        _arc = new CAShapeLayer
        {
            Path = arc,
            FillColor = null,
            StrokeColor = White(1),
            LineWidth = 2.2f,
            LineCap = CAShapeLayer.CapRound,
        };
        _lit = Dark(ControlPictures.Knob(word, knob, scale, isLit: true));
        _knob.AddSublayer(Picture(ControlPictures.Knob(word, knob, scale, isLit: false)));
        _knob.AddSublayer(_lit);
        Add(_ring, _arc, _knob);
        Show(default);
    }

    public override void Show(in ControlShown shown)
    {
        // A stick that follows the finger stands under it meanwhile.
        Layer.Position = shown.Middle is { } middle ? new CGPoint(middle.X, middle.Y) : new CGPoint(Place.X, Place.Y);

        // Up is positive for a stick and negative on the screen.
        var (x, y) = (shown.PushX, -shown.PushY);
        var push = Math.Sqrt((x * x) + (y * y));
        _knob.Position = new CGPoint(x * _way, y * _way);
        _arc.AffineTransform = CGAffineTransform.MakeRotation((nfloat)Math.Atan2(y, x));
        _arc.Opacity = push > LeastPushWithAnArc ? (float)(0.3 + (0.65 * push)) : 0;
        if (shown.IsHeld != _isHeld)
        {
            _isHeld = shown.IsHeld;
            _ring.FillColor = White(shown.IsHeld ? 0.05 : 0);
            _ring.StrokeColor = White(shown.IsHeld ? 0.5 : 0.17);
            Light(_lit, shown.IsHeld);
        }
    }
}

// A d-pad, whose arms light up one by one, or two at once.
internal sealed class DrawnCross : DrawnControl
{
    // From how far on an arm shows as pushed.
    private const double LeastPush = 0.3;

    private readonly CAShapeLayer[] _arms;

    public DrawnCross(PresetControl control, ControlPlace place, ControlLook look, double scale)
        : base(control, place)
    {
        // Up, right, down and left.
        var arm = ControlPictures.ArmOf(place.Width);
        _arms =
        [
            .. Enumerable.Range(0, 4).Select(at => new CAShapeLayer
            {
                Path = arm,
                FillColor = White(0.34),
                Opacity = 0,
                AffineTransform = CGAffineTransform.MakeRotation((nfloat)(at * Math.PI / 2)),
            }),
        ];
        Add([Picture(ControlPictures.Of(control, look, place, scale, isLit: false)), .. _arms]);
    }

    public override void Show(in ControlShown shown)
    {
        Light(_arms[0], shown.PushY > LeastPush);
        Light(_arms[1], shown.PushX > LeastPush);
        Light(_arms[2], shown.PushY < -LeastPush);
        Light(_arms[3], shown.PushX < -LeastPush);
    }
}

// A strip whose notches go with the finger.
internal sealed class DrawnWheel : DrawnControl
{
    private readonly double _notch;
    private readonly CALayer _notches;
    private readonly CALayer _lit;

    public DrawnWheel(PresetControl control, ControlPlace place, ControlLook look, double scale)
        : base(control, place)
    {
        _notch = ControlPictures.NotchOf(scale);
        _notches = Picture(ControlPictures.Notches(scale));
        _lit = Dark(ControlPictures.Of(control, look, place, scale, isLit: true));
        Add(Picture(ControlPictures.Of(control, look, place, scale, isLit: false)), _lit, _notches);
    }

    public override void Show(in ControlShown shown)
    {
        Light(_lit, shown.IsHeld);
        _notches.Position = new CGPoint(0, -shown.Turn % _notch);
    }
}
