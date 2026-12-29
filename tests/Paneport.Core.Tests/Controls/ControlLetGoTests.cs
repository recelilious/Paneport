// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// Nothing stays pressed (C-0008 section 7).
public sealed class ControlLetGoTests
{
    private const int Shift = 0xe1;

    // One of everything that can be held: a button, one that locks, one that repeats, a stick of the gamepad, one that
    // sends keys, one that moves the mouse, a press that has not come up yet, and a macro that holds a key.
    private static readonly ControlPreset s_all = TestPresets.With(
        TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.A), -400),
        TestPresets.Control(ControlFace.Blank, ControlAction.Key(0x15), -330) with { Press = PressMode.Lock },
        TestPresets.Control(ControlFace.Blank, ControlAction.Mouse(MousePart.Left), -260) with { Press = PressMode.Repeat },
        TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick), -120),
        TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd), 40) with
        {
            EdgeAction = ControlAction.Key(Shift),
        },
        TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move), 200),
        TestPresets.Control(ControlFace.B, ControlAction.Pad(PadPart.RightTrigger), 300),
        TestPresets.Control(ControlFace.Blank, ControlAction.Macro(0), 400)) with
    {
        Macros =
        [
            new("Hold", MacroPlay.UntilNextTouch, [MacroStep.Down(ControlAction.Key(0x09)), MacroStep.Wait(5000)]),
        ],
    };

    // What lets go, and what brings the controls back.
    private static readonly (string What, Action<ControlPlay> LetsGo, Action<ControlPlay> ComesBack)[] s_cases =
    [
        ("the menu opens", play => play.Router.IsBlocked = true, play => play.Router.IsBlocked = false),
        ("the app's keyboard opens", play => play.Router.IsTyping = true, play => play.Router.IsTyping = false),
        ("the preset changes", play => play.Touches.Show(ControlPlay.On(s_all with { Name = "Another" })), _ => { }),
        ("the phone is turned", play => play.Touches.Show(new ControlPlaces(s_all, 956, 440, 62, 0, 62, 21)), _ => { }),
        ("a controller connects", play => play.Router.Connected(s_all), play => play.Router.Disconnected(s_all)),
        ("the controls are turned off",
            play => play.Router.ShowsOnScreenGamepad = false, play => play.Router.ShowsOnScreenGamepad = true),
        ("the app is no longer active", play => play.Router.ReleaseAll(), _ => { }),
        ("the title is asked to close", play => play.Router.TryAskToClose(), _ => { }),
        ("the title ends", play => play.Router.IsActive = false, play => play.Router.IsActive = true),
        ("the controls are adjusted", play => play.Touches.LetGo(), _ => { }),
        ("the view goes", play => play.Touches.Dispose(), _ => { }),
    ];

    public static TheoryData<string> Cases { get; } = [.. s_cases.Select(one => one.What)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void EverythingIsLetGoAtOnce(string what)
    {
        var (_, letsGo, comesBack) = s_cases.Single(one => one.What == what);
        using var play = new ControlPlay(s_all);
        HoldAll(play);
        Assert.Equal(["A", "RT", "key 07", "key 09", "key 15", "key e1", "mouse Left"], play.Down);
        Assert.Equal((short)32767, play.Pad?.LeftX);
        play.Take();

        letsGo(play);

        // At this moment, without the rest of the shortest press, and with nothing left that a timer would send.
        Assert.Empty(play.Down);
        Assert.True(play.Pad is null || play.Pad == PadState.Neutral);
        Assert.All(play.Take(), line => Assert.StartsWith("112 ", line, StringComparison.Ordinal));
        Assert.Equal(0, play.Later.Pending);
        Assert.All(Enumerable.Range(0, 8), control => Assert.Equal(default, play.Touches.ShownBy(control)));

        // The fingers that are still down count for nothing, also when the controls are back.
        comesBack(play);
        play.Take();
        for (var finger = 0; finger < 8; finger++)
        {
            play.Move(3, finger, x: 20);
            play.Lift(finger);
        }

        play.After(1000);
        Assert.Empty(play.Take());
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AFingerThatComesLaterCountsAgain(string what)
    {
        var (_, letsGo, comesBack) = s_cases.Single(one => one.What == what);
        using var play = new ControlPlay(s_all);
        HoldAll(play);
        letsGo(play);
        comesBack(play);
        play.Take();
        if (what == "the view goes")
        {
            return;
        }

        // What was locked is not, so the first touch locks it again.
        play.Touch(0, finger: 10);
        play.Touch(1, finger: 11);
        play.Lift(11);

        Assert.Equal(["112 +A", "112 +key 15"], play.Take());
    }

    // While the menu or the app's keyboard is open, a controller plays or the user turned the controls off, a finger
    // is on the picture.
    [Fact]
    public void WhileTheControlsAreAwayNoFingerIsOnThem()
    {
        using var play = new ControlPlay(s_all);
        foreach (var (what, letsGo, comesBack) in s_cases.Where(one => one.What
            is "the menu opens" or "the app's keyboard opens" or "a controller connects" or "the controls are turned off" or "the title ends"))
        {
            letsGo(play);
            Assert.False(play.Touch(0), what);
            comesBack(play);
            Assert.True(play.Touch(0), what);
            play.Lift();
            play.After(100);
        }
    }

    // View and Menu that are held for half a second open the menu. After a moment in which the main thread was busy that
    // is found out while another finger moves, between what the finger lets go and what it presses next.
    [Theory]
    [InlineData(ControlFace.A, "600 +key 07")]
    [InlineData(ControlFace.DPad, "600 +DPadUp")]
    public void AMenuThatOpensWhileAFingerMovesLeavesNothingPressed(ControlFace face, string pressedNext)
    {
        var isDPad = face == ControlFace.DPad;
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.View, ControlAction.Pad(PadPart.View), -200),
            TestPresets.Control(ControlFace.Menu, ControlAction.Pad(PadPart.Menu), -120),
            TestPresets.Control(face, ControlAction.Pad(isDPad ? PadPart.DPad : PadPart.A)),
            TestPresets.Control(ControlFace.B, ControlAction.Key(0x07), 120)));
        play.Router.MenuRequested += (_, _) => play.Router.IsBlocked = true;
        play.Touch(0, finger: 1);
        play.Touch(1, finger: 2);
        play.Touch(2, finger: 3, x: isDPad ? 30 : 0);
        play.Stall(600);

        moveOn(play.Move);

        Assert.True(play.Router.IsBlocked);
        Assert.Empty(play.Down);
        play.Router.IsBlocked = false;
        play.Take();
        moveOn((control, finger, x, y) => play.Touch(control, finger + 1, x, y));
        Assert.Equal([pressedNext], play.Take());

        void moveOn(Action<int, long, double, double> move) => move(isDPad ? 2 : 3, 3, 0, isDPad ? -30 : 0);
    }

    // The same between the button of a double tap and the push of its stick, and with a menu that shows other controls.
    [Fact]
    public void AMenuThatADoubleTapOpensMayShowFewerControls()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.View, ControlAction.Pad(PadPart.View), -200),
            TestPresets.Control(ControlFace.Menu, ControlAction.Pad(PadPart.Menu), -120),
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick), 60)));
        var fewer = ControlPlay.On(TestPresets.With(TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.A))));
        play.Router.MenuRequested += (_, _) => play.Touches.Show(fewer);
        play.Touch(0, finger: 1);
        play.Touch(1, finger: 2);
        play.After(400);
        play.Touch(2, finger: 3);
        play.Lift(3);
        play.Stall(200);

        Assert.True(play.Touch(2, finger: 4, x: 30));

        Assert.Same(fewer, play.Touches.Places);
        Assert.Empty(play.Down);
        Assert.Equal(0, play.Later.Pending);
    }

    // A few hundred games of fingers that do anything: whatever they did, nothing stays down after them, no press and
    // no pause is shorter than 50 ms unless everything was let go, and no control still shows a finger.
    [Fact]
    public void WhateverTheFingersDoNothingStaysPressed()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            var preset = TestPresets.Random(seed);
            using var play = new ControlPlay(preset);
            var changed = new Dictionary<string, double>();
            for (var step = 0; step < 60; step++)
            {
                var finger = random.Next(5);
                var (x, y) = (random.NextDouble() * 874, random.NextDouble() * 402);
                switch (random.Next(8))
                {
                    case 0 or 1 or 2:
                        play.Touches.Began(finger, x, y);
                        break;
                    case 3 or 4:
                        play.Touches.Moved(finger, x, y);
                        break;
                    case 5:
                        play.Touches.Ended(finger);
                        break;
                    case 6:
                        play.Touches.Cancelled(finger);
                        break;
                    default:
                        play.After(random.Next(1, 70));
                        break;
                }

                Check(play, changed, seed);
            }

            for (var finger = 0; finger < 5; finger++)
            {
                play.Touches.Ended(finger);
            }

            // A macro that runs once ends by itself.
            play.After(11_000);
            Check(play, changed, seed);

            // Each locked control, and each macro that runs on, lets go at its next touch.
            for (var control = 0; control < preset.Controls.Count; control++)
            {
                for (var tries = 0; tries < 2 && isOn(control); tries++)
                {
                    play.Touch(control);
                    play.Lift();
                }
            }

            if (Enumerable.Range(0, preset.Controls.Count).Any(isOn))
            {
                // One that lies wholly below another cannot be reached.
                play.Touches.LetGo();
                changed.Clear();
            }

            play.After(11_000);
            Check(play, changed, seed);
            Assert.DoesNotContain(Enumerable.Range(0, preset.Controls.Count), isOn);
            Assert.True(play.Down.Count == 0, $"{seed}: {string.Join(' ', play.Down)}");
            Assert.True(play.Pad is null || play.Pad == PadState.Neutral, $"{seed}");
            Assert.Equal(0, play.Later.Pending);

            bool isOn(int control) => play.Touches.ShownBy(control) is { IsHeld: true } or { IsLocked: true };
        }
    }

    private static void Check(ControlPlay play, Dictionary<string, double> changed, int seed)
    {
        foreach (var line in play.Take())
        {
            var parts = line.Split(' ', 2);
            if (parts[1][0] is not ('+' or '-'))
            {
                continue;
            }

            var (at, name) = (double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), parts[1][1..]);
            // The NumLock that goes before a digit of the number pad is down and up in one batch.
            var known = changed.TryGetValue(name, out var before);
            if (name != "key 53" || !known || at != before)
            {
                Assert.True(!known || at - before >= 50, $"{seed}: {line} after {before}");
            }

            changed[name] = at;
        }
    }

    private static void HoldAll(ControlPlay play)
    {
        play.Touch(0, finger: 0);
        play.Touch(1, finger: 1);
        play.Lift(1);
        play.Touch(2, finger: 2);
        play.Touch(3, finger: 3, x: 60);
        play.Touch(4, finger: 4, x: 60);
        play.Touch(5, finger: 5, x: 60);
        play.Touch(7, finger: 7);
        play.After(105);

        // A tap whose press is not over yet.
        play.Touch(6, finger: 6);
        play.After(7);
        play.Lift(6);
    }
}
