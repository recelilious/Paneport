// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Tests.Controls;

// Presets for the tests, with invented names.
internal static class TestPresets
{
    private const string Wide = "一二三四五六七八九十一二三四五六七八九十";

    // A small preset that breaks no limit, from which a test departs.
    public static ControlPreset Orchard { get; } = new("Orchard", ControlPresetKind.Gamepad)
    {
        Controls =
        [
            new(ControlFace.A, ControlAnchor.BottomRight, 84, 72, ControlAction.Pad(PadPart.A)),
            new(ControlFace.LeftStick, ControlAnchor.BottomLeft, 82, 112, ControlAction.Pad(PadPart.LeftStick)),
        ],
    };

    // A preset with these controls, whose sticks give what is pushed.
    public static ControlPreset With(params PresetControl[] controls) => new("Copper Orchard", ControlPresetKind.Gamepad)
    {
        Controls = controls,
        LeftStick = new() { DeadZone = StickDeadZone.None },
        RightStick = new() { DeadZone = StickDeadZone.None },
    };

    // A control over the middle of the lower edge, or beside it.
    public static PresetControl Control(ControlFace face, ControlAction action, int x = 0) =>
        new(face, ControlAnchor.BottomMiddle, x, 150, action);

    // The preset with the longest text: every list full, every member set and every word as long as it may be.
    public static ControlPreset Largest { get; } = new(Wide, ControlPresetKind.KeyboardMouse)
    {
        Picture = new() { Frame = new(PictureShape.ScreenTurned, 100, 1000, 1000) },
        MenuButton = new() { Spot = new(ControlAnchor.TopMiddle, 511, 511), Size = 150, Strength = 99 },
        Controls = [.. Enumerable.Repeat(
            new PresetControl(
                ControlFace.Stick, ControlAnchor.TopMiddle, 511, 511, ControlAction.Directions(DirectionKeys.Digits))
            {
                Size = 200,
                Strength = 100,
                Label = Wide[..5],
                EdgeAction = ControlAction.Key(0xe7),
            },
            40)],
        Macros = [.. Enumerable.Repeat(
            new ControlMacro(
                Wide[..10],
                MacroPlay.UntilNextTouch,
                [.. Enumerable.Repeat(MacroStep.Tap(ControlAction.Key(0xe7)), 16), .. Enumerable.Repeat(MacroStep.Wait(500), 16)]),
            8)],
    };

    // A preset within the limits that holds whatever the numbers say, the same for the same seed.
    public static ControlPreset Random(int seed)
    {
        var random = new Random(seed);
        var kind = any<ControlPresetKind>();
        var macros = many(8, () => new ControlMacro(words(10), any<MacroPlay>(), many(16, step)));
        var controls = many(40, control);
        var hasFrame = random.Next(3) == 0;
        var preset = new ControlPreset(words(20), kind)
        {
            Picture = new()
            {
                IsBesideControls = flag(),
                Border = any<PictureBorder>(),
                Size = hasFrame ? 100 : random.Next(80, 121),
                Frame = hasFrame
                    ? new(any<PictureShape>(), random.Next(30, 101), random.Next(1001), random.Next(1001))
                    : null,
            },
            MenuButton = random.Next(3) > 0 ? new() : new()
            {
                Spot = flag() ? new(any<ControlAnchor>(), random.Next(-512, 512), random.Next(512)) : null,
                Size = random.Next(70, 151),
                Strength = random.Next(30, 101),
            },
            Size = random.Next(50, 151),
            Strength = random.Next(0, 101),
            LeftStick = stick(),
            RightStick = stick(),
            Controls = controls,
            Macros = macros,
        };
        PresetMouse mouse;
        do
        {
            mouse = new PresetMouse
            {
                Movement = any<MouseMovement>(),
                Clicks = any<MouseClicks>(),
                LongPressClicksRight = flag(),
                PointerAboveFinger = flag(),
                Speed = random.Next(5, 101),
                FastGoesFurther = flag(),
                WheelFollowsFinger = flag(),
            };
        }
        while (!mouse.ClicksFit || (mouse.Movement == MouseMovement.Off && preset.SendsGamepadAlone));

        return preset with { Mouse = mouse };

        bool flag() => random.Next(2) == 1;

        T any<T>()
            where T : struct, Enum => random.GetItems(Enum.GetValues<T>(), 1)[0];

        T[] many<T>(int most, Func<T> make) => [.. Enumerable.Range(0, random.Next(most + 1)).Select(_ => make())];

        string words(int most) => string.Concat(random.GetItems(Wide.Concat("abcXYZ0189+&<").ToArray(), random.Next(1, most + 1)));

        StickFeel stick()
        {
            var (x1, y1) = (random.Next(5, 86), random.Next(0, 101));
            return new StickFeel
            {
                FollowsFinger = flag(),
                DoubleTapPresses = flag(),
                Curve = new(x1, y1, random.Next(x1 + 10, 96), random.Next(y1, 101)),
                DeadZone = new(random.Next(0, 41), random.Next(60, 101), random.Next(0, 41)),
            };
        }

        ControlAction held() => random.Next(3) switch
        {
            0 => ControlAction.Key(random.Next(2) == 0 ? random.Next(4, 102) : random.Next(224, 232)),
            1 => ControlAction.Mouse((MousePart)random.Next((int)MousePart.NotchDown + 1)),
            _ => ControlAction.Pad((PadPart)random.Next((int)PadPart.Menu + 1)),
        };

        MacroStep step() => random.Next(4) switch
        {
            0 => MacroStep.Wait(random.Next(10, 500)),
            1 => MacroStep.Down(held()),
            2 => MacroStep.Up(held()),
            _ => MacroStep.Tap(held()),
        };

        ControlAction pressed() => random.Next(5) switch
        {
            0 => ControlAction.None,
            1 => ControlAction.App(any<AppControl>()),
            2 when macros.Length > 0 => ControlAction.Macro(random.Next(macros.Length)),
            _ => held(),
        };

        ControlAction pushed() => random.Next(4) switch
        {
            0 => ControlAction.Pad((PadPart)random.Next((int)PadPart.DPad, (int)PadPart.RightStick + 1)),
            1 => ControlAction.Mouse(MousePart.Move),
            _ => ControlAction.Directions(any<DirectionKeys>()),
        };

        PresetControl control()
        {
            ControlFace face;
            do
            {
                face = any<ControlFace>();
            }
            while (!face.BelongsTo(kind));

            var action = face.Gesture() switch
            {
                ControlGesture.Direction => pushed(),
                ControlGesture.Turn => ControlAction.Mouse(MousePart.Wheel),
                _ => flag() && face.OwnAction() is { CanBeHeld: true } own ? own : pressed(),
            };
            return new PresetControl(face, any<ControlAnchor>(), random.Next(-512, 512), random.Next(0, 512), action)
            {
                Size = flag() ? 100 : random.Next(50, 201),
                Strength = flag() ? null : random.Next(0, 101),
                Label = flag() ? null : words(5),
                Press = action.CanBeHeld ? any<PressMode>() : PressMode.Hold,
                EdgeAction = action.Kind == ControlActionKind.DirectionKeys && face.IsStick() && flag()
                    ? held() : ControlAction.None,
            };
        }
    }
}
