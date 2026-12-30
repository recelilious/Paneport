// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>What stands on a control, in the language of the app.</summary>
/// <param name="Sign">The sign.</param>
/// <param name="Word">
/// The word, or an empty text. On a d-pad, what stands on its arms, up, right, down and left, where they have no arrows.
/// </param>
/// <param name="Second">
/// A smaller word below it, which says what the control sends where the first does not, or an empty text.
/// </param>
public readonly record struct ControlLook(ControlSign Sign, string Word, string Second = "")
{
    /// <summary>Says what stands on a control.</summary>
    /// <param name="control">The control.</param>
    /// <param name="preset">Its preset, which holds the macros.</param>
    /// <returns>What stands on it.</returns>
    public static ControlLook Of(PresetControl control, ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(preset);
        var (face, action, label) = (control.Face, control.Action, control.Label);
        var sendsItsOwn = action == face.OwnAction();
        if (face is ControlFace.DPad or ControlFace.Wheel)
        {
            return new ControlLook(ControlSign.None, face == ControlFace.DPad ? OnTheArms(action) : string.Empty);
        }

        if (face.IsStick())
        {
            return new ControlLook(ControlSign.None, label ?? (sendsItsOwn ? string.Empty : NameOf(action, preset)));
        }

        if (face.IsPad())
        {
            var sign = label is not null ? ControlSign.None
                : face == ControlFace.View ? ControlSign.View
                : face == ControlFace.Menu ? ControlSign.Menu
                : ControlSign.None;
            return new ControlLook(
                sign,
                label ?? (sign == ControlSign.None ? NameOf((PadPart)face) : string.Empty),
                sendsItsOwn ? string.Empty : NameOf(action, preset));
        }

        // An arrow key has the same sign, so this one says below it where it is.
        if (action.Kind == ControlActionKind.Pad && ArrowOf((PadPart)action.Value) is { } arrow)
        {
            return new ControlLook(
                ControlSign.None, label ?? arrow, label is null ? ControlPresetTexts.DPad : NameOf(action, preset));
        }

        // Beside keys, a part of the gamepad says that it is one.
        var name = action.Kind == ControlActionKind.Pad
            ? ControlPresetTexts.OfTheGamepad(NameOf(action, preset))
            : NameOf(action, preset);
        return SignOf(action) switch
        {
            ControlSign.None => label is null
                ? new ControlLook(ControlSign.None, name)
                : new ControlLook(ControlSign.None, label, name),

            // These two say no more than that there is a mouse, or a macro.
            (ControlSign.Mouse or ControlSign.Macro) and var sign => new ControlLook(sign, label ?? name),
            var sign => new ControlLook(sign, label ?? string.Empty),
        };
    }

    /// <summary>Names what a control sends.</summary>
    /// <param name="control">The control.</param>
    /// <param name="preset">Its preset, which holds the macros.</param>
    /// <returns>The name, in the language of the app.</returns>
    public static string Sends(PresetControl control, ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(preset);
        var name = NameOf(control.Action, preset);

        // As on the control itself: beside keys, a part of the gamepad says that it is one.
        return !control.Face.IsPad() && control.Action.Kind == ControlActionKind.Pad
            ? ControlPresetTexts.OfTheGamepad(name)
            : name;
    }

    // As a step of a macro sends it, which is on no control.
    internal static string Sends(ControlAction action, ControlPreset preset) =>
        preset.Kind != ControlPresetKind.Gamepad && action.Kind == ControlActionKind.Pad
            ? ControlPresetTexts.OfTheGamepad(NameOf(action, preset))
            : NameOf(action, preset);

    // What a step of a macro does, as it stands in a row of steps.
    internal static string Say(MacroStep step, ControlPreset preset) => step.Kind switch
    {
        MacroStepKind.Down => ControlPresetTexts.HoldDown(Sends(step.Action, preset)),
        MacroStepKind.Up => ControlPresetTexts.LetGo(Sends(step.Action, preset)),
        MacroStepKind.Wait => ControlPresetTexts.Pause(step.Milliseconds),
        _ => Sends(step.Action, preset),
    };

    private static ControlSign SignOf(ControlAction action) => action.Kind switch
    {
        ControlActionKind.Macro => ControlSign.Macro,
        ControlActionKind.App when (AppControl)action.Value == AppControl.Keyboard => ControlSign.Keyboard,
        ControlActionKind.Mouse => (MousePart)action.Value switch
        {
            MousePart.Left => ControlSign.LeftButton,
            MousePart.Right => ControlSign.RightButton,
            MousePart.Middle => ControlSign.MiddleButton,
            _ => ControlSign.Mouse,
        },
        _ => ControlSign.None,
    };

    private static string OnTheArms(ControlAction action) =>
        action == ControlAction.Directions(DirectionKeys.Digits) ? "1234"
        : action == ControlAction.Directions(DirectionKeys.Wasd) ? "WDSA"
        : string.Empty;

    private static string NameOf(ControlAction action, ControlPreset preset) => action.Kind switch
    {
        ControlActionKind.Pad => NameOf((PadPart)action.Value),
        ControlActionKind.Key => WordOfKey(action.Value),
        ControlActionKind.Mouse => ControlPresetTexts.OfTheMouse((MousePart)action.Value),
        ControlActionKind.DirectionKeys => (DirectionKeys)action.Value switch
        {
            DirectionKeys.Wasd => "WASD",
            DirectionKeys.Digits => "1234",
            _ => "↑↓←→",
        },
        ControlActionKind.App => ControlPresetTexts.OfTheApp((AppControl)action.Value),
        ControlActionKind.Macro when (uint)action.Value < (uint)preset.Macros.Count => preset.Macros[action.Value].Name,
        _ => ControlPresetTexts.Nothing,
    };

    private static string? ArrowOf(PadPart part) => part switch
    {
        PadPart.DPadUp => "↑",
        PadPart.DPadDown => "↓",
        PadPart.DPadLeft => "←",
        PadPart.DPadRight => "→",
        _ => null,
    };

    private static string NameOf(PadPart part) => part switch
    {
        PadPart.LeftShoulder => "LB",
        PadPart.RightShoulder => "RB",
        PadPart.LeftTrigger => "LT",
        PadPart.RightTrigger => "RT",
        PadPart.LeftThumb => "L3",
        PadPart.RightThumb => "R3",
        PadPart.LeftStick => "LS",
        PadPart.RightStick => "RS",
        PadPart.DPad => ControlPresetTexts.DPad,
        _ when ArrowOf(part) is { } arrow => $"{ControlPresetTexts.DPad} {arrow}",

        // A, B, X, Y, View and Menu.
        _ => part.ToString(),
    };

    // As short as on a keyboard, whose two Shift keys say the same.
    internal static string WordOfKey(int usage) => usage switch
    {
        0x29 => "Esc",
        0x2a => "⌫",
        0x2c => ControlPresetTexts.Space,
        >= 0x2d and <= 0x38 => @"-=[]\#;'`,./"[usage - 0x2d].ToString(),
        0x39 => "Caps",
        0x46 => "PrtSc",
        0x47 => "ScrLk",
        0x49 => "Ins",
        0x4b => "PgUp",
        0x4c => "Del",
        0x4e => "PgDn",
        0x4f => "→",
        0x50 => "←",
        0x51 => "↓",
        0x52 => "↑",
        0x53 => "Num",
        >= 0x54 and <= 0x63 => "Num " + "/*-+↵1234567890."[usage - 0x54],
        0x64 => @"\",
        0x65 => "☰",
        0xe0 or 0xe4 => "Ctrl",
        0xe1 or 0xe5 => "Shift",
        0xe2 or 0xe6 => "Alt",
        0xe3 or 0xe7 => "Win",
        _ => InputNames.OfKey((uint)usage) ?? ControlPresetTexts.Nothing,
    };
}
