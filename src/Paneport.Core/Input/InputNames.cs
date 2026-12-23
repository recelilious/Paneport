// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Input;

/// <summary>
/// The names of gamepad buttons, keys and mouse buttons on the pages that show input
/// (docs/design/input.md section 11).
/// </summary>
public static class InputNames
{
    /// <summary>The name of an empty set.</summary>
    public const string None = "none";

    private static readonly (PadButtons Button, string Name)[] s_buttons =
    [
        (PadButtons.DPadUp, "DPadUp"),
        (PadButtons.DPadDown, "DPadDown"),
        (PadButtons.DPadLeft, "DPadLeft"),
        (PadButtons.DPadRight, "DPadRight"),
        (PadButtons.Menu, "Menu"),
        (PadButtons.View, "View"),
        (PadButtons.LeftThumb, "L3"),
        (PadButtons.RightThumb, "R3"),
        (PadButtons.LeftShoulder, "LB"),
        (PadButtons.RightShoulder, "RB"),
        (PadButtons.A, "A"),
        (PadButtons.B, "B"),
        (PadButtons.X, "X"),
        (PadButtons.Y, "Y"),
    ];

    /// <summary>Names the pressed buttons of a gamepad, joined with plus signs.</summary>
    /// <param name="buttons">The buttons.</param>
    /// <returns>The names, with bits that name no button in hexadecimal, or <see cref="None"/>.</returns>
    public static string OfPadButtons(uint buttons)
    {
        var names = new List<string>();
        foreach (var (button, name) in s_buttons)
        {
            if ((buttons & (uint)button) != 0)
            {
                names.Add(name);
                buttons &= ~(uint)button;
            }
        }

        if (buttons != 0)
        {
            names.Add(string.Create(CultureInfo.InvariantCulture, $"0x{buttons:x}"));
        }

        return Joined(names);
    }

    /// <summary>Names keys, joined with plus signs.</summary>
    /// <param name="usages">The usages on the HID page 7.</param>
    /// <returns>The names, or <see cref="None"/>.</returns>
    public static string OfKeys(IEnumerable<uint> usages) =>
        Joined(usages.Select(usage => OfKey(usage) ?? string.Create(CultureInfo.InvariantCulture, $"usage {usage}")));

    /// <summary>Names mouse buttons, joined with plus signs.</summary>
    /// <param name="buttons">The buttons.</param>
    /// <returns>The names, or <see cref="None"/>.</returns>
    public static string OfMouseButtons(IEnumerable<uint> buttons) => Joined(buttons.Select(OfMouseButton));

    /// <summary>Names a key as a US keyboard has it, or as one of the two that only other keyboards have.</summary>
    /// <param name="usage">The usage on the HID page 7.</param>
    /// <returns>The name, or null for a key without one here.</returns>
    public static string? OfKey(uint usage) => usage switch
    {
        >= 4 and <= 29 => ((char)('A' + (int)usage - 4)).ToString(),
        >= 30 and <= 38 => ((char)('1' + (int)usage - 30)).ToString(),
        39 => "0",
        40 => "Enter",
        41 => "Escape",
        42 => "Backspace",
        43 => "Tab",
        44 => "Space",
        45 => "Minus",
        46 => "Equals",
        47 => "LeftBracket",
        48 => "RightBracket",
        49 => "Backslash",
        50 => "NonUSHash",
        51 => "Semicolon",
        52 => "Quote",
        53 => "Backquote",
        54 => "Comma",
        55 => "Period",
        56 => "Slash",
        57 => "CapsLock",
        >= 58 and <= 69 => string.Create(CultureInfo.InvariantCulture, $"F{usage - 57}"),
        70 => "PrintScreen",
        71 => "ScrollLock",
        72 => "Pause",
        73 => "Insert",
        74 => "Home",
        75 => "PageUp",
        76 => "Delete",
        77 => "End",
        78 => "PageDown",
        79 => "Right",
        80 => "Left",
        81 => "Down",
        82 => "Up",
        83 => "NumLock",
        84 => "NumpadSlash",
        85 => "NumpadAsterisk",
        86 => "NumpadMinus",
        87 => "NumpadPlus",
        88 => "NumpadEnter",
        >= 89 and <= 97 => string.Create(CultureInfo.InvariantCulture, $"Numpad{usage - 88}"),
        98 => "Numpad0",
        99 => "NumpadPeriod",
        100 => "NonUSBackslash",
        101 => "Application",
        224 => "LeftControl",
        225 => "LeftShift",
        226 => "LeftAlt",
        227 => "LeftWindows",
        228 => "RightControl",
        229 => "RightShift",
        230 => "RightAlt",
        231 => "RightWindows",
        _ => null,
    };

    /// <summary>Names a mouse button.</summary>
    /// <param name="button">The button, with the values of <see cref="MouseButton"/>.</param>
    /// <returns>The name.</returns>
    public static string OfMouseButton(uint button) => (MouseButton)button switch
    {
        MouseButton.Left => "left",
        MouseButton.Right => "right",
        MouseButton.Middle => "middle",
        MouseButton.Extra1 => "extra 1",
        MouseButton.Extra2 => "extra 2",
        _ => string.Create(CultureInfo.InvariantCulture, $"button {button}"),
    };

    private static string Joined(IEnumerable<string> names)
    {
        var text = string.Join('+', names);
        return text.Length == 0 ? None : text;
    }
}
