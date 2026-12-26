// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

/// <summary>Where the game's picture stands on the screen (<c>docs/design/display-driver.md</c> section 3).</summary>
public sealed class PictureAreaTests
{
    // 2622x1206 is the screen of the iPhone 17 Pro in landscape, 1334x750 one that is less wide than
    // 16:9, and the higher than wide ones a phone that stayed upright.
    [Theory]
    [InlineData(2622, 1206, AspectRatio.Screen, 0, 0, 2622, 1206)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, 239, 0, 2144, 1206)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x10, 346, 0, 1930, 1206)]
    [InlineData(2622, 1206, AspectRatio.Ratio4x3, 507, 0, 1608, 1206)]
    [InlineData(1334, 750, AspectRatio.Ratio16x9, 0, 0, 1334, 750)]
    [InlineData(1334, 750, AspectRatio.Ratio4x3, 167, 0, 1000, 750)]
    [InlineData(2048, 1536, AspectRatio.Ratio16x9, 0, 192, 2048, 1152)]
    [InlineData(1206, 2622, AspectRatio.Ratio16x9, 0, 972, 1206, 678)]
    [InlineData(1206, 2622, AspectRatio.Screen, 0, 0, 1206, 2622)]
    [InlineData(1125, 2001, AspectRatio.Screen, 0, 0, 1125, 2001)]
    [InlineData(1920, 1080, AspectRatio.Ratio16x9, 0, 0, 1920, 1080)]
    [InlineData(0, 0, AspectRatio.Ratio16x9, 0, 0, 0, 0)]
    public void ThePictureIsTheLargestOfItsShapeInTheMiddle(
        int width, int height, AspectRatio shape, int x, int y, int across, int down) =>
        Assert.Equal(new PictureArea(x, y, across, down), PictureArea.Fit(new ScreenPixels(width, height), shape));

    // Every size near those of phones and tablets, and both shapes of an odd one.
    [Theory]
    [InlineData(AspectRatio.Ratio16x9, 16, 9)]
    [InlineData(AspectRatio.Ratio16x10, 16, 10)]
    [InlineData(AspectRatio.Ratio4x3, 4, 3)]
    public void ThePictureNeverReachesOutsideAndKeepsItsShapeToAPixelOfTheShortenedSide(
        AspectRatio shape, int across, int down)
    {
        foreach (var width in Enumerable.Range(1100, 1700).Where(width => width % 7 < 2))
        {
            foreach (var height in (int[])[750, 1125, 1179, 1206, 1320, 2001])
            {
                var picture = PictureArea.Fit(new ScreenPixels(width, height), shape);

                Assert.True(picture.X >= 0 && picture.Y >= 0, $"{width}x{height}: {picture}");
                Assert.True(picture.X + picture.Width <= width && picture.Y + picture.Height <= height, $"{width}x{height}: {picture}");

                // In the middle: the two bars differ by the one pixel that an odd rest leaves.
                Assert.InRange(width - (2 * picture.X) - picture.Width, 0, 1);
                Assert.InRange(height - (2 * picture.Y) - picture.Height, 0, 1);

                // One side is the screen's, and the other one even and a pixel off the shape at most.
                var exactWidth = picture.Height * (double)across / down;
                var exactHeight = picture.Width * (double)down / across;
                Assert.True(
                    (picture.Height == height && Math.Abs(picture.Width - exactWidth) <= 1 && (picture.Width % 2 == 0 || picture.Width == width))
                        || (picture.Width == width && Math.Abs(picture.Height - exactHeight) <= 1 && (picture.Height % 2 == 0 || picture.Height == height)),
                    $"{width}x{height}: {picture}");
            }
        }
    }
}
