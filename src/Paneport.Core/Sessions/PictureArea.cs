// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;

namespace Paneport.Core.Sessions;

/// <summary>
/// The part of the game screen that the game's picture takes, in the screen's own pixels. The monitor that
/// the game sees, the layer that it draws into and MetalFX's target all come from this one rule, so that a
/// picture of another shape than the screen's is neither stretched nor scaled twice.
/// </summary>
/// <param name="X">The left edge, counted from the screen's.</param>
/// <param name="Y">The top edge, counted from the screen's.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct PictureArea(int X, int Y, int Width, int Height)
{
    // The usual smaller picture's room, as parts of the area: what the controls beside it and above it leave.
    private const double UsualWidth = 2.0 / 3;
    private const double UsualHeight = 0.81;

    // What is usually free below the upper row of controls, as a part of the area's height.
    private const double BelowTheUpperRow = 0.81;

    // A picture in a frame can be smaller than most games can draw. Below this part of the largest picture of its shape,
    // in percent, the monitor stays at it, which is some 720 lines on a phone, and the layer is scaled to the picture.
    private const int LeastMonitor = 60;

    /// <summary>
    /// Gives the largest rectangle of a shape that stands in the middle of an area. It starts on a whole
    /// pixel, so that no edge is blurred, and its shortened side has an even number of pixels.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">The shape; <see cref="AspectRatio.Screen"/> takes the whole area.</param>
    /// <returns>The rectangle, which never reaches outside the area.</returns>
    public static PictureArea Fit(ScreenPixels area, AspectRatio shape)
    {
        return shape == AspectRatio.Screen
            ? new(0, 0, area.Width, area.Height)
            : Fit(area, SidesOf(area, shape));
    }

    /// <summary>
    /// Gives the place of a title's picture as its control preset wants it. A smaller picture has the shape, the
    /// size and the place of the preset's frame. Without one it is the largest one of the title's shape in a box of
    /// the usual size times the preset's. It stands in the middle across then, and in the middle of what is free
    /// below the upper row of controls, or at the bottom when it is higher than that.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">
    /// The title's shape; for a smaller picture without a frame, <see cref="AspectRatio.Screen"/> is the shape of the
    /// area.
    /// </param>
    /// <param name="picture">Where the preset wants the picture.</param>
    /// <returns>The rectangle, which never reaches outside the area.</returns>
    public static PictureArea Of(ScreenPixels area, AspectRatio shape, PresetPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return !picture.IsBesideControls || !area.IsKnown ? Fit(area, shape)
            : picture.Frame is { } frame ? InFrame(area, SidesOf(area, shape, frame.Shape), frame)
            : Usual(area, SidesOf(area, shape), picture.Size);
    }

    /// <summary>
    /// Gives the place of a running game's picture. It keeps the shape that it began with, because some games fail
    /// when their monitor changes: a frame of another shape holds it as large as fits, and it is never stretched.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">The title's shape, as the game began with it.</param>
    /// <param name="picture">Where the preset wants the picture now.</param>
    /// <param name="started">Where the preset wanted it as the game began.</param>
    /// <returns>The picture, and the room that the preset gives it: the same rectangle where the shapes agree.</returns>
    public static (PictureArea Picture, PictureArea Room) Of(
        ScreenPixels area, AspectRatio shape, PresetPicture picture, PresetPicture started)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(started);
        if (!area.IsKnown)
        {
            return Alone(Fit(area, shape));
        }

        var sides = started is { IsBesideControls: true, Frame: { } begun }
            ? SidesOf(area, shape, begun.Shape)
            : SidesOf(area, shape);
        if (!picture.IsBesideControls)
        {
            return Alone(Fit(area, sides));
        }

        if (picture.Frame is not { } frame)
        {
            return Alone(Usual(area, sides, picture.Size));
        }

        var wanted = SidesOf(area, shape, frame.Shape);
        var room = InFrame(area, wanted, frame);
        if ((long)sides.Across * wanted.Down == (long)sides.Down * wanted.Across)
        {
            return Alone(room);
        }

        var inside = Fit(new ScreenPixels(room.Width, room.Height), sides);
        return (inside with { X = room.X + inside.X, Y = room.Y + inside.Y }, room);
    }

    /// <summary>
    /// Gives the size of the picture that the monitor of a game is made for at its start: that of <c>Of</c>, or a
    /// larger one where the picture is too small for a game to draw.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">The title's shape.</param>
    /// <param name="picture">Where the preset wants the picture.</param>
    /// <returns>A rectangle of that size inside the area.</returns>
    public static PictureArea OfTheMonitor(ScreenPixels area, AspectRatio shape, PresetPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Of(area, shape, picture.Frame is { Size: < LeastMonitor } frame
            ? picture with { Frame = frame with { Size = LeastMonitor } }
            : picture);
    }

    // The largest rectangle with these sides that stands in the middle of the area.
    internal static PictureArea Fit(ScreenPixels area, (int Across, int Down) sides)
    {
        // An area that is wider than the shape leaves room beside the picture, and another one above
        // and below it.
        var (across, down) = sides;
        var wider = (long)area.Width * down > (long)area.Height * across;
        var width = wider ? Shortened(area.Height, across, down, area.Width) : area.Width;
        var height = wider ? area.Height : Shortened(area.Width, down, across, area.Height);
        return new((area.Width - width) / 2, (area.Height - height) / 2, width, height);
    }

    // A smaller picture at the usual place, of the usual size times so many percent.
    internal static PictureArea Usual(ScreenPixels area, (int Across, int Down) sides, int size)
    {
        var (width, height) = SizeIn(
            area,
            sides,
            Math.Min(area.Width, area.Width * UsualWidth * size / 100),
            Math.Min(area.Height, area.Height * UsualHeight * size / 100));
        return new((area.Width - width) / 2, UsualTop(area, height), width, height);
    }

    // The usual size, in percent of the largest rectangle with these sides.
    internal static double UsualSize(ScreenPixels area, (int Across, int Down) sides)
    {
        var (across, down) = sides;
        return 100 * Math.Min(area.Width * UsualWidth / across, area.Height * UsualHeight / down)
            / Math.Min((double)area.Width / across, (double)area.Height / down);
    }

    // Where a picture of that height usually begins.
    internal static int UsualTop(ScreenPixels area, int height)
    {
        var middle = area.Height - (((area.Height * BelowTheUpperRow) + height) / 2);
        return Math.Min(area.Height - height, (int)Math.Round(middle, MidpointRounding.AwayFromZero));
    }

    // The sides of a shape of a preset. A title that is to fill the screen is drawn at 16:9 beside the controls.
    internal static (int Across, int Down) SidesOf(ScreenPixels area, AspectRatio title, PictureShape shape) =>
        shape switch
        {
            PictureShape.OfTheTitle => title == AspectRatio.Screen ? (16, 9) : SidesOf(area, title),
            PictureShape.Screen => (area.Width, area.Height),
            PictureShape.Ratio16x9 => (16, 9),
            PictureShape.Ratio4x3 => (4, 3),
            PictureShape.Square => (1, 1),
            PictureShape.Ratio3x4 => (3, 4),
            PictureShape.Ratio9x16 => (9, 16),
            PictureShape.ScreenTurned => (area.Height, area.Width),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "There is no such shape."),
        };

    private static (int Across, int Down) SidesOf(ScreenPixels area, AspectRatio shape) => shape switch
    {
        AspectRatio.Screen => (area.Width, area.Height),
        AspectRatio.Ratio16x9 => (16, 9),
        AspectRatio.Ratio16x10 => (16, 10),
        AspectRatio.Ratio4x3 => (4, 3),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "There is no such shape."),
    };

    private static PictureArea InFrame(ScreenPixels area, (int Across, int Down) sides, PictureFrame frame)
    {
        var (width, height) = SizeIn(
            area, sides, area.Width * frame.Size / 100.0, area.Height * frame.Size / 100.0);
        return new(partOf(area.Width - width, frame.X), partOf(area.Height - height, frame.Y), width, height);

        static int partOf(int free, int thousandths) =>
            (int)Math.Round(free * thousandths / 1000.0, MidpointRounding.AwayFromZero);
    }

    // The largest rectangle with these sides in a box. The side that the box limits is made even first, and the other
    // one follows from it, so that the two are a pixel off the shape at most.
    private static (int Width, int Height) SizeIn(
        ScreenPixels area, (int Across, int Down) sides, double boxWidth, double boxHeight)
    {
        var (across, down) = sides;
        if (boxWidth * down > boxHeight * across)
        {
            var height = Even(boxHeight, area.Height);
            return (Shortened(height, across, down, area.Width), height);
        }

        var width = Even(boxWidth, area.Width);
        return (width, Shortened(width, down, across, area.Height));
    }

    private static (PictureArea Picture, PictureArea Room) Alone(PictureArea picture) => (picture, picture);

    private static int Shortened(int other, int parts, int otherParts, int side) =>
        Even(other * (double)parts / otherParts, side);

    private static int Even(double exact, int side) =>
        Math.Min(side, 2 * (int)Math.Round(exact / 2, MidpointRounding.AwayFromZero));
}
