// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Heat;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// One of the two points of the chart, with its number. In Custom it has a ring, and a finger moves it up and down. The
// phone lets the finger feel each step of the caps.
internal sealed class HeatPointView : UIView
{
    private const int Side = 44;
    private const int RingSide = 30;
    private const int DotSide = 14;

    // How far the number stands from the middle of the point, and how far above a finger that hides the point.
    private const int Beside = 12;
    private const int BesideTheRing = 18;
    private const int Above = 4;
    private const int AboveAFinger = 34;
    private const double SecondsOfTheRise = 0.15;

    private readonly bool _isHigh;
    private readonly UIView _ring = Circle(RingSide, UIColor.SystemFill);
    private HeatCurveRowViewModel? _row;
    private UISelectionFeedbackGenerator? _steps;
    private HeatPoints? _held;
    private nfloat _finger;
    private nfloat _heightOfThePlot;

    public HeatPointView(bool isHigh)
    {
        _isHigh = isHigh;
        Bounds = new CGRect(0, 0, Side, Side);
        ExclusiveTouch = true;
        Number.Font = Styles.Font(UIFontTextStyle.Headline);
        Number.TextColor = UIColor.Label;
        Number.AdjustsFontForContentSizeCategory = true;

        // The dot has a rim in the color of the row, which sets it off against the curve.
        AddSubviews(
            _ring, Circle(DotSide + 5, UIColor.SecondarySystemGroupedBackground), Circle(DotSide, UIColor.Label));
    }

    // It lies in the chart, where a finger on it moves nothing.
    public UILabel Number { get; } = new();

    public void Show(HeatCurveRowViewModel row)
    {
        _row = row;
        _ring.Hidden = !row.CanMove;
        UserInteractionEnabled = row.CanMove;
        Number.Text = SettingsTexts.Rate(RateOf(row.Points));
    }

    public void Place(CGPoint middle, nfloat heightOfThePlot, nfloat widthOfTheChart)
    {
        _heightOfThePlot = heightOfThePlot;
        Center = middle;

        // A falling curve leaves room above the point, to the right.
        Number.SizeToFit();
        var size = Number.Bounds.Size;
        var x = middle.X + (_ring.Hidden ? Beside : BesideTheRing);
        var y = middle.Y - (_held is null ? Above : AboveAFinger) - size.Height;
        Number.Frame = new CGRect(
            new CGPoint(Math.Min(x, widthOfTheChart - size.Width), Math.Max(y, 0)), size);
    }

    // No gesture of the views around it takes the finger away, as in TouchArea.
    public override bool GestureRecognizerShouldBegin(UIGestureRecognizer gestureRecognizer) => false;

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        _finger = HeightOf(touches);
        Hold();
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt) => MoveUp(_finger - HeightOf(touches));

    public override void TouchesEnded(NSSet touches, UIEvent? evt) => LetGo();

    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => LetGo();

    public void Hold()
    {
        _held = _row?.Points;
        _steps = new UISelectionFeedbackGenerator();
        _steps.Prepare();
        PlaceTheNumber();
    }

    // Counted from where the finger came down, so that the point does not jump to it. The other point gives way, and
    // comes back with the finger.
    public void MoveUp(nfloat way)
    {
        if (_row is not { CanMove: true } row || _held is not { } held || _heightOfThePlot <= 0)
        {
            return;
        }

        var rate = HeatChart.RateAt(HeatChart.HeightOf(RateOf(held)) + (way / _heightOfThePlot));
        if (HeatCurve.MeetsAStep(RateOf(row.Points), rate))
        {
            _steps?.SelectionChanged();
        }

        row.Move(_isHigh ? held.WithHigh(rate) : held.WithNormal(rate));
    }

    public void LetGo()
    {
        _held = null;
        _steps = null;
        _row?.EndMove();
        PlaceTheNumber();
    }

    // It rises above the finger, and comes down again when that has gone.
    private void PlaceTheNumber()
    {
        Superview?.SetNeedsLayout();
        Animate(SecondsOfTheRise, () => Superview?.LayoutIfNeeded());
    }

    private int RateOf(HeatPoints points) => _isHigh ? points.High : points.Normal;

    // In the chart, which does not move with the finger.
    private nfloat HeightOf(NSSet touches) => ((UITouch)touches.AnyObject!).LocationInView(Superview).Y;

    private static UIView Circle(int side, UIColor color)
    {
        var circle = new UIView(new CGRect((Side - side) / 2.0, (Side - side) / 2.0, side, side))
        {
            BackgroundColor = color,
            UserInteractionEnabled = false,
        };
        circle.Layer.CornerRadius = side / 2f;
        return circle;
    }
}
