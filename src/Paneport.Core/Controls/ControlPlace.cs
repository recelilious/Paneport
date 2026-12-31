// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>Where a control stands on the screen, in points.</summary>
/// <param name="X">Its middle, from the left edge.</param>
/// <param name="Y">Its middle, from the upper edge.</param>
/// <param name="Width">How wide it is drawn.</param>
/// <param name="Height">How high it is drawn.</param>
/// <param name="IsRound">Whether it is a circle.</param>
public readonly record struct ControlPlace(double X, double Y, double Width, double Height, bool IsRound)
{
    /// <summary>Gets what is drawn, as a rectangle.</summary>
    public PadRect Rect => new(X - (Width / 2), Y - (Height / 2), Width, Height);
}
