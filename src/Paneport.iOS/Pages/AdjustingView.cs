// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Controls;
using UIKit;

namespace Paneport.IOS.Pages;

// The fingers that adjust the on-screen controls, and what shows the chosen one: a frame with a dot for its size, and
// lines where it stands in line with others (native-pages.md section 26). It lies over the controls and takes every
// touch beside the panel, so that none of them reaches the game.
//
// As with everything over a running game, no code of ours runs while UIKit lays it out (OverGameView).
internal sealed class AdjustingView : UIView
{
    private const double RadiusOfTheDot = 7.5;
    private const double Corner = 12;

    private static readonly CGColor s_color = UIColor.FromRGB(255, 214, 10).CGColor;
    private static readonly CGColor s_colorOfACrowd = UIColor.FromRGB(255, 159, 10).CGColor;
    private static readonly CGColor s_dark = UIColor.Black.ColorWithAlpha(0.45f).CGColor;

    private readonly ControlsEditor _editor;

    // Each line has a dark one under it, so that it can be seen on a bright picture too.
    private readonly CAShapeLayer _underTheGuides = Line(3, s_dark);
    private readonly CAShapeLayer _guides = Line(1, s_color);
    private readonly CAShapeLayer _underTheFrame = Line(3.5, s_dark);
    private readonly CAShapeLayer _frame = Line(1.5, s_color);
    private readonly CAShapeLayer _dot = Line(1, s_dark);
    private UISelectionFeedbackGenerator? _ticks;
    private int _lines;

    public AdjustingView(ControlsEditor editor)
    {
        _editor = editor;
        Hidden = true;
        MultipleTouchEnabled = true;
        using var dot = CGPath.EllipseFromRect(
            new CGRect(-RadiusOfTheDot, -RadiusOfTheDot, 2 * RadiusOfTheDot, 2 * RadiusOfTheDot));
        _dot.Path = dot;
        foreach (var layer in (CALayer[])[_underTheGuides, _guides, _underTheFrame, _frame, _dot])
        {
            Layer.AddSublayer(layer);
        }

        _editor.Changed += OnChanged;
    }

    public void Show(bool isAdjusting)
    {
        Hidden = !isAdjusting;
        _ticks = isAdjusting ? new UISelectionFeedbackGenerator() : null;
        if (!isAdjusting)
        {
            _editor.LetGo();
        }

        Draw();
    }

    // The game is over, and its model with it.
    public void Leave() => _editor.Changed -= OnChanged;

    // No base implementation is called, which would send the touch on to the views behind.
    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        _ticks?.Prepare();
        foreach (var touch in touches.ToArray<UITouch>())
        {
            var place = touch.LocationInView(this);
            _editor.Began(IdOf(touch), (double)place.X, (double)place.Y);
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            var place = touch.LocationInView(this);
            _editor.Moved(IdOf(touch), (double)place.X, (double)place.Y);
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt) => End(touches);

    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => End(touches);

    private static long IdOf(UITouch touch) => (IntPtr)touch.Handle;

    private void End(NSSet touches)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            _editor.Ended(IdOf(touch));
        }
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        if (!Hidden)
        {
            Draw();
        }
    }

    // The places are those of the view, which fills the screen.
    private void Draw()
    {
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        var chosen = _editor.Chosen;
        var dot = chosen < 0 ? null : _editor.Handle;
        _frame.Hidden = _underTheFrame.Hidden = _dot.Hidden = dot is null;
        if (dot is { } corner)
        {
            // The dot is the lower right corner of the frame.
            var place = _editor.Places.All[chosen];
            var (width, height) = (2 * (corner.X - place.X), 2 * (corner.Y - place.Y));
            var round = (nfloat)Math.Min(Corner, Math.Min(width, height) / 2);
            using var frame = CGPath.FromRoundedRect(
                new CGRect(place.X - (width / 2), place.Y - (height / 2), width, height), round, round);
            _frame.Path = _underTheFrame.Path = frame;
            _frame.StrokeColor = _dot.FillColor = _editor.IsCrowded ? s_colorOfACrowd : s_color;
            _dot.Position = new CGPoint(corner.X, corner.Y);
        }

        using var lines = new CGPath();
        foreach (var guide in _editor.Guides)
        {
            var at = (nfloat)guide.At;
            lines.MoveToPoint(guide.IsUpright ? at : 0, guide.IsUpright ? 0 : at);
            lines.AddLineToPoint(guide.IsUpright ? at : Bounds.Width, guide.IsUpright ? Bounds.Height : at);
        }

        _guides.Path = _underTheGuides.Path = lines;
        CATransaction.Commit();

        // The phone lets the finger feel that the control has found a line.
        if (_editor.Guides.Count > _lines)
        {
            _ticks?.SelectionChanged();
        }

        _lines = _editor.Guides.Count;
    }

    private static CAShapeLayer Line(double width, CGColor color) => new()
    {
        FillColor = null,
        StrokeColor = color,
        LineWidth = (nfloat)width,
    };
}
