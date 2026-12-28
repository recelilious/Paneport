// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.IOS.Pages;

// How large a cover is drawn, in points, and how round the corners are that the picture itself has. A cover is half as
// high again as it is wide, as Steam's own are; in a row and in the strip it is cut at the top and at the bottom.
internal readonly record struct CoverSize(int Width, int Height, int Radius)
{
    public static CoverSize Row => new(46, 56, 8);

    public static CoverSize Strip => new(32, 32, 6);

    public static CoverSize Head => new(120, 180, 14);

    public static CoverSize End => new(150, 225, 18);

    // The widest tile that the grid makes on a phone held upright. Its view gives it round corners.
    public static CoverSize Tile => Styles.HasLargestTexts ? new(198, 297, 0) : new(128, 192, 0);
}
