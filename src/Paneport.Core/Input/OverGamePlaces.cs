// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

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

    // One line of the texts with the ground behind it.
    private const double LineOfTheTexts = 30;

    /// <summary>The height of the bar with the buttons of the app's keyboard.</summary>
    public const double HeightOfTheKeyboardBar = 44;

    // What the keyboard keeps beside and below its keys, the gap to the safe area's edge, what stays free on its other
    // side, and how high a key is at the most.
    private const double BesideTheKeys = 8;
    private const double GapOfTheKeyboard = 4;
    private const double FreeBesideTheKeyboard = 60;
    private const double HighestKey = 40;
    private const double WidestKey = 52;

    /// <summary>Gives where the app's keyboard stands.</summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="height">Its height.</param>
    /// <param name="left">The safe area's inset at the left.</param>
    /// <param name="top">The safe area's inset at the top.</param>
    /// <param name="right">The safe area's inset at the right.</param>
    /// <param name="bottom">The safe area's inset at the bottom.</param>
    /// <param name="page">The page of its keys.</param>
    /// <param name="isAtTheTop">Whether it stands at the top.</param>
    /// <returns>The place.</returns>
    public static KeyboardPlace Keyboard(
        double width,
        double height,
        double left,
        double top,
        double right,
        double bottom,
        KeyboardPage page,
        bool isAtTheTop)
    {
        var safeWidth = width - left - right;
        var wide = Math.Min(
            (KeyboardLayout.Columns * WidestKey) + (2 * BesideTheKeys), safeWidth - (2 * BesideTheKeys));

        // The same on both pages: the six rows of the first one fit.
        var unitHeight = Math.Min(
            HighestKey,
            (height - top - bottom - BesideTheKeys - HeightOfTheKeyboardBar - (3 * GapOfTheKeyboard)
                - FreeBesideTheKeyboard) / KeyboardLayout.RowsOf(KeyboardPage.Main));
        var keys = KeyboardLayout.RowsOf(page) * unitHeight;
        var high = HeightOfTheKeyboardBar + keys + BesideTheKeys;
        var whole = new PadRect(
            left + ((safeWidth - wide) / 2),
            isAtTheTop ? top + GapOfTheKeyboard : height - bottom - GapOfTheKeyboard - high,
            wide,
            high);
        var board = new PadRect(
            whole.Left + BesideTheKeys, whole.Top + HeightOfTheKeyboardBar, wide - (2 * BesideTheKeys), keys);
        return new(whole, board, board.Width / KeyboardLayout.Columns, unitHeight);
    }

    /// <summary>
    /// Gives how far below the top of the screen the button of the menu and the texts stand while the keyboard is at the
    /// top.
    /// </summary>
    /// <param name="place">Where the keyboard stands.</param>
    /// <returns>The distance.</returns>
    public static double TopBelowTheKeyboard(KeyboardPlace place) => place.Whole.Bottom + Edge;

    /// <summary>Gives the place of the menu button on a screen.</summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The place.</returns>
    public static PadRect MenuButton(double width, double safeTop, double safeRight) =>
        new(width - RightOf(safeRight) - ButtonWidth, safeTop + Edge, ButtonWidth, ButtonHeight);

    /// <summary>
    /// Gives the place of the menu button above a smaller picture: in the middle of the upper edge, where the
    /// controls beside the picture leave it free.
    /// </summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The place.</returns>
    public static PadRect MenuButtonAbovePicture(double width, double safeLeft, double safeTop, double safeRight) =>
        new(safeLeft + ((width - safeLeft - safeRight - ButtonWidth) / 2), safeTop + Edge, ButtonWidth, ButtonHeight);

    /// <summary>Gives the menu button at one of its places.</summary>
    /// <param name="place">The place.</param>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>Its rectangle. At the left it keeps from the edge what it keeps from the right one.</returns>
    public static PadRect MenuButtonAt(
        MenuButtonPlace place, double width, double safeLeft, double safeTop, double safeRight) =>
        place switch
        {
            MenuButtonPlace.Right => MenuButton(width, safeTop, safeRight),
            MenuButtonPlace.Middle => MenuButtonAbovePicture(width, safeLeft, safeTop, safeRight),
            _ => new(RightOf(safeLeft), safeTop + Edge, ButtonWidth, ButtonHeight),
        };

    /// <summary>
    /// Finds the menu button its place. The size of the picture says which one is usual. But the controls need not be
    /// those that leave it free, because the picture can be changed alone, the sides can be swapped and each control
    /// can be moved. So the button stands where it covers least of them, and at the usual place if it can.
    /// </summary>
    /// <param name="isAbovePicture">Whether the picture is a smaller one, with the controls beside it.</param>
    /// <param name="controls">Where the on-screen controls stand.</param>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The place.</returns>
    public static MenuButtonPlace PlaceOfTheMenuButton(
        bool isAbovePicture,
        ControlPlaces controls,
        double width,
        double safeLeft,
        double safeTop,
        double safeRight)
    {
        ArgumentNullException.ThrowIfNull(controls);
        MenuButtonPlace[] places = isAbovePicture
            ? [MenuButtonPlace.Middle, MenuButtonPlace.Right, MenuButtonPlace.Left]
            : [MenuButtonPlace.Right, MenuButtonPlace.Middle, MenuButtonPlace.Left];
        return places.MinBy(covered);

        // How much of what is drawn of the controls would lie under the button.
        double covered(MenuButtonPlace place)
        {
            var button = MenuButtonAt(place, width, safeLeft, safeTop, safeRight);
            return controls.All.Sum(control =>
                shared(button.Left, button.Right, control.X, control.Width)
                * shared(button.Top, button.Bottom, control.Y, control.Height));
        }

        static double shared(double from, double to, double middle, double size) =>
            Math.Max(0, Math.Min(to, middle + (size / 2)) - Math.Max(from, middle - (size / 2)));
    }

    /// <summary>Gives how far the button stands from the right edge of the screen, or from the left one.</summary>
    /// <param name="safeRight">The safe area's inset at that side.</param>
    /// <returns>The distance.</returns>
    public static double RightOf(double safeRight) => Math.Max(LeastRight, safeRight + Edge);

    /// <summary>
    /// Gives how far the open menu ends from the right edge of the screen. It covers the on-screen controls behind it
    /// up to their right edge, because a line of one beside the menu would look like a fault.
    /// </summary>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The distance.</returns>
    public static double RightOfTheMenu(double safeRight) => Math.Max(LeastRightOfTheMenu, safeRight);

    /// <summary>
    /// Gives where the panel that adjusts the on-screen controls stands: where it covers the chosen control least.
    /// It stays where it is if it can, and prefers the middle to a side.
    /// </summary>
    /// <param name="from">Where the safe area begins, from the left edge.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="width">The width of the panel.</param>
    /// <param name="now">Where its middle is now.</param>
    /// <param name="left">The left side of the chosen control.</param>
    /// <param name="right">Its right side, the same as the left one where none is chosen.</param>
    /// <returns>The place of its middle.</returns>
    public static double MiddleOfThePanel(double from, double to, double width, double now, double left, double right)
    {
        var (first, last) = (from + Edge + (width / 2), to - Edge - (width / 2));
        if (first >= last)
        {
            return (first + last) / 2;
        }

        double[] places = [Math.Clamp(now, first, last), (first + last) / 2, first, last];
        return places.MinBy(covered);

        double covered(double place) =>
            Math.Max(0, Math.Min(place + (width / 2), right) - Math.Max(place - (width / 2), left));
    }

    /// <summary>
    /// Gives how far below the top of the safe area the texts begin: below a menu button in the middle and below the
    /// controls that stand there, so that they cover none of them.
    /// </summary>
    /// <param name="top">Where the menu button begins, and the texts too with nothing in their way.</param>
    /// <param name="button">Where the menu button stands.</param>
    /// <param name="width">The width of the screen.</param>
    /// <param name="height">The height of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeTop">The safe area's inset at the top.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <param name="controls">The controls that show.</param>
    /// <returns>The distance. Where the upper half has no room below the controls, they do not count.</returns>
    public static double TopOfTheTexts(
        double top,
        MenuButtonPlace button,
        double width,
        double height,
        double safeLeft,
        double safeTop,
        double safeRight,
        IEnumerable<ControlPlace> controls)
    {
        var first = button == MenuButtonPlace.Middle ? top + ButtonHeight + Edge : top;
        var middle = (safeLeft + width - safeRight) / 2;
        var half = WidestTexts(width, safeLeft, safeRight) / 2;
        var place = safeTop + first;
        foreach (var control in controls
            .Where(control => Math.Abs(control.X - middle) < half + (control.Width / 2))
            .OrderBy(control => control.Y - (control.Height / 2)))
        {
            var bottom = control.Y + (control.Height / 2);
            if (bottom > place && bottom - control.Height < place + LineOfTheTexts)
            {
                place = bottom + Edge;
            }
        }

        return place + LineOfTheTexts <= height / 2 ? place - safeTop : first;
    }

    /// <summary>Gives the widest that the texts may be.</summary>
    /// <param name="width">The width of the screen.</param>
    /// <param name="safeLeft">The safe area's inset at the left.</param>
    /// <param name="safeRight">The safe area's inset at the right.</param>
    /// <returns>The width.</returns>
    public static double WidestTexts(double width, double safeLeft, double safeRight) =>
        Math.Max(0, width - safeLeft - safeRight) * ShareOfTheTexts;
}
