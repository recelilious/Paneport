// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Input;

/// <summary>
/// Where the button of the menu stands over a game (docs/design/control-presets.md section 3). A player without a
/// controller has no other way out of a game, so the button is always in sight: it stands inside the safe area, and it
/// gives way to the controls and to the app's keyboard, never they to it. All sizes are in points.
/// </summary>
public static class MenuButtonPlaces
{
    /// <summary>How wide and high the circle of the button is drawn at its usual size.</summary>
    public const double Drawn = 38;

    // What a finger finds of it at that size.
    private const double Width = 48;
    private const double Height = 44;

    // What the button keeps at its usual places from the safe area, and from the sides of the screen at the least. In
    // the middle it stands on one line with the small controls that the shipped preset has beside it there.
    private const double Usual = 8;
    private const double UsualInTheMiddle = 6;
    private const double LeastBeside = 48;

    // What it keeps elsewhere: from a control, and from the edge of the safe area where the user puts it there.
    private const double Gap = 6;
    private const double Edge = 3;

    // Two numbers that differ by less are the same place, whichever way they were worked out.
    private const double Same = 0.001;

    /// <summary>
    /// Gives the button's place: where the user put it, or the usual one, and beside it where something stands there.
    /// </summary>
    /// <param name="controls">The preset's controls on the screen.</param>
    /// <param name="areShown">Whether they are there. Else they take no room.</param>
    /// <param name="isAbovePicture">Whether the picture is a smaller one, with the controls beside it.</param>
    /// <param name="keyboard">What the app's keyboard takes while it is open, or null.</param>
    /// <returns>
    /// Where a finger finds it, with the circle in the middle. Where the screen has no room, it lies on what is there, on
    /// as little as it can.
    /// </returns>
    public static PadRect Of(ControlPlaces controls, bool areShown, bool isAbovePicture, PadRect? keyboard = null)
    {
        ArgumentNullException.ThrowIfNull(controls);
        return Of(controls, controls.Preset.MenuButton, areShown, isAbovePicture, keyboard);
    }

    // The same for another button than the preset's.
    internal static PadRect Of(
        ControlPlaces controls, PresetMenuButton button, bool areShown, bool isAbovePicture, PadRect? keyboard = null)
    {
        var screen = controls.Screen;
        List<PadRect> taken = areShown ? [.. controls.All.Select(control => control.Rect)] : [];
        if (keyboard is { } keys)
        {
            taken.Add(Grown(keys, Usual - Gap));
        }

        // A small button takes no smaller place, because a finger needs that much.
        var (width, height) = (
            Math.Max(ControlPlaces.LeastTouch, Width * button.Size / 100),
            Math.Max(ControlPlaces.LeastTouch, Height * button.Size / 100));
        if (button.Spot is { } spot)
        {
            var (x, y) = screen.PointOf(spot);
            return Beside(new(x - (width / 2), y - (height / 2), width, height), taken, screen);
        }

        // At a usual place the button may stand nearer to a control, so that a preset looks as it did before the
        // button could be moved.
        var usual = UsualPlaces(isAbovePicture, screen, width, height);
        foreach (var place in usual)
        {
            if (!taken.Exists(place.Overlaps))
            {
                return place;
            }
        }

        return Beside(usual[0], taken, screen);
    }

    // At the upper edge: at the right, above a smaller picture in the middle, and else at one of the others.
    private static PadRect[] UsualPlaces(bool isAbovePicture, ControlScreen screen, double width, double height)
    {
        PadRect right = at(screen.Width - Math.Max(LeastBeside, screen.Right + Usual) - width, Usual);
        PadRect middle = at(screen.Middle - (width / 2), UsualInTheMiddle);
        PadRect left = at(Math.Max(LeastBeside, screen.Left + Usual), Usual);
        return isAbovePicture ? [middle, right, left] : [right, middle, left];

        PadRect at(double x, double below) => new(x, screen.Top + below, width, height);
    }

    // The nearest place that is free. The middle of the button has to stay out of all that is taken, made larger by
    // half of the button and the gap. The nearest point outside of such rectangles is the wanted one, or lies on their
    // edges: beside or below the wanted one, or where two edges meet.
    private static PadRect Beside(PadRect wanted, List<PadRect> taken, ControlScreen screen)
    {
        var (halfWidth, halfHeight) = (wanted.Width / 2, wanted.Height / 2);
        var (left, right) = range(screen.Left + Edge + halfWidth, screen.Width - screen.Right - Edge - halfWidth);
        var (top, bottom) = range(screen.Top + Edge + halfHeight, screen.Height - screen.Bottom - Edge - halfHeight);
        var (x, y) = (Math.Clamp(wanted.Center.X, left, right), Math.Clamp(wanted.Center.Y, top, bottom));
        var walls = taken.ConvertAll(rect => new PadRect(
            rect.Left - Gap - halfWidth,
            rect.Top - Gap - halfHeight,
            rect.Width + (2 * (Gap + halfWidth)),
            rect.Height + (2 * (Gap + halfHeight))));

        // The nearest lines first, so that a free place is found soon and those that are further away are left out.
        double[] columns =
        [
            x, .. walls.SelectMany(wall => new[] { wall.Left, wall.Right }).Append(left).Append(right)
                .Where(at => at >= left && at <= right).OrderBy(at => Math.Abs(at - x)),
        ];
        double[] rows =
        [
            y, .. walls.SelectMany(wall => new[] { wall.Top, wall.Bottom }).Append(top).Append(bottom)
                .Where(at => at >= top && at <= bottom).OrderBy(at => Math.Abs(at - y)),
        ];

        // What the button covers counts first, and then the way there. At a free place it covers nothing.
        var (best, covered, way) = ((X: x, Y: y), double.MaxValue, double.MaxValue);
        foreach (var column in columns)
        {
            foreach (var row in rows)
            {
                var distance = ((column - x) * (column - x)) + ((row - y) * (row - y));
                if (covered == 0 && distance >= way)
                {
                    break;
                }

                var lies = walls.Sum(wall => DepthIn(wall, column, row));
                if (lies < covered || (lies == covered && distance < way))
                {
                    (best, covered, way) = ((column, row), lies, distance);
                }
            }
        }

        return new(best.X - halfWidth, best.Y - halfHeight, wanted.Width, wanted.Height);

        static (double From, double To) range(double from, double to) =>
            from <= to ? (from, to) : ((from + to) / 2, (from + to) / 2);
    }

    // How deep a point lies in a rectangle: 0 on its edge and outside.
    private static double DepthIn(PadRect wall, double x, double y)
    {
        var across = Math.Min(x - wall.Left, wall.Right - x);
        var down = Math.Min(y - wall.Top, wall.Bottom - y);
        return across <= Same || down <= Same ? 0 : across * down;
    }

    private static PadRect Grown(PadRect rect, double by) =>
        new(rect.Left - by, rect.Top - by, rect.Width + (2 * by), rect.Height + (2 * by));
}
