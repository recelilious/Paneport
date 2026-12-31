// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// The macros that controls send (docs/design/control-presets.md).
public sealed class MacroPlayerTests
{
    private const int Q = 0x14;
    private const int W = 0x1a;
    private const int Shift = 0xe1;

    private static readonly ControlAction s_q = ControlAction.Key(Q);
    private static readonly ControlAction s_w = ControlAction.Key(W);

    [Fact]
    public void ATapIsDownAndUpAndTheNextStepFollows()
    {
        using var play = Play(MacroPlay.Once, MacroStep.Tap(s_q), MacroStep.Wait(60), MacroStep.Tap(s_q));

        play.Touch(0);
        Assert.True(play.Touches.ShownBy(0).IsHeld);
        play.Lift();
        play.Touch(0);
        play.Lift();
        play.After(1000);

        Assert.Equal(["0 +key 14", "50 -key 14", "110 +key 14", "160 -key 14"], play.Take());
        Assert.False(play.Touches.ShownBy(0).IsHeld);
        Assert.Equal(0, play.Later.Pending);
    }

    [Fact]
    public void AKeyThatWentUpAMomentAgoWaitsAndTheOrderStays()
    {
        using var play = Play(MacroPlay.Once, MacroStep.Tap(s_q), MacroStep.Tap(s_q), MacroStep.Tap(s_w));

        play.Touch(0);
        play.After(1000);

        Assert.Equal(
            ["0 +key 14", "50 -key 14", "100 +key 14", "150 -key 14", "150 +key 1a", "200 -key 1a"], play.Take());
    }

    [Fact]
    public void WhatIsHeldAtTheEndGoesUpAfterItsShortestPress()
    {
        using var play = Play(
            MacroPlay.Once, MacroStep.Up(s_w), MacroStep.Down(s_q), MacroStep.Down(s_q), MacroStep.Down(s_w));

        play.Touch(0);
        play.After(1000);

        Assert.Equal(["0 +key 14", "0 +key 1a", "50 -key 14", "50 -key 1a"], play.Take());
    }

    [Fact]
    public void AnUpWaitsForTheShortestPress()
    {
        using var play = Play(MacroPlay.Once, MacroStep.Down(s_q), MacroStep.Up(s_q), MacroStep.Tap(s_w));

        play.Touch(0);
        play.After(1000);

        Assert.Equal(["0 +key 14", "50 -key 14", "50 +key 1a", "100 -key 1a"], play.Take());
    }

    [Fact]
    public void WhileHeldRunsAgainAndAgainAndEndsWithTheFinger()
    {
        using var play = Play(MacroPlay.WhileHeld, MacroStep.Tap(s_q));

        play.Touch(0);
        play.After(220);
        Assert.Equal(["0 +key 14", "50 -key 14", "100 +key 14", "150 -key 14", "200 +key 14"], play.Take());
        play.Lift();
        play.After(1000);

        Assert.Equal(["250 -key 14"], play.Take());
        Assert.Equal(0, play.Later.Pending);
    }

    [Fact]
    public void UntilTheNextTouchRunsFromOneTouchToTheNext()
    {
        using var play = Play(MacroPlay.UntilNextTouch, MacroStep.Down(s_q), MacroStep.Wait(1000));

        play.Touch(0);
        play.Lift();
        play.After(1200);
        Assert.True(play.Touches.ShownBy(0).IsHeld);
        Assert.Equal(["0 +key 14", "1000 -key 14", "1050 +key 14"], play.Take());
        play.Touch(0);

        Assert.Equal(["1200 -key 14"], play.Take());
        play.Lift();
        Assert.False(play.Touches.ShownBy(0).IsHeld);
        play.After(2000);
        Assert.Empty(play.Take());
    }

    [Fact]
    public void OneWithoutStepsRunsOnWithPauses()
    {
        using var play = Play(MacroPlay.UntilNextTouch);

        play.Touch(0);
        play.Lift();
        play.After(1000);

        Assert.True(play.Touches.ShownBy(0).IsHeld);
        Assert.Empty(play.Take());
        Assert.Equal(1, play.Later.Pending);
        play.Touch(0);
        Assert.Equal(0, play.Later.Pending);
    }

    [Fact]
    public void ARunNeverTakesLongerThanTenSeconds()
    {
        using var play = Play(MacroPlay.Once, MacroStep.Down(s_q), MacroStep.Wait(5000), MacroStep.Wait(5000),
            MacroStep.Wait(5000), MacroStep.Tap(s_w));

        play.Touch(0);
        play.After(20_000);

        Assert.Equal(["0 +key 14", "15000 -key 14"], play.Take());
        play.Lift();
        Assert.False(play.Touches.ShownBy(0).IsHeld);
    }

    [Fact]
    public void TwoMacrosDoNotLetGoOfEachOthersKeys()
    {
        using var play = new ControlPlay(TestPresets.With(
            TestPresets.Control(ControlFace.Blank, ControlAction.Macro(0), -200),
            TestPresets.Control(ControlFace.Blank, ControlAction.Macro(1), 200)) with
        {
            Macros =
            [
                new("One", MacroPlay.Once, [MacroStep.Down(s_q), MacroStep.Wait(500)]),
                new("Two", MacroPlay.Once, [MacroStep.Down(s_q), MacroStep.Wait(100)]),
            ],
        });

        play.Touch(0, finger: 1);
        play.Touch(1, finger: 2);
        play.After(1000);

        Assert.Equal(["0 +key 14", "500 -key 14"], play.Take());
    }

    [Theory]
    [InlineData("menu")]
    [InlineData("keyboard")]
    [InlineData("away")]
    [InlineData("panel")]
    [InlineData("preset")]
    [InlineData("controller")]
    [InlineData("end")]
    public void WhatLetsGoEndsTheMacroAndAPressStartsItAnew(string what)
    {
        using var play = Play(
            MacroPlay.UntilNextTouch, MacroStep.Down(ControlAction.Key(Shift)), MacroStep.Wait(100), MacroStep.Tap(s_q));
        play.Touch(0);
        play.Lift();
        play.After(30);
        play.Take();

        switch (what)
        {
            case "menu":
                play.Router.IsBlocked = true;
                play.Router.IsBlocked = false;
                break;
            case "keyboard":
                play.Router.IsTyping = true;
                play.Router.IsTyping = false;
                break;
            case "away":
                play.Router.ReleaseAll();
                break;
            case "panel":
                play.Touches.LetGo();
                break;
            case "preset":
                play.Touches.Show(play.Touches.Places);
                break;
            case "controller":
                play.Router.Connected(what);
                play.Router.Disconnected(what);
                break;
            default:
                play.Router.IsActive = false;
                play.Router.IsActive = true;
                break;
        }

        Assert.Empty(play.Down);
        Assert.False(play.Touches.ShownBy(0).IsHeld);
        Assert.Equal(0, play.Later.Pending);
        play.Take();
        play.After(1000);
        Assert.Empty(play.Take());

        play.Touch(0);
        Assert.Equal(["key e1"], play.Down);
    }

    [Fact]
    public void AMacroOfAControllerEndsWithWhatLetsTheControlsGo()
    {
        var time = new FakeTimeProvider();
        var later = new ManualScheduler(time);
        var sink = new RecordingInputSink();
        var router = new GameInputRouter(sink, time, later.Schedule) { IsActive = true };
        router.ControllerPreset = TestPresets.With(TestPresets.Control(ControlFace.A, ControlAction.Macro(0))) with
        {
            Macros = [new("Hop", MacroPlay.WhileHeld, [MacroStep.Tap(s_q), MacroStep.Tap(ControlAction.Pad(PadPart.B))])],
        };
        var one = new object();
        router.Connected(one);

        router.Update(one, new PadState(PadButtons.A, 0, 0, 0, 0, 0, 0));
        later.Advance(TimeSpan.FromMilliseconds(70));
        Assert.Contains(sink.Events, input => input.Kind == InputEventKind.Gamepad && input.Code != 0);
        later.Advance(TimeSpan.FromMilliseconds(100));
        router.IsBlocked = true;

        Assert.Equal(0, later.Pending);
        var count = sink.Events.Count;
        later.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(count, sink.Events.Count);
        router.IsBlocked = false;
        router.Update(one, PadState.Neutral);
        count = sink.Events.Count(input => input.Kind == InputEventKind.Key && input.State == 1);
        router.Update(one, new PadState(PadButtons.A, 0, 0, 0, 0, 0, 0));
        later.Advance(TimeSpan.FromMilliseconds(70));
        Assert.Equal(count + 1, sink.Events.Count(input => input.Kind == InputEventKind.Key && input.State == 1));
        router.Update(one, PadState.Neutral);
        later.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0, later.Pending);
        Assert.Equal(
            sink.Events.Count(input => input.Kind == InputEventKind.Key && input.State == 1),
            sink.Events.Count(input => input.Kind == InputEventKind.Key && input.State == 0));
    }

    [Fact]
    public void TheShippedMacroChangesTheWeaponAndBack()
    {
        var preset = ShippedPresets.Find("shooter")!;
        var control = preset.Controls.ToList().FindIndex(one => one.Action == ControlAction.Macro(0));
        using var play = new ControlPlay(preset);

        play.Touch(control);
        play.Lift();
        play.After(1000);

        Assert.Equal(["0 +key 14", "50 -key 14", "110 +key 14", "160 -key 14"], play.Take());
    }

    private static ControlPlay Play(MacroPlay way, params MacroStep[] steps) => new(
        TestPresets.With(TestPresets.Control(ControlFace.Blank, ControlAction.Macro(0))) with
        {
            Macros = [new("Hop", way, steps)],
        });
}
