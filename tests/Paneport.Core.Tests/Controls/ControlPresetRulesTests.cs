// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// The limits of C-0008 section 7: the last value that each one takes, and the first that it refuses.
public sealed class ControlPresetRulesTests
{
    private static readonly PresetControl s_button = TestPresets.Orchard.Controls[0];
    private static readonly PresetControl s_stick = TestPresets.Orchard.Controls[1];
    private static readonly PresetControl s_walk = s_stick with { Action = ControlAction.Directions(DirectionKeys.Wasd) };
    private static readonly ControlAction s_space = ControlAction.Key(0x2c);
    private static readonly PictureFrame s_frame = new(PictureShape.Square, 60, 500, 1000);

    // What each limit is called, a change that stays within it, and one that goes beyond.
    private static readonly (string What, Change Within, Change Beyond)[] s_limits =
    [
        ("the kind", preset => preset, preset => preset with { Kind = (ControlPresetKind)2 }),
        ("the name", preset => preset with { Name = new('a', 20) }, preset => preset with { Name = new('a', 21) }),
        ("the name", preset => preset with { Name = "a b" }, preset => preset with { Name = "a " }),
        ("the name", preset => preset with { Name = "7" }, preset => preset with { Name = string.Empty }),
        ("the size of the picture", Picture(80), Picture(79)),
        ("the size of the picture", Picture(120), Picture(121)),
        ("the border of the picture",
            preset => preset with { Picture = new() { Border = PictureBorder.Green } },
            preset => preset with { Picture = new() { Border = PictureBorder.Green + 1 } }),
        ("the usual size of a picture with a frame",
            Framed(s_frame), preset => Framed(s_frame)(preset) with { Picture = new() { Size = 99, Frame = s_frame } }),
        ("the shape of the picture",
            Framed(s_frame with { Shape = PictureShape.ScreenTurned }),
            Framed(s_frame with { Shape = PictureShape.ScreenTurned + 1 })),
        ("the size of the picture's frame", Framed(s_frame with { Size = 30 }), Framed(s_frame with { Size = 29 })),
        ("the size of the picture's frame", Framed(s_frame with { Size = 100 }), Framed(s_frame with { Size = 101 })),
        ("the place of the picture", Framed(s_frame with { X = 0, Y = 0 }), Framed(s_frame with { X = -1 })),
        ("the place of the picture", Framed(s_frame with { X = 1000, Y = 1000 }), Framed(s_frame with { X = 1001 })),
        ("the place of the picture", Framed(s_frame with { X = 0, Y = 0 }), Framed(s_frame with { Y = -1 })),
        ("the place of the picture", Framed(s_frame with { X = 1000, Y = 1000 }), Framed(s_frame with { Y = 1001 })),
        ("the place of the menu's button", ButtonAt(ControlAnchor.TopMiddle, -512, 0), ButtonAt(ControlAnchor.TopMiddle, -513, 0)),
        ("the place of the menu's button", ButtonAt(ControlAnchor.TopLeft, 511, 511), ButtonAt(ControlAnchor.TopLeft, 512, 511)),
        ("the place of the menu's button", ButtonAt(ControlAnchor.TopLeft, 0, 0), ButtonAt(ControlAnchor.TopLeft, 0, -1)),
        ("the place of the menu's button", ButtonAt(ControlAnchor.TopLeft, 0, 511), ButtonAt(ControlAnchor.TopLeft, 0, 512)),
        ("the place of the menu's button",
            ButtonAt(ControlAnchor.TopMiddle, 0, 0), ButtonAt(ControlAnchor.TopMiddle + 1, 0, 0)),
        ("the size of the menu's button", MenuButton(new() { Size = 70 }), MenuButton(new() { Size = 69 })),
        ("the size of the menu's button", MenuButton(new() { Size = 150 }), MenuButton(new() { Size = 151 })),
        ("the strength of the menu's button", MenuButton(new() { Strength = 30 }), MenuButton(new() { Strength = 29 })),
        ("the strength of the menu's button", MenuButton(new() { Strength = 100 }), MenuButton(new() { Strength = 101 })),
        ("the size of all controls", preset => preset with { Size = 50 }, preset => preset with { Size = 49 }),
        ("the size of all controls", preset => preset with { Size = 150 }, preset => preset with { Size = 151 }),
        ("the strength of all controls", preset => preset with { Strength = 0 }, preset => preset with { Strength = -1 }),
        ("the strength of all controls", preset => preset with { Strength = 100 }, preset => preset with { Strength = 101 }),
        ("the speed of the mouse", Mouse(new() { Speed = 5 }), Mouse(new() { Speed = 4 })),
        ("the speed of the mouse", Mouse(new() { Speed = 100 }), Mouse(new() { Speed = 101 })),
        ("the mouse turned off beside a gamepad alone",
            preset => Off(preset) with { Controls = [s_button, s_walk] },
            Off),
        ("the curve of a stick", Curve(5, 0, 15, 0), Curve(4, 0, 15, 0)),
        ("the curve of a stick", Curve(85, 100, 95, 100), Curve(85, 100, 96, 100)),
        ("the curve of a stick", Curve(50, 50, 60, 50), Curve(50, 50, 59, 50)),
        ("the curve of a stick", Curve(50, 50, 60, 50), Curve(50, 50, 60, 49)),
        ("the curve of a stick", Curve(50, 0, 60, 100), Curve(50, -1, 60, 100)),
        ("the curve of a stick", Curve(50, 0, 60, 100), Curve(50, 0, 60, 101)),
        ("the dead zone of a stick", Zone(40, 60, 40), Zone(41, 60, 40)),
        ("the dead zone of a stick", Zone(0, 100, 0), Zone(0, 101, 0)),
        ("the dead zone of a stick", Zone(0, 60, 0), Zone(0, 59, 0)),
        ("the dead zone of a stick", Zone(0, 60, 40), Zone(0, 60, 41)),
        ("the number of controls",
            preset => preset with { Controls = [.. Enumerable.Repeat(s_button, 40)] },
            preset => preset with { Controls = [.. Enumerable.Repeat(s_button, 41)] }),
        ("the face of a control", Button(control => control with { Face = ControlFace.Blank }), Button(control => control with { Face = ControlFace.Key })),
        ("the face of a control", Button(control => control with { Face = ControlFace.Blank }), Button(control => control with { Face = ControlFace.Blank + 1 })),
        ("the place of a control", Button(control => control with { X = -512 }), Button(control => control with { X = -513 })),
        ("the place of a control", Button(control => control with { X = 511 }), Button(control => control with { X = 512 })),
        ("the place of a control", Button(control => control with { Y = 0 }), Button(control => control with { Y = -1 })),
        ("the place of a control", Button(control => control with { Y = 511 }), Button(control => control with { Y = 512 })),
        ("the place of a control",
            Button(control => control with { Anchor = ControlAnchor.TopMiddle }), Button(control => control with { Anchor = ControlAnchor.TopMiddle + 1 })),
        ("the size of a control", Button(control => control with { Size = 50 }), Button(control => control with { Size = 49 })),
        ("the size of a control", Button(control => control with { Size = 200 }), Button(control => control with { Size = 201 })),
        ("the strength of a control", Button(control => control with { Strength = 0 }), Button(control => control with { Strength = -1 })),
        ("the strength of a control", Button(control => control with { Strength = 100 }), Button(control => control with { Strength = 101 })),
        ("the word on a control", Button(control => control with { Label = "12345" }), Button(control => control with { Label = "123456" })),
        ("the word on a control", Button(control => control with { Label = "1" }), Button(control => control with { Label = string.Empty })),
        ("the press of a control", Button(control => control with { Press = PressMode.Repeat }), Button(control => control with { Press = PressMode.Repeat + 1 })),
        ("the number of macros", Macros(8, MacroStep.Tap(s_space)), Macros(9, MacroStep.Tap(s_space))),
        ("the name of a macro", MacroCalled("1234567890"), MacroCalled("12345678901")),
        ("how often a macro runs",
            Macro(new("Row", MacroPlay.UntilNextTouch, [])), Macro(new("Row", MacroPlay.UntilNextTouch + 1, []))),
        ("the number of steps of a macro",
            Steps([.. Enumerable.Repeat(MacroStep.Wait(10), 32)]),
            Steps([.. Enumerable.Repeat(MacroStep.Wait(10), 33)])),
        ("a step of a macro", Steps(MacroStep.Wait(10)), Steps(MacroStep.Wait(9))),
        ("a step of a macro", Steps(MacroStep.Wait(5000)), Steps(MacroStep.Wait(5001))),
        ("a step of a macro", Steps(MacroStep.Tap(s_space)), Steps(MacroStep.Tap(ControlAction.None))),
        ("a step of a macro", Steps(MacroStep.Tap(s_space)), Steps(MacroStep.Tap(ControlAction.Macro(0)))),
        ("a step of a macro", Steps(MacroStep.Tap(s_space)), Steps(MacroStep.Tap(ControlAction.App(AppControl.Menu)))),
        ("a step of a macro", Steps(MacroStep.Tap(s_space)), Steps(MacroStep.Down(ControlAction.Pad(PadPart.LeftStick)))),
        ("a step of a macro", Steps(MacroStep.Up(s_space)), Steps(new MacroStep(MacroStepKind.Up, s_space, 1))),

        // 10 seconds, with 100 ms for a tap, which may wait 50 ms for the pause before it.
        ("the time of a macro",
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4900), MacroStep.Tap(s_space)),
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4901), MacroStep.Tap(s_space))),
        ("the time of a macro",
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4900), MacroStep.Down(s_space)),
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4901), MacroStep.Down(s_space))),
        ("the time of a macro",
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4950), MacroStep.Up(s_space)),
            Steps(MacroStep.Wait(5000), MacroStep.Wait(4951), MacroStep.Up(s_space))),
    ];

    private delegate ControlPreset Change(ControlPreset preset);

    public static TheoryData<int> Limits { get; } = [.. Enumerable.Range(0, s_limits.Length)];

    [Theory]
    [MemberData(nameof(Limits))]
    public void ALimitTakesItsLastValueAndRefusesTheNext(int at)
    {
        var (what, within, beyond) = s_limits[at];

        Assert.Null(ControlPresetRules.BrokenBy(within(TestPresets.Orchard)));
        Assert.Equal(what, ControlPresetRules.BrokenBy(beyond(TestPresets.Orchard)));
    }

    // A control sends only what its face lets a finger do, and only what can be held is locked or repeated.
    [Theory]
    [InlineData(ControlFace.A, "press", true)]
    [InlineData(ControlFace.A, "direction", false)]
    [InlineData(ControlFace.A, "turn", false)]
    [InlineData(ControlFace.LeftStick, "press", false)]
    [InlineData(ControlFace.LeftStick, "direction", true)]
    [InlineData(ControlFace.DPad, "direction", true)]
    [InlineData(ControlFace.DPad, "turn", false)]
    [InlineData(ControlFace.Wheel, "turn", true)]
    [InlineData(ControlFace.Wheel, "press", false)]
    [InlineData(ControlFace.Stick, "direction", true)]
    [InlineData(ControlFace.Key, "press", true)]
    public void AFaceSendsOnlyWhatFitsIt(ControlFace face, string gesture, bool fits)
    {
        ControlAction[] actions = gesture switch
        {
            "press" =>
            [
                ControlAction.Key(4), ControlAction.Pad(PadPart.B), ControlAction.Pad(PadPart.DPadUp),
                ControlAction.Mouse(MousePart.NotchDown), ControlAction.App(AppControl.Menu), ControlAction.Macro(0),
            ],
            "direction" =>
            [
                ControlAction.Pad(PadPart.RightStick), ControlAction.Pad(PadPart.DPad),
                ControlAction.Mouse(MousePart.Move), ControlAction.Directions(DirectionKeys.Arrows),
            ],
            _ => [ControlAction.Mouse(MousePart.Wheel)],
        };
        var preset = TestPresets.Orchard with
        {
            Kind = face.BelongsTo(ControlPresetKind.Gamepad) ? ControlPresetKind.Gamepad : ControlPresetKind.KeyboardMouse,
            Macros = [new("Row", MacroPlay.Once, [])],
        };

        Assert.All(actions, action => Assert.Equal(
            fits ? null : "the action of a control",
            ControlPresetRules.BrokenBy(preset with { Controls = [s_button with { Face = face, Action = action }] })));
        Assert.Null(ControlPresetRules.BrokenBy(
            preset with { Controls = [s_button with { Face = face, Action = ControlAction.None }] }));
    }

    [Fact]
    public void AnActionThatThereIsNotIsRefused()
    {
        ControlAction[] unknown =
        [
            new(ControlActionKind.None, 1), new(ControlActionKind.Pad, 19), new(ControlActionKind.Pad, -1),
            ControlAction.Key(3), ControlAction.Key(102), ControlAction.Key(232), ControlAction.Key(-1),
            new(ControlActionKind.Mouse, 9), new(ControlActionKind.App, 3), ControlAction.Macro(1),
            ControlAction.Macro(-1), new((ControlActionKind)7, 0),
        ];
        var preset = TestPresets.Orchard with { Macros = [new("Row", MacroPlay.Once, [])] };

        Assert.All(unknown, action => Assert.Equal(
            "the action of a control",
            ControlPresetRules.BrokenBy(preset with { Controls = [s_button with { Action = action }] })));
        Assert.Equal(
            "the action of a control",
            ControlPresetRules.BrokenBy(
                preset with { Controls = [s_stick with { Action = new(ControlActionKind.DirectionKeys, 3) }] }));
    }

    [Fact]
    public void OnlyWhatCanBeHeldIsLockedOrRepeated()
    {
        ControlAction[] never = [ControlAction.None, ControlAction.App(AppControl.Keyboard), ControlAction.Macro(0)];
        var preset = TestPresets.Orchard with { Macros = [new("Row", MacroPlay.Once, [])] };

        Assert.All(never, action => Assert.Equal(
            "the press of a control",
            ControlPresetRules.BrokenBy(
                preset with { Controls = [s_button with { Action = action, Press = PressMode.Lock }] })));
        Assert.Equal(
            "the press of a control",
            ControlPresetRules.BrokenBy(preset with { Controls = [s_stick with { Press = PressMode.Repeat }] }));
    }

    // Shift while a stick that sends W, A, S and D is pushed to its edge.
    [Fact]
    public void OnlyAStickThatSendsKeysHoldsAnotherAtItsEdge()
    {
        var shift = ControlAction.Key(0xe1);

        Assert.Null(broken(s_walk with { EdgeAction = shift }));
        Assert.Equal("the action at the edge of a stick", broken(s_stick with { EdgeAction = shift }));
        Assert.Equal("the action at the edge of a stick", broken(s_button with { EdgeAction = shift }));
        Assert.Equal("the action at the edge of a stick", broken(s_walk with { Face = ControlFace.DPad, EdgeAction = shift }));
        Assert.Equal("the action at the edge of a stick", broken(s_walk with { EdgeAction = ControlAction.Macro(0) }));

        static string? broken(PresetControl control) =>
            ControlPresetRules.BrokenBy(TestPresets.Orchard with { Controls = [control] });
    }

    [Theory]
    [InlineData(MouseMovement.Direct, MouseClicks.TapAndHold, true)]
    [InlineData(MouseMovement.Direct, MouseClicks.Fingers, true)]
    [InlineData(MouseMovement.Direct, MouseClicks.Halves, false)]
    [InlineData(MouseMovement.Direct, MouseClicks.ControlsOnly, true)]
    [InlineData(MouseMovement.Trackpad, MouseClicks.TapAndHold, true)]
    [InlineData(MouseMovement.Trackpad, MouseClicks.Fingers, true)]
    [InlineData(MouseMovement.Trackpad, MouseClicks.Halves, true)]
    [InlineData(MouseMovement.Trackpad, MouseClicks.ControlsOnly, true)]
    [InlineData(MouseMovement.Look, MouseClicks.TapAndHold, true)]
    [InlineData(MouseMovement.Look, MouseClicks.Fingers, false)]
    [InlineData(MouseMovement.Look, MouseClicks.Halves, false)]
    [InlineData(MouseMovement.Look, MouseClicks.ControlsOnly, true)]
    [InlineData(MouseMovement.Off, MouseClicks.TapAndHold, false)]
    [InlineData(MouseMovement.Off, MouseClicks.ControlsOnly, true)]
    [InlineData(MouseMovement.Trackpad, MouseClicks.ControlsOnly + 1, false)]
    [InlineData(MouseMovement.Off + 1, MouseClicks.ControlsOnly, false)]
    public void AWayToClickFitsAWayToMove(MouseMovement movement, MouseClicks clicks, bool fits)
    {
        var preset = TestPresets.Orchard with
        {
            Controls = [s_walk],
            Mouse = new PresetMouse { Movement = movement, Clicks = clicks },
        };

        Assert.Equal(fits ? null : "the clicks of the mouse", ControlPresetRules.BrokenBy(preset));
    }

    // Pasted words show in the app, so nothing hides in them or turns the line around.
    [Theory]
    [InlineData("Copper Orchard", true)]
    [InlineData("果园 2", true)]
    [InlineData("\U0001F3C3", true)]
    [InlineData("\U0001F3C3\u200D\u2642\uFE0F", true)]
    [InlineData(" a", false)]
    [InlineData("a\u3000", false)]
    [InlineData("a\nb", false)]
    [InlineData("a\u0000b", false)]
    [InlineData("a\u2028b", false)]
    [InlineData("a\u202Eb", false)]
    [InlineData("a\u200Bb", false)]
    [InlineData("a\uFEFFb", false)]
    [InlineData("\U000E0041", false)]
    [InlineData("\u2764\uFE0F a", true)]
    [InlineData("\u200D", false)]
    [InlineData("a\u200D", false)]
    [InlineData("\u200Da", false)]
    [InlineData("a\u200D\u200Db", false)]
    [InlineData("\uFE0F", false)]
    [InlineData("\U000E0100", false)]
    [InlineData("a\u034Fb", false)]
    [InlineData("\u115F", false)]
    [InlineData("\u1160", false)]
    [InlineData("\u17B4", false)]
    [InlineData("\u180B", false)]
    [InlineData("\u2800", false)]
    [InlineData("\u3164", false)]
    [InlineData("\uFFA0", false)]
    public void AWordHoldsNothingThatAReaderCannotSee(string word, bool stands) =>
        Assert.Equal(stands ? null : "the name", ControlPresetRules.BrokenBy(TestPresets.Orchard with { Name = word }));

    // Half of a surrogate pair is no text, and an attribute could not hold it.
    [Fact]
    public void HalfACharacterIsNoWord()
    {
        Assert.Equal("the name", ControlPresetRules.BrokenBy(TestPresets.Orchard with { Name = "a" + (char)0xD83C }));
        Assert.Equal("the name", ControlPresetRules.BrokenBy(TestPresets.Orchard with { Name = (char)0xDFC3 + "a" }));
    }

    [Theory]
    [InlineData("  Jump ", "Jump")]
    [InlineData("\u200D\uFE0FJump\u200D ", "Jump")]
    [InlineData("\u200B Jump\u3164", "Jump")]
    [InlineData("\U0001F3C3\u200D\u2642\uFE0F", "\U0001F3C3\u200D\u2642\uFE0F")]
    [InlineData("\u3164", null)]
    [InlineData(" \u200D\u200B", null)]
    public void ATypedWordKeepsWhatAReaderSees(string typed, string? word) =>
        Assert.Equal(word, ControlPresetRules.WordOf(typed));

    [Fact]
    public void WhateverIsTypedGivesAWordThatMayStandOrNone()
    {
        string[] parts =
        [
            "a", " ", "\n", "\u200D", "\uFE0F", "\u3164", "\u200B", "\u0301", "\u8DD1", "\U0001F3C3",
            "\U0001F3C3\u200D\u2642\uFE0F", ((char)0xD83C).ToString(),
        ];
        var random = new Random(7);
        var words = 0;
        for (var round = 0; round < 5000; round++)
        {
            var typed = string.Concat(Enumerable.Range(0, random.Next(1, 16)).Select(_ => parts[random.Next(parts.Length)]));
            if (ControlPresetRules.WordOf(typed) is { } word)
            {
                words++;
                Assert.Null(ControlPresetRules.BrokenBy(TestPresets.With(s_button with { Label = word })));
            }
        }

        Assert.True(words > 4000);
    }

    // What decides whether the player gets the switch of the mouse by touch.
    [Fact]
    public void OnlyAPresetThatSendsNothingButTheGamepadSendsItAlone()
    {
        var tapSpace = new ControlMacro("Row", MacroPlay.Once, [MacroStep.Wait(50), MacroStep.Tap(s_space)]);
        var tapX = new ControlMacro("Row", MacroPlay.Once, [MacroStep.Wait(50), MacroStep.Tap(ControlAction.Pad(PadPart.X))]);
        var open = s_button with { Action = ControlAction.App(AppControl.Keyboard) };
        var macro = s_button with { Action = ControlAction.Macro(0) };

        Assert.True(alone([s_button, s_stick]));
        Assert.True(alone([s_button, open, s_button with { Action = ControlAction.None }]));
        Assert.True(alone([macro], tapX));
        Assert.True(alone([s_button], tapSpace));
        Assert.False(alone([]));
        Assert.False(alone([open]));
        Assert.False(alone([s_button, s_button with { Action = s_space }]));
        Assert.False(alone([s_button, s_walk]));
        Assert.False(alone([s_button, s_button with { Action = ControlAction.Mouse(MousePart.Left) }]));
        Assert.False(alone([s_button, macro], tapSpace));

        static bool alone(PresetControl[] controls, params ControlMacro[] macros) =>
            (TestPresets.Orchard with { Controls = controls, Macros = macros }).SendsGamepadAlone;
    }

    private static Change Picture(int size) =>
        preset => preset with { Picture = new() { Size = size } };

    private static Change Framed(PictureFrame frame) =>
        preset => preset with { Picture = new() { IsBesideControls = true, Frame = frame } };

    private static Change MenuButton(PresetMenuButton button) => preset => preset with { MenuButton = button };

    private static Change ButtonAt(ControlAnchor anchor, int x, int y) => MenuButton(new() { Spot = new(anchor, x, y) });

    private static Change Mouse(PresetMouse mouse) => preset => preset with { Mouse = mouse };

    private static ControlPreset Off(ControlPreset preset) => preset with
    {
        Mouse = new() { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly },
    };

    private static Change Curve(int x1, int y1, int x2, int y2) =>
        preset => preset with { RightStick = new() { Curve = new(x1, y1, x2, y2) } };

    private static Change Zone(int inner, int outer, int start) =>
        preset => preset with { LeftStick = new() { DeadZone = new(inner, outer, start) } };

    private static Change Macro(ControlMacro macro) => preset => preset with { Macros = [macro] };

    private static Change MacroCalled(string name) => Macro(new(name, MacroPlay.Once, []));

    private static Change Steps(params MacroStep[] steps) =>
        Macro(new("Row", MacroPlay.Once, steps));

    private static Change Macros(int count, MacroStep step) =>
        preset => preset with { Macros = [.. Enumerable.Repeat(new ControlMacro("Row", MacroPlay.Once, [step]), count)] };

    private static Change Button(Func<PresetControl, PresetControl> change) =>
        preset => preset with { Controls = [change(s_button)] };
}
