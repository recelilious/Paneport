// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// What a touch on a control sends (docs/design/control-presets.md section 9).
public sealed class ControlTouchesTests
{
    private const int Space = 0x2c;
    private const int Shift = 0xe1;

    private static readonly PresetControl s_a = TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.A));
    private static readonly PresetControl s_stick =
        TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick));

    // The way of a stick from its middle to its edge, in points.
    private static double Way => 0.38 * 128;

    [Theory]
    [InlineData(PadPart.A, "A")]
    [InlineData(PadPart.B, "B")]
    [InlineData(PadPart.X, "X")]
    [InlineData(PadPart.Y, "Y")]
    [InlineData(PadPart.LeftShoulder, "LeftShoulder")]
    [InlineData(PadPart.RightShoulder, "RightShoulder")]
    [InlineData(PadPart.LeftTrigger, "LT")]
    [InlineData(PadPart.RightTrigger, "RT")]
    [InlineData(PadPart.LeftThumb, "LeftThumb")]
    [InlineData(PadPart.RightThumb, "RightThumb")]
    [InlineData(PadPart.View, "View")]
    [InlineData(PadPart.Menu, "Menu")]
    [InlineData(PadPart.DPadUp, "DPadUp")]
    [InlineData(PadPart.DPadDown, "DPadDown")]
    [InlineData(PadPart.DPadLeft, "DPadLeft")]
    [InlineData(PadPart.DPadRight, "DPadRight")]
    public void AButtonOfTheGamepadIsDownForAsLongAsItsFinger(PadPart part, string button)
    {
        using var play = new ControlPlay(TestPresets.With(TestPresets.Control(ControlFace.Blank, ControlAction.Pad(part))));

        Assert.True(play.Touch(0));
        play.After(500);

        // A finger that wanders off still holds it.
        play.Move(0, x: 200);
        play.After(500);
        play.Lift();

        Assert.Equal([$"0 +{button}", $"1000 -{button}"], play.Take());
    }

    [Theory]
    [InlineData(MousePart.Left, "+mouse Left", "-mouse Left")]
    [InlineData(MousePart.Right, "+mouse Right", "-mouse Right")]
    [InlineData(MousePart.Middle, "+mouse Middle", "-mouse Middle")]
    [InlineData(MousePart.Extra1, "+mouse Extra1", "-mouse Extra1")]
    [InlineData(MousePart.Extra2, "+mouse Extra2", "-mouse Extra2")]
    [InlineData(MousePart.NotchUp, "wheel 1", null)]
    [InlineData(MousePart.NotchDown, "wheel -1", null)]
    public void AButtonOfTheMouseIsDownForAsLongAsItsFingerAndANotchIsOne(MousePart part, string press, string? release)
    {
        using var play = new ControlPlay(TestPresets.With(TestPresets.Control(ControlFace.B, ControlAction.Mouse(part))));

        play.Touch(0);
        play.After(500);
        play.Lift();
        play.After(500);

        Assert.Equal(release is null ? [$"0 {press}"] : [$"0 {press}", $"500 {release}"], play.Take());
    }

    [Fact]
    public void AKeyIsDownForAsLongAsItsFinger()
    {
        using var play = new ControlPlay(TestPresets.With(TestPresets.Control(ControlFace.B, ControlAction.Key(Space))));

        play.Touch(0);
        play.After(500);
        play.Lift();

        Assert.Equal(["0 +key 2c", "500 -key 2c"], play.Take());
    }

    [Fact]
    public void AControlThatSendsNothingStillKeepsItsFingerFromThePicture()
    {
        using var play = new ControlPlay(TestPresets.With(TestPresets.Control(ControlFace.Blank, ControlAction.None)));

        Assert.True(play.Touch(0));
        play.Move(0, x: 3);
        play.Lift();

        Assert.Empty(play.Take());
        Assert.False(play.Touch(0, x: 100));
    }

    // A title that looks 24 times a second does so every 42 ms.
    [Fact]
    public void APressLastsAtLeastFiftyMilliseconds()
    {
        using var play = new ControlPlay(TestPresets.With(s_a));

        play.Touch(0);
        play.After(5);
        play.Lift();
        play.After(500);

        Assert.Equal(["0 +A", "50 -A"], play.Take());
    }

    [Fact]
    public void ThePauseBeforeTheNextPressLastsAsLong()
    {
        using var play = new ControlPlay(TestPresets.With(s_a));

        play.Touch(0);
        play.After(100);
        play.Lift();
        play.After(10);
        play.Touch(0);
        play.After(10);
        play.Lift();
        play.After(500);

        // The second press came 10 ms after the first and is as long as any other.
        Assert.Equal(["0 +A", "100 -A", "150 +A", "200 -A"], play.Take());
    }

    [Fact]
    public void APressBeforeTheLastOneCameUpIsSeenAsWell()
    {
        using var play = new ControlPlay(TestPresets.With(s_a));

        play.Touch(0);
        play.After(10);
        play.Lift();
        play.After(10);
        play.Touch(0);
        play.After(500);
        play.Lift();

        Assert.Equal(["0 +A", "50 -A", "100 +A", "520 -A"], play.Take());
    }

    // It waits also when its finger is gone again before the first press came up.
    [Fact]
    public void ASecondShortPressWaitsForTheFirstOne()
    {
        using var play = new ControlPlay(TestPresets.With(s_a));

        for (var press = 0; press < 2; press++)
        {
            play.Touch(0);
            play.After(5);
            play.Lift();
            play.After(5);
        }

        play.After(500);

        Assert.Equal(["0 +A", "50 -A", "100 +A", "150 -A"], play.Take());
    }

    // Faster than a title can see, the presses do not pile up: nothing comes long after the last finger.
    [Fact]
    public void AVeryFastFingerLeavesNoRowOfPressesBehind()
    {
        using var play = new ControlPlay(TestPresets.With(s_a));
        for (var tap = 0; tap < 20; tap++)
        {
            play.Touch(0);
            play.After(10);
            play.Lift();
            play.After(10);
        }

        play.Take();
        play.After(1000);

        Assert.Equal(["450 -A"], play.Take()[^1..]);
        Assert.Equal(0, play.Later.Pending);
    }

    [Fact]
    public void TwoControlsWithOneKeyHoldItUntilBothAreFree()
    {
        var key = ControlAction.Key(Space);
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.B, key), TestPresets.Control(ControlFace.Blank, key, 100)));

        play.Touch(0, finger: 1);
        play.After(100);
        play.Touch(1, finger: 2);
        play.After(100);
        play.Lift(1);
        play.After(100);
        play.Lift(2);

        Assert.Equal(["0 +key 2c", "300 -key 2c"], play.Take());
    }

    // Another control that presses the same key again and again takes it from nobody, and goes on alone after that.
    [Theory]
    [InlineData(PressMode.Hold)]
    [InlineData(PressMode.Lock)]
    public void WhatOneControlHoldsStaysDownWhileAnotherOneRepeatsIt(PressMode press)
    {
        var key = ControlAction.Key(Space);
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.B, key) with { Press = press },
            TestPresets.Control(ControlFace.Blank, key, 100) with { Press = PressMode.Repeat }));

        play.Touch(1, finger: 2);
        play.After(70);
        play.Touch(0, finger: 1);
        play.After(300);
        play.Lift(1);
        if (press == PressMode.Lock)
        {
            play.After(200);
            play.Touch(0, finger: 1);
        }

        var got = play.Take();
        var free = press == PressMode.Lock ? 570 : 370;
        Assert.Equal(["0 +key 2c", "50 -key 2c", "100 +key 2c", $"{free} -key 2c"], got);
        play.After(120);
        play.Lift(2);
        play.After(500);

        Assert.Equal([$"{free + 50} +key 2c", $"{free + 100} -key 2c"], play.Take());
    }

    // The router knows who holds a button, so nobody takes it from another.
    [Fact]
    public void WhatAControlHoldsStaysDownWhenAnotherSourceLetsGoOfIt()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.B, ControlAction.Mouse(MousePart.Left)) with { Press = PressMode.Lock },
            TestPresets.Control(ControlFace.Blank, ControlAction.Key(Space), 100)));
        play.Touch(0, finger: 1);
        play.Lift(1);
        play.Touch(1, finger: 2);
        Assert.Equal(["0 +mouse Left", "0 +key 2c"], play.Take());
        play.After(100);

        // A mouse that clicks, and a mouse and a keyboard that go away. For a finger on the picture see
        // TouchToMouseTests.AControlAndAFingerDoNotLetGoOfEachOthersButton.
        play.Router.MouseButton(MouseButton.Left, true);
        play.Router.MouseButton(MouseButton.Left, false);
        play.Router.Key(Space, true);
        play.Router.ReleaseMouseButtons();
        play.Router.ReleaseKeys();
        Assert.Empty(play.Take());

        play.Lift(2);
        play.Touch(0, finger: 1);
        Assert.Equal(["100 -key 2c", "100 -mouse Left"], play.Take());
    }

    [Fact]
    public void ALockingControlHoldsFromOneTouchToTheNext()
    {
        using var play = new ControlPlay(TestPresets.With(s_a with { Press = PressMode.Lock }));

        play.Touch(0);
        play.After(100);
        play.Lift();
        play.After(1000);
        Assert.Equal(new ControlShown(IsHeld: false, IsLocked: true), play.Touches.ShownBy(0));
        play.Touch(0);
        Assert.Equal(new ControlShown(IsHeld: true, IsLocked: false), play.Touches.ShownBy(0));
        play.Lift();
        play.After(1000);

        Assert.Equal(["0 +A", "1100 -A"], play.Take());
    }

    // Ten times a second, with a pause as long as the press.
    [Theory]
    [InlineData(230, "250 -A")]
    [InlineData(270, "250 -A")]
    [InlineData(300, "350 -A")]
    public void ARepeatingControlPressesAgainAndAgain(int lifted, string last)
    {
        using var play = new ControlPlay(TestPresets.With(s_a with { Press = PressMode.Repeat }));

        play.Touch(0);
        play.After(lifted);
        play.Lift();
        play.After(1000);

        var got = play.Take();
        Assert.Equal(["0 +A", "50 -A", "100 +A", "150 -A", "200 +A", "250 -A"], got[..6]);
        Assert.Equal(last, got[^1]);
        Assert.Equal(0, play.Later.Pending);
    }

    [Fact]
    public void AThumbSlidesBetweenTheFourFaceButtons()
    {
        using var play = new ControlPlay(TestPresets.With(
            s_a,
            TestPresets.Control(ControlFace.B, ControlAction.Key(Space), 70),
            TestPresets.Control(ControlFace.Y, ControlAction.Pad(PadPart.Y), 140) with { Press = PressMode.Lock },
            TestPresets.Control(ControlFace.Blank, ControlAction.Pad(PadPart.X), -70)));

        play.Touch(0);
        play.After(100);
        play.Move(1);
        play.After(100);

        // Off all four, onto one that locks, and onto a button that is none of the four.
        play.Move(1, y: 60);
        play.After(100);
        play.Move(2);
        play.Move(3);
        play.After(100);
        play.Move(0);
        play.Lift();
        play.After(100);

        Assert.Equal(["0 +A", "100 -A", "100 +key 2c", "200 -key 2c", "400 +A", "450 -A"], play.Take());
    }

    [Theory]
    [InlineData(0, 0, "0 0")]
    [InlineData(1, 0, "1 0")]
    [InlineData(-1, 0, "-1 0")]
    [InlineData(0, -1, "0 1")]
    [InlineData(0, 1, "0 -1")]
    [InlineData(0.5, 0, "0.5 0")]
    [InlineData(3, 0, "1 0")]
    [InlineData(3, 3, "0.71 -0.71")]
    public void AStickGivesHowFarItIsPushed(double x, double y, string value)
    {
        using var play = new ControlPlay(TestPresets.With(s_stick));

        play.Touch(0);
        play.Move(0, x: x * Way, y: y * Way);
        play.Lift();

        Assert.Equal(value == "0 0" ? [] : [$"0 left {value}", "0 left 0 0"], play.Take());
    }

    [Fact]
    public void AStickAnswersByTheFeelOfItsSide()
    {
        var right = TestPresets.Control(ControlFace.RightStick, ControlAction.Pad(PadPart.LeftStick), 160);
        using var play = new ControlPlay(TestPresets.With(s_stick, right) with
        {
            LeftStick = new() { DeadZone = new(40, 60, 20) },
            RightStick = new() { DeadZone = new(0, 100, 0) },
        });

        play.Touch(0, x: 0.39 * Way);
        play.Move(0, x: 0.41 * Way);
        play.Move(0, x: 0.6 * Way);
        play.Lift();
        play.Touch(1, x: 0.4 * Way);

        Assert.Equal(["0 left 0.24 0", "0 left 1 0", "0 left 0 0", "0 left 0.4 0"], play.Take());
    }

    // Two sticks that send the same one, as nobody should make them.
    [Fact]
    public void OfTwoFingersOnOneStickOfTheGamepadTheLaterOneCounts()
    {
        using var play = new ControlPlay(TestPresets.With(
            s_stick, TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.LeftStick), 160)));

        play.Touch(0, finger: 1, x: Way);
        play.Touch(1, finger: 2, y: -40);
        play.Move(0, finger: 1, x: -Way);
        play.Lift(2);

        Assert.Equal(["0 left 1 0", "0 left 0 1", "0 left -1 0"], play.Take());
    }

    [Theory]
    [InlineData(ControlFace.LeftStick, PadPart.LeftStick, "0 left 1 0")]
    [InlineData(ControlFace.DPad, PadPart.DPad, "0 +DPadRight")]
    public void ASecondFingerOnAStickOrADPadDoesNothing(ControlFace face, PadPart part, string got)
    {
        using var play = new ControlPlay(TestPresets.With(TestPresets.Control(face, ControlAction.Pad(part))));

        play.Touch(0, finger: 1, x: Way);
        Assert.True(play.Touch(0, finger: 2, x: -40));
        play.Move(0, finger: 2, y: 40);
        play.Lift(2);
        play.After(500);

        Assert.Equal([got], play.Take());
    }

    [Fact]
    public void ASecondFingerOnTheWheelDoesNothing()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.Wheel, ControlAction.Mouse(MousePart.Wheel))));

        play.Touch(0, finger: 1);
        Assert.True(play.Touch(0, finger: 2));
        play.Move(0, finger: 2, y: 40);
        play.Lift(2);
        play.Move(0, finger: 1, y: -13);

        Assert.Equal(["0 wheel 1"], play.Take());
    }

    // The stick would take a finger that lands on nothing here.
    [Fact]
    public void AButtonBesideAStickThatFollowsTheFingerIsStillPressed()
    {
        using var play = new ControlPlay(TestPresets.With(
            s_stick, TestPresets.Control(ControlFace.Blank, ControlAction.Pad(PadPart.X), 100)) with
        {
            LeftStick = new() { FollowsFinger = true },
        });

        play.Touch(1);

        Assert.Equal(["0 +X"], play.Take());
        Assert.Equal((false, true), (play.Touches.ShownBy(0).IsHeld, play.Touches.ShownBy(1).IsHeld));
    }

    [Fact]
    public void AStickThatFollowsTheFingerHasItsMiddleWhereTheFingerLands()
    {
        var button = TestPresets.Control(ControlFace.Blank, ControlAction.Pad(PadPart.X), 100);
        using var play = new ControlPlay(TestPresets.With(s_stick, button) with
        {
            LeftStick = new() { FollowsFinger = true, DeadZone = StickDeadZone.None },
        });

        // Beside the stick, but not on another control, and not too far away.
        Assert.False(play.Touch(0, x: -121));
        Assert.True(play.Touch(0, x: -110));
        Assert.Empty(play.Take());
        var place = play.Touches.Places.All[0];
        Assert.Equal(new(place.X - 110, place.Y), play.Touches.ShownBy(0).Middle);
        play.Move(0, x: -110 + Way);
        Assert.Equal(["0 left 1 0"], play.Take());

        // It is taken, so the next finger is on the picture.
        Assert.False(play.Touch(0, finger: 2, x: -100));
        Assert.True(play.Touch(1, finger: 3));
        Assert.Equal(["0 +X"], play.Take());
        play.Lift();
        Assert.Null(play.Touches.ShownBy(0).Middle);
    }

    [Theory]
    [InlineData(PadPart.LeftStick, 100, true, "LeftThumb")]
    [InlineData(PadPart.LeftStick, 200, true, "LeftThumb")]
    [InlineData(PadPart.RightStick, 200, true, "RightThumb")]
    [InlineData(PadPart.LeftStick, 330, true, null)]
    [InlineData(PadPart.LeftStick, 200, false, null)]
    public void ADoubleTapPressesTheStick(PadPart stick, int pause, bool isOn, string? button)
    {
        var control = TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(stick));
        using var play = new ControlPlay(TestPresets.With(control) with { LeftStick = new() { DoubleTapPresses = isOn } });

        // The third touch begins a double tap of its own, also when it comes at once.
        for (var touch = 0; touch < 3; touch++)
        {
            play.Touch(0);
            play.After(pause / 2);
            play.Lift();
            play.After(pause / 2);
        }

        Assert.Equal(button is null ? [] : [$"{pause} +{button}", $"{pause + 50} -{button}"], play.Take());
    }

    [Fact]
    public void ATapFromBeforeEverythingWasLetGoIsNoHalfOfADoubleTap()
    {
        using var play = new ControlPlay(TestPresets.With(s_stick));

        play.Touch(0);
        play.Lift();
        play.Touches.LetGo();
        play.After(100);
        play.Touch(0);
        play.After(100);

        Assert.Empty(play.Take());
    }

    [Fact]
    public void AStickThatSendsKeysHasNoButtonForADoubleTap()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd))));

        play.Touch(0);
        play.Lift();
        play.Touch(0);
        play.Lift();
        play.After(100);

        Assert.Empty(play.Take());
    }

    // The light of an arm goes by what the title gets, not by how far the finger is out on one side alone.
    [Fact]
    public void TheArmsThatShowAreTheDirectionsThatAreSent()
    {
        PadButtons[] buttons = [PadButtons.DPadUp, PadButtons.DPadRight, PadButtons.DPadDown, PadButtons.DPadLeft];
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.DPad), 160)));
        for (var turn = 0; turn < 360; turn += 5)
        {
            for (var far = 0; far <= 60; far += 3)
            {
                var (up, right) = (far * Math.Cos(turn * Math.PI / 180), far * Math.Sin(turn * Math.PI / 180));
                Assert.True(play.Touch(0));
                play.Move(0, x: right, y: -up);
                play.After(1000);

                var sent = buttons.Select((button, at) => play.Pad!.Value.Buttons.HasFlag(button) ? 1 << at : 0).Sum();
                Assert.Equal((turn, far, sent), (turn, far, play.Touches.ShownBy(0).Arms));

                play.Lift();
                play.After(1000);
                Assert.Equal(0, play.Touches.ShownBy(0).Arms);
            }
        }
    }

    [Theory]
    [InlineData(0, -1, "DPadUp", "1a", "52", "1e")]
    [InlineData(1, -1, "DPadRight DPadUp", "07 1a", "4f 52", "1e 1f")]
    [InlineData(1, 0, "DPadRight", "07", "4f", "1f")]
    [InlineData(1, 1, "DPadDown DPadRight", "07 16", "4f 51", "1f 20")]
    [InlineData(0, 1, "DPadDown", "16", "51", "20")]
    [InlineData(-1, 1, "DPadDown DPadLeft", "04 16", "50 51", "20 21")]
    [InlineData(-1, 0, "DPadLeft", "04", "50", "21")]
    [InlineData(-1, -1, "DPadLeft DPadUp", "04 1a", "50 52", "1e 21")]
    [InlineData(0.4, -1, "DPadUp", "1a", "52", "1e")]
    [InlineData(0.43, -1, "DPadRight DPadUp", "07 1a", "4f 52", "1e 1f")]
    public void AStickOrADPadHoldsOneOrTwoOfFourDirections(
        double x, double y, string buttons, string wasd, string arrows, string digits)
    {
        (ControlAction Action, string Down)[] cases =
        [
            (ControlAction.Pad(PadPart.DPad), buttons),
            (ControlAction.Directions(DirectionKeys.Wasd), keys(wasd)),
            (ControlAction.Directions(DirectionKeys.Arrows), keys(arrows)),
            (ControlAction.Directions(DirectionKeys.Digits), keys(digits)),
        ];
        foreach (var (action, down) in cases)
        {
            foreach (var face in new[] { ControlFace.DPad, ControlFace.LeftStick })
            {
                using var play = new ControlPlay(TestPresets.With(TestPresets.Control(face, action)));

                play.Touch(0, x: 30 * x, y: 30 * y);
                Assert.Equal(down, string.Join(' ', play.Down));
                play.After(50);
                play.Lift();
                Assert.Empty(play.Down);
            }
        }

        static string keys(string usages) => string.Join(' ', usages.Split(' ').Select(usage => $"key {usage}"));
    }

    // From a quarter of the way on, and from the end of the dead zone where that is further out. A finger that rests
    // there does not press again and again, and the curve has no say.
    [Theory]
    [InlineData(10, 0.24, 0.26, 0.21, 0.19)]
    [InlineData(40, 0.39, 0.41, 0.36, 0.34)]
    public void AShortPushIsNoDirection(int inner, double before, double from, double still, double after)
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd))) with
        {
            LeftStick = new() { Curve = new(85, 0, 95, 0), DeadZone = new(inner, 100, 0) },
        });

        play.Touch(0, x: before * Way);
        Assert.Empty(play.Take());
        play.Move(0, x: from * Way);
        play.After(100);
        play.Move(0, x: still * Way);
        play.After(100);
        play.Move(0, x: after * Way);
        play.After(100);
        play.Move(0, x: before * Way);

        Assert.Equal(["0 +key 07", "200 -key 07"], play.Take());
    }

    // One way has 45 degrees and keeps the finger for 5 more. 22.5 degrees are 0.41 of the other side.
    [Fact]
    public void AFingerThatRestsBetweenTwoWaysPressesOnce()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.DPad))));

        play.Touch(0, x: 30, y: -11);
        foreach (var y in new[] { -14, -11, -15 })
        {
            play.After(100);
            play.Move(0, x: 30, y: y);
        }

        Assert.Equal(["0 +DPadRight"], play.Take());
        play.Move(0, x: 30, y: -17);
        play.After(100);
        play.Move(0, x: 30, y: -11);
        play.After(100);
        play.Move(0, x: 30, y: -9);

        Assert.Equal(["300 +DPadUp", "500 -DPadUp"], play.Take());

        // Straight to the other side.
        play.After(100);
        play.Move(0, x: -30);
        Assert.Equal(["600 -DPadRight", "600 +DPadLeft"], play.Take());
    }

    // A d-pad that sends a stick of the gamepad pushes it all the way, from the same place on and as steadily.
    [Fact]
    public void ADPadThatSendsAStickPushesItAllTheWayOrNotAtAll()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.LeftStick))));
        var way = 0.38 * 112;

        play.Touch(0, x: 0.24 * way);
        Assert.Empty(play.Take());
        play.Move(0, x: 0.26 * way);
        play.Move(0, x: 0.21 * way);
        Assert.Equal(["0 left 1 0"], play.Take());
        play.Move(0, x: 0.19 * way);

        Assert.Equal(["0 left 0 0"], play.Take());
    }

    [Fact]
    public void AStickHoldsItsSecondKeyAtItsEdge()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd)) with
            {
                EdgeAction = ControlAction.Key(Shift),
            }));

        play.Touch(0, x: 0.96 * Way);
        play.After(100);
        play.Move(0, x: 0.98 * Way);
        play.After(100);

        // A finger that rests at the edge does not press it again and again.
        play.Move(0, x: 0.91 * Way);
        play.After(100);
        play.Move(0, x: 0.89 * Way);
        play.After(100);
        play.Move(0, x: 2 * Way);
        play.After(100);
        play.Lift();

        Assert.Equal(
            ["0 +key 07", "100 +key e1", "300 -key e1", "400 +key e1", "500 -key 07", "500 -key e1"], play.Take());
    }

    // The same key for the edge and for a direction goes up once and down once.
    [Fact]
    public void ASecondKeyThatIsADirectionAsWellIsHeldOnce()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd)) with
            {
                EdgeAction = ControlAction.Key(0x07),
            }));

        play.Touch(0, x: Way);
        play.After(100);
        play.Lift();

        Assert.Equal(["0 +key 07", "100 -key 07"], play.Take());
    }

    // 900 counts a second for a stick at its edge at the usual speed.
    [Theory]
    [InlineData(50, 1, 0, 900, 0)]
    [InlineData(100, 0, 1, 0, 1800)]
    [InlineData(5, -1, 0, -90, 0)]
    [InlineData(50, 0, -0.5, 0, -450)]
    public void AStickMovesTheMouseForAsLongAsItIsPushed(int speed, double x, double y, int right, int down)
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move))) with
        {
            Mouse = new() { Speed = speed },
        });

        play.Touch(0, x: x * Way, y: y * Way);
        play.After(1000);
        play.Lift();
        var moved = play.Moved;

        // Every 8 ms, as long as that makes a whole count.
        Assert.InRange(play.Take().Length, speed < 10 ? 85 : 120, 125);
        play.After(1000);

        Assert.Equal((right, down), (moved.X, moved.Y), new Nearly(8));
        Assert.Equal(moved, play.Moved);
        Assert.Equal(0, play.Later.Pending);
    }

    // The view of a title does not jump when the app was held up.
    [Fact]
    public void AStickMovesTheMouseForATenthOfASecondAtMostAtOnce()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move))));

        play.Touch(0, x: Way);
        play.Stall(2000);
        play.After(0);

        Assert.Equal(["2000 move 90 0"], play.Take());
    }

    [Theory]
    [InlineData(-12, "")]
    [InlineData(-13, "0 wheel 1")]
    [InlineData(-40, "0 wheel 3")]
    [InlineData(27, "0 wheel -2")]
    public void TheWheelTurnsANotchForThirteenPoints(int y, string turned)
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.Wheel, ControlAction.Mouse(MousePart.Wheel))));

        play.Touch(0);
        play.Move(0, y: y);
        Assert.Equal(-y, play.Touches.ShownBy(0).Turn);
        Assert.Equal(turned.Length == 0 ? [] : [turned], play.Take());

        // What is left of a notch counts for the next one.
        play.Move(0, y: -52);
        play.Lift();
        Assert.Equal(4, play.Take().Prepend(turned).Sum(line => line.Length == 0 ? 0 : int.Parse(line[8..], Culture)));
    }

    [Fact]
    public void TheWheelCanBeTurnedRound()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.Wheel, ControlAction.Mouse(MousePart.Wheel))) with
        {
            Mouse = new() { WheelFollowsFinger = false },
        });

        play.Touch(0);
        play.Move(0, y: -13);

        Assert.Equal(["0 wheel -1"], play.Take());
    }

    // While a finger on the picture turns the view, a thumb on a button turns it too, and so can fire and aim.
    [Fact]
    public void AFingerOnAButtonTurnsTheViewAndStaysOnItsButton()
    {
        using var play = new ControlPlay(TestPresets.With(
            s_a,
            TestPresets.Control(ControlFace.B, ControlAction.Pad(PadPart.B), 60),
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick), -200),
            TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.DPad), 200),
            TestPresets.Control(ControlFace.Wheel, ControlAction.Mouse(MousePart.Wheel), 300)));
        play.Router.TouchMouse = new() { Movement = MouseMovement.Look, Speed = 100 };
        play.Touch(0);
        play.Take();

        play.Move(0, x: 60, y: 10);

        Assert.Equal(["0 move 180 30"], play.Take());
        Assert.True(play.Touches.ShownBy(0).IsHeld);
        Assert.False(play.Touches.ShownBy(1).IsHeld);
        for (var control = 2; control < 5; control++)
        {
            play.Touch(control, finger: control);
            play.Move(control, finger: control, y: -30);
        }

        Assert.Equal((0, 0), (play.Moved.X - 180, play.Moved.Y - 30));

        // With another movement it slides over to its neighbor, and nothing turns.
        play.Router.TouchMouse = new() { Movement = MouseMovement.Trackpad };
        play.Move(0, x: 60);
        Assert.True(play.Touches.ShownBy(1).IsHeld);
        Assert.Equal((180, 30), play.Moved);
    }

    [Fact]
    public void AControlOfTheAppAsksForItWhenTheFingerLiftsOnIt()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.Blank, ControlAction.App(AppControl.Keyboard)),
            TestPresets.Control(ControlFace.A, ControlAction.App(AppControl.Menu), 100),
            TestPresets.Control(ControlFace.B, ControlAction.Pad(PadPart.B), 170)));

        play.Touch(0);
        Assert.Empty(play.Asked);
        play.Lift();
        play.Touch(1);
        play.Lift();
        Assert.Equal([AppControl.Keyboard, AppControl.Menu], play.Asked);

        // One that lifts elsewhere, that iOS takes back, or that began on another button asks for nothing.
        play.Touch(0);
        play.Move(0, x: 50);
        play.Lift();
        play.Touch(0);
        play.Touches.Cancelled(1);
        play.Touch(2);
        play.Move(1);
        play.Lift();
        play.After(100);
        Assert.Equal(2, play.Asked.Count);
        Assert.Equal(["0 +B", "50 -B"], play.Take());
    }

    [Fact]
    public void WhatAControlShowsIsToldOnceForEachChange()
    {
        using var play = new ControlPlay(TestPresets.With(s_a, s_stick with { X = 160 }));
        var told = new List<int[]>();
        play.Touches.ControlsChanged += (_, e) => told.Add([.. e.Controls]);

        play.Touch(0, finger: 1);
        play.Move(0, finger: 1, x: 2);
        play.Touch(1, finger: 2, x: Way / 2);
        Assert.Equal(new ControlShown(IsHeld: true), play.Touches.ShownBy(0));
        Assert.Equal((true, 0.5, 0.0), (play.Touches.ShownBy(1).IsHeld, Math.Round(play.Touches.ShownBy(1).PushX, 9), play.Touches.ShownBy(1).PushY));
        play.Touches.LetGo();

        Assert.Equal([[0], [1], [0, 1]], told);
        Assert.Equal((default, default), (play.Touches.ShownBy(0), play.Touches.ShownBy(1)));
    }

    [Fact]
    public void ATitleGetsAGamepadOnlyWhereAControlSendsOne()
    {
        using var play = new ControlPlay(ShippedPresets.Find(ShippedPresets.ToKeyboardMouse)!);
        Assert.Null(play.Pad);

        play.Touches.Show(ControlPlay.On(ShippedPresets.Find(ShippedPresets.FullScreen)!));
        Assert.Equal(["0 gamepad"], play.Take());
        play.Touches.Show(ControlPlay.On(ShippedPresets.Find(ShippedPresets.Shooter)!));
        Assert.Equal(["0 no gamepad"], play.Take());

        // The gamepad that the app draws today sends one.
        play.Touches.Dispose();
        Assert.Equal(["0 gamepad"], play.Take());
    }

    private static IFormatProvider Culture => System.Globalization.CultureInfo.InvariantCulture;

    private sealed class Nearly(int within) : IEqualityComparer<(int X, int Y)>
    {
        public bool Equals((int X, int Y) one, (int X, int Y) other) =>
            Math.Abs(one.X - other.X) <= within && Math.Abs(one.Y - other.Y) <= within;

        public int GetHashCode((int X, int Y) one) => 0;
    }
}
