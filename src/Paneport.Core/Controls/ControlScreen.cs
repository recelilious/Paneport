// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// A screen with its safe area: where a control of a preset stands on it, and how a place on it is written into a
// preset. The two are each other's reverse.
internal readonly record struct ControlScreen(
    double Width, double Height, double Left, double Top, double Right, double Bottom)
{
    // What stays free between a control and the edge of the screen.
    private const double Edge = 3;

    // How near the middle of the safe area a control counts from it, and above which part of the height from the
    // upper edge, so that it stays under the same thumb on another screen.
    private const double NearTheMiddle = 100;
    private const double UpperPart = 0.42;

    // The middle of the safe area across, which the places of the middle count from.
    public double Middle => (Left + Width - Right) / 2;

    public ControlPlace Place(ControlPreset preset, PresetControl control)
    {
        var size = ControlSizes.Of(control);
        var scale = preset.Size / 100.0 * control.Size / 100.0;
        var (drawnWidth, drawnHeight) = (size.Width * scale, size.Height * scale);
        var (x, y) = PointOf(new(control.Anchor, control.X, control.Y));
        (x, y) = Keep(x, y, drawnWidth, drawnHeight);
        return new ControlPlace(
            x, y, drawnWidth, drawnHeight, size.Width == size.Height && control.Face != ControlFace.Key);
    }

    // Where a place of a preset is on this screen, which can be outside it.
    public (double X, double Y) PointOf(ControlSpot spot) => (
        spot.Anchor switch
        {
            ControlAnchor.BottomLeft or ControlAnchor.TopLeft => Left + spot.X,
            ControlAnchor.BottomRight or ControlAnchor.TopRight => Width - Right - spot.X,
            _ => Middle + spot.X,
        },
        spot.Anchor is ControlAnchor.TopLeft or ControlAnchor.TopRight or ControlAnchor.TopMiddle
            ? Top + spot.Y
            : Height - Bottom - spot.Y);

    // A preset from a larger phone may name a place outside this screen. Beside the camera there is room for a
    // control, and below the safe area there is none.
    public (double X, double Y) Keep(double x, double y, double drawnWidth, double drawnHeight)
    {
        return (
            within(x, (drawnWidth / 2) + Edge, Width - (drawnWidth / 2) - Edge),
            within(y, (drawnHeight / 2) + Edge, Math.Min(Height - (drawnHeight / 2) - Edge, Height - Bottom)));

        static double within(double value, double from, double to) =>
            from <= to ? Math.Clamp(value, from, to) : (from + to) / 2;
    }

    // The control with its middle there.
    public PresetControl Put(PresetControl control, double x, double y)
    {
        var spot = SpotAt(x, y);
        return control with { Anchor = spot.Anchor, X = spot.X, Y = spot.Y };
    }

    // The place as an anchor and whole points within the limits of a preset.
    public ControlSpot SpotAt(double x, double y)
    {
        var across = x - Middle;
        var isInTheMiddle = Math.Abs(across) <= NearTheMiddle;
        var isOnTheLeft = across < 0;
        var isAbove = y < UpperPart * Height;
        var anchor = isInTheMiddle ? (isAbove ? ControlAnchor.TopMiddle : ControlAnchor.BottomMiddle)
            : isOnTheLeft ? (isAbove ? ControlAnchor.TopLeft : ControlAnchor.BottomLeft)
            : isAbove ? ControlAnchor.TopRight : ControlAnchor.BottomRight;
        var fromSide = isInTheMiddle ? across : isOnTheLeft ? x - Left : Width - Right - x;
        var fromEdge = isAbove ? y - Top : Height - Bottom - y;
        return new(anchor, Math.Clamp(whole(fromSide), -512, 511), Math.Clamp(whole(fromEdge), 0, 511));

        static int whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
