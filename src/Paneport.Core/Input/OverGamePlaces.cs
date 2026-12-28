// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Where the menu button and the texts stand over a game, so that neither covers a control of the on-screen
/// gamepad (docs/design/input.md section 8). All sizes are in points.
/// </summary>
/// <remarks>
/// The button stands at the top right and the texts at the top in the middle, between the bumpers: in the standard
/// layout that gap is at least <see cref="ShareOfTheTexts"/> of the safe width, whatever the shape of the screen.
/// </remarks>
public static class OverGamePlaces
{
    /// <summary>What both keep from the safe area's edge.</summary>
    public const double Edge = 8;

    /// <summary>What the button keeps from the right edge of the screen at the least.</summary>
    public const double LeastRight = 48;

    /// <summary>What the menu keeps from the right edge of the screen at the least.</summary>
    public const double LeastRightOfTheMenu = 3;

    /// <summary>The width of the menu button.</summary>
    public const double ButtonWidth = 48;

    /// <summary>The height of the menu button.</summary>
    public const double ButtonHeight = 44;

    /// <summary>The widest texts, as a share of the width of the safe area.</summary>
    public const double ShareOfTheTexts = 0.47;

    /// <summary>Gives the place of the menu button on a screen.</summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The place.</returns>
    public static PadRect MenuButton(double width, double safeTop, double safeRight) =>
        new(width - RightOf(safeRight) - ButtonWidth, safeTop + Edge, ButtonWidth, ButtonHeight);

    /// <summary>Gives how far the button stands from the right edge of the screen.</summary>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The distance.</returns>
    public static double RightOf(double safeRight) => Math.Max(LeastRight, safeRight + Edge);

    /// <summary>
    /// Gives how far the open menu ends from the right edge of the screen. It covers the on-screen controls behind it
    /// up to their right edge, because a line of one beside the menu would look like a fault.
    /// </summary>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The distance.</returns>
    public static double RightOfTheMenu(double safeRight) => Math.Max(LeastRightOfTheMenu, safeRight);

    /// <summary>Gives the widest that the texts may be.</summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The width.</returns>
    public static double WidestTexts(double width, double safeLeft, double safeRight) =>
        Math.Max(0, width - safeLeft - safeRight) * ShareOfTheTexts;
}
