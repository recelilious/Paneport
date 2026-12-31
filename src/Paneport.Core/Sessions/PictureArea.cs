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

    /// <summary>
    /// Gives the largest rectangle of a shape that stands in the middle of an area. It starts on a whole
    /// pixel, so that no edge is blurred, and its shortened side has an even number of pixels.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">The shape; <see cref="AspectRatio.Screen"/> takes the whole area.</param>
    /// <returns>The rectangle, which never reaches outside the area.</returns>
    public static PictureArea Fit(ScreenPixels area, AspectRatio shape)
    {
        if (shape == AspectRatio.Screen)
        {
            return new(0, 0, area.Width, area.Height);
        }

        var (across, down) = SidesOf(shape);

        // An area that is wider than the shape leaves room beside the picture, and another one above
        // and below it.
        var wider = (long)area.Width * down > (long)area.Height * across;
        var width = wider ? Shortened(area.Height, across, down, area.Width) : area.Width;
        var height = wider ? area.Height : Shortened(area.Width, down, across, area.Height);
        return new((area.Width - width) / 2, (area.Height - height) / 2, width, height);
    }

    /// <summary>
    /// Gives the place of a title's picture as its control preset wants it. A smaller picture is the largest one
    /// of its shape in a box of the usual size times the preset's. It stands in the middle across, and in the
    /// middle of what is free below the upper row of controls, or at the bottom when it is higher than that.
    /// </summary>
    /// <param name="area">The pixels that the picture may use.</param>
    /// <param name="shape">
    /// The shape; for a smaller picture, <see cref="AspectRatio.Screen"/> is the shape of the area.
    /// </param>
    /// <param name="picture">Where the preset wants the picture.</param>
    /// <returns>The rectangle, which never reaches outside the area.</returns>
    public static PictureArea Of(ScreenPixels area, AspectRatio shape, PresetPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!picture.IsBesideControls || !area.IsKnown)
        {
            return Fit(area, shape);
        }

        var (across, down) = shape == AspectRatio.Screen ? (area.Width, area.Height) : SidesOf(shape);
        var boxWidth = Math.Min(area.Width, area.Width * UsualWidth * picture.Size / 100);
        var boxHeight = Math.Min(area.Height, area.Height * UsualHeight * picture.Size / 100);

        // The side that the box limits is made even first, and the other one follows from it, so that the two
        // are a pixel off the shape at most.
        int width, height;
        if (boxWidth * down > boxHeight * across)
        {
            height = Even(boxHeight, area.Height);
            width = Shortened(height, across, down, area.Width);
        }
        else
        {
            width = Even(boxWidth, area.Width);
            height = Shortened(width, down, across, area.Height);
        }

        var middle = area.Height - (((area.Height * BelowTheUpperRow) + height) / 2);
        var y = Math.Min(area.Height - height, (int)Math.Round(middle, MidpointRounding.AwayFromZero));
        return new((area.Width - width) / 2, y, width, height);
    }

    private static (int Across, int Down) SidesOf(AspectRatio shape) => shape switch
    {
        AspectRatio.Ratio16x9 => (16, 9),
        AspectRatio.Ratio16x10 => (16, 10),
        _ => (4, 3),
    };

    private static int Shortened(int other, int parts, int otherParts, int side) =>
        Even(other * (double)parts / otherParts, side);

    private static int Even(double exact, int side) =>
        Math.Min(side, 2 * (int)Math.Round(exact / 2, MidpointRounding.AwayFromZero));
}
