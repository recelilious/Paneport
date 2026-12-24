// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Paneport.Core.Input;
using Paneport.Core.Texts;

namespace Paneport.UI.Input;

/// <summary>
/// One control of the on-screen gamepad. The control is as large as the control's hit area and
/// draws the smaller shape in its middle, so that a touch in the hit area but beside the shape is
/// still the overlay's. It draws itself with no image files, and again only when it is told that
/// what it shows has changed (docs/design/input.md section 8). It takes no input of its own: the
/// gamepad that holds it does.
/// </summary>
internal sealed class PadElementView : Control
{
    private static readonly Typeface s_bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    private PadElementFrame _place;
    private PadElementState _state;
    private PadPalette _palette = PadPalette.Plain;

    /// <summary>Creates the view of a control.</summary>
    /// <param name="element">The control.</param>
    public PadElementView(PadElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Element = element;
        IsHitTestVisible = true;

        // It draws its label itself, so a screen reader has no text to find.
        AutomationProperties.SetName(this, SpokenName(element));
    }

    // The layout names its controls in English; the two languages of the standard ones are in the table.
    private static string SpokenName(PadElement element) => element.Id switch
    {
        "left-stick" => InputCheckTexts.PadLeftStick,
        "dpad" => InputCheckTexts.PadDirectionalPad,
        "right-stick" => InputCheckTexts.PadRightStick,
        "a" => InputCheckTexts.PadButtonA,
        "b" => InputCheckTexts.PadButtonB,
        "x" => InputCheckTexts.PadButtonX,
        "y" => InputCheckTexts.PadButtonY,
        "lt" => InputCheckTexts.PadLeftTrigger,
        "lb" => InputCheckTexts.PadLeftBumper,
        "rb" => InputCheckTexts.PadRightBumper,
        "rt" => InputCheckTexts.PadRightTrigger,
        "view" => InputCheckTexts.PadViewButton,
        "menu" => InputCheckTexts.PadMenuButton,
        "l3" => InputCheckTexts.PadLeftStickButton,
        "r3" => InputCheckTexts.PadRightStickButton,
        _ => element.Name,
    };

    /// <summary>Gets the control that the view shows.</summary>
    public PadElement Element { get; }

    /// <summary>Gets what the view shows.</summary>
    public PadElementState State => _state;

    /// <summary>Tells the view where its control lies, which draws it again.</summary>
    /// <param name="place">The control's place on the screen.</param>
    public void Place(PadElementFrame place)
    {
        _place = place;
        InvalidateVisual();
    }

    /// <summary>Takes what the control shows now. Nothing is drawn again when it is the same.</summary>
    /// <param name="state">The state.</param>
    public void Show(PadElementState state)
    {
        if (state == _state)
        {
            return;
        }

        _state = state;
        InvalidateVisual();
    }

    /// <summary>Takes the colors to draw with.</summary>
    /// <param name="palette">The palette.</param>
    public void Paint(PadPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        _palette = palette;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The whole hit area takes touches, even where nothing is drawn: a transparent fill is
        // what the compositor's hit test finds.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var width = _place.Drawn.Width;
        var height = _place.Drawn.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var shape = new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
        switch (Element.Kind)
        {
            case PadElementKind.Stick:
                DrawStick(context, shape);
                break;
            case PadElementKind.DPad:
                DrawDPad(context, shape);
                break;
            case PadElementKind.Trigger:
                DrawPill(context, shape);
                break;
            default:
                if ((Element.Buttons & (PadButtons.LeftShoulder | PadButtons.RightShoulder)) != 0)
                {
                    DrawPill(context, shape);
                }
                else
                {
                    DrawRound(context, shape);
                }

                break;
        }
    }

    // A plain control has a peer that screen readers pass over, so its name would never be read.
    /// <inheritdoc/>
    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer(this);

    private static Point Middle(Rect rect) => new(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));

    private static StreamGeometry Triangle(Point tip, Point baseA, Point baseB)
    {
        var geometry = new StreamGeometry();
        using var figure = geometry.Open();
        figure.BeginFigure(tip, true);
        figure.LineTo(baseA);
        figure.LineTo(baseB);
        figure.EndFigure(true);
        return geometry;
    }

    private void DrawBase(DrawingContext context, Rect shape, IBrush fill, bool pressed, bool ellipse)
    {
        var outline = pressed ? _palette.PressedOutline : _palette.Outline;
        if (ellipse)
        {
            var center = Middle(shape);
            context.DrawEllipse(null, _palette.Halo, center, shape.Width / 2, shape.Height / 2);
            context.DrawEllipse(fill, outline, center, shape.Width / 2, shape.Height / 2);
        }
        else
        {
            var radius = shape.Height * 0.3;
            context.DrawRectangle(null, _palette.Halo, shape, radius, radius);
            context.DrawRectangle(fill, outline, shape, radius, radius);
        }
    }

    private static void DrawText(DrawingContext context, Rect shape, string text, double size, IBrush brush)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, s_bold, size, brush);
        var middle = Middle(shape);
        context.DrawText(formatted, new Point(middle.X - (formatted.Width / 2), middle.Y - (formatted.Height / 2)));
    }

    // A face button, L3 or R3, View or Menu: a circle with a letter or a glyph.
    private void DrawRound(DrawingContext context, Rect shape)
    {
        var pressed = _state.Pressed;
        var face = Element.Kind == PadElementKind.FaceButton;
        var fill = pressed ? (face ? _palette.PressedFillOf(Element.Buttons) : _palette.PressedFill) : _palette.Fill;
        DrawBase(context, shape, fill, pressed, ellipse: true);
        var ink = pressed ? _palette.PressedGlyph : (face ? _palette.LetterOf(Element.Buttons) : _palette.Glyph);
        var diameter = Math.Min(shape.Width, shape.Height);
        switch (Element.Buttons)
        {
            case PadButtons.View:
                DrawViewGlyph(context, shape, ink);
                break;
            case PadButtons.Menu:
                DrawMenuGlyph(context, shape, ink);
                break;
            default:
                DrawText(context, shape, Element.Label, diameter * (face ? 0.46 : 0.34), ink);
                break;
        }
    }

    // A bumper or a trigger: a rounded bar with its name.
    private void DrawPill(DrawingContext context, Rect shape)
    {
        var pressed = _state.Pressed;
        var fill = pressed ? _palette.PressedFill : _state.Fill > 0 ? PartlyFilled(_state.Fill) : _palette.Fill;
        DrawBase(context, shape, fill, pressed, ellipse: false);
        DrawText(context, shape, Element.Label, shape.Height * 0.44, pressed ? _palette.PressedGlyph : _palette.Glyph);
    }

    // A real trigger that is partly down fills from its left end, with a sharp edge.
    private ImmutableLinearGradientBrush PartlyFilled(double part) => new(
        [
            new ImmutableGradientStop(part, _palette.Knob.Color),
            new ImmutableGradientStop(part, _palette.Fill.Color),
        ],
        startPoint: new RelativePoint(0, 0.5, RelativeUnit.Relative),
        endPoint: new RelativePoint(1, 0.5, RelativeUnit.Relative));

    // Two overlapping squares, as the View button is usually drawn.
    private static void DrawViewGlyph(DrawingContext context, Rect shape, IBrush ink)
    {
        var diameter = Math.Min(shape.Width, shape.Height);
        var middle = Middle(shape);
        var side = diameter * 0.28;
        var shift = diameter * 0.09;
        var pen = new Pen(ink, Math.Max(1.5, diameter * 0.06), null, PenLineCap.Round, PenLineJoin.Round);
        context.DrawRectangle(null, pen, new Rect(middle.X - (side / 2) - shift, middle.Y - (side / 2) - shift, side, side));
        context.DrawRectangle(null, pen, new Rect(middle.X - (side / 2) + shift, middle.Y - (side / 2) + shift, side, side));
    }

    // Three lines, as the Menu button is usually drawn.
    private static void DrawMenuGlyph(DrawingContext context, Rect shape, IBrush ink)
    {
        var diameter = Math.Min(shape.Width, shape.Height);
        var middle = Middle(shape);
        var half = diameter * 0.2;
        var gap = diameter * 0.14;
        var pen = new Pen(ink, Math.Max(1.5, diameter * 0.07), null, PenLineCap.Round, PenLineJoin.Round);
        for (var line = -1; line <= 1; line++)
        {
            var y = middle.Y + (line * gap);
            context.DrawLine(pen, new Point(middle.X - half, y), new Point(middle.X + half, y));
        }
    }

    private void DrawStick(DrawingContext context, Rect shape)
    {
        var pressed = _state.Pressed;
        DrawBase(context, shape, pressed ? _palette.StickPressedFill : _palette.Fill, pressed, ellipse: true);
        var radius = Math.Min(shape.Width, shape.Height) / 2;
        var knob = radius * 0.42;
        var middle = Middle(shape);

        // The knob stays inside the ring: its center goes as far as the ring minus the knob.
        var reach = radius - knob - (radius * 0.12);
        var center = new Point(
            middle.X + (_state.DeflectionX * reach),
            middle.Y - (_state.DeflectionY * reach));
        var outline = pressed ? _palette.PressedOutline : _palette.Outline;
        context.DrawEllipse(pressed ? _palette.PressedFill : _palette.Knob, outline, center, knob, knob);
    }

    private void DrawDPad(DrawingContext context, Rect shape)
    {
        var size = Math.Min(shape.Width, shape.Height);
        var arm = size * 0.36;
        var middle = Middle(shape);
        var left = middle.X - (size / 2);
        var top = middle.Y - (size / 2);
        var plus = new StreamGeometry();
        using (var figure = plus.Open())
        {
            var a = middle.X - (arm / 2);
            var b = middle.X + (arm / 2);
            var c = middle.Y - (arm / 2);
            var d = middle.Y + (arm / 2);
            figure.BeginFigure(new Point(a, top), true);
            figure.LineTo(new Point(b, top));
            figure.LineTo(new Point(b, c));
            figure.LineTo(new Point(left + size, c));
            figure.LineTo(new Point(left + size, d));
            figure.LineTo(new Point(b, d));
            figure.LineTo(new Point(b, top + size));
            figure.LineTo(new Point(a, top + size));
            figure.LineTo(new Point(a, d));
            figure.LineTo(new Point(left, d));
            figure.LineTo(new Point(left, c));
            figure.LineTo(new Point(a, c));
            figure.EndFigure(true);
        }

        context.DrawGeometry(null, _palette.Halo, plus);
        context.DrawGeometry(_palette.Fill, null, plus);
        var held = _state.Buttons;
        // The lit part of an arm stops at the center square, which stays dark.
        var length = (size / 2) - (arm / 2);
        var tip = size * 0.07;
        var spread = arm * 0.22;
        var inset = size * 0.12;
        DrawArm(context, held, PadButtons.DPadUp, new Rect(middle.X - (arm / 2), top, arm, length), Triangle(new Point(middle.X, top + inset), new Point(middle.X - spread, top + inset + (tip * 2)), new Point(middle.X + spread, top + inset + (tip * 2))));
        DrawArm(context, held, PadButtons.DPadDown, new Rect(middle.X - (arm / 2), middle.Y + (arm / 2), arm, length), Triangle(new Point(middle.X, top + size - inset), new Point(middle.X - spread, top + size - inset - (tip * 2)), new Point(middle.X + spread, top + size - inset - (tip * 2))));
        DrawArm(context, held, PadButtons.DPadLeft, new Rect(left, middle.Y - (arm / 2), length, arm), Triangle(new Point(left + inset, middle.Y), new Point(left + inset + (tip * 2), middle.Y - spread), new Point(left + inset + (tip * 2), middle.Y + spread)));
        DrawArm(context, held, PadButtons.DPadRight, new Rect(middle.X + (arm / 2), middle.Y - (arm / 2), length, arm), Triangle(new Point(left + size - inset, middle.Y), new Point(left + size - inset - (tip * 2), middle.Y - spread), new Point(left + size - inset - (tip * 2), middle.Y + spread)));
        context.DrawGeometry(null, _state.Pressed ? _palette.PressedOutline : _palette.Outline, plus);
    }

    private void DrawArm(DrawingContext context, PadButtons held, PadButtons direction, Rect arm, StreamGeometry marker)
    {
        var down = (held & direction) != 0;
        if (down)
        {
            context.DrawRectangle(_palette.PressedFill, null, arm);
        }

        context.DrawGeometry(down ? _palette.PressedGlyph : _palette.Glyph, null, marker);
    }
}
