// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// How the chosen stick answers (native-pages.md section 26): how far it is pushed to the right, and what the game gets
// upwards. With a curve of the player's own, a finger drags its two points.
//
// It has one size, so nothing here is laid out by code of ours (OverGameView).
internal sealed class StickFeelView : UIView
{
    public const int Side = 196;

    private const int Corner = 10;
    private const int Parts = 98;
    private const double SideOfAPoint = 44;
    private const double RadiusOfAPoint = 7;

    private readonly ControlsEditorViewModel _model;
    // What the stick ignores in its middle.
    private readonly CALayer _silent = new()
    {
        BackgroundColor = White(0.1),
        CornerRadius = Corner,
        MaskedCorners = CACornerMask.MinXMinYCorner | CACornerMask.MinXMaxYCorner,
    };

    private readonly CAShapeLayer _curve = Line(2.5, White(1));
    private readonly CAShapeLayer _push = new()
    {
        FillColor = White(1),
        StrokeColor = UIColor.Black.ColorWithAlpha(0.5f).CGColor,
        LineWidth = 1,
        Hidden = true,
    };

    private readonly PointView[] _points;

    public StickFeelView(ControlsEditorViewModel model)
    {
        _model = model;
        BackgroundColor = UIColor.White.ColorWithAlpha(0.06f);
        Layer.CornerRadius = Corner;
        TranslatesAutoresizingMaskIntoConstraints = false;
        NSLayoutConstraint.ActivateConstraints(
        [
            WidthAnchor.ConstraintEqualTo(Side), HeightAnchor.ConstraintEqualTo(Side),
        ]);
        using var straight = new CGPath();
        straight.MoveToPoint(0, Side);
        straight.AddLineToPoint(Side, 0);
        using var middle = new CGPath();
        middle.MoveToPoint(Side / 2, 0);
        middle.AddLineToPoint(Side / 2, Side);
        middle.MoveToPoint(0, Side / 2);
        middle.AddLineToPoint(Side, Side / 2);
        using var push = CGPath.EllipseFromRect(new CGRect(-5, -5, 10, 10));
        var dashes = Line(1, White(0.3));
        dashes.LineDashPattern = [new NSNumber(3), new NSNumber(4)];
        dashes.Path = straight;
        var cross = Line(0.7, White(0.16));
        cross.Path = middle;
        _push.Path = push;
        foreach (var layer in (CALayer[])[_silent, cross, dashes, _curve, _push])
        {
            Layer.AddSublayer(layer);
        }

        _points = [new PointView(model, 0), new PointView(model, 1)];
        AddSubviews(_points);

        // VoiceOver hears the names of the curve and the dead zone beside it.
        IsAccessibilityElement = false;
    }

    // Shows where a push of the stick beside it lands, or none.
    public void ShowPush(double push)
    {
        AtOnce(() =>
        {
            _push.Hidden = push <= 0;
            _push.Position = PlaceOf(push, _model.StickFeel.AnswerTo(push));
        });
    }

    public void Draw()
    {
        var feel = _model.StickFeel;
        AtOnce(() =>
        {
            _silent.Frame = new CGRect(0, 0, Side * feel.DeadZone.Inner / 100.0, Side);
            using var curve = new CGPath();
            curve.AddLines([.. Enumerable.Range(0, Parts + 1).Select(at =>
                PlaceOf((double)at / Parts, feel.AnswerTo((double)at / Parts)))]);
            _curve.Path = curve;
        });
        for (var at = 0; at < _points.Length; at++)
        {
            var (across, up) = feel.PointAt(at);
            _points[at].Center = PlaceOf(across, up);
            _points[at].Hidden = !_model.HasOwnCurve;
        }
    }

    private static CGPoint PlaceOf(double across, double up) => new(across * Side, (1 - up) * Side);

    private static CGColor White(double strength) => UIColor.FromWhiteAlpha(1, (nfloat)strength).CGColor;

    private static CAShapeLayer Line(double width, CGColor color) => new()
    {
        FillColor = null,
        StrokeColor = color,
        LineWidth = (nfloat)width,
        LineJoin = CAShapeLayer.JoinRound,
        LineCap = CAShapeLayer.CapRound,
    };

    private static void AtOnce(Action change)
    {
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        change();
        CATransaction.Commit();
    }

    // A point of the curve, larger for a finger than it is drawn.
    private sealed class PointView : UIView
    {
        private readonly ControlsEditorViewModel _model;
        private readonly int _point;
        private CGPoint _began;
        private CGPoint _finger;

        public PointView(ControlsEditorViewModel model, int point)
        {
            _model = model;
            _point = point;
            Bounds = new CGRect(0, 0, SideOfAPoint, SideOfAPoint);
            using var circle = CGPath.EllipseFromRect(
                new CGRect(-RadiusOfAPoint, -RadiusOfAPoint, 2 * RadiusOfAPoint, 2 * RadiusOfAPoint));
            Layer.AddSublayer(new CAShapeLayer
            {
                Path = circle,
                FillColor = UIColor.FromRGB(255, 214, 10).CGColor,
                StrokeColor = UIColor.Black.ColorWithAlpha(0.4f).CGColor,
                LineWidth = 1,
                Position = new CGPoint(SideOfAPoint / 2, SideOfAPoint / 2),
            });
        }

        // The panel around it scrolls and moves, and must not take the finger away.
        public override bool GestureRecognizerShouldBegin(UIGestureRecognizer gestureRecognizer) => false;

        // Counted from where the finger came down, so that the point does not jump to it.
        public override void TouchesBegan(NSSet touches, UIEvent? evt) =>
            (_began, _finger) = (Center, FingerOf(touches));

        public override void TouchesMoved(NSSet touches, UIEvent? evt)
        {
            var finger = FingerOf(touches);
            var place = new CGPoint(_began.X + finger.X - _finger.X, _began.Y + finger.Y - _finger.Y);
            _model.MovePoint(_point, (double)place.X / Side, 1 - ((double)place.Y / Side));
        }

        public override void TouchesEnded(NSSet touches, UIEvent? evt) => _model.EndMove();

        public override void TouchesCancelled(NSSet touches, UIEvent? evt) => _model.EndMove();

        private CGPoint FingerOf(NSSet touches) => ((UITouch)touches.AnyObject!).LocationInView(Superview);
    }
}
