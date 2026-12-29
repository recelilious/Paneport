// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// What a control's face says about it.
internal static class ControlFaces
{
    public static bool BelongsTo(this ControlFace face, ControlPresetKind kind) =>
        face == ControlFace.Blank || face.IsPad() == (kind == ControlPresetKind.Gamepad);

    // What a control with this face sends until the user changes it, or nothing.
    public static ControlAction OwnAction(this ControlFace face) =>
        face.IsPad() ? ControlAction.Pad((PadPart)face) : ControlAction.None;

    public static bool IsStick(this ControlFace face) =>
        face is ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick;

    public static ControlGesture Gesture(this ControlFace face) => face switch
    {
        ControlFace.Wheel => ControlGesture.Turn,
        ControlFace.DPad => ControlGesture.Direction,
        _ => face.IsStick() ? ControlGesture.Direction : ControlGesture.Press,
    };

    private static bool IsPad(this ControlFace face) => face <= ControlFace.RightStick;
}
