// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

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

        var (across, down) = shape switch
        {
            AspectRatio.Ratio16x9 => (16, 9),
            AspectRatio.Ratio16x10 => (16, 10),
            _ => (4, 3),
        };

        // An area that is wider than the shape leaves room beside the picture, and another one above
        // and below it.
        var wider = (long)area.Width * down > (long)area.Height * across;
        var width = wider ? Shortened(area.Height, across, down, area.Width) : area.Width;
        var height = wider ? area.Height : Shortened(area.Width, down, across, area.Height);
        return new((area.Width - width) / 2, (area.Height - height) / 2, width, height);
    }

    private static int Shortened(int other, int parts, int otherParts, int side) =>
        Math.Min(side, 2 * (int)Math.Round(other * (double)parts / (2 * otherParts), MidpointRounding.AwayFromZero));
}
