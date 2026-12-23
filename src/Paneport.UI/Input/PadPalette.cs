// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Media;
using Avalonia.Media.Immutable;
using Paneport.Core.Input;

namespace Paneport.UI.Input;

/// <summary>
/// The colors and line widths of the on-screen gamepad (docs/design/input.md section 8). Every
/// control is a translucent dark fill with a light outline and a dark halo around it, so that it
/// stays visible on dark and on bright pictures, and a lighter fill while a finger holds it.
/// </summary>
public sealed class PadPalette
{
    /// <summary>The width of the light outline, in points.</summary>
    public const double OutlineWidth = 1.5;

    /// <summary>The width of the dark halo, which is centered on the outline, in points.</summary>
    public const double HaloWidth = 3.5;

    private readonly IBrush? _faceA;
    private readonly IBrush? _faceB;
    private readonly IBrush? _faceX;
    private readonly IBrush? _faceY;

    private PadPalette(bool colored)
    {
        if (colored)
        {
            _faceA = Brush(0xE0, 0x5B, 0xD6, 0x6C);
            _faceB = Brush(0xE0, 0xF2, 0x5C, 0x5C);
            _faceX = Brush(0xE0, 0x5C, 0xA8, 0xFF);
            _faceY = Brush(0xE0, 0xFF, 0xD2, 0x4D);
        }

        Fill = Brush(0x99, 0x10, 0x10, 0x16);
        PressedFill = Brush(0xC8, 0xF2, 0xF2, 0xF2);
        Knob = Brush(0x66, 0xFF, 0xFF, 0xFF);
        StickPressedFill = Brush(0x8C, 0x5A, 0x5A, 0x66);
        Glyph = Brush(0xF0, 0xFF, 0xFF, 0xFF);
        PressedGlyph = Brush(0xF2, 0x10, 0x10, 0x16);
        Outline = new ImmutablePen(Brush(0xE0, 0xFF, 0xFF, 0xFF), OutlineWidth, null, PenLineCap.Round, PenLineJoin.Round);
        PressedOutline = new ImmutablePen(Brush(0xFF, 0xFF, 0xFF, 0xFF), OutlineWidth, null, PenLineCap.Round, PenLineJoin.Round);
        Halo = new ImmutablePen(Brush(0x80, 0x00, 0x00, 0x00), HaloWidth, null, PenLineCap.Round, PenLineJoin.Round);
    }

    /// <summary>Gets the palette in which everything is monochrome. It is the default.</summary>
    public static PadPalette Plain { get; } = new(colored: false);

    /// <summary>Gets the palette in which the letters of the four face buttons are green, red, blue and yellow.</summary>
    public static PadPalette Colored { get; } = new(colored: true);

    /// <summary>Gets the fill of a control that nothing holds.</summary>
    public ImmutableSolidColorBrush Fill { get; }

    /// <summary>Gets the fill of a control that a finger holds.</summary>
    public IBrush PressedFill { get; }

    /// <summary>Gets the fill of a stick's knob.</summary>
    public ImmutableSolidColorBrush Knob { get; }

    /// <summary>Gets the fill of a stick's ring while a finger holds it.</summary>
    public IBrush StickPressedFill { get; }

    /// <summary>Gets the color of letters and glyphs on <see cref="Fill"/>.</summary>
    public IBrush Glyph { get; }

    /// <summary>Gets the color of letters and glyphs on <see cref="PressedFill"/>.</summary>
    public IBrush PressedGlyph { get; }

    /// <summary>Gets the light outline.</summary>
    public IPen Outline { get; }

    /// <summary>Gets the outline of a control that a finger holds.</summary>
    public IPen PressedOutline { get; }

    /// <summary>Gets the dark line behind the outline.</summary>
    public IPen Halo { get; }

    /// <summary>Gets the color of a face button's letter while nothing holds it.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The face color of the button in the colored palette, otherwise <see cref="Glyph"/>.</returns>
    public IBrush LetterOf(PadButtons button) => FaceColor(button) ?? Glyph;

    /// <summary>Gets the fill of a face button while a finger holds it.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The face color of the button in the colored palette, otherwise <see cref="PressedFill"/>.</returns>
    public IBrush PressedFillOf(PadButtons button) => FaceColor(button) ?? PressedFill;

    private static ImmutableSolidColorBrush Brush(byte alpha, byte red, byte green, byte blue) =>
        new(Color.FromArgb(alpha, red, green, blue));

    private IBrush? FaceColor(PadButtons button) => button switch
    {
        PadButtons.A => _faceA,
        PadButtons.B => _faceB,
        PadButtons.X => _faceX,
        PadButtons.Y => _faceY,
        _ => null,
    };
}
