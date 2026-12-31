// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

// What a preset makes of each part of a real controller (docs/design/control-presets.md). A part is named by the face
// of the same name, up to the right stick. Its digital inputs are the buttons of PadButtons and one bit for each
// trigger above them.
internal sealed class ControllerParts
{
    public const uint LeftTriggerBit = 1u << 16;
    public const uint RightTriggerBit = 1u << 17;
    public const int Count = (int)ControlFace.RightStick + 1;

    // Where a trigger counts as pressed, and below which as let go: 50 and 40 percent of its way.
    private const int TriggerPressed = 128;
    private const int TriggerLetGo = 102;

    private readonly PresetControl?[] _controls = new PresetControl?[Count];

    public ControllerParts(ControlPreset? preset)
    {
        Preset = preset;
        for (var part = 0; part < Count; part++)
        {
            var face = (ControlFace)part;
            _controls[part] = preset?.Controls.FirstOrDefault(control => control.Face == face);
            if (IsPlain(face))
            {
                Plain |= BitsOf(face);
            }
        }

        // A player who took every part of the gamepad off the screen has said nothing about a real one.
        SendsGamepad = preset is null || preset.SendsGamepad || _controls.All(control => control is null);
    }

    public ControlPreset? Preset { get; }

    public bool SendsGamepad { get; }

    // The digital inputs that go through as they are.
    public uint Plain { get; }

    public static uint BitsOf(ControlFace face) => face switch
    {
        ControlFace.A => (uint)PadButtons.A,
        ControlFace.B => (uint)PadButtons.B,
        ControlFace.X => (uint)PadButtons.X,
        ControlFace.Y => (uint)PadButtons.Y,
        ControlFace.LeftShoulder => (uint)PadButtons.LeftShoulder,
        ControlFace.RightShoulder => (uint)PadButtons.RightShoulder,
        ControlFace.LeftTrigger => LeftTriggerBit,
        ControlFace.RightTrigger => RightTriggerBit,
        ControlFace.LeftThumb => (uint)PadButtons.LeftThumb,
        ControlFace.RightThumb => (uint)PadButtons.RightThumb,
        ControlFace.View => (uint)PadButtons.View,
        ControlFace.Menu => (uint)PadButtons.Menu,
        ControlFace.DPad => (uint)(PadButtons.DPadUp | PadButtons.DPadDown | PadButtons.DPadLeft | PadButtons.DPadRight),
        _ => 0,
    };

    // The digital inputs of a state. A trigger that was down stays so until it is well let go.
    public static uint Pressed(PadState state, uint before)
    {
        var pressed = (uint)state.Buttons;
        pressed |= state.LeftTrigger >= ((before & LeftTriggerBit) != 0 ? TriggerLetGo : TriggerPressed)
            ? LeftTriggerBit : 0;
        pressed |= state.RightTrigger >= ((before & RightTriggerBit) != 0 ? TriggerLetGo : TriggerPressed)
            ? RightTriggerBit : 0;
        return pressed;
    }

    // Null where the preset has no control with that face.
    public PresetControl? Of(ControlFace face) => _controls[(int)face];

    // Whether the part does its own, held for as long as it is: what has no control does so too.
    public bool IsPlain(ControlFace face) =>
        Of(face) is not { } control
        || (control.Action == face.OwnAction()
            && (face.IsStick() || face == ControlFace.DPad || control.Press == PressMode.Hold));

    // The digital inputs of the parts that do something else in the other preset.
    public uint ChangedFrom(ControllerParts other)
    {
        var changed = 0u;
        for (var part = 0; part < Count; part++)
        {
            var face = (ControlFace)part;
            var (one, two) = (Of(face), other.Of(face));
            if ((one?.Action ?? face.OwnAction()) != (two?.Action ?? face.OwnAction())
                || (one?.Press ?? PressMode.Hold) != (two?.Press ?? PressMode.Hold)
                || !IsPlain(face))
            {
                changed |= BitsOf(face);
            }
        }

        return changed;
    }

    // A stick as the title gets it from a part that does its own. A straight curve without a dead zone changes
    // nothing, not even a push into a corner, which goes further than all the way.
    public (short X, short Y) Shape(ControlFace face, short x, short y)
    {
        if (Of(face) is null || Preset is null)
        {
            return (x, y);
        }

        var feel = FeelOf(face);
        if (feel.Curve == StickCurve.Line && feel.DeadZone == StickDeadZone.None)
        {
            return (x, y);
        }

        var push = StickPush.Within(x / (double)short.MaxValue, y / (double)short.MaxValue);
        var (across, up) = StickPush.Sent(push.X, push.Y, push.Length, feel.AnswerTo(push.Length));
        return (PadMapping.ToAxis((float)across), PadMapping.ToAxis((float)up));
    }

    public StickFeel FeelOf(ControlFace face) =>
        face == ControlFace.RightStick ? Preset!.RightStick : Preset!.LeftStick;
}
