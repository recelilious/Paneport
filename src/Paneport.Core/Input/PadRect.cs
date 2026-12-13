// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>A rectangle in points, with y growing downward as on the screen.</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct PadRect(double Left, double Top, double Width, double Height)
{
    /// <summary>Gets the right edge.</summary>
    public double Right => Left + Width;

    /// <summary>Gets the bottom edge.</summary>
    public double Bottom => Top + Height;

    /// <summary>Gets the center.</summary>
    public PadPoint Center => new(Left + (Width / 2), Top + (Height / 2));

    /// <summary>Tells whether a point lies inside, the left and top edges included.</summary>
    /// <param name="x">The x of the point.</param>
    /// <param name="y">The y of the point.</param>
    /// <returns>True when it lies inside.</returns>
    public bool Contains(double x, double y) => x >= Left && x < Right && y >= Top && y < Bottom;

    /// <summary>Tells whether two rectangles share an area. Rectangles that only touch do not.</summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>True when they overlap.</returns>
    public bool Overlaps(PadRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;

    /// <summary>Tells whether another rectangle lies inside this one, edges included.</summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>True when it lies inside.</returns>
    public bool Encloses(PadRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;
}
