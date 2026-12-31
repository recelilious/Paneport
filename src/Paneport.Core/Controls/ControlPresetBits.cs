// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// The bits of a preset in the forms of its text. The order, the widths and the numbers of the enumerations are part of
// a form: they stay as they are, and anything new needs a form of its own (ControlPresetCode).
internal static class ControlPresetBits
{
    // What makes a place to the left of its anchor a positive number.
    private const int Middle = 512;

    // The size of a control that the user left alone.
    private const int UsualSize = 100;

    private const int FirstMouse = 24;
    private const int FirstDirectionKeys = 36;
    private const int FirstApp = 44;
    private const int FirstMacro = 52;

    // The first form that has room for all of a preset. So a preset without anything new has the same text as before,
    // which an older app reads too.
    public static ControlPresetForm FormOf(ControlPreset preset) =>
        preset.Picture.Frame is null && preset.MenuButton == new PresetMenuButton()
            ? ControlPresetForm.First
            : ControlPresetForm.Second;

    public static byte[] Pack(ControlPreset preset)
    {
        var isSecond = FormOf(preset) == ControlPresetForm.Second;
        var bits = new BitWriter();
        bits.Write((int)preset.Kind, 1);
        bits.Write(preset.Name, 6);
        if (isSecond)
        {
            // Whether the preset is for a phone that is held upright, which this app has none of.
            bits.Write(false);
        }

        bits.Write(preset.Picture.IsBesideControls);
        if (isSecond)
        {
            PackFrame(bits, preset.Picture);
        }
        else
        {
            bits.Write(preset.Picture.Size, 7);
        }

        bits.Write((int)preset.Picture.Border, 3);
        bits.Write(preset.Size, 8);
        bits.Write(preset.Strength, 7);
        bits.Write((int)preset.Mouse.Movement, 2);
        bits.Write((int)preset.Mouse.Clicks, 2);
        bits.Write(preset.Mouse.LongPressClicksRight);
        bits.Write(preset.Mouse.PointerAboveFinger);
        bits.Write(preset.Mouse.Speed, 7);
        bits.Write(preset.Mouse.FastGoesFurther);
        bits.Write(preset.Mouse.WheelFollowsFinger);
        if (isSecond)
        {
            PackMenuButton(bits, preset.MenuButton);
        }

        PackStick(bits, preset.LeftStick);
        PackStick(bits, preset.RightStick);
        bits.Write(preset.Controls.Count, 6);
        foreach (var control in preset.Controls)
        {
            PackControl(bits, control);
        }

        bits.Write(preset.Macros.Count, 4);
        foreach (var macro in preset.Macros)
        {
            PackMacro(bits, macro);
        }

        return bits.ToArray();
    }

    // The preset, whose numbers still have to be checked, or null when the bits end too soon. One for a phone that is
    // held upright comes from a newer app, and what it says about places would mean something else here.
    public static (ControlPreset? Preset, bool IsNewer) Unpack(byte[] content, ControlPresetForm form)
    {
        var isSecond = form == ControlPresetForm.Second;
        var bits = new BitReader(content);
        var kind = (ControlPresetKind)bits.Read(1);
        var name = bits.ReadText(6);
        if (isSecond && bits.ReadFlag())
        {
            return (null, !bits.IsBroken);
        }

        var preset = new ControlPreset(name, kind)
        {
            Picture = isSecond ? UnpackPicture(bits) : new PresetPicture
            {
                IsBesideControls = bits.ReadFlag(),
                Size = bits.Read(7),
                Border = (PictureBorder)bits.Read(3),
            },
            Size = bits.Read(8),
            Strength = bits.Read(7),
            Mouse = new PresetMouse
            {
                Movement = (MouseMovement)bits.Read(2),
                Clicks = (MouseClicks)bits.Read(2),
                LongPressClicksRight = bits.ReadFlag(),
                PointerAboveFinger = bits.ReadFlag(),
                Speed = bits.Read(7),
                FastGoesFurther = bits.ReadFlag(),
                WheelFollowsFinger = bits.ReadFlag(),
            },
            MenuButton = isSecond ? UnpackMenuButton(bits) : new(),
            LeftStick = UnpackStick(bits),
            RightStick = UnpackStick(bits),
            Controls = UnpackList(bits, 6, UnpackControl),
            Macros = UnpackList(bits, 4, UnpackMacro),
        };
        return (bits.IsBroken ? null : preset, false);
    }

    private static void PackFrame(BitWriter bits, PresetPicture picture)
    {
        bits.Write(picture.Frame is not null);
        if (picture.Frame is not { } frame)
        {
            bits.Write(picture.Size, 7);
            return;
        }

        bits.Write((int)frame.Shape, 4);
        bits.Write(frame.Size, 7);
        bits.Write(frame.X, 10);
        bits.Write(frame.Y, 10);
    }

    private static PresetPicture UnpackPicture(BitReader bits)
    {
        var isBesideControls = bits.ReadFlag();
        var picture = bits.ReadFlag()
            ? new PresetPicture
            {
                Frame = new PictureFrame((PictureShape)bits.Read(4), bits.Read(7), bits.Read(10), bits.Read(10)),
            }
            : new PresetPicture { Size = bits.Read(7) };
        return picture with { IsBesideControls = isBesideControls, Border = (PictureBorder)bits.Read(3) };
    }

    private static void PackMenuButton(BitWriter bits, PresetMenuButton button)
    {
        bits.Write(button.Spot is not null);
        if (button.Spot is { } spot)
        {
            bits.Write((int)spot.Anchor, 3);
            bits.Write(spot.X + Middle, 10);
            bits.Write(spot.Y, 9);
        }

        bits.Write(button.Size, 8);
        bits.Write(button.Strength, 7);
    }

    private static PresetMenuButton UnpackMenuButton(BitReader bits) => new()
    {
        Spot = bits.ReadFlag() ? new ControlSpot((ControlAnchor)bits.Read(3), bits.Read(10) - Middle, bits.Read(9)) : null,
        Size = bits.Read(8),
        Strength = bits.Read(7),
    };

    private static void PackStick(BitWriter bits, StickFeel stick)
    {
        bits.Write(stick.FollowsFinger);
        bits.Write(stick.DoubleTapPresses);
        bits.Write(stick.Curve.X1, 7);
        bits.Write(stick.Curve.Y1, 7);
        bits.Write(stick.Curve.X2, 7);
        bits.Write(stick.Curve.Y2, 7);
        bits.Write(stick.DeadZone.Inner, 7);
        bits.Write(stick.DeadZone.Outer, 7);
        bits.Write(stick.DeadZone.Start, 7);
    }

    private static StickFeel UnpackStick(BitReader bits) => new()
    {
        FollowsFinger = bits.ReadFlag(),
        DoubleTapPresses = bits.ReadFlag(),
        Curve = new StickCurve(bits.Read(7), bits.Read(7), bits.Read(7), bits.Read(7)),
        DeadZone = new StickDeadZone(bits.Read(7), bits.Read(7), bits.Read(7)),
    };

    private static void PackControl(BitWriter bits, PresetControl control)
    {
        bits.Write((int)control.Face, 5);

        // Most buttons of a gamepad send what they are.
        var isOwn = control.Action == control.Face.OwnAction();
        bits.Write(isOwn);
        if (!isOwn)
        {
            PackAction(bits, control.Action);
        }

        bits.Write((int)control.Anchor, 3);
        bits.Write(control.X + Middle, 10);
        bits.Write(control.Y, 9);
        bits.Write(control.Size != UsualSize);
        if (control.Size != UsualSize)
        {
            bits.Write(control.Size, 8);
        }

        bits.Write(control.Strength is not null);
        if (control.Strength is { } strength)
        {
            bits.Write(strength, 7);
        }

        bits.Write(control.Label is not null);
        if (control.Label is { } label)
        {
            bits.Write(label, 4);
        }

        bits.Write((int)control.Press, 2);
        bits.Write(control.EdgeAction != ControlAction.None);
        if (control.EdgeAction != ControlAction.None)
        {
            PackAction(bits, control.EdgeAction);
        }
    }

    private static PresetControl UnpackControl(BitReader bits)
    {
        var face = (ControlFace)bits.Read(5);
        var action = bits.ReadFlag() ? face.OwnAction() : UnpackAction(bits);
        return new PresetControl(face, (ControlAnchor)bits.Read(3), bits.Read(10) - Middle, bits.Read(9), action)
        {
            Size = bits.ReadFlag() ? bits.Read(8) : UsualSize,
            Strength = bits.ReadFlag() ? bits.Read(7) : null,
            Label = bits.ReadFlag() ? bits.ReadText(4) : null,
            Press = (PressMode)bits.Read(2),
            EdgeAction = bits.ReadFlag() ? UnpackAction(bits) : ControlAction.None,
        };
    }

    private static void PackMacro(BitWriter bits, ControlMacro macro)
    {
        bits.Write(macro.Name, 5);
        bits.Write((int)macro.Play, 2);
        bits.Write(macro.Steps.Count, 6);
        foreach (var step in macro.Steps)
        {
            bits.Write((int)step.Kind, 2);
            if (step.Kind == MacroStepKind.Wait)
            {
                bits.Write(step.Milliseconds, 13);
            }
            else
            {
                PackAction(bits, step.Action);
            }
        }
    }

    private static ControlMacro UnpackMacro(BitReader bits) =>
        new(bits.ReadText(5), (MacroPlay)bits.Read(2), UnpackList(bits, 6, UnpackStep));

    private static MacroStep UnpackStep(BitReader bits)
    {
        var kind = (MacroStepKind)bits.Read(2);
        return kind == MacroStepKind.Wait
            ? MacroStep.Wait(bits.Read(13))
            : new MacroStep(kind, UnpackAction(bits), 0);
    }

    // A key by its usage, and any other action by its place in one row, with room behind each sort for a later form.
    private static void PackAction(BitWriter bits, ControlAction action)
    {
        var isKey = action.Kind == ControlActionKind.Key;
        bits.Write(isKey);
        if (isKey)
        {
            bits.Write(action.Value, 8);
            return;
        }

        var first = action.Kind switch
        {
            ControlActionKind.Pad => 1,
            ControlActionKind.Mouse => FirstMouse,
            ControlActionKind.DirectionKeys => FirstDirectionKeys,
            ControlActionKind.App => FirstApp,
            ControlActionKind.Macro => FirstMacro,
            _ => 0,
        };
        bits.Write(first + action.Value, 6);
    }

    private static ControlAction UnpackAction(BitReader bits)
    {
        if (bits.ReadFlag())
        {
            return ControlAction.Key(bits.Read(8));
        }

        return bits.Read(6) switch
        {
            0 => ControlAction.None,
            >= FirstMacro and var place => ControlAction.Macro(place - FirstMacro),
            >= FirstApp and var place => new(ControlActionKind.App, place - FirstApp),
            >= FirstDirectionKeys and var place => new(ControlActionKind.DirectionKeys, place - FirstDirectionKeys),
            >= FirstMouse and var place => new(ControlActionKind.Mouse, place - FirstMouse),
            var place => new(ControlActionKind.Pad, place - 1),
        };
    }

    private static List<T> UnpackList<T>(BitReader bits, int widthOfCount, Func<BitReader, T> unpack)
    {
        var list = new List<T>();
        for (var left = bits.Read(widthOfCount); left > 0 && !bits.IsBroken; left--)
        {
            list.Add(unpack(bits));
        }

        return list;
    }
}
