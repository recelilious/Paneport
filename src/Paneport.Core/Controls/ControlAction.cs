// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>What a control or a step of a macro does.</summary>
/// <param name="Kind">The sort.</param>
/// <param name="Value">
/// Which one of that sort: a <see cref="PadPart"/>, a <see cref="MousePart"/>, a <see cref="DirectionKeys"/> or an
/// <see cref="AppControl"/> as a number, the usage of a key, or the place of a macro.
/// </param>
public readonly record struct ControlAction(ControlActionKind Kind, int Value)
{
    /// <summary>Gets the action that does nothing.</summary>
    public static ControlAction None => default;

    /// <summary>A part of the gamepad.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The action.</returns>
    public static ControlAction Pad(PadPart part) => new(ControlActionKind.Pad, (int)part);

    /// <summary>A key of the keyboard.</summary>
    /// <param name="usage">Its usage on the HID page 7.</param>
    /// <returns>The action.</returns>
    public static ControlAction Key(int usage) => new(ControlActionKind.Key, usage);

    /// <summary>A part of the mouse.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The action.</returns>
    public static ControlAction Mouse(MousePart part) => new(ControlActionKind.Mouse, (int)part);

    /// <summary>Four keys, one for each direction.</summary>
    /// <param name="keys">The keys.</param>
    /// <returns>The action.</returns>
    public static ControlAction Directions(DirectionKeys keys) => new(ControlActionKind.DirectionKeys, (int)keys);

    /// <summary>Something of the app itself.</summary>
    /// <param name="control">What it is.</param>
    /// <returns>The action.</returns>
    public static ControlAction App(AppControl control) => new(ControlActionKind.App, (int)control);

    /// <summary>A macro of the same preset.</summary>
    /// <param name="index">Its place in the list, from 0.</param>
    /// <returns>The action.</returns>
    public static ControlAction Macro(int index) => new(ControlActionKind.Macro, index);

    // What a finger has to do for it, or null for the action that does nothing.
    internal ControlGesture? Gesture => Kind switch
    {
        ControlActionKind.None => null,
        ControlActionKind.DirectionKeys => ControlGesture.Direction,
        ControlActionKind.Pad when (PadPart)Value is PadPart.DPad or PadPart.LeftStick or PadPart.RightStick =>
            ControlGesture.Direction,
        ControlActionKind.Mouse when (MousePart)Value is MousePart.Move => ControlGesture.Direction,
        ControlActionKind.Mouse when (MousePart)Value is MousePart.Wheel => ControlGesture.Turn,
        _ => ControlGesture.Press,
    };

    // Whether the title sees it go down and up, so that it can be locked, repeated or a step of a macro.
    internal bool CanBeHeld =>
        Kind is ControlActionKind.Pad or ControlActionKind.Key or ControlActionKind.Mouse
        && Gesture == ControlGesture.Press;

    // Whether there is such a thing. A macro is looked up in its preset.
    internal bool IsKnown => Kind switch
    {
        ControlActionKind.None => Value == 0,
        ControlActionKind.Pad => Enum.IsDefined((PadPart)Value),
        ControlActionKind.Key => Value >= 0 && InputNames.OfKey((uint)Value) is not null,
        ControlActionKind.Mouse => Enum.IsDefined((MousePart)Value),
        ControlActionKind.DirectionKeys => Enum.IsDefined((DirectionKeys)Value),
        ControlActionKind.App => Enum.IsDefined((AppControl)Value),
        ControlActionKind.Macro => Value >= 0,
        _ => false,
    };
}
