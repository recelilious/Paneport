// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// A layout placed on a screen: the frame, and for each control the rectangle that it draws and the
/// one that takes its touches (docs/design/input.md section 8). The frame is as wide as the safe
/// area and as tall as <c>min(safe height, safe width / 1.96)</c>, at the bottom of the safe area.
/// </summary>
public sealed class PadLayoutFrame
{
    /// <summary>The least size, in points, of a rectangle that takes touches.</summary>
    public const double MinimumHitSize = 44;

    // The narrowest frame, in units, in which the standard layout's controls keep clear of each other.
    private const double NarrowestAspect = 1.96;

    private readonly PadElementFrame[] _elements;

    /// <summary>Places a layout.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="viewWidth">The width of the game view, in points.</param>
    /// <param name="viewHeight">The height of the game view, in points.</param>
    /// <param name="insetLeft">The safe area's inset on the left.</param>
    /// <param name="insetTop">The safe area's inset at the top.</param>
    /// <param name="insetRight">The safe area's inset on the right.</param>
    /// <param name="insetBottom">The safe area's inset at the bottom.</param>
    public PadLayoutFrame(
        PadLayout layout,
        double viewWidth,
        double viewHeight,
        double insetLeft = 0,
        double insetTop = 0,
        double insetRight = 0,
        double insetBottom = 0)
    {
        ArgumentNullException.ThrowIfNull(layout);
        Layout = layout;
        var width = Math.Max(0, viewWidth - insetLeft - insetRight);
        var safeHeight = Math.Max(0, viewHeight - insetTop - insetBottom);
        Unit = Math.Min(safeHeight, width / NarrowestAspect);
        var top = viewHeight - insetBottom - Unit;
        Frame = new PadRect(insetLeft, top, width, Unit);

        _elements = new PadElementFrame[layout.Elements.Count];
        for (var index = 0; index < _elements.Length; index++)
        {
            var element = layout.Elements[index];
            var centerX = element.Anchor switch
            {
                PadAnchor.Left => Frame.Left + (element.CenterX * Unit),
                PadAnchor.Right => Frame.Right - (element.CenterX * Unit),
                _ => Frame.Left + (width / 2) + (element.CenterX * Unit),
            };
            var centerY = Frame.Top + (element.CenterY * Unit);
            var drawn = Around(centerX, centerY, element.Width * Unit, element.Height * Unit);
            var hit = Around(
                centerX,
                centerY,
                Math.Max(element.HitWidth * Unit, MinimumHitSize),
                Math.Max(element.HitHeight * Unit, MinimumHitSize));
            _elements[index] = new PadElementFrame(element, drawn, hit);
        }
    }

    /// <summary>Gets the layout.</summary>
    public PadLayout Layout { get; }

    /// <summary>Gets the frame: the area whose edges and middle the controls count from.</summary>
    public PadRect Frame { get; }

    /// <summary>Gets the frame's height, which is the unit of every size.</summary>
    public double Unit { get; }

    /// <summary>Gets the places of the controls, in the layout's order.</summary>
    public IReadOnlyList<PadElementFrame> Elements => _elements;

    /// <summary>Finds the place of a control.</summary>
    /// <param name="element">A control of the layout.</param>
    /// <returns>Its place.</returns>
    /// <exception cref="ArgumentException">The control is not in this layout.</exception>
    public PadElementFrame Of(PadElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (var place in _elements)
        {
            if (ReferenceEquals(place.Element, element))
            {
                return place;
            }
        }

        throw new ArgumentException("The control is not in this layout.", nameof(element));
    }

    /// <summary>
    /// Finds the control that takes a touch. Where hit areas overlap, the control whose center is
    /// nearer wins, with the distance measured in the control's own size.
    /// </summary>
    /// <param name="x">The x of the touch, in points.</param>
    /// <param name="y">The y of the touch, in points.</param>
    /// <returns>The control, or null when no hit area holds the point, which the pass-through rule gives to the game.</returns>
    public PadElement? ElementAt(double x, double y) => Nearest(x, y, null);

    /// <summary>Like <see cref="ElementAt(double, double)"/>, but only among controls of one kind.</summary>
    /// <param name="x">The x of the touch, in points.</param>
    /// <param name="y">The y of the touch, in points.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The control, or null.</returns>
    public PadElement? ElementAt(double x, double y, PadElementKind kind) => Nearest(x, y, kind);

    private static PadRect Around(double centerX, double centerY, double width, double height) =>
        new(centerX - (width / 2), centerY - (height / 2), width, height);

    private PadElement? Nearest(double x, double y, PadElementKind? kind)
    {
        PadElement? best = null;
        var bestDistance = double.MaxValue;
        foreach (var place in _elements)
        {
            if ((kind is { } only && place.Element.Kind != only) || !place.Hit.Contains(x, y))
            {
                continue;
            }

            var center = place.Center;
            var scaledX = (x - center.X) / Math.Max(place.Drawn.Width, 1);
            var scaledY = (y - center.Y) / Math.Max(place.Drawn.Height, 1);
            var distance = (scaledX * scaledX) + (scaledY * scaledY);
            if (distance < bestDistance)
            {
                best = place.Element;
                bestDistance = distance;
            }
        }

        return best;
    }
}
