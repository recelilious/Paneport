// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// A real controller works by the title's gamepad preset (docs/design/control-presets.md).
public sealed class ControllerPlayTests
{
    private const int KeyR = 0x15;
    private const int Shift = 0xe1;
    private const int W = 0x1a;
    private const int A = 0x04;
    private const int D = 0x07;

    // One of everything that a controller can hold by a preset: a key, one that locks, one that repeats, a trigger on
    // another part of the gamepad, a d-pad and a stick on keys, a stick that moves the mouse, and a part of the
    // gamepad that does its own.
    private static readonly ControlPreset s_all = TestPresets.With(
        TestPresets.Control(ControlFace.A, ControlAction.Key(KeyR)),
        TestPresets.Control(ControlFace.B, ControlAction.Key(0x16)) with { Press = PressMode.Lock },
        TestPresets.Control(ControlFace.X, ControlAction.Mouse(MousePart.Left)) with { Press = PressMode.Repeat },
        TestPresets.Control(ControlFace.LeftTrigger, ControlAction.Pad(PadPart.RightShoulder)),
        TestPresets.Control(ControlFace.LeftShoulder, ControlAction.Pad(PadPart.LeftShoulder)) with { Press = PressMode.Lock },
        TestPresets.Control(ControlFace.DPad, ControlAction.Directions(DirectionKeys.Arrows)),
        TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd)) with
        {
            EdgeAction = ControlAction.Key(Shift),
        },
        TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move)),
        TestPresets.Control(ControlFace.Y, ControlAction.Pad(PadPart.Y)));

    private static readonly PadState s_everything = new(
        PadButtons.A | PadButtons.B | PadButtons.X | PadButtons.LeftShoulder | PadButtons.DPadUp,
        LeftTrigger: 255, LeftY: 32767, RightX: 32767);

    private static readonly (string What, Action<Rig> LetsGo)[] s_cases =
    [
        ("the menu opens", rig => rig.Router.IsBlocked = true),
        ("the app's keyboard opens", rig => rig.Router.IsTyping = true),
        ("the app is no longer active", rig => rig.Router.ReleaseAll()),
        ("the title is asked to close", rig => rig.Router.TryAskToClose()),
        ("the title ends", rig => rig.Router.IsActive = false),
        ("the preset changes", rig => rig.Router.ControllerPreset = s_all with { Name = "Another" }),
        ("the preset goes", rig => rig.Router.ControllerPreset = null),
        ("another controller connects", rig => rig.Router.Connected(new object())),
        ("the controller disconnects", rig => rig.Router.Disconnected(rig.One)),
    ];

    public static TheoryData<string> Cases { get; } = [.. s_cases.Select(one => one.What)];

    public static TheoryData<ControlFace> ButtonFaces { get; } =
    [
        .. Enumerable.Range(0, (int)ControlFace.Menu + 1).Select(face => (ControlFace)face),
    ];

    public static TheoryData<int, int> Feels { get; } = new(
        from curve in Enumerable.Range(0, 4) from zone in Enumerable.Range(0, 4) select (curve, zone));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void APresetWhosePartsDoTheirOwnChangesNothing(int seed)
    {
        // The shipped one with all parts, one with a single control, so that the others have none, and two that have
        // no part of a controller.
        var raw = new StickFeel { DeadZone = StickDeadZone.None };
        foreach (var preset in new[]
        {
            ShippedPresets.Find(ShippedPresets.FullScreen)! with { LeftStick = raw, RightStick = raw },
            TestPresets.With(TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.A))),
            TestPresets.With(),
            TestPresets.With(TestPresets.Control(ControlFace.Blank, ControlAction.Key(KeyR))),
        })
        {
            var (plain, played) = (new Rig(null), new Rig(preset));
            var random = new Random(seed);
            var state = PadState.Neutral;
            for (var step = 0; step < 3000; step++)
            {
                state = Next(random, state);
                var what = random.Next(40);
                foreach (var rig in new[] { plain, played })
                {
                    switch (what)
                    {
                        case 0:
                            rig.Router.IsBlocked = !rig.Router.IsBlocked;
                            break;
                        case 1:
                            rig.Router.ReleaseAll();
                            break;
                        case 2:
                            rig.Router.IsTyping = !rig.Router.IsTyping;
                            break;
                        case 3:
                            rig.Router.Disconnected(rig.One);
                            rig.Router.Connected(rig.One);
                            break;
                        case 4:
                            rig.Router.IsActive = !rig.Router.IsActive;
                            break;
                        case 6:
                            rig.After(600);
                            break;
                    }

                    rig.Router.Update(rig.One, state);
                    if (what == 5 && rig == played)
                    {
                        rig.Router.ControllerPreset = rig.Router.ControllerPreset is null ? preset : null;
                    }
                }

                Assert.Equal(plain.Sink.Take(), played.Sink.Take());
            }
        }
    }

    [Theory]
    [MemberData(nameof(ButtonFaces))]
    public void APartWithAnotherActionSendsThatInItsPlace(ControlFace face)
    {
        var rig = new Rig(TestPresets.With(
            TestPresets.Control(face, ControlAction.Key(KeyR)),
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick))));

        rig.Send(Holding(face));

        Assert.Equal(["key 15"], rig.Down);
        Assert.Equal(PadState.Neutral, rig.Pads[0]);
        rig.Send(PadState.Neutral);
        Assert.Equal(["key 15"], rig.Down);
        rig.After(50);
        Assert.Empty(rig.Down);
    }

    [Theory]
    [MemberData(nameof(ButtonFaces))]
    public void APartWithoutAControlDoesItsOwn(ControlFace face)
    {
        var other = face == ControlFace.A ? ControlFace.B : ControlFace.A;
        var rig = new Rig(TestPresets.With(
            TestPresets.Control(other, ControlAction.Key(KeyR)),
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick))));

        rig.Send(Holding(face));

        Assert.Equal(Holding(face), rig.Pads[0]);
        Assert.Empty(rig.Down);
    }

    [Fact]
    public void APartCanSendAnotherPartOfTheGamepad()
    {
        var rig = new Rig(TestPresets.With(
            TestPresets.Control(ControlFace.B, ControlAction.Pad(PadPart.A)),
            TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.LeftTrigger))));

        rig.Send(new PadState(PadButtons.B));
        Assert.Equal(new PadState(PadButtons.A), rig.Pads[0]);
        rig.Send(new PadState(PadButtons.A | PadButtons.B));
        Assert.Equal(new PadState(PadButtons.A, LeftTrigger: 255), rig.Pads[0]);

        rig.After(60);
        rig.Send(PadState.Neutral);
        Assert.Equal(PadState.Neutral, rig.Pads[0]);
    }

    [Fact]
    public void ATriggerIsPressedFromHalfOfItsWayAndLetGoBelowTwoFifths()
    {
        var rig = new Rig(TestPresets.With(
            TestPresets.Control(ControlFace.RightTrigger, ControlAction.Key(KeyR)),
            TestPresets.Control(ControlFace.A, ControlAction.Pad(PadPart.A))));

        foreach (var (way, isDown) in new[] { (127, false), (128, true), (102, true), (101, false), (127, false), (255, true), (0, false) })
        {
            rig.Send(new PadState(RightTrigger: (byte)way));
            rig.After(100);
            Assert.Equal(isDown, rig.Down.Count == 1);
            Assert.Equal(PadState.Neutral, rig.Pads[0]);
        }
    }

    [Theory]
    [MemberData(nameof(Feels))]
    public void AStickAnswersAsAFingerOnTheScreenDoes(int curve, int zone)
    {
        var preset = TestPresets.With(TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.RightStick)))
            with
        {
            LeftStick = new()
            {
                Curve = new[] { StickCurve.Line, StickCurve.Soft, StickCurve.Fine, StickCurve.Fast }[curve],
                DeadZone = new[] { StickDeadZone.None, StickDeadZone.Small, StickDeadZone.Normal, StickDeadZone.Large }[zone],
            },
        };
        var rig = new Rig(preset);
        using var screen = new ControlPlay(preset);
        screen.Touch(0);
        var way = ControlTouches.WayOfAStick * screen.Touches.Places.All[0].Width;

        foreach (var (x, y) in new[] { (0.05, 0.0), (0.15, 0.1), (0.5, 0.0), (0.4, -0.6), (0.93, 0.0), (1.0, 0.0), (-0.8, 0.9) })
        {
            screen.Move(0, x: x * way, y: -y * way);
            rig.Send(new PadState(LeftX: PadMapping.ToAxis((float)x), LeftY: PadMapping.ToAxis((float)y)));
            var finger = screen.Pad ?? PadState.Neutral;
            var controller = rig.Pads[0];
            Assert.InRange(controller.RightX - finger.RightX, -3, 3);
            Assert.InRange(controller.RightY - finger.RightY, -3, 3);
            Assert.Equal((0, 0), (controller.LeftX, controller.LeftY));
        }
    }

    // The page of the stick shows this curve, also for the feel that nobody changed.
    [Theory]
    [MemberData(nameof(Feels))]
    public void AStickThatDoesItsOwnGoesThroughItsFeelToo(int curve, int zone)
    {
        var feel = new StickFeel
        {
            Curve = new[] { StickCurve.Line, StickCurve.Soft, StickCurve.Fine, StickCurve.Fast }[curve],
            DeadZone = new[] { StickDeadZone.None, StickDeadZone.Small, StickDeadZone.Normal, StickDeadZone.Large }[zone],
        };
        var stick = TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick));
        var rig = new Rig(TestPresets.With(stick) with { LeftStick = feel });

        foreach (var push in new[] { 0.04, 0.08, 0.3, 0.6, 0.94, 1.0 })
        {
            rig.Send(new PadState(LeftX: PadMapping.ToAxis((float)push), RightX: 700));

            Assert.InRange(rig.Pads[0].LeftX - (feel.AnswerTo(push) * short.MaxValue), -4, 4);
            Assert.Equal(700, rig.Pads[0].RightX);
        }
    }

    [Fact]
    public void AStickHoldsDirectionKeysAndAnotherOneAtItsEdge()
    {
        var rig = new Rig(s_all);

        rig.Send(new PadState(LeftY: 16000));
        Assert.Equal(["key 1a"], rig.Down);
        rig.Send(new PadState(LeftX: 23170, LeftY: 23170));
        rig.After(60);
        Assert.Equal(["key 07", "key 1a", "key e1"], rig.Down);
        rig.Send(new PadState(LeftY: 30000));
        rig.After(60);
        Assert.Equal(["key 1a", "key e1"], rig.Down);
        rig.Send(new PadState(LeftY: 16000));
        rig.After(60);
        Assert.Equal(["key 1a"], rig.Down);
        rig.Send(PadState.Neutral);
        rig.After(60);
        Assert.Empty(rig.Down);
        Assert.Equal(PadState.Neutral, rig.Pads[0]);
    }

    // A real stick never rests quite still.
    [Fact]
    public void AStickThatRestsWhereADirectionBeginsKeepsWhatItHolds()
    {
        var rig = new Rig(s_all);
        push(0.26, 0);
        Assert.Equal(["key 1a"], rig.Down);
        foreach (var (length, degrees) in new[] { (0.24, 0), (0.21, 5), (0.25, 0), (0.6, 21), (0.6, 26), (0.6, 20) })
        {
            push(length, degrees);
            Assert.Equal(["key 1a"], rig.Down);
        }

        push(0.6, 29);
        Assert.Equal(["key 07", "key 1a"], rig.Down);
        push(0.6, 19);
        Assert.Equal(["key 07", "key 1a"], rig.Down);
        push(0.21, 0);
        Assert.Equal(["key 1a"], rig.Down);

        // Once everything was let go, it has to go as far as at first.
        rig.Router.ReleaseAll();
        push(0.22, 0);
        Assert.Empty(rig.Down);
        push(0.26, 0);
        Assert.Equal(["key 1a"], rig.Down);
        push(0.19, 0);
        Assert.Empty(rig.Down);

        void push(double length, double degrees)
        {
            var (across, up) = Math.SinCos(degrees * Math.PI / 180);
            rig.Send(new PadState(
                LeftX: PadMapping.ToAxis((float)(length * across)), LeftY: PadMapping.ToAxis((float)(length * up))));
            rig.After(60);
        }
    }

    [Fact]
    public void TheDPadHoldsDirectionKeysOrPushesAStick()
    {
        var rig = new Rig(s_all);
        rig.Send(new PadState(PadButtons.DPadUp | PadButtons.DPadLeft));
        Assert.Equal(["key 50", "key 52"], rig.Down);
        Assert.Equal(PadState.Neutral, rig.Pads[0]);

        var stick = new Rig(TestPresets.With(
            TestPresets.Control(ControlFace.DPad, ControlAction.Pad(PadPart.LeftStick)),
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick))));
        stick.Send(new PadState(PadButtons.DPadRight, LeftY: 500));
        Assert.Equal(new PadState(LeftX: 32767), stick.Pads[0]);
        stick.Send(new PadState(LeftY: 500));
        Assert.Equal(new PadState(LeftY: 500), stick.Pads[0]);
    }

    [Fact]
    public void AStickMovesTheMouseAtTheSpeedOfThePreset()
    {
        var rig = new Rig(s_all with { Mouse = s_all.Mouse with { Speed = 100 } });

        rig.Send(new PadState(RightX: 32767));
        rig.After(1000);

        Assert.InRange(rig.Moved, 1780, 1800);
        rig.Send(PadState.Neutral);
        var moved = rig.Moved;
        rig.After(500);
        Assert.Equal(moved, rig.Moved);
        Assert.Equal(0, rig.Later.Pending);
    }

    [Fact]
    public void ALockHoldsFromOnePressToTheNextAndARepeatPressesAgain()
    {
        var rig = new Rig(s_all);

        rig.Send(new PadState(PadButtons.B));
        rig.Send(PadState.Neutral);
        rig.After(500);
        Assert.Equal(["key 16"], rig.Down);
        rig.Send(new PadState(PadButtons.B));
        Assert.Empty(rig.Down);
        rig.Send(PadState.Neutral);

        rig.Send(new PadState(PadButtons.X));
        rig.After(299);
        rig.Send(PadState.Neutral);
        rig.After(500);
        Assert.Equal(3, rig.Sink.Events.Count(e => e.Kind == InputEventKind.MouseButton && e.State == 1));
        Assert.Empty(rig.Down);
    }

    [Fact]
    public void AnAppActionIsAskedForAsTheButtonGoesUp()
    {
        var rig = new Rig(TestPresets.With(TestPresets.Control(ControlFace.View, ControlAction.App(AppControl.Keyboard))));

        rig.Send(new PadState(PadButtons.View));
        Assert.Empty(rig.Asked);
        rig.Send(PadState.Neutral);
        Assert.Equal([AppControl.Keyboard], rig.Asked);

        // One that was let go of by the menu in between asks nothing.
        rig.Send(new PadState(PadButtons.View));
        rig.Router.IsBlocked = true;
        rig.Router.IsBlocked = false;
        rig.Send(PadState.Neutral);
        Assert.Single(rig.Asked);
    }

    [Fact]
    public void TheChordOfTheMenuStaysOnTheRawButtons()
    {
        var rig = new Rig(TestPresets.With(
            TestPresets.Control(ControlFace.View, ControlAction.Key(KeyR)),
            TestPresets.Control(ControlFace.Menu, ControlAction.None)));
        var asked = 0;
        rig.Router.MenuRequested += (_, _) =>
        {
            asked++;
            rig.Router.IsBlocked = true;
        };

        rig.Send(new PadState(PadButtons.View | PadButtons.Menu));
        rig.After(500);

        Assert.Equal(1, asked);
        Assert.Empty(rig.Down);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NothingStaysPressed(string what)
    {
        var (_, letsGo) = s_cases.Single(one => one.What == what);
        var rig = new Rig(s_all);
        var two = new object();
        rig.Router.Connected(two);
        rig.Send(s_everything);
        rig.Router.Update(two, s_everything);
        rig.After(10);
        Assert.Equal(["key 15", "key 16", "key 1a", "key 52", "key e1", "mouse Left"], rig.Down);

        letsGo(rig);

        Assert.Empty(rig.Down);
        Assert.All(rig.Pads.Values, pad => Assert.Equal(PadButtons.None, pad.Buttons));
        var moved = rig.Moved;
        rig.After(1000);
        Assert.Empty(rig.Down);
        Assert.Equal(moved, rig.Moved);
        Assert.Equal(0, rig.Later.Pending);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AButtonThatWasHeldCountsOnlyAfterItWasUp(string what)
    {
        if (what is "the controller disconnects" or "the preset goes")
        {
            return;
        }

        var (_, letsGo) = s_cases.Single(one => one.What == what);
        var rig = new Rig(s_all);
        var held = new PadState(PadButtons.A | PadButtons.LeftShoulder, LeftTrigger: 255);
        rig.Send(held);
        letsGo(rig);
        rig.Router.IsBlocked = false;
        rig.Router.IsTyping = false;
        rig.Router.IsActive = true;

        rig.Send(held with { RightX = 1 });
        rig.After(100);
        Assert.Empty(rig.Down);
        Assert.Equal(PadButtons.None, rig.Pads[0].Buttons);

        rig.Send(PadState.Neutral);
        rig.Send(held);
        Assert.Equal(["key 15"], rig.Down);
        Assert.Equal(PadButtons.LeftShoulder | PadButtons.RightShoulder, rig.Pads[0].Buttons);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void NothingIsDownAfterAnyInput(int seed)
    {
        var rig = new Rig(s_all);
        var two = new object();
        rig.Router.Connected(two);
        var random = new Random(seed);
        var (one, other) = (PadState.Neutral, PadState.Neutral);
        for (var step = 0; step < 4000; step++)
        {
            one = Next(random, one);
            other = Next(random, other);
            switch (random.Next(30))
            {
                case 0:
                    rig.Router.IsBlocked = !rig.Router.IsBlocked;
                    break;
                case 1:
                    rig.Router.ReleaseAll();
                    break;
                case 2:
                    rig.Router.IsTyping = !rig.Router.IsTyping;
                    break;
                case 3:
                    rig.Router.Disconnected(two);
                    rig.Router.Connected(two);
                    break;
                case 4:
                    rig.Router.ControllerPreset = random.Next(2) == 0 ? s_all with { } : TestPresets.Random(step);
                    break;
                case 5:
                    rig.Router.ControllerPreset = s_all;
                    break;
                case 6:
                    rig.After(random.Next(200));
                    break;
            }

            rig.Send(one);
            rig.Router.Update(two, other);
        }

        rig.Router.IsBlocked = false;
        rig.Router.IsTyping = false;
        rig.Router.ControllerPreset = s_all;
        rig.Send(PadState.Neutral);
        rig.Router.Update(two, PadState.Neutral);
        rig.After(200);

        // What a lock holds is down by the player's wish; another preset ends it.
        rig.Router.ControllerPreset = null;
        rig.After(200);
        Assert.Empty(rig.Down);
        Assert.All(rig.Pads.Values, pad => Assert.Equal(PadState.Neutral, pad));
        Assert.Equal(0, rig.Later.Pending);
    }

    [Fact]
    public void TwoControllersDoNotLetGoOfEachOthersKeys()
    {
        var rig = new Rig(s_all);
        var two = new object();
        rig.Router.Connected(two);

        rig.Send(new PadState(PadButtons.A));
        rig.Router.Update(two, new PadState(PadButtons.A));
        rig.After(60);
        rig.Send(PadState.Neutral);
        rig.After(60);
        Assert.Equal(["key 15"], rig.Down);
        rig.Router.Update(two, PadState.Neutral);
        Assert.Empty(rig.Down);
    }

    [Fact]
    public void AControllerThatGoesTakesTheKeysOfTheOthersWithIt()
    {
        var rig = new Rig(s_all);
        var two = new object();
        rig.Router.Connected(two);
        rig.Send(new PadState(PadButtons.A | PadButtons.B | PadButtons.Y));
        Assert.Equal(["key 15", "key 16"], rig.Down);

        rig.Router.Disconnected(two);

        Assert.Empty(rig.Down);
        Assert.Equal(PadButtons.Y, rig.Pads[0].Buttons);
        rig.After(500);
        Assert.Empty(rig.Down);
    }

    [Fact]
    public void AGameSeesNoGamepadWhileThePresetSendsNone()
    {
        var keys = TestPresets.With(TestPresets.Control(ControlFace.A, ControlAction.Key(KeyR)));
        var rig = new Rig(keys);
        Assert.DoesNotContain(0, rig.Pads.Keys);

        rig.Send(new PadState(PadButtons.A | PadButtons.Y));
        Assert.DoesNotContain(0, rig.Pads.Keys);
        Assert.Equal(["key 15"], rig.Down);
        Assert.False(rig.Router.HasOnScreenGamepad);
        Assert.Same(rig.One, rig.Router.ControllerAt(0));

        rig.Router.ControllerPreset = s_all;
        Assert.Contains(0, rig.Pads.Keys);
        rig.Router.ControllerPreset = keys;
        Assert.DoesNotContain(0, rig.Pads.Keys);
        rig.Router.ControllerPreset = null;
        Assert.Contains(0, rig.Pads.Keys);
    }

    [Fact]
    public void WhatTheScreensControlsLetGoTakesTheControllersHoldsAndNoMore()
    {
        using var screen = new ControlPlay(s_all);
        var key = new object();
        screen.Router.Connected(key);
        screen.Router.ControllerPreset = s_all;
        screen.Router.Update(key, new PadState(PadButtons.A | PadButtons.B, LeftTrigger: 255));
        Assert.Equal(["RightShoulder", "key 15", "key 16"], screen.Down);

        screen.Touches.LetGo();

        Assert.Empty(screen.Down);
        screen.After(500);
        Assert.Empty(screen.Down);
        Assert.Equal(0, screen.Later.Pending);
    }

    private static PadState Holding(ControlFace face) => face switch
    {
        ControlFace.LeftTrigger => new PadState(LeftTrigger: 255),
        ControlFace.RightTrigger => new PadState(RightTrigger: 255),
        _ => new PadState((PadButtons)ControllerParts.BitsOf(face)),
    };

    // A state that differs a little from the one before, with whole ranges.
    private static PadState Next(Random random, PadState state) => random.Next(6) switch
    {
        0 => state with { Buttons = state.Buttons ^ random.GetItems(Enum.GetValues<PadButtons>(), 1)[0] },
        1 => state with { LeftTrigger = (byte)random.Next(256) },
        2 => state with { RightTrigger = (byte)random.Next(256) },
        3 => state with { LeftX = (short)random.Next(-32768, 32768), LeftY = (short)random.Next(-32768, 32768) },
        4 => state with { RightX = (short)random.Next(-32768, 32768), RightY = (short)random.Next(-32768, 32768) },
        _ => PadState.Neutral,
    };

    // The router with a controller in slot 0 and what the game got.
    private sealed class Rig
    {
        private readonly FakeTimeProvider _time = new();
        private int _read;

        public Rig(ControlPreset? preset)
        {
            Later = new ManualScheduler(_time);
            Router = new GameInputRouter(Sink, _time, Later.Schedule) { IsActive = true };
            Router.ControllerAsked += (_, e) => Asked.Add(e.Control);
            Router.ControllerPreset = preset;
            Router.Connected(One);
        }

        public RecordingInputSink Sink { get; } = new();

        public ManualScheduler Later { get; }

        public GameInputRouter Router { get; }

        public object One { get; } = new();

        public List<AppControl> Asked { get; } = [];

        public SortedSet<string> Down
        {
            get
            {
                Read();
                return _down;
            }
        }

        public Dictionary<int, PadState> Pads
        {
            get
            {
                Read();
                return _pads;
            }
        }

        public int Moved
        {
            get
            {
                Read();
                return _moved;
            }
        }

        private readonly SortedSet<string> _down = new(StringComparer.Ordinal);
        private readonly Dictionary<int, PadState> _pads = [];
        private int _moved;

        public void Send(PadState state) => Router.Update(One, state);

        public void After(double milliseconds) => Later.Advance(TimeSpan.FromMilliseconds(milliseconds));

        private void Read()
        {
            for (; _read < Sink.Events.Count; _read++)
            {
                var input = Sink.Events[_read];
                switch (input.Kind)
                {
                    case InputEventKind.Key:
                        Turn($"key {input.Code:x2}", input.State == 1);
                        break;
                    case InputEventKind.MouseButton:
                        Turn($"mouse {(MouseButton)input.Code}", input.State == 1);
                        break;
                    case InputEventKind.MouseMove:
                        _moved += input.X;
                        break;
                    case InputEventKind.Gamepad when input == InputEvent.GamepadGone((int)input.Id):
                        _pads.Remove((int)input.Id);
                        break;
                    case InputEventKind.Gamepad:
                        _pads[(int)input.Id] = new PadState(
                            (PadButtons)input.Code, (byte)input.LeftTrigger, (byte)input.RightTrigger, (short)input.X,
                            (short)input.Y, (short)input.RightX, (short)input.RightY);
                        break;
                }
            }
        }

        private void Turn(string name, bool down) => Assert.True(down ? _down.Add(name) : _down.Remove(name), name);
    }
}
