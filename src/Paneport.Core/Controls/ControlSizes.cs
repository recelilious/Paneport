// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// How large a control is at 100 percent, in points.
internal static class ControlSizes
{
    private const int Space = 0x2c;

    public static (double Width, double Height) Of(PresetControl control) => control.Face switch
    {
        ControlFace.A or ControlFace.B or ControlFace.X or ControlFace.Y => (52, 52),
        ControlFace.LeftShoulder or ControlFace.RightShoulder => (76, 40),
        ControlFace.LeftTrigger or ControlFace.RightTrigger => (76, 44),
        ControlFace.LeftThumb or ControlFace.RightThumb => (38, 38),
        ControlFace.View or ControlFace.Menu => (36, 36),
        ControlFace.DPad => (112, 112),
        ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick => (128, 128),
        ControlFace.MouseButton => (54, 54),
        ControlFace.Wheel => (42, 104),
        ControlFace.Blank => (54, 44),
        _ => control.Action == ControlAction.Key(Space) ? (104, 42) : (WidthOfKey(control.Action), 46),
    };

    // Keys with a longer word are wider, by their usage.
    private static double WidthOfKey(ControlAction action) => action.Kind != ControlActionKind.Key ? 46 : action.Value switch
    {
        0x28 => 62, // Enter
        0x29 => 54, // Escape
        0x2a => 84, // Backspace
        0x2b => 56, // Tab
        0x39 => 58, // Caps Lock
        0xe0 or 0xe4 => 62, // Ctrl
        0xe1 or 0xe5 => 62, // Shift
        0xe2 or 0xe6 => 56, // Alt
        _ => 46,
    };
}
