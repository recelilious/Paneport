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
    private static readonly ScreenPixels s_phone = new(2622, 1206);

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

    // Parts of the largest picture of the shape, and parts of the room that is left beside it and above it.
    [Theory]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.Square, 60, 500, 1000, 949, 482, 724, 724)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.Ratio9x16, 100, 500, 500, 972, 0, 678, 1206)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.ScreenTurned, 100, 0, 500, 0, 0, 554, 1206)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.Screen, 50, 1000, 0, 1310, 0, 1312, 604)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.Ratio3x4, 40, 250, 750, 565, 543, 362, 482)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x9, PictureShape.Ratio4x3, 30, 500, 0, 1070, 0, 482, 362)]
    [InlineData(2622, 1206, AspectRatio.Ratio4x3, PictureShape.Ratio16x9, 81, 500, 1000, 443, 230, 1736, 976)]
    [InlineData(2622, 1206, AspectRatio.Screen, PictureShape.OfTheTitle, 81, 500, 1000, 443, 230, 1736, 976)]
    [InlineData(2622, 1206, AspectRatio.Ratio16x10, PictureShape.OfTheTitle, 81, 500, 1000, 530, 230, 1562, 976)]
    [InlineData(1206, 2622, AspectRatio.Ratio16x9, PictureShape.OfTheTitle, 100, 0, 500, 0, 972, 1206, 678)]
    public void AFrameGivesThePictureItsShapeItsSizeAndItsPlace(
        int width, int height, AspectRatio title, PictureShape shape, int size, int x, int y,
        int left, int top, int across, int down) =>
        Assert.Equal(
            new PictureArea(left, top, across, down),
            PictureArea.Of(new ScreenPixels(width, height), title, Framed(new(shape, size, x, y))));

    // A shape that is new and has no sides here yet must not become another one without a word.
    [Fact]
    public void AShapeThatThereIsNotIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PictureArea.Of(
            s_phone, AspectRatio.Screen, Framed(new(PictureShape.ScreenTurned + 1, 60, 500, 500))));
        Assert.Throws<ArgumentOutOfRangeException>(() => PictureArea.Fit(s_phone, AspectRatio.Ratio4x3 + 1));
    }

    // The game goes on with the monitor that it began with, so its picture stands in the new room as large as it fits.
    [Theory]
    [InlineData(AspectRatio.Ratio16x9, null, PictureShape.Square, 949, 640, 724, 408)]
    [InlineData(AspectRatio.Screen, null, PictureShape.Square, 949, 677, 724, 334)]
    [InlineData(AspectRatio.Ratio16x9, PictureShape.Ratio3x4, PictureShape.Square, 1039, 482, 544, 724)]
    [InlineData(AspectRatio.Ratio16x9, PictureShape.Square, PictureShape.Square, 949, 482, 724, 724)]
    [InlineData(AspectRatio.Ratio16x9, PictureShape.Ratio3x4, null, 945, 230, 732, 976)]
    [InlineData(AspectRatio.Screen, null, null, 437, 316, 1748, 804)]
    public void ARunningPictureKeepsItsShapeInAnotherRoom(
        AspectRatio title, PictureShape? began, PictureShape? now, int left, int top, int across, int down)
    {
        var started = began is { } first ? Framed(new(first, 100, 0, 0)) : new PresetPicture();
        var picture = now is { } next ? Framed(new(next, 60, 500, 1000)) : new() { IsBesideControls = true };

        var place = PictureArea.Of(s_phone, title, picture, started);

        Assert.Equal(new PictureArea(left, top, across, down), place.Picture);
        Assert.Equal(now is null ? place.Picture : new PictureArea(949, 482, 724, 724), place.Room);
    }

    [Fact]
    public void ARunningPictureThatBeganInAFrameFillsTheScreenInItsShape()
    {
        var place = PictureArea.Of(
            s_phone, AspectRatio.Ratio4x3, new(), Framed(new(PictureShape.Ratio3x4, 40, 0, 0)));

        Assert.Equal((new PictureArea(859, 0, 904, 1206), new PictureArea(859, 0, 904, 1206)), place);
    }

    [Fact]
    public void ARunningPictureIsNeverStretchedAndNeverOutsideItsRoom()
    {
        foreach (var area in new[] { s_phone, new(2868, 1320), new(1206, 2622), new(1320, 2868), new(1334, 750) })
        {
            foreach (var title in Enum.GetValues<AspectRatio>())
            {
                PresetPicture[] pictures =
                [
                    new(),
                    new() { IsBesideControls = true, Size = 90 },
                    .. Enum.GetValues<PictureShape>().Select(shape => Framed(new(shape, 57, 300, 800))),
                ];
                foreach (var started in pictures)
                {
                    var began = PictureArea.Of(area, title, started);
                    Assert.Equal((began, began), PictureArea.Of(area, title, started, started));
                    foreach (var picture in pictures)
                    {
                        var (now, room) = PictureArea.Of(area, title, picture, started);

                        Assert.True(
                            now.X >= room.X && now.Y >= room.Y
                                && now.X + now.Width <= room.X + room.Width && now.Y + now.Height <= room.Y + room.Height
                                && room.X >= 0 && room.Y >= 0
                                && room.X + room.Width <= area.Width && room.Y + room.Height <= area.Height,
                            $"{area} {title} {started} {picture}: {now} in {room}");

                        // The title's own shape beside the controls is 16:9 for one that is to fill the screen, but a
                        // game that began over the whole screen goes on in the screen's.
                        if (title != AspectRatio.Screen)
                        {
                            Assert.InRange(
                                now.Width - (now.Height * (double)began.Width / began.Height), -4, 4);
                        }
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(30, 724)]
    [InlineData(59, 724)]
    [InlineData(60, 724)]
    [InlineData(80, 964)]
    public void TheMonitorOfASmallPictureHasRoomForAGame(int size, int side)
    {
        var monitor = PictureArea.OfTheMonitor(
            s_phone, AspectRatio.Ratio16x9, Framed(new(PictureShape.Square, size, 0, 0)));

        Assert.Equal((side, side), (monitor.Width, monitor.Height));
    }

    [Fact]
    public void TheMonitorOfEveryOtherPictureHasItsSize()
    {
        PresetPicture[] pictures = [new(), new() { IsBesideControls = true }, new() { IsBesideControls = true, Size = 80 }];

        Assert.All(pictures, picture => Assert.Equal(
            PictureArea.Of(s_phone, AspectRatio.Ratio4x3, picture),
            PictureArea.OfTheMonitor(s_phone, AspectRatio.Ratio4x3, picture)));
    }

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

    private static PresetPicture Framed(PictureFrame frame) => new() { IsBesideControls = true, Frame = frame };
}
