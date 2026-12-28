// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Paneport.Core.Heat;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The chart of the frame rate by heat: heat to the right, frames up, no limit at the top, and the curve of the chosen
// preset through its two points. HeatChart says where everything stands, and this scales it to its own size.
internal sealed class HeatChartView : UIView
{
    private const int Tall = 250;

    // On a phone that lies on its side, where it has to fit on the screen with the presets.
    private const int Low = 176;
    private const int Gap = 8;
    private const double SecondsOfAChange = 0.25;

    // The lines with a number. The last one is the lowest cap.
    private static readonly double[] s_rates =
        [double.PositiveInfinity, HeatPoints.Maximum, 60, HeatPoints.Minimum];

    private readonly UILabel[] _rates =
    [
        .. s_rates.Select(rate => Small(double.IsInfinity(rate) ? GraphicsTexts.NoLimit : $"{(int)rate}")),
    ];

    private readonly UILabel _cool = Small(DefaultsTexts.Cool);
    private readonly UILabel _hot = Small(DefaultsTexts.Hot);
    private readonly UIView[] _across = [.. s_rates.Append(0).Select(_ => Ground(UIColor.Separator))];
    private readonly UIView[] _upwards = [Ground(UIColor.Separator), Ground(UIColor.Separator)];

    // The curve and what lies under it cut their shapes out of a ground, whose color then follows the look by itself.
    private readonly UIView _line = Ground(UIColor.Label);
    private readonly UIView _under = Ground(UIColor.QuaternarySystemFill);
    private readonly CAShapeLayer _lineShape = new()
    {
        FillColor = null,
        StrokeColor = UIColor.Black.CGColor,
        LineWidth = 3,
        LineCap = CAShapeLayer.CapRound,
        LineJoin = CAShapeLayer.JoinRound,
    };

    private readonly CAShapeLayer _underShape = new();
    private readonly HeatPointView _normal = new(isHigh: false);
    private readonly HeatPointView _high = new(isHigh: true);
    private HeatPoints _points = HeatPoints.Default;
    private HeatPreset? _preset;

    public HeatChartView()
    {
        MaximumContentSizeCategory = UIContentSizeCategory.ExtraExtraLarge;
        _line.Layer.Mask = _lineShape;
        _under.Layer.Mask = _underShape;
        AddSubviews([_under, .. _across, .. _upwards, _line, .. _rates, _cool, _hot, _normal, _high]);
        AddSubviews(_normal.Number, _high.Number);

        // VoiceOver hears the chart in words. The steppers below it change the numbers.
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Image;
        RegisterForTraitChanges(
            [typeof(UITraitVerticalSizeClass)],
            static (environment, _) => (environment as HeatChartView)?.InvalidateIntrinsicContentSize());
    }

    public override CGSize IntrinsicContentSize => new(
        NoIntrinsicMetric,
        TraitCollection.VerticalSizeClass == UIUserInterfaceSizeClass.Compact ? Low : Tall);

    // The curve follows a finger and a stepper at once, and glides to that of another preset.
    public void Show(HeatCurveRowViewModel row)
    {
        var glides = _preset is { } before && before != row.Preset && Window is not null
            && !UIAccessibility.IsReduceMotionEnabled;
        (_preset, _points) = (row.Preset, row.Points);
        _normal.Show(row);
        _high.Show(row);
        AccessibilityLabel = row.Words;
        if (glides)
        {
            Animate(SecondsOfAChange, () => Arrange(SecondsOfAChange));
        }
        else
        {
            SetNeedsLayout();
        }
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Arrange(seconds: 0);
    }

    private void Arrange(double seconds)
    {
        foreach (var label in (UILabel[])[.. _rates, _cool, _hot])
        {
            label.SizeToFit();
        }

        // Half of the highest number and of the thick line stand above the plot, and the curve ends at the edge.
        var left = _rates.Max(label => (double)label.Bounds.Width) + Gap;
        var top = (double)_rates[0].Bounds.Height / 2;
        var plot = new CGRect(
            left, top, Bounds.Width - left - 2, Bounds.Height - top - _cool.Bounds.Height - Gap);
        if (plot.Width <= 0 || plot.Height <= 0)
        {
            return;
        }

        double xOf(double across) => plot.X + (across * plot.Width);
        double yOf(double up) => plot.Bottom - (up * plot.Height);

        var hair = 1 / Math.Max(1, (double)TraitCollection.DisplayScale);
        for (var index = 0; index < _across.Length; index++)
        {
            var y = yOf(index < s_rates.Length ? HeatChart.HeightOf(s_rates[index]) : 0);
            _across[index].Frame = new CGRect(plot.X, y, plot.Width, hair);
            if (index < _rates.Length)
            {
                var size = _rates[index].Bounds.Size;
                _rates[index].Frame = new CGRect(new CGPoint(left - Gap - size.Width, y - (size.Height / 2)), size);
            }
        }

        foreach (var (name, line, point, across, rate) in new[]
        {
            (_cool, _upwards[0], _normal, HeatChart.NormalPlace, _points.Normal),
            (_hot, _upwards[1], _high, HeatChart.HighPlace, _points.High),
        })
        {
            line.Frame = new CGRect(xOf(across), plot.Y, hair, plot.Height);
            name.Center = new CGPoint(xOf(across), plot.Bottom + Gap + (name.Bounds.Height / 2));
            point.Place(new CGPoint(xOf(across), yOf(HeatChart.HeightOf(rate))), plot.Height, Bounds.Width);
        }

        // Both shapes have as many points for every preset, so that one turns into the other.
        using var curve = new CGPath();
        curve.AddLines([.. HeatChart.CurveOf(_points).Select(place => new CGPoint(xOf(place.Across), yOf(place.Up)))]);
        using var under = new CGPath(curve);
        under.AddLineToPoint(plot.Right, plot.Bottom);
        under.AddLineToPoint(plot.X, plot.Bottom);
        under.CloseSubpath();
        _line.Frame = _under.Frame = Bounds;
        Turn(_lineShape, curve, seconds);
        Turn(_underShape, under, seconds);
    }

    // A path does not take part in the animations of views.
    private static void Turn(CAShapeLayer shape, CGPath path, double seconds)
    {
        if (seconds > 0 && ((shape.PresentationLayer as CAShapeLayer)?.Path ?? shape.Path) is { } before)
        {
            var change = CABasicAnimation.FromKeyPath("path");
            change.SetFrom(before);
            change.Duration = seconds;
            change.TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.EaseInEaseOut);
            shape.AddAnimation(change, "path");
        }

        shape.Path = path;
    }

    private static UIView Ground(UIColor color) => new() { BackgroundColor = color, UserInteractionEnabled = false };

    // A text at the edge of the plot. Its place is a frame and no constraint.
    private static UILabel Small(string text)
    {
        var label = Styles.Label(Styles.Font(UIFontTextStyle.Caption1), UIColor.SecondaryLabel);
        label.TranslatesAutoresizingMaskIntoConstraints = true;
        label.Text = text;
        return label;
    }
}
