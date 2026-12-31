// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Controls;

/// <summary>What the player makes of the picture beside the controls (<c>control-presets.md</c> section 12).</summary>
public sealed class PictureFramesTests
{
    private static readonly ScreenPixels s_phone = new(2622, 1206);
    private static readonly PictureFrame s_usual = new(PictureShape.OfTheTitle, 81, 500, 1000);

    // The first change goes on from where the picture is.
    [Theory]
    [InlineData(2622, 1206)]
    [InlineData(2868, 1320)]
    [InlineData(1334, 750)]
    [InlineData(1206, 2622)]
    [InlineData(1320, 2868)]
    public void APresetWithoutAFrameShowsTheSamePictureWithOne(int width, int height)
    {
        var area = new ScreenPixels(width, height);
        foreach (var title in Enum.GetValues<AspectRatio>())
        {
            for (var size = 80; size <= 120; size++)
            {
                var picture = new PresetPicture { IsBesideControls = true, Size = size };

                var place = PictureFrames.Place(area, title, PictureFrames.Of(area, title, picture));

                // A percent more or less than half of one is what whole percents can lose.
                var before = PictureArea.Of(area, PictureFrames.TitleBeside(title, picture), picture);
                var most = (0.005 * Math.Max(width, height)) + 3;
                Assert.InRange(place.X - before.X, -most, most);
                Assert.InRange(place.Y - before.Y, -most, most);
                Assert.InRange(place.Width - before.Width, -most, most);
                Assert.InRange(place.Height - before.Height, -most, most);
            }
        }
    }

    [Fact]
    public void AFrameThatIsThereIsTheOne()
    {
        var frame = new PictureFrame(PictureShape.Square, 44, 1, 2);

        Assert.Equal(s_usual, PictureFrames.Of(s_phone, AspectRatio.Screen, new() { IsBesideControls = true }));
        Assert.Same(
            frame, PictureFrames.Of(s_phone, AspectRatio.Screen, new() { IsBesideControls = true, Frame = frame }));
    }

    [Fact]
    public void APictureAtItsPlaceStaysThereWithAnotherSize()
    {
        var smaller = PictureFrames.Sized(s_phone, AspectRatio.Screen, s_usual, 60);
        var largest = PictureFrames.Sized(s_phone, AspectRatio.Screen, smaller, 130);

        Assert.Equal(s_usual with { Size = 60, Y = 739 }, smaller);
        Assert.Equal(s_usual with { Size = 100, Y = 500 }, largest);
        Assert.Equal(s_usual, PictureFrames.Sized(s_phone, AspectRatio.Screen, largest, 81));
        Assert.Equal(30, PictureFrames.Sized(s_phone, AspectRatio.Screen, largest, 1).Size);
    }

    [Fact]
    public void APictureThatWasMovedKeepsItsPartOfTheFreeRoom()
    {
        var moved = new PictureFrame(PictureShape.OfTheTitle, 81, 0, 250);

        Assert.Equal(moved with { Size = 40 }, PictureFrames.Sized(s_phone, AspectRatio.Screen, moved, 40));
        Assert.Equal(
            moved with { Shape = PictureShape.Ratio4x3 },
            PictureFrames.Shaped(s_phone, AspectRatio.Screen, moved, PictureShape.Ratio4x3));
        Assert.Equal(s_usual, PictureFrames.AtItsPlace(s_phone, AspectRatio.Screen, moved));
    }

    // The screen's shape is so wide that the controls leave it less of its largest size than the others.
    [Fact]
    public void AnotherShapeIsAsLargeAsItUsuallyIs()
    {
        var screen = PictureFrames.Shaped(s_phone, AspectRatio.Screen, s_usual, PictureShape.Screen);

        Assert.Equal(new(PictureShape.Screen, 67, 500, 789), screen);
        Assert.Equal(
            new(PictureShape.Ratio9x16, 81, 500, 1000),
            PictureFrames.Shaped(s_phone, AspectRatio.Screen, screen, PictureShape.Ratio9x16));
        Assert.Equal(s_usual, PictureFrames.Shaped(s_phone, AspectRatio.Screen, screen, PictureShape.OfTheTitle));
    }

    [Fact]
    public void ThePictureStaysOnTheScreen()
    {
        Assert.Equal(s_usual with { X = 0, Y = 0 }, at(-4000, -1));
        Assert.Equal(s_usual with { X = 1000, Y = 1000 }, at(887, 231));
        Assert.Equal(s_usual with { X = 250, Y = 500 }, at(221.5, 115));

        // As high as the screen, it can only go to the sides.
        var high = s_usual with { Size = 100, Y = 370 };
        Assert.Equal(high with { X = 1000 }, PictureFrames.At(s_phone, AspectRatio.Screen, high, 9999, 40));

        static PictureFrame at(double left, double top) =>
            PictureFrames.At(s_phone, AspectRatio.Screen, s_usual, left, top);
    }

    [Theory]
    [InlineData(AspectRatio.Screen, PictureShape.Ratio16x9)]
    [InlineData(AspectRatio.Ratio16x9, PictureShape.Ratio16x9)]
    [InlineData(AspectRatio.Ratio4x3, PictureShape.Ratio4x3)]
    [InlineData(AspectRatio.Ratio16x10, null)]
    public void ATitleHasOneOfTheShapesByItself(AspectRatio title, PictureShape? shape) =>
        Assert.Equal(shape, PictureFrames.ShapeOf(title));
}
