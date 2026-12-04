// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests.OverlayGate;

// docs/design/game-view-and-overlay.md section 8: the gate page's layout is a pure function of the
// size and the safe area. At iPhone sizes in both orientations nothing overlaps, everything stays
// in the safe area, controls have a finger's size, the board and every part fall on whole pixels,
// and a large part of the pattern stays free.
public sealed class OverlayGateLayoutTests
{
    // The sizes of the iPhone 17 Pro and Pro Max, in points, with the safe areas of their
    // orientations, at the scales 3 and 2.
    public static TheoryData<double, double, double, double, double, double, double> Cases() => new()
    {
        { 402, 874, 0, 62, 0, 34, 3 },
        { 440, 956, 0, 62, 0, 34, 3 },
        { 874, 402, 62, 0, 62, 21, 3 },
        { 956, 440, 62, 0, 62, 21, 3 },
        { 402, 874, 0, 62, 0, 34, 2 },
        { 440, 956, 0, 62, 0, 34, 2 },
        { 874, 402, 62, 0, 62, 21, 2 },
        { 956, 440, 62, 0, 62, 21, 2 },
    };

    private static OverlayGateLayout Compute(double width, double height, double left, double top, double right, double bottom, double scale) =>
        OverlayGateLayout.Compute(width, height, left, top, right, bottom, scale);

    [Theory]
    [MemberData(nameof(Cases))]
    public void NothingOverlapsAndEverythingStaysInTheSafeArea(double width, double height, double left, double top, double right, double bottom, double scale)
    {
        var layout = Compute(width, height, left, top, right, bottom, scale);

        var parts = layout.Parts;
        Assert.True(parts.Count >= 12);
        foreach (var (name, rect) in parts)
        {
            Assert.False(rect.IsEmpty, name);
            Assert.True(layout.Safe.Contains(rect), $"{name} leaves the safe area");
        }

        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
            {
                Assert.False(parts[i].Rect.Intersects(parts[j].Rect), $"{parts[i].Name} overlaps {parts[j].Name}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ControlsHaveAFingersSize(double width, double height, double left, double top, double right, double bottom, double scale)
    {
        var layout = Compute(width, height, left, top, right, bottom, scale);

        Assert.Equal(8, layout.Controls.Count);
        foreach (var control in layout.Controls)
        {
            var points = layout.ToPoints(control);
            Assert.True(points.Width >= OverlayGateLayout.FingerPoints, $"{points}");
            Assert.True(points.Height >= OverlayGateLayout.FingerPoints, $"{points}");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheBoardAndEveryPanelEdgeFallOnWholePixels(double width, double height, double left, double top, double right, double bottom, double scale)
    {
        var layout = Compute(width, height, left, top, right, bottom, scale);

        // The module is a whole number of points, and so of pixels.
        Assert.Equal(layout.ModulePoints * scale, layout.ModulePixels);
        Assert.Equal(OverlayBoard.Columns * layout.ModulePixels, layout.Board.Width);
        Assert.Equal(OverlayBoard.Rows * layout.ModulePixels, layout.Board.Height);
        foreach (var region in OverlayBoard.Regions)
        {
            if (region.Panel is not { } panel)
            {
                continue;
            }

            var points = layout.ToPoints(layout.Board);
            var module = layout.ModulePixels / scale;
            foreach (var edge in new[]
            {
                (points.X + (panel.Bounds.X * module)) * scale,
                (points.Y + (panel.Bounds.Y * module)) * scale,
                (points.X + ((panel.Bounds.X + panel.Bounds.Width) * module)) * scale,
                (points.Y + ((panel.Bounds.Y + panel.Bounds.Height) * module)) * scale,
            })
            {
                Assert.True(Math.Abs(edge - Math.Round(edge)) < 1e-9, $"{region.Name}: {edge}");
            }
        }

        // The sizes of the parts in points, too, so that layout rounding at this scale changes none.
        foreach (var (name, rect) in layout.Parts)
        {
            var points = layout.ToPoints(rect);
            foreach (var value in new[] { points.X * scale, points.Y * scale, points.Width * scale, points.Height * scale })
            {
                Assert.True(Math.Abs(value - Math.Round(value)) < 1e-9, $"{name}: {value}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ALargePartOfThePatternStaysFree(double width, double height, double left, double top, double right, double bottom, double scale)
    {
        var layout = Compute(width, height, left, top, right, bottom, scale);

        // Free is what no part of the overlay and no board covers, with the checkerboard counted as
        // pattern; a grid of points in the safe area is sampled.
        var blockers = layout.Parts.Where(part => part.Name != "checker").Select(part => part.Rect).ToList();
        var step = (int)(20 * scale);
        var free = 0;
        var total = 0;
        for (var y = layout.Safe.Y; y < layout.Safe.Bottom; y += step)
        {
            for (var x = layout.Safe.X; x < layout.Safe.Right; x += step)
            {
                total++;
                var point = new PixelRect(x, y, 1, 1);
                if (!blockers.Any(blocker => blocker.Intersects(point)))
                {
                    free++;
                }
            }
        }

        Assert.True(free * 100 >= total * 25, $"{free} of {total} points are free");
    }

    [Theory]
    [InlineData(402, 874, 0, 62, 0, 34, 6)]
    [InlineData(440, 956, 0, 62, 0, 34, 6)]
    [InlineData(874, 402, 62, 0, 62, 21, 6)]
    [InlineData(956, 440, 62, 0, 62, 21, 7)]
    public void TheModuleTakesTheLargestSizeThatFitsBesideTheRest(double width, double height, double left, double top, double right, double bottom, int module)
    {
        var layout = Compute(width, height, left, top, right, bottom, 3);

        Assert.Equal(module, layout.ModulePoints);
    }

    [Fact]
    public void ALandscapeScreenTooNarrowForTheFullBoardShrinksTheModule()
    {
        var wide = Compute(956, 440, 62, 0, 62, 21, 3);
        var narrow = Compute(740, 360, 40, 0, 40, 20, 3);

        Assert.True(narrow.ModulePoints < wide.ModulePoints);
        Assert.True(narrow.ModulePoints >= 1);
        Assert.Equal(narrow.ModulePoints * 3, narrow.ModulePixels);
        for (var i = 0; i < narrow.Parts.Count; i++)
        {
            Assert.True(narrow.Safe.Contains(narrow.Parts[i].Rect), narrow.Parts[i].Name);
            for (var j = i + 1; j < narrow.Parts.Count; j++)
            {
                Assert.False(narrow.Parts[i].Rect.Intersects(narrow.Parts[j].Rect), $"{narrow.Parts[i].Name} {narrow.Parts[j].Name}");
            }
        }
    }

    [Fact]
    public void ThePortraitBoardIsCenteredAndTheLogHasRoomForSomeLines()
    {
        var layout = Compute(402, 874, 0, 62, 0, 34, 3);

        var board = layout.ToPoints(layout.Board);
        Assert.Equal((402 - board.Width) / 2, board.X);
        Assert.False(layout.Landscape);
        Assert.True(layout.LogLines >= 7);
        Assert.False(layout.Checker.IsEmpty);
    }
}
