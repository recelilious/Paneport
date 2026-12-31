// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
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

    // Both target screens. The box of the usual picture is two thirds of the width and 0.81 of the height:
    // 1748 by 976.86 on the first, 1912 by 1069.2 on the second. At 100 percent a 16:9 picture is 976 high on
    // the first and stands in the middle of what is free below the upper row, and 1070 high on the second,
    // where it ends at the bottom.
    [Theory]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, 80, 616, 327, 1390, 782)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, 100, 443, 230, 1736, 976)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, 120, 269, 34, 2084, 1172)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x10, 80, 685, 327, 1252, 782)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x10, 100, 530, 230, 1562, 976)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x10, 120, 373, 34, 1876, 1172)]
    [InlineData(2622, 1206, AspectRatio.Ratio4x3, 80, 790, 327, 1042, 782)]
    [InlineData(2622, 1206, AspectRatio.Ratio4x3, 100, 660, 230, 1302, 976)]
    [InlineData(2622, 1206, AspectRatio.Ratio4x3, 120, 530, 34, 1562, 1172)]
    [InlineData(2622, 1206, AspectRatio.Screen, 80, 612, 396, 1398, 644)]
    [InlineData(2622, 1206, AspectRatio.Screen, 100, 437, 316, 1748, 804)]
    [InlineData(2622, 1206, AspectRatio.Screen, 120, 262, 236, 2098, 964)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x9, 80, 673, 357, 1522, 856)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x9, 100, 483, 250, 1902, 1070)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x9, 120, 293, 36, 2282, 1284)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x10, 80, 749, 357, 1370, 856)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x10, 100, 578, 250, 1712, 1070)]
    [InlineData(2868, 1320, AspectRatio.Ratio16x10, 120, 407, 36, 2054, 1284)]
    [InlineData(2868, 1320, AspectRatio.Ratio4x3, 80, 863, 357, 1142, 856)]
    [InlineData(2868, 1320, AspectRatio.Ratio4x3, 100, 721, 250, 1426, 1070)]
    [InlineData(2868, 1320, AspectRatio.Ratio4x3, 120, 578, 36, 1712, 1284)]
    [InlineData(2868, 1320, AspectRatio.Screen, 80, 669, 433, 1530, 704)]
    [InlineData(2868, 1320, AspectRatio.Screen, 100, 478, 345, 1912, 880)]
    [InlineData(2868, 1320, AspectRatio.Screen, 120, 287, 257, 2294, 1056)]
    [InlineData(1206, 2622, AspectRatio.Ratio16x9, 100, 201, 1334, 804, 452)]
    [InlineData(1206, 2622, AspectRatio.Screen, 100, 201, 686, 804, 1748)]
    [InlineData(0, 0, AspectRatio.Screen, 100, 0, 0, 0, 0)]
    public void ASmallerPictureStandsBelowTheUpperRowOfControls(
        int width, int height, AspectRatio shape, int size, int x, int y, int across, int down) =>
        Assert.Equal(
            new PictureArea(x, y, across, down),
            PictureArea.Of(
                new ScreenPixels(width, height), shape, new PresetPicture { IsBesideControls = true, Size = size }));

    [Theory]
    [InlineData(AspectRatio.Screen)]
    [InlineData(AspectRatio.Ratio4x3)]
    public void AFullPictureIsFittedWhateverItsSizeSays(AspectRatio shape) => Assert.Equal(
        PictureArea.Fit(new ScreenPixels(2622, 1206), shape),
        PictureArea.Of(new ScreenPixels(2622, 1206), shape, new PresetPicture { Size = 80 }));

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
