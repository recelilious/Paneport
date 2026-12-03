// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Paneport.DeviceTest;
using Paneport.UI.Input;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/game-view-and-overlay.md sections 6, 8 and 9: the gate page's overlay keeps the
// touches on its controls and passes every other, probe panels, readouts and the gaps of its
// containers included; its buttons count; and its probe panels are drawn where the board says.
public sealed class OverlayGateTests
{
    private static readonly Thickness s_portraitSafe = new(0, 62, 0, 34);
    private static readonly Thickness s_landscapeSafe = new(62, 0, 62, 21);

    public static TheoryData<double, double, bool> Sizes() => new()
    {
        { 402, 874, false },
        { 440, 956, false },
        { 874, 402, true },
        { 956, 440, true },
    };

    private static EmbeddableControlRoot Show(double width, double height, bool landscape, out OverlayGateView view)
    {
        view = new OverlayGateView
        {
            SafeArea = landscape ? s_landscapeSafe : s_portraitSafe,
            ScaleOverride = 3,
        };
        var host = new Grid
        {
            Width = width,
            Height = height,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { view },
        };
        return EmbeddedRoot.Show(host, new Size(width, height));
    }

    private static Rect Points(OverlayGateLayout layout, Paneport.DeviceTest.PixelRect rect)
    {
        var points = layout.ToPoints(rect);
        return new Rect(points.X, points.Y, points.Width, points.Height);
    }

    private static Point Center(Rect rect) => new(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void TheOverlayKeepsItsControlsAndPassesEverythingElse(double width, double height, bool landscape)
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = Show(width, height, landscape, out var view);
        var layout = Assert.IsType<OverlayGateLayout>(view.Layout);
        var controls = layout.Controls.Select(control => Points(layout, control)).ToList();
        var stick = Points(layout, layout.Stick).Inflate(5);

        // The middle of every control is kept, and so is a point one point inside the middle of each
        // edge (the corners are rounded). A point two points outside is passed.
        Assert.Equal(8, controls.Count);
        foreach (var control in controls)
        {
            Assert.True(TouchPassThrough.Keeps(root, Center(control)), $"{control}");
            var middle = Center(control);
            Assert.True(TouchPassThrough.Keeps(root, new Point(control.X + 1, middle.Y)), $"{control}");
            Assert.True(TouchPassThrough.Keeps(root, new Point(control.Right - 1, middle.Y)), $"{control}");
            Assert.True(TouchPassThrough.Keeps(root, new Point(middle.X, control.Y + 1)), $"{control}");
            Assert.True(TouchPassThrough.Keeps(root, new Point(middle.X, control.Bottom - 1)), $"{control}");
            Assert.False(TouchPassThrough.Keeps(root, new Point(control.X - 2, middle.Y)), $"{control}");
            Assert.False(TouchPassThrough.Keeps(root, new Point(middle.X, control.Bottom + 2)), $"{control}");
        }

        // Every point of a grid that is not on a control passes: the probe panels, the readouts,
        // the board's bare patches and the gaps between controls included.
        var passed = 0;
        for (double y = 3; y < height; y += 5)
        {
            for (double x = 3; x < width; x += 5)
            {
                // A point in a control but within 5 points of its edge may lie outside its rounded
                // corner, and the stick is a circle, so those are not asserted.
                var point = new Point(x, y);
                var deep = controls.Any(control => control.Deflate(5).Contains(point));
                var near = controls.Any(control => control.Inflate(5).Contains(point));
                if (deep && !stick.Contains(point))
                {
                    Assert.True(TouchPassThrough.Keeps(root, point), $"{point}");
                }
                else if (!near)
                {
                    Assert.False(TouchPassThrough.Keeps(root, point), $"{point}");
                    passed++;
                }
            }
        }

        Assert.True(passed > 1000);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    [AvaloniaFact]
    public void ProbePanelsReadoutsAndTheGapBetweenControlsPassTouches()
    {
        using var root = Show(402, 874, landscape: false, out var view);
        var layout = Assert.IsType<OverlayGateLayout>(view.Layout);

        foreach (var (probe, panel, bounds) in view.ProbeBounds)
        {
            Assert.False(panel.IsHitTestVisible);
            Assert.False(TouchPassThrough.Keeps(root, Center(bounds)), $"{probe}");
        }

        foreach (var readout in new[] { layout.FrameRate, layout.Counters, layout.Log })
        {
            Assert.False(TouchPassThrough.Keeps(root, Center(Points(layout, readout))));
        }

        // The gap between the first two buttons, and the one between the stick and the buttons.
        var first = Points(layout, layout.Buttons[0]);
        var second = Points(layout, layout.Buttons[1]);
        Assert.False(TouchPassThrough.Keeps(root, new Point((first.Right + second.X) / 2, Center(first).Y)));
        var stick = Points(layout, layout.Stick);
        Assert.False(TouchPassThrough.Keeps(root, new Point((stick.Right + first.X) / 2, Center(first).Y)));

        // A bare patch of the board, between the markers, and the view itself have no background.
        Assert.Null(view.Background);
        var bare = OverlayBoard.Regions.First(region => region.Panel is null);
        var board = Points(layout, layout.Board);
        var module = layout.ModulePixels / layout.Scale;
        var patch = new Rect(board.X + (bare.Patch.X * module), board.Y + (bare.Patch.Y * module), bare.Patch.Width * module, bare.Patch.Height * module);
        Assert.False(TouchPassThrough.Keeps(root, Center(patch)));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void TheProbePanelsAreDrawnWhereTheBoardPutsThem(double width, double height, bool landscape)
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = Show(width, height, landscape, out var view);
        var layout = Assert.IsType<OverlayGateLayout>(view.Layout);
        var board = Points(layout, layout.Board);
        var module = layout.ModulePixels / layout.Scale;
        var expected = OverlayBoard.Regions.Where(region => region.Panel is not null).ToList();

        Assert.Equal(landscape, layout.Landscape);
        Assert.Equal(expected.Count, view.ProbeBounds.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            var panel = expected[i].Panel!;
            var (probe, border, bounds) = view.ProbeBounds[i];
            Assert.Same(panel, probe);

            var rect = new Rect(
                board.X + (panel.Bounds.X * module),
                board.Y + (panel.Bounds.Y * module),
                panel.Bounds.Width * module,
                panel.Bounds.Height * module);
            Assert.Equal(rect, bounds);

            // Whole pixels at the scale of 3, and the exact color, alpha and corner radius.
            foreach (var value in new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height })
            {
                Assert.Equal(Math.Round(value * 3), value * 3, 6);
            }

            var brush = Assert.IsAssignableFrom<ISolidColorBrush>(border.Background);
            Assert.Equal(Color.FromArgb(panel.Alpha, panel.Color.R, panel.Color.G, panel.Color.B), brush.Color);
            Assert.Equal(1, brush.Opacity);
            Assert.Equal(new CornerRadius(panel.CornerRadius * module), border.CornerRadius);
        }

        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    [AvaloniaFact]
    public void TheReadoutsSitOnAnOpaqueDarkPlateThatTakesNoTouches()
    {
        using var root = Show(402, 874, landscape: false, out var view);
        var layout = Assert.IsType<OverlayGateLayout>(view.Layout);
        var plates = view.Children.OfType<Border>().Where(border => !border.IsHitTestVisible).ToList();

        // The frame-rate readout, the counters and the log.
        Assert.Equal(3, plates.Count);
        foreach (var plate in plates)
        {
            var brush = Assert.IsAssignableFrom<ISolidColorBrush>(plate.Background);
            Assert.Equal(255, brush.Color.A);
            Assert.True(brush.Color.R < 40 && brush.Color.G < 40 && brush.Color.B < 40);
        }

        var readouts = new[] { layout.FrameRate, layout.Counters, layout.Log }.Select(rect => Points(layout, rect)).ToList();
        foreach (var rect in readouts)
        {
            Assert.Contains(plates, plate => plate.Bounds == rect);
        }
    }

    [AvaloniaFact]
    public void EachButtonCountsItsOwnClicks()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = Show(402, 874, landscape: false, out var view);
        var buttons = view.Children.OfType<Button>().Where(button => button is not ToggleButton && button.Content is string text && text.Contains(':', StringComparison.Ordinal)).ToList();
        Assert.Equal(4, buttons.Count);

        for (var i = 0; i < buttons.Count; i++)
        {
            for (var n = 0; n <= i; n++)
            {
                buttons[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }

        Assert.Equal([1, 2, 3, 4], view.ButtonCounts);
        Assert.Equal("A: 1", buttons[0].Content);
        Assert.Equal("D: 4", buttons[3].Content);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    [AvaloniaFact]
    public void ResetClearsTheCountsAndDoneAsksToEnd()
    {
        using var root = Show(402, 874, landscape: false, out var view);
        var resets = 0;
        var dones = 0;
        view.ResetRequested += (_, _) => resets++;
        view.DoneRequested += (_, _) => dones++;
        var buttons = view.Children.OfType<Button>().ToList();
        var counters = buttons.Where(button => button is not ToggleButton && button.Content is string text && text.Contains(':', StringComparison.Ordinal)).ToList();
        counters[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, view.ButtonCounts[2]);

        buttons.Single(button => Equals(button.Content, "Reset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([0, 0, 0, 0], view.ButtonCounts);
        Assert.Equal(1, resets);

        buttons.Single(button => Equals(button.Content, "Done")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, dones);
    }

    [AvaloniaFact]
    public void TheStickKnobFollowsTheFingerAndStaysInsideTheStick()
    {
        using var root = Show(402, 874, landscape: false, out var view);
        var layout = Assert.IsType<OverlayGateLayout>(view.Layout);
        var stick = Points(layout, layout.Stick);

        view.MoveStick(new Point(stick.Width / 2, stick.Height / 2));
        Assert.Equal(default, view.StickOffset);

        view.MoveStick(new Point((stick.Width / 2) + 10, (stick.Height / 2) - 6));
        Assert.Equal(new Vector(10, -6), view.StickOffset);

        // Far outside, the knob stops at the edge, in the direction of the finger.
        view.MoveStick(new Point(stick.Width * 5, stick.Height / 2));
        Assert.True(view.StickOffset.X > 40 && view.StickOffset.X < stick.Width / 2);
        Assert.Equal(0, view.StickOffset.Y, 6);

        view.CenterStick();
        Assert.Equal(default, view.StickOffset);
    }

    [AvaloniaFact]
    public void TurningTheScreenLaysTheOverlayOutAgain()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = Show(402, 874, landscape: false, out var view);
        var changes = 0;
        view.LayoutChanged += (_, _) => changes++;
        var portrait = view.Layout;
        Assert.NotNull(portrait);

        view.SafeArea = s_landscapeSafe;
        EmbeddedRoot.Settle(root);

        // The same size with another safe area is another layout.
        Assert.True(changes >= 1);
        Assert.NotEqual(portrait, view.Layout);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    [AvaloniaFact]
    public void ReadoutsTakeTheirTextAndTheLogItsLines()
    {
        using var root = Show(402, 874, landscape: false, out var view);

        view.SetFrameRateText("No Metal device.");
        view.SetCountersText("Began 1");
        view.SetLogLines(["#2 overlay Began", "#1 game view Ended"]);
        EmbeddedRoot.Settle(root);

        var texts = view.Children.OfType<Border>().Select(border => border.Child).OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains("Began 1", texts);
        Assert.Contains("#2 overlay Began\n#1 game view Ended", texts);
        Assert.Contains(view.Children.OfType<Border>().Select(border => border.Child).OfType<Grid>(), grid => grid.Children.OfType<TextBlock>().Any(block => block.Text == "No Metal device."));
    }

    [AvaloniaFact]
    public void TheAnimateToggleCountsAvaloniasAnimationFrames()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = Show(402, 874, landscape: false, out var view);
        var animate = view.Children.OfType<ToggleButton>().Single();

        Assert.False(view.AnimateOn);
        animate.IsChecked = true;
        for (var i = 0; i < 20; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.True(view.AnimateOn);
        Assert.True(view.AnimationFrames.Events > 3, $"{view.AnimationFrames.Events} frames");

        animate.IsChecked = false;
        var frames = view.AnimationFrames.Events;
        for (var i = 0; i < 5; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.True(view.AnimationFrames.Events <= frames + 1);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }
}
