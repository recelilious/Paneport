// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Where the controls of a preset stand on a screen, and which one a finger means.</summary>
public sealed class ControlPlaces
{
    /// <summary>The smallest area in points, across and down, in which a finger finds a control.</summary>
    public const double LeastTouch = 44;

    // A finger finds a control a little beside what is drawn as well.
    private const double Around = 5;

    private readonly ControlPlace[] _all;

    /// <summary>Places the controls on a screen.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="width">The width of the screen in points.</param>
    /// <param name="height">Its height.</param>
    /// <param name="left">How far the safe area begins from the left edge.</param>
    /// <param name="top">How far it begins from the upper edge.</param>
    /// <param name="right">How far it ends from the right edge.</param>
    /// <param name="bottom">How far it ends from the lower edge.</param>
    public ControlPlaces(
        ControlPreset preset,
        double width,
        double height,
        double left = 0,
        double top = 0,
        double right = 0,
        double bottom = 0)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Preset = preset;
        Screen = new ControlScreen(width, height, left, top, right, bottom);
        _all = [.. preset.Controls.Select(control => Screen.Place(preset, control))];
    }

    /// <summary>Gets the preset.</summary>
    public ControlPreset Preset { get; }

    // The screen that they stand on.
    internal ControlScreen Screen { get; }

    /// <summary>Gets the places, in the order of the preset's controls.</summary>
    public IReadOnlyList<ControlPlace> All => _all;

    /// <summary>
    /// Finds the control that a finger means: of those that it is on, the one whose middle is nearest, measured in
    /// the control's own size.
    /// </summary>
    /// <param name="x">The finger's place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    /// <returns>The control's place in the list, or -1.</returns>
    public int At(double x, double y) => At(x, y, _ => true);

    // Only among some of the controls.
    internal int At(double x, double y, Func<PresetControl, bool> counts)
    {
        var (found, nearest) = (-1, 1.0);
        for (var at = 0; at < _all.Length; at++)
        {
            // Of two that are as near, the later one lies above the other.
            if (DistanceTo(_all[at], x, y) is var distance && distance <= nearest && counts(Preset.Controls[at]))
            {
                (found, nearest) = (at, distance);
            }
        }

        return found;
    }

    // 0 at the middle, and 1 where a finger no longer finds the control.
    private static double DistanceTo(ControlPlace place, double x, double y)
    {
        var across = Math.Abs(x - place.X) / Math.Max((place.Width / 2) + Around, LeastTouch / 2);
        var down = Math.Abs(y - place.Y) / Math.Max((place.Height / 2) + Around, LeastTouch / 2);
        return place.IsRound ? Math.Sqrt((across * across) + (down * down)) : Math.Max(across, down);
    }
}
