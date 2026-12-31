// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// A preset as a text (C-0008 section 7): one text for one preset, and nothing of a text that is not whole.
public sealed class ControlPresetCodeTests
{
    private const string LettersAndDigits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private static readonly ControlAction s_left = ControlAction.Pad(PadPart.DPadLeft);

    // Every face and every action once, so that the numbers of all enumerations stand in the text.
    private static readonly ControlPreset s_everything = new("果园 Everything", ControlPresetKind.KeyboardMouse)
    {
        Picture = new() { IsBesideControls = true, Size = 117, Border = PictureBorder.Green },
        Size = 143,
        Strength = 61,
        Mouse = new()
        {
            Movement = MouseMovement.Look,
            Clicks = MouseClicks.ControlsOnly,
            LongPressClicksRight = true,
            PointerAboveFinger = true,
            Speed = 97,
            FastGoesFurther = false,
            WheelFollowsFinger = false,
        },
        LeftStick = new() { FollowsFinger = true, Curve = StickCurve.Fast, DeadZone = StickDeadZone.Large },
        RightStick = new() { DoubleTapPresses = false, Curve = StickCurve.Fine, DeadZone = new(3, 81, 7) },
        Controls =
        [
            .. Enum.GetValues<PadPart>().Select(part => ControlAction.Pad(part))
                .Concat(Enum.GetValues<MousePart>().Select(part => ControlAction.Mouse(part)))
                .Concat(Enum.GetValues<DirectionKeys>().Select(keys => ControlAction.Directions(keys)))
                .Concat(Enum.GetValues<AppControl>().Select(control => ControlAction.App(control)))
                .Concat([ControlAction.None, ControlAction.Key(4), ControlAction.Key(231)])
                .Concat([ControlAction.Macro(0), ControlAction.Macro(2)])
                .Select((action, at) => new PresetControl(
                    action.Gesture switch
                    {
                        ControlGesture.Direction => ControlFace.Stick,
                        ControlGesture.Turn => ControlFace.Wheel,
                        _ => at % 3 == 0 ? ControlFace.Key : at % 3 == 1 ? ControlFace.MouseButton : ControlFace.Blank,
                    },
                    (ControlAnchor)(at % 6),
                    (at * 26) - 512,
                    at * 13,
                    action)
                {
                    Size = 50 + at,
                    Strength = at % 4 == 0 ? at : null,
                    Label = at % 5 == 0 ? $"键{at}" : null,
                    Press = action.CanBeHeld ? (PressMode)(at % 3) : PressMode.Hold,
                    EdgeAction = action.Kind == ControlActionKind.DirectionKeys ? s_left : ControlAction.None,
                }),
        ],
        Macros =
        [
            new("一", MacroPlay.Once, [MacroStep.Tap(ControlAction.Key(20)), MacroStep.Wait(4321)]),
            new("Two", MacroPlay.WhileHeld, [MacroStep.Down(s_left), MacroStep.Up(s_left)]),
            new("3", MacroPlay.UntilNextTouch, []),
        ],
    };

    [Fact]
    public void APresetComesBackAsItWas()
    {
        var presets = Enumerable.Range(0, 400).Select(TestPresets.Random)
            .Concat(ShippedPresets.Names.Select(name => ShippedPresets.Find(name)!))
            .Concat([TestPresets.Orchard, TestPresets.Largest, s_everything]);

        Assert.All(presets, preset =>
        {
            var text = ControlPresetCode.Write(preset);
            var (read, problem) = ControlPresetCode.Read(text);

            Assert.Equal(ControlPresetCodeProblem.None, problem);
            AssertSame(preset, read!);
            Assert.Equal(text, ControlPresetCode.Write(read!));
        });
    }

    // Texts that somebody may have copied already. They never change: another form of the bits, or another order in an
    // enumeration, gets another version in front (ControlPresetBits).
    [Fact]
    public void TheTextsOfTheFirstFormStayAsTheyAre()
    {
        const string Everything = """
            PP1-7cJ5utTXoySSqmLUWP560Hi1tSnJ1CTUB62xMBahUmu5uPKveeE25pe3BLL3ZZRsjl5f8s8g1dCkDus9tFkz0BkY8Hcw
            d8kausgvmhNVdt6ZfdqnDNnfgjqEyRtyZWFxlkjiZFRBsk1aiDTNm26uCkRqo1Ym3S5jsIXJyjfiPzefcMZqKPtZVkKITjct
            74wGyPBnPrRof0fAfh4Wt633tOPX8RDJ7FrS2htjBegpqFv8nEBOhfQl6AHNEkDelu8v3cu8dO9XCTzuKuyNAWbZgRRDG3kj
            e3V3EGdv2yib5KWeEgtdBUuI6lFvh4pdG1Tz3HPylU0BsWHTz6rZudMKYnTOwsWJ7Hu73b1HmC5uGPBCGLKe2FVg79StPlR6
            QdXNOq004FUCLlbW7ODvdkAsxLtmhWYiJLE3nW2Km1pwUWl0faWuOeaRg6R0DntwdkpUPv9LATZa2qwIY6kNCNJL1eDGXm
            """;

        Assert.Equal(
            "PP1-0sPRct1MSPhbEXzDmOAe6Iqzchr1Vn4f44GGx0fDBNsbsqUnOZLpSSm5", ControlPresetCode.Write(TestPresets.Orchard));
        Assert.Equal(Everything.ReplaceLineEndings(string.Empty), ControlPresetCode.Write(s_everything));
    }

    // Only what the first form has no room for gets the second one, and that text never changes either.
    [Fact]
    public void WhatTheFirstFormHasNoRoomForGetsTheSecond()
    {
        var framed = s_everything with
        {
            Picture = new() { IsBesideControls = true, Border = PictureBorder.Red, Frame = new(PictureShape.Ratio3x4, 87, 412, 968) },
            MenuButton = new() { Spot = new(ControlAnchor.TopLeft, -300, 401), Size = 133, Strength = 47 },
            Controls = [],
            Macros = [],
        };

        Assert.Equal(
            "PP2-14vsVkUHTcuGoJK6WrJbkAJhiUYy0kuu2oOOlOloCIIbbMWiDo0fQXC8kmUpB1OcJtei",
            ControlPresetCode.Write(framed));
        Assert.Equal(
            "PP2-0v84Q78XuV3UUVbYSL2Uzrg5qoXSrl18UezzFaTzCICIGo7fUyb4tslDPNY",
            ControlPresetCode.Write(TestPresets.Orchard with { MenuButton = new() { Size = 120 } }));
        Assert.All(
            Enumerable.Range(0, 400).Select(TestPresets.Random),
            preset => Assert.StartsWith(
                preset.Picture.Frame is null && preset.MenuButton == new PresetMenuButton() ? "PP1-" : "PP2-",
                ControlPresetCode.Write(preset),
                StringComparison.Ordinal));
    }

    // A preset for a phone that is held upright. This app has none, and its places would mean something else here.
    [Fact]
    public void APresetForAnUprightPhoneIsFromANewerApp()
    {
        var content = ControlPresetBits.Pack(TestPresets.Orchard with { MenuButton = new() { Size = 120 } });

        // Behind the kind, the length of the name in 6 bits and its 7 letters.
        const int Upright = 1 + 6 + (7 * 8);
        content[Upright / 8] |= (byte)(0x80 >> (Upright % 8));

        Assert.Equal(
            new(null, ControlPresetCodeProblem.Newer),
            ControlPresetCode.Read(ControlPresetCode.TextOf(content, ControlPresetForm.Second)));
    }

    // The bits hold a member's number, so another order would give a text that somebody copied another meaning. The
    // texts above would not show it, because the presets of the test are made of the members themselves.
    [Fact]
    public void AMemberKeepsItsNumber()
    {
        HoldsInOrder<ControlPresetKind>("Gamepad KeyboardMouse");
        HoldsInOrder<ControlFace>(
            "A B X Y LeftShoulder RightShoulder LeftTrigger RightTrigger LeftThumb RightThumb View Menu DPad LeftStick "
            + "RightStick Key MouseButton Wheel Stick Blank");
        HoldsInOrder<ControlActionKind>("None Pad Key Mouse DirectionKeys App Macro");
        HoldsInOrder<PadPart>(
            "A B X Y LeftShoulder RightShoulder LeftTrigger RightTrigger LeftThumb RightThumb View Menu DPad LeftStick "
            + "RightStick DPadUp DPadDown DPadLeft DPadRight");
        HoldsInOrder<MousePart>("Left Right Middle Extra1 Extra2 NotchUp NotchDown Wheel Move");
        HoldsInOrder<DirectionKeys>("Wasd Arrows Digits");
        HoldsInOrder<AppControl>("Keyboard ChangePreset Menu");
        HoldsInOrder<ControlAnchor>("BottomLeft BottomRight BottomMiddle TopLeft TopRight TopMiddle");
        HoldsInOrder<PressMode>("Hold Lock Repeat");
        HoldsInOrder<PictureBorder>("Black Graphite Red Blue Green");
        HoldsInOrder<PictureShape>("OfTheTitle Screen Ratio16x9 Ratio4x3 Square Ratio3x4 Ratio9x16 ScreenTurned");
        HoldsInOrder<MouseMovement>("Direct Trackpad Look Off");
        HoldsInOrder<MouseClicks>("TapAndHold Fingers Halves ControlsOnly");
        HoldsInOrder<MacroPlay>("Once WhileHeld UntilNextTouch");
        HoldsInOrder<MacroStepKind>("Tap Down Up Wait");
    }

    [Fact]
    public void ATextIsLettersAndDigitsBehindItsVersion() => Assert.All(
        ShippedPresets.Names,
        name => Assert.Matches("^PP1-[0-9A-Za-z]+\\z", ControlPresetCode.Write(ShippedPresets.Find(name)!)));

    // The app reads 4,000 characters of a pasted text, so a preset with all that the limits allow has to fit.
    [Fact]
    public void TheLargestPresetFitsIntoATextThatTheAppReads()
    {
        var text = ControlPresetCode.Write(TestPresets.Largest);

        Assert.InRange(text.Length, 2000, ControlPresetCode.MaxTextLength);
        Assert.NotNull(ControlPresetCode.Read(text).Preset);
    }

    [Fact]
    public void APresetOutsideTheLimitsGivesNoText() => Assert.Throws<ArgumentException>(
        () => ControlPresetCode.Write(TestPresets.Orchard with { Size = 151 }));

    // Messengers break a long text into lines, and people write around it.
    [Fact]
    public void WordsAroundATextAndBreaksInsideItDoNotMatter()
    {
        var text = ControlPresetCode.Write(TestPresets.Orchard);
        var broken = string.Join("\r\n", text.Chunk(20).Select(line => new string(line)));
        var spaced = string.Join(' ', text.Skip(4).Select(character => $"{character}"));

        Assert.All(
            [
                $"  {text}\n", $"Mine, try it: {text} and tell me", $"这是我的，你试试：{text}。谢谢", $"\"{text}\"",
                broken, $"{broken}\r\nThanks", $"PP1-{spaced} abc", $"{text}{text}", $"{text}PP2-",
            ],
            pasted => Assert.Equal(text, ControlPresetCode.Write(ControlPresetCode.Read(pasted).Preset!)));
    }

    [Theory]
    [InlineData("", ControlPresetCodeProblem.NoPreset)]
    [InlineData("Copper Orchard", ControlPresetCodeProblem.NoPreset)]
    [InlineData("pp1-0A00000000", ControlPresetCodeProblem.NoPreset)]
    [InlineData("PP-0A00000000", ControlPresetCodeProblem.NoPreset)]
    [InlineData("PP0-0A00000000", ControlPresetCodeProblem.NoPreset)]
    [InlineData("PP3-0A00000000", ControlPresetCodeProblem.Newer)]
    [InlineData("Look: PP14-0A00000000", ControlPresetCodeProblem.Newer)]
    [InlineData("PP1-", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP1-0", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP1-00", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP1-0A00000000", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP1-0A0000000000", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP2-", ControlPresetCodeProblem.Damaged)]
    [InlineData("PP2-0A00000000", ControlPresetCodeProblem.Damaged)]
    public void ATextWithoutAWholePresetSaysWhy(string text, ControlPresetCodeProblem problem) =>
        Assert.Equal(new(null, problem), ControlPresetCode.Read(text));

    [Fact]
    public void ATextThatIsTooLongIsNotReadAtAll()
    {
        var text = ControlPresetCode.Write(TestPresets.Orchard);

        Assert.NotNull(ControlPresetCode.Read(text.PadRight(ControlPresetCode.MaxTextLength)).Preset);
        Assert.Equal(
            new(null, ControlPresetCodeProblem.TooLong),
            ControlPresetCode.Read(text.PadRight(ControlPresetCode.MaxTextLength + 1)));
    }

    // Each character changed, left out, doubled and changed with the next one.
    [Fact]
    public void ATextWithOneFaultGivesNothing()
    {
        var text = ControlPresetCode.Write(ShippedPresets.Find(ShippedPresets.Shooter)!);
        var faulty = new List<string>();
        for (var at = 0; at < text.Length; at++)
        {
            foreach (var character in "0Az-")
            {
                faulty.Add(text[..at] + character + text[(at + 1)..]);
            }

            faulty.Add(text.Remove(at, 1));
            faulty.Add(text.Insert(at, text[at].ToString()));
            faulty.Add(at + 1 < text.Length ? $"{text[..at]}{text[at + 1]}{text[at]}{text[(at + 2)..]}" : text[..at]);
        }

        faulty = [.. faulty.Distinct(StringComparer.Ordinal).Where(changed => changed != text)];

        // The first character doubled stands before the text, and the last one behind it.
        Assert.Equal(
            [text[0] + text, text + text[^1]], faulty.Where(changed => ControlPresetCode.Read(changed).Preset is not null));
        Assert.True(faulty.Count > 1000, $"{faulty.Count}");
    }

    [Fact]
    public void ARowOfRandomDigitsGivesNothing()
    {
        var random = new Random(8511);

        Assert.All(Enumerable.Range(0, 3000), _ =>
        {
            var count = random.Next(8, 400);
            var digits = string.Concat(random.GetItems(LettersAndDigits.ToCharArray(), count));

            Assert.Null(ControlPresetCode.Read(
                $"PP1-{LettersAndDigits[count / 62]}{LettersAndDigits[count % 62]}{digits}").Preset);
        });
    }

    // The check sum of these is right, as in a text that somebody made with a tool of their own.
    [Fact]
    public void AWholeTextWithAPartOutsideTheLimitsGivesNothing()
    {
        var button = TestPresets.Orchard.Controls[0];
        ControlPreset[] presets =
        [
            TestPresets.Orchard with { Size = 0 },
            TestPresets.Orchard with { Name = string.Empty },
            TestPresets.Orchard with { Name = "a\u202Eb" },
            TestPresets.Orchard with { Controls = [.. Enumerable.Repeat(button, 63)] },
            TestPresets.Orchard with { Controls = [button with { Face = (ControlFace)31 }] },
            TestPresets.Orchard with { Controls = [button with { Face = ControlFace.Key }] },
            TestPresets.Orchard with { Controls = [button with { Anchor = (ControlAnchor)7 }] },
            TestPresets.Orchard with { Controls = [button with { Press = (PressMode)3 }] },
            TestPresets.Orchard with { Controls = [button with { Action = ControlAction.Macro(0) }] },
            TestPresets.Orchard with { Controls = [button with { Action = ControlAction.Key(255) }] },
            TestPresets.Orchard with { Mouse = new() { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly } },
            TestPresets.Orchard with { Macros = [new("Long", MacroPlay.Once, [MacroStep.Wait(8191)])] },
            TestPresets.Orchard with { Macros = [.. Enumerable.Repeat(new ControlMacro("Row", MacroPlay.Once, []), 15)] },
            .. ((PictureFrame[])
            [
                new((PictureShape)8, 81, 500, 500), new(PictureShape.Square, 29, 500, 500),
                new(PictureShape.Square, 101, 500, 500), new(PictureShape.Square, 81, 1001, 500),
                new(PictureShape.Square, 81, 500, 1001),
            ]).Select(frame => TestPresets.Orchard with { Picture = new() { IsBesideControls = true, Frame = frame } }),
            .. ((PresetMenuButton[])
            [
                new() { Size = 69 }, new() { Size = 151 }, new() { Strength = 29 }, new() { Strength = 101 },
                new() { Spot = new((ControlAnchor)6, 0, 0) },
            ]).Select(button => TestPresets.Orchard with { MenuButton = button }),
        ];

        Assert.All(presets, preset => Assert.Equal(
            new(null, ControlPresetCodeProblem.NotUnderstood),
            ControlPresetCode.Read(ControlPresetCode.TextOf(ControlPresetBits.Pack(preset), ControlPresetBits.FormOf(preset)))));
    }

    // Zeros behind the preset, and bits that end too soon, both with the right check sum. The bits of one form with the
    // number of the other are no preset either.
    [Theory]
    [InlineData(100)]
    [InlineData(120)]
    public void APresetHasNoSecondText(int sizeOfTheMenuButton)
    {
        var preset = TestPresets.Orchard with { MenuButton = new() { Size = sizeOfTheMenuButton } };
        var (content, form) = (ControlPresetBits.Pack(preset), ControlPresetBits.FormOf(preset));
        byte[][] others = [[.. content, 0], .. Enumerable.Range(1, content.Length - 1).Select(length => content[..length])];

        Assert.NotNull(ControlPresetCode.Read(ControlPresetCode.TextOf(content, form)).Preset);
        Assert.All(others, other => Assert.Equal(
            new(null, ControlPresetCodeProblem.NotUnderstood),
            ControlPresetCode.Read(ControlPresetCode.TextOf(other, form))));
        Assert.Null(ControlPresetCode.Read(ControlPresetCode.TextOf(
            content, form == ControlPresetForm.First ? ControlPresetForm.Second : ControlPresetForm.First)).Preset);
    }

    private static void AssertSame(ControlPreset expected, ControlPreset actual)
    {
        // The lists by their contents, and everything else as a record compares it.
        Assert.Equal(expected.Controls, actual.Controls);
        Assert.Equal(expected.Macros.Count, actual.Macros.Count);
        Assert.All(expected.Macros.Zip(actual.Macros), pair =>
        {
            Assert.Equal((pair.First.Name, pair.First.Play), (pair.Second.Name, pair.Second.Play));
            Assert.Equal(pair.First.Steps, pair.Second.Steps);
        });
        Assert.Equal(expected with { Controls = [], Macros = [] }, actual with { Controls = [], Macros = [] });
    }

    private static void HoldsInOrder<T>(string members)
        where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        Assert.Equal(members.Split(' '), values.Select(value => value.ToString()));
        Assert.Equal(
            Enumerable.Range(0, values.Length), values.Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture)));
    }
}
