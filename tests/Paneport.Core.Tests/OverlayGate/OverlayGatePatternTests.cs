// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests.OverlayGate;

// docs/design/game-view-and-overlay.md section 8: the pixels of the pattern, and the clipping of
// every copy to the target.
public sealed class OverlayGatePatternTests
{
    private static (byte B, byte G, byte R, byte A) At(byte[] pixels, int width, int x, int y)
    {
        var i = ((y * width) + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
    }

    [Fact]
    public void TheGradientHasThePeriodOfMarginOnEachSide()
    {
        var pixels = OverlayGatePattern.Gradient(40, 30);

        Assert.Equal((40 + 256) * (30 + 256) * 4, pixels.Length);
    }

    [Fact]
    public void AMovingOffsetWrapsWithoutAJump()
    {
        var width = 40;
        var height = 30;
        var pixels = OverlayGatePattern.Gradient(width, height);
        var imageWidth = width + OverlayGatePattern.Period;

        // The window at an offset of one period is the window at 0, so the picture at 255 followed
        // by 256 equals the picture at 255 followed by 0: no pixel of the window jumps at the wrap.
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal(At(pixels, imageWidth, x, y), At(pixels, imageWidth, x + OverlayGatePattern.Period, y));
                Assert.Equal(At(pixels, imageWidth, x, y), At(pixels, imageWidth, x, y + OverlayGatePattern.Period));
            }
        }
    }

    [Fact]
    public void NeighboursDifferByAtMostTwoLevelsAcrossTheWrap()
    {
        var pixels = OverlayGatePattern.Gradient(8, 8);
        var imageWidth = 8 + OverlayGatePattern.Period;

        // The triangle wave rises and falls by two a pixel, also from 255 to 0.
        for (var x = 0; x < imageWidth - 1; x++)
        {
            var a = At(pixels, imageWidth, x, 3);
            var b = At(pixels, imageWidth, x + 1, 3);
            Assert.True(Math.Abs(a.R - b.R) <= 2, $"column {x}");
            Assert.True(Math.Abs(a.B - b.B) <= 2, $"column {x}");
            Assert.Equal(255, a.A);
        }
    }

    [Fact]
    public void TheTriangleWaveIsPeriodicAndSymmetric()
    {
        for (var v = 0; v < OverlayGatePattern.Period; v++)
        {
            Assert.Equal(OverlayGatePattern.Triangle(v), OverlayGatePattern.Triangle(v + OverlayGatePattern.Period));
            Assert.Equal(OverlayGatePattern.Triangle(v), OverlayGatePattern.Triangle(OverlayGatePattern.Period - 1 - v));
        }

        Assert.Equal(0, OverlayGatePattern.Triangle(0));
        Assert.Equal(254, OverlayGatePattern.Triangle(127));
    }

    [Fact]
    public void TheCheckerboardHasSquaresAndFineLines()
    {
        var width = 64;
        var height = 64;
        var pixels = OverlayGatePattern.Checkerboard(width, height);

        Assert.Equal(width * height * 4, pixels.Length);
        Assert.Equal((235, 235, 235, 255), At(pixels, width, 1, 1));
        Assert.Equal((30, 30, 30, 255), At(pixels, width, 9, 1));
        Assert.Equal((255, 0, 255, 255), At(pixels, width, 16, 3));
        Assert.Equal((255, 255, 0, 255), At(pixels, width, 3, 16));
    }

    [Fact]
    public void TheDotIsRoundAndItsRunsCoverExactlyItsPixels()
    {
        var color = new BoardColor(10, 20, 30);
        foreach (var diameter in new[] { 1, 2, 7, 16, 30, 45 })
        {
            var pixels = OverlayGatePattern.Dot(diameter, color);
            var runs = OverlayGatePattern.DotRuns(diameter);
            var covered = new bool[diameter, diameter];
            foreach (var run in runs)
            {
                for (var row = run.FirstRow; row < run.FirstRow + run.Rows; row++)
                {
                    for (var x = run.Start; x < run.Start + run.Length; x++)
                    {
                        Assert.False(covered[row, x]);
                        covered[row, x] = true;
                    }
                }
            }

            for (var y = 0; y < diameter; y++)
            {
                for (var x = 0; x < diameter; x++)
                {
                    var pixel = At(pixels, diameter, x, y);
                    Assert.Equal(covered[y, x], pixel.A == 255);
                    if (covered[y, x])
                    {
                        Assert.Equal((30, 20, 10, 255), pixel);
                    }
                }
            }
        }

        // The corners are outside a disc, and rows with one span share a run.
        var big = OverlayGatePattern.Dot(30, color);
        Assert.Equal(0, At(big, 30, 0, 0).A);
        Assert.Equal(255, At(big, 30, 15, 15).A);
        Assert.True(OverlayGatePattern.DotRuns(30).Count < 30);
    }

    [Fact]
    public void SolidBlocksFollowOneAnotherInMemory()
    {
        var pixels = OverlayGatePattern.SolidBlocks(2, [new BoardColor(1, 2, 3), new BoardColor(4, 5, 6)]);

        Assert.Equal(2 * 2 * 4 * 2, pixels.Length);
        Assert.Equal([3, 2, 1, 255], pixels[..4]);
        Assert.Equal([6, 5, 4, 255], pixels[16..20]);
    }

    [Theory]
    [InlineData(10, 10, 4, 4, 100, 100, true, 0, 0, 4, 4, 10, 10)]
    [InlineData(-2, -3, 10, 10, 100, 100, true, 2, 3, 8, 7, 0, 0)]
    [InlineData(96, 98, 10, 10, 100, 100, true, 0, 0, 4, 2, 96, 98)]
    [InlineData(-20, 5, 10, 10, 100, 100, false, 0, 0, 0, 0, 0, 0)]
    [InlineData(100, 5, 10, 10, 100, 100, false, 0, 0, 0, 0, 0, 0)]
    [InlineData(5, 100, 10, 10, 100, 100, false, 0, 0, 0, 0, 0, 0)]
    [InlineData(-5, -5, 200, 200, 100, 100, true, 5, 5, 100, 100, 0, 0)]
    [InlineData(5, 5, 0, 5, 100, 100, false, 0, 0, 0, 0, 0, 0)]
    public void ACopyIsClippedToTheTarget(int x, int y, int width, int height, int targetWidth, int targetHeight, bool visible, int sx, int sy, int w, int h, int dx, int dy)
    {
        var clipped = BlitClip.TryClip(x, y, width, height, targetWidth, targetHeight, out var region);

        Assert.Equal(visible, clipped);
        if (visible)
        {
            Assert.Equal(new BlitRegion(sx, sy, w, h, dx, dy), region);
        }
    }
}
