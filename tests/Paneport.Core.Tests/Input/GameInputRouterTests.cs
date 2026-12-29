// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md sections 7 and 8: slots, the on-screen gamepad's place, blocking and
// releasing, reconnecting, the menu chord and the mouse's fractions.
public sealed class GameInputRouterTests
{
    private static readonly PadState s_pressedA = new(PadButtons.A);
    private static readonly PadState s_stickRight = new(LeftX: 20000);

    private readonly FakeTimeProvider _time = new();
    private readonly RecordingInputSink _sink = new();
    private readonly ManualScheduler _scheduler;
    private readonly GameInputRouter _router;
    private int _menuRequests;
    private int _screenChanges;

    public GameInputRouterTests()
    {
        _scheduler = new ManualScheduler(_time);
        _router = new GameInputRouter(_sink, _time, _scheduler.Schedule);
        _router.MenuRequested += (_, _) => _menuRequests++;
        _router.OnScreenGamepadChanged += (_, _) => _screenChanges++;
    }

    [Fact]
    public void TheUseSaysWhatReachedTheGameAndHowLongTheOnScreenGamepadShowed()
    {
        var pad = new object();
        _router.IsActive = true;
        _time.Advance(TimeSpan.FromSeconds(10));

        // The overlay leaves the on-screen gamepad out while the app's keyboard is open.
        _router.IsTyping = true;
        _time.Advance(TimeSpan.FromSeconds(100));
        _router.IsTyping = false;
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(15), _router.ReadUse().OnScreen);

        // A controller that nothing was done with is not one that was used.
        _router.Connected(pad);
        _router.Update(pad, PadState.Neutral);
        _time.Advance(TimeSpan.FromSeconds(100));
        Assert.Null(_router.ReadUse().Controller);
        Assert.Equal(TimeSpan.FromSeconds(15), _router.ReadUse().OnScreen);

        _router.Update(pad, s_pressedA);
        Assert.Equal("unknown", _router.ReadUse().Controller);
        _router.Connected(pad, "Xbox One");
        _router.Update(pad, s_stickRight);

        var use = _router.ReadUse();
        Assert.Equal("Xbox One", use.Controller);
        Assert.Equal(2, use.ControllerStates);
        Assert.Equal(_sink.Events.Count, use.Events[InputEventKind.Gamepad]);
    }

    [Fact]
    public void NothingIsSubmittedWhileNoGameShows()
    {
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        _router.Key(4, true);
        _router.MouseMove(5, 5);
        _router.MouseButton(MouseButton.Left, true);
        _router.MouseWheel(0, 1);
        _router.MousePosition(0.5f, 0.5f);
        _router.UpdateOnScreen(s_pressedA);

        Assert.Empty(_sink.Events);
        Assert.False(_router.IsActive);
        Assert.False(_router.HasOnScreenGamepad);
        Assert.False(_router.IsOnScreenGamepadVisible);
    }

    [Fact]
    public void EachPressThatReachesTheGameTurnsCapsLockAndNumLock()
    {
        _router.IsActive = true;
        _router.Key(0x39, true);
        _router.Key(0x39, true);
        _router.Key(0x39, false);
        _router.Key(0x53, true);
        Assert.Equal((true, true), (_router.IsCapsLockOn, _router.IsNumLockOn));

        _router.IsBlocked = true;
        _router.Key(0x39, true);
        _router.IsBlocked = false;
        _router.Key(0x39, true);
        _router.Key(0x39, false);
        Assert.False(_router.IsCapsLockOn);

        _router.Key(0x39, true);
        _router.IsActive = false;
        _router.IsActive = true;
        Assert.Equal((false, false), (_router.IsCapsLockOn, _router.IsNumLockOn));
    }

    [Theory]
    [InlineData(0x59)]
    [InlineData(0x62)]
    [InlineData(0x63)]
    public void TheFirstDigitOfTheNumberPadTurnsNumLockOnBeforeItInOneBatch(int usage)
    {
        _router.IsActive = true;
        _sink.Take();
        _sink.BatchSizes.Clear();

        _router.Key(usage, true);

        Assert.Equal(
            [InputEvent.Key(0x53, true), InputEvent.Key(0x53, false), InputEvent.Key(usage, true)], _sink.Take());
        Assert.Equal([3], _sink.BatchSizes);
        Assert.True(_router.IsNumLockOn);

        _router.Key(usage, false);
        _router.Key(usage, true);
        Assert.Equal([InputEvent.Key(usage, false), InputEvent.Key(usage, true)], _sink.Take());

        // Another session is another Windows.
        _router.IsActive = false;
        _router.IsActive = true;
        _sink.Take();
        _router.Key(usage, true);
        Assert.Equal(InputEvent.Key(0x53, true), _sink.Take()[0]);
    }

    [Fact]
    public void ANumLockThatWasPressedAlreadyIsLeftAloneAndTheSignsNeedNone()
    {
        _router.IsActive = true;
        _router.Key(0x57, true);
        _router.Key(0x57, false);
        _router.Key(0x53, true);
        _router.Key(0x53, false);
        _router.Key(0x53, true);
        _router.Key(0x53, false);
        _sink.Take();

        _router.Key(0x59, true);

        Assert.Equal([InputEvent.Key(0x59, true)], _sink.Take());
        Assert.False(_router.IsNumLockOn);
    }

    // session-flow.md section 3, Quit: Alt and F4, in one batch, with nothing left held.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AskingTheGameToCloseSendsAltF4InOneBatchAfterARelease(bool typing)
    {
        _router.IsActive = true;
        _router.Key(4, true);
        _router.MouseButton(MouseButton.Left, true);
        _router.IsTyping = typing;
        if (typing)
        {
            _router.TypeKey(new UsKey(5), true);
        }
        else
        {
            _router.Key(4, true);
        }

        _sink.Take();
        _sink.BatchSizes.Clear();

        Assert.True(_router.TryAskToClose());

        var sent = _sink.Take();
        InputEvent[] keys =
        [
            InputEvent.Key(0xE2, true), InputEvent.Key(0x3D, true),
            InputEvent.Key(0x3D, false), InputEvent.Key(0xE2, false),
        ];
        Assert.Equal(keys, sent[^4..]);
        Assert.Equal(4, _sink.BatchSizes[^1]);
        Assert.Contains(InputEvent.Key(typing ? 5 : 4, false), sent[..^4]);

        // Nothing stays held.
        _router.ReleaseAll();
        Assert.Empty(_sink.Take());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGameThatGetsNoInputIsNotAsked(bool blocked)
    {
        _router.IsActive = blocked;
        _router.IsBlocked = blocked;
        _sink.Take();

        Assert.False(_router.TryAskToClose());
        Assert.Empty(_sink.Take());
    }

    [Fact]
    public void ShowingAGameConnectsThePresentControllersWithoutTheirHeldButtons()
    {
        var first = new object();
        var second = new object();
        _router.Connected(first);
        _router.Connected(second);
        _router.Update(second, new PadState(PadButtons.B, LeftTrigger: 200));
        _router.Update(first, s_stickRight);

        _router.IsActive = true;

        Assert.Equal(
            [InputEvent.Gamepad(0, s_stickRight), InputEvent.Gamepad(1, new PadState(LeftTrigger: 200))],
            _sink.Take());

        // The held B counts after a release.
        _router.Update(second, new PadState(PadButtons.B, LeftTrigger: 200));
        Assert.Empty(_sink.Take());
        _router.Update(second, default);
        _router.Update(second, new PadState(PadButtons.B));
        Assert.Equal(
            [InputEvent.Gamepad(1, default), InputEvent.Gamepad(1, new PadState(PadButtons.B))],
            _sink.Take());
    }

    [Fact]
    public void AControllerTakesTheLowestFreeSlotAndKeepsIt()
    {
        _router.IsActive = true;
        var first = new object();
        var second = new object();
        var third = new object();
        _router.Connected(first);
        _router.Connected(second);
        _router.Connected(third);
        _sink.Take();

        _router.Disconnected(first);
        Assert.Equal([InputEvent.GamepadGone(0)], _sink.Take());

        _router.Update(second, s_pressedA);
        Assert.Equal([InputEvent.Gamepad(1, s_pressedA)], _sink.Take());

        var fourth = new object();
        _router.Connected(fourth);
        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
    }

    [Fact]
    public void AFifthControllerIsIgnoredUntilASlotIsFree()
    {
        _router.IsActive = true;
        var pads = Enumerable.Range(0, 5).Select(_ => new object()).ToArray();
        foreach (var pad in pads)
        {
            _router.Connected(pad);
        }

        _sink.Take();
        _router.Update(pads[4], s_pressedA);
        Assert.Empty(_sink.Events);

        _router.Disconnected(pads[2]);
        _router.Connected(pads[4]);
        _router.Update(pads[4], s_pressedA);

        Assert.Equal([InputEvent.GamepadGone(2), InputEvent.Gamepad(2, default), InputEvent.Gamepad(2, s_pressedA)], _sink.Take());
    }

    [Fact]
    public void AnIdenticalGamepadStateIsNotSubmittedTwice()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _sink.Take();

        _router.Update(pad, s_pressedA);
        _router.Update(pad, s_pressedA);
        _router.Update(pad, default);
        _router.Update(pad, default);

        Assert.Equal([InputEvent.Gamepad(0, s_pressedA), InputEvent.Gamepad(0, default)], _sink.Take());
    }

    [Fact]
    public void TheOnScreenGamepadTakesSlotZeroWhileAGameShowsAndNoControllerIsConnected()
    {
        Assert.False(_router.HasOnScreenGamepad);

        _router.IsActive = true;

        Assert.True(_router.HasOnScreenGamepad);
        Assert.True(_router.IsOnScreenGamepadVisible);
        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
        Assert.Equal(1, _screenChanges);

        _router.UpdateOnScreen(s_pressedA);
        _router.UpdateOnScreen(s_pressedA);
        Assert.Equal([InputEvent.Gamepad(0, s_pressedA)], _sink.Take());

        _router.IsActive = false;
        Assert.Equal([InputEvent.GamepadGone(0)], _sink.Take());
        Assert.False(_router.HasOnScreenGamepad);
        Assert.Equal(2, _screenChanges);
    }

    [Fact]
    public void HidingTheOnScreenGamepadLeavesSlotZeroEmpty()
    {
        _router.IsActive = true;
        _router.UpdateOnScreen(s_pressedA);
        _sink.Take();
        _screenChanges = 0;

        _router.ShowsOnScreenGamepad = false;

        Assert.Equal([InputEvent.GamepadGone(0)], _sink.Take());
        Assert.True(_router.HasOnScreenGamepad);
        Assert.False(_router.IsOnScreenGamepadVisible);
        Assert.False(_router.ShowsOnScreenGamepad);
        Assert.Equal(1, _screenChanges);

        _router.UpdateOnScreen(s_pressedA);
        Assert.Empty(_sink.Events);

        _router.ShowsOnScreenGamepad = true;
        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
        Assert.True(_router.IsOnScreenGamepadVisible);
    }

    [Fact]
    public void TheWishToShowItIsKeptWhileNoGameShows()
    {
        _router.ShowsOnScreenGamepad = false;
        _router.IsActive = true;

        Assert.Empty(_sink.Events);
        Assert.True(_router.HasOnScreenGamepad);
        Assert.False(_router.IsOnScreenGamepadVisible);
        Assert.True(new GameInputRouter(_sink, _time, _scheduler.Schedule).ShowsOnScreenGamepad);
    }

    [Fact]
    public void AConnectingControllerTakesOverSlotZeroWithoutADisconnectInBetween()
    {
        _router.IsActive = true;
        _router.UpdateOnScreen(s_pressedA);
        _sink.Take();
        _screenChanges = 0;
        var pad = new object();

        _router.Connected(pad);

        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
        Assert.False(_router.HasOnScreenGamepad);
        Assert.False(_router.IsOnScreenGamepadVisible);
        Assert.Equal(1, _screenChanges);

        // The pad no longer takes touches.
        _router.UpdateOnScreen(s_pressedA);
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void TheOnScreenGamepadComesBackWhenTheLastControllerIsGone()
    {
        _router.IsActive = true;
        var first = new object();
        var second = new object();
        _router.Connected(first);
        _router.Connected(second);
        _sink.Take();

        _router.Disconnected(first);
        Assert.Equal([InputEvent.GamepadGone(0)], _sink.Take());
        Assert.False(_router.HasOnScreenGamepad);

        _router.Disconnected(second);
        Assert.Equal([InputEvent.Gamepad(0, default), InputEvent.GamepadGone(1)], _sink.Take());
        Assert.True(_router.IsOnScreenGamepadVisible);
    }

    [Fact]
    public void ADisconnectingControllerHandsSlotZeroBackWithoutAGoneEvent()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        _sink.Take();

        _router.Disconnected(pad);

        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
    }

    [Fact]
    public void BlockingReleasesEverythingAndKeepsTheGamepadsConnected()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.A, 255, 0, 1000, 0, 0, 0));
        _router.Key(0x04, true);
        _router.Key(0x05, true);
        _router.MouseButton(MouseButton.Left, true);
        _sink.Take();

        _router.IsBlocked = true;

        var events = _sink.Take();
        Assert.Equal(
            [
                InputEvent.Gamepad(0, default),
                InputEvent.Key(0x04, false),
                InputEvent.Key(0x05, false),
                InputEvent.MouseButton(MouseButton.Left, false),
            ],
            events.OrderBy(inputEvent => inputEvent.Kind).ThenBy(inputEvent => inputEvent.Code));

        // Nothing passes while blocked.
        _router.Update(pad, s_pressedA);
        _router.Key(0x06, true);
        _router.MouseMove(3, 3);
        _router.MouseButton(MouseButton.Right, true);
        _router.MouseWheel(1, 1);
        _router.MousePosition(0.1f, 0.1f);
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void AfterABlockHeldKeysAndButtonsCountOnlyAfterARelease()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        _router.Key(0x04, true);
        _router.MouseButton(MouseButton.Left, true);
        _router.IsBlocked = true;
        _router.Key(0x05, true);
        _sink.Take();

        _router.IsBlocked = false;
        Assert.Empty(_sink.Take());

        // The key and the button that were down are still down, and the key that went down during the block too.
        _router.Key(0x04, false);
        _router.Key(0x05, false);
        _router.MouseButton(MouseButton.Left, false);
        Assert.Empty(_sink.Events);

        _router.Key(0x04, true);
        _router.MouseButton(MouseButton.Left, true);
        _router.Update(pad, default);
        _router.Update(pad, s_pressedA);
        Assert.Equal(
            [
                InputEvent.Key(0x04, true),
                InputEvent.MouseButton(MouseButton.Left, true),
                InputEvent.Gamepad(0, s_pressedA),
            ],
            _sink.Take());
    }

    [Fact]
    public void SticksAndTriggersCountAtOnceAfterABlockButHeldButtonsDoNot()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        _router.IsBlocked = true;
        _sink.Take();

        _router.Update(pad, new PadState(PadButtons.A | PadButtons.B, 90, 0, 20000, 0, 0, 0));
        _router.IsBlocked = false;

        // Both buttons were down during the block.
        Assert.Equal([InputEvent.Gamepad(0, new PadState(PadButtons.None, 90, 0, 20000))], _sink.Take());

        _router.Update(pad, new PadState(PadButtons.A, 90, 0, 21000, 0, 0, 0));
        Assert.Equal([InputEvent.Gamepad(0, new PadState(PadButtons.None, 90, 0, 21000))], _sink.Take());
    }

    [Fact]
    public void AControllerThatConnectsWhileBlockedShowsAsNeutralAndKeepsItsHeldButtonsOut()
    {
        _router.IsActive = true;
        _router.IsBlocked = true;
        _sink.Take();
        _screenChanges = 0;
        var pad = new object();

        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        Assert.Empty(_sink.Take());
        _router.IsBlocked = false;

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ReleaseAllLetsGoWithoutBlocking()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.X, 0, 0, 5000, 0, 0, 0));
        _router.Key(0x10, true);
        _router.MouseButton(MouseButton.Middle, true);
        _router.MouseButton(MouseButton.Extra2, true);
        _sink.Take();

        _router.ReleaseAll();

        Assert.Equal(
            [
                InputEvent.Key(0x10, false),
                InputEvent.MouseButton(MouseButton.Middle, false),
                InputEvent.MouseButton(MouseButton.Extra2, false),
                InputEvent.Gamepad(0, default),
            ],
            _sink.Take());
        Assert.False(_router.HasOnScreenGamepad);

        // Not blocked: new input passes, but the held X waits for its release.
        _router.Key(0x11, true);
        _router.Update(pad, new PadState(PadButtons.X, 0, 0, 6000, 0, 0, 0));
        Assert.Equal([InputEvent.Key(0x11, true), InputEvent.Gamepad(0, new PadState(LeftX: 6000))], _sink.Take());
    }

    [Fact]
    public void AKeyboardOrMouseThatGoesAwayLetsGoOfItsOwnOnly()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, s_pressedA);
        _router.Key(0x10, true);
        _router.MouseButton(MouseButton.Left, true);
        _sink.Take();

        _router.ReleaseMouseButtons();
        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());

        _router.MouseButton(MouseButton.Right, true);
        _sink.Take();
        _router.ReleaseKeys();
        Assert.Equal([InputEvent.Key(0x10, false)], _sink.Take());

        _router.MouseButton(MouseButton.Right, false);
        Assert.Equal([InputEvent.MouseButton(MouseButton.Right, false)], _sink.Take());
    }

    // The game sees one press for both, until the last of them lets go.
    [Fact]
    public void WhatTwoHoldIsDownUntilBothLetGoOfIt()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.Key(0x10, true);
        _router.Key(0x10, true, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, true, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, true);
        Assert.Equal([InputEvent.Key(0x10, true), InputEvent.MouseButton(MouseButton.Left, true)], _sink.Take());

        _router.Key(0x10, false);
        _router.Key(0x10, false);
        _router.MouseButton(MouseButton.Left, false, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, false, InputHolders.Screen);
        Assert.Empty(_sink.Take());

        _router.Key(0x10, false, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, false);
        Assert.Equal([InputEvent.Key(0x10, false), InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());
    }

    // The menu lets go of what each of them holds, and a release that comes after that is none.
    [Fact]
    public void TheMenuTakesAKeyFromAllWhoHoldIt()
    {
        _router.IsActive = true;
        _router.Key(0x10, true);
        _router.Key(0x10, true, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, true, InputHolders.Screen);
        _sink.Take();

        _router.IsBlocked = true;
        Assert.Equal(
            [InputEvent.Key(0x10, false), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take().Where(sent => sent.Kind is InputEventKind.Key or InputEventKind.MouseButton));

        _router.IsBlocked = false;
        _router.Key(0x10, false, InputHolders.Screen);
        _router.MouseButton(MouseButton.Left, false, InputHolders.Screen);
        Assert.DoesNotContain(_sink.Take(), sent => sent.Kind is InputEventKind.Key or InputEventKind.MouseButton);
    }

    [Fact]
    public void AThrowingSinkLosesItsEventsButTheAnnouncementStillComes()
    {
        var sink = new ThrowingSink();
        var router = new GameInputRouter(sink, _time, _scheduler.Schedule) { IsActive = true };
        router.UpdateOnScreen(s_pressedA);
        var announced = 0;
        router.OnScreenGamepadChanged += (_, _) => announced++;

        sink.Throws = true;
        Assert.Throws<InvalidOperationException>(() => router.Connected(new object()));
        Assert.Equal(1, announced);
        Assert.Throws<InvalidOperationException>(() => router.Key(4, true));

        sink.Throws = false;
        router.Key(4, false);
        Assert.Equal([InputEvent.Key(4, false)], sink.Last);
    }

    [Fact]
    public void BlockingIsAnnouncedOncePerChangeAfterTheRelease()
    {
        _router.IsActive = true;
        _router.Key(0x10, true);
        _sink.Take();
        var seen = new List<(bool Blocked, int Events)>();
        _router.IsBlockedChanged += (_, _) => seen.Add((_router.IsBlocked, _sink.Take().Length));

        _router.IsBlocked = true;
        _router.IsBlocked = true;
        _router.IsBlocked = false;

        Assert.Equal([(true, 1), (false, 0)], seen);
    }

    [Fact]
    public void ReleaseAllOfAnIdleRouterSubmitsNothing()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.ReleaseAll();

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ALargeReleaseGoesOutInBatchesOfAtMost256()
    {
        _router.IsActive = true;
        for (var usage = 1; usage <= 300; usage++)
        {
            _router.Key(usage, true);
        }

        _sink.Events.Clear();
        _sink.BatchSizes.Clear();

        _router.ReleaseAll();

        Assert.Equal(300, _sink.Events.Count);
        Assert.Equal([256, 44], _sink.BatchSizes);
    }

    [Fact]
    public void LeavingTheGameDisconnectsEveryGamepadAndReleasesWhatIsHeld()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Key(0x04, true);
        _sink.Take();

        _router.IsActive = false;

        Assert.Equal([InputEvent.Key(0x04, false), InputEvent.GamepadGone(0)], _sink.Take());

        // The controller is still there, and connects again with the game.
        _router.Update(pad, s_pressedA);
        Assert.Empty(_sink.Events);
        _router.IsActive = true;
        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
    }

    [Fact]
    public void AControllerThatDisconnectedWhileNoGameShowedIsNotConnectedWhenItReturns()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.IsActive = false;
        _router.Disconnected(pad);
        _sink.Take();

        _router.IsActive = true;

        Assert.Equal([InputEvent.Gamepad(0, default)], _sink.Take());
        Assert.True(_router.IsOnScreenGamepadVisible);
    }

    [Fact]
    public void KeysAreSubmittedOncePerPress()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.Key(0x04, true);
        _router.Key(0x04, true);
        _router.Key(0x04, false);
        _router.Key(0x04, false);
        _router.Key(0, true);
        _router.Key(0x10000, true);
        _router.Key(-3, false);

        Assert.Equal([InputEvent.Key(0x04, true), InputEvent.Key(0x04, false)], _sink.Take());
    }

    [Fact]
    public void MouseButtonsAreSubmittedOncePerPressAndOnlyWhenValid()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.MouseButton(MouseButton.Left, true);
        _router.MouseButton(MouseButton.Left, true);
        _router.MouseButton(MouseButton.Right, false);
        _router.MouseButton((MouseButton)0, true);
        _router.MouseButton((MouseButton)6, true);
        _router.MouseButton(MouseButton.Left, false);

        Assert.Equal(
            [InputEvent.MouseButton(MouseButton.Left, true), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take());
    }

    [Fact]
    public void FractionsOfMouseMotionAreCarriedOver()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.MouseMove(0.6f, -0.6f);
        Assert.Empty(_sink.Events);
        _router.MouseMove(0.6f, -0.6f);
        _router.MouseMove(2.5f, 0);
        _router.MouseMove(0.5f, 0);
        _router.MouseMove(float.NaN, 1);
        _router.MouseMove(1, float.PositiveInfinity);

        Assert.Equal(
            [InputEvent.MouseMove(1, -1), InputEvent.MouseMove(2, 0), InputEvent.MouseMove(1, 0)],
            _sink.Take());
    }

    [Fact]
    public void FractionsOfTheWheelAreCarriedOverAndOneNotchIs120()
    {
        _router.IsActive = true;
        _sink.Take();

        _router.MouseWheel(0, 1);
        _router.MouseWheel(0.0025f, -0.5f);
        _router.MouseWheel(0, 0.004f);
        _router.MouseWheel(-1, 0);

        Assert.Equal(
            [InputEvent.MouseWheel(0, 120), InputEvent.MouseWheel(0, -60), InputEvent.MouseWheel(-119, 0)],
            _sink.Take());
    }

    [Fact]
    public void AReleaseForgetsTheFractionsOfMotionThatWasHeldBack()
    {
        _router.IsActive = true;
        _router.MouseMove(0.9f, 0);
        _router.ReleaseAll();
        _sink.Take();

        _router.MouseMove(0.9f, 0);

        Assert.Empty(_sink.Events);
    }

    [Theory]
    [InlineData(0f, 0f, 0, 0)]
    [InlineData(1f, 1f, 65535, 65535)]
    [InlineData(0.5f, 0.25f, 32768, 16384)]
    [InlineData(-3f, 7f, 0, 65535)]
    public void PositionsGoFrom0To65535AndAreClamped(float x, float y, int expectedX, int expectedY)
    {
        _router.IsActive = true;
        _sink.Take();

        _router.MousePosition(x, y);
        _router.MousePosition(float.NaN, 0.5f);

        Assert.Equal([InputEvent.MousePosition(expectedX, expectedY)], _sink.Take());
    }

    [Fact]
    public void TheMenuChordFiresThroughTheTimerWithoutAnotherEvent()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _sink.Take();

        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));

        // The two presses reach the game at once.
        Assert.Equal([InputEvent.Gamepad(0, new PadState(PadButtons.View | PadButtons.Menu))], _sink.Take());
        Assert.Equal(0, _menuRequests);

        _scheduler.Advance(MenuChord.Hold - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _menuRequests);
        _scheduler.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _menuRequests);

        // Once per hold, however long, and not again for later events of the same hold.
        _scheduler.Advance(TimeSpan.FromSeconds(5));
        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu, LeftTrigger: 3));
        _scheduler.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, _menuRequests);
        Assert.Equal(0, _scheduler.Pending);

        // A new hold fires again.
        _router.Update(pad, default);
        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));
        _scheduler.Advance(MenuChord.Hold);
        Assert.Equal(2, _menuRequests);
    }

    [Fact]
    public void ReleasingBeforeAHalfSecondCancelsTheChord()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));
        _scheduler.Advance(TimeSpan.FromMilliseconds(300));

        _router.Update(pad, new PadState(PadButtons.View));
        Assert.Equal(0, _scheduler.Pending);
        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(0, _menuRequests);
    }

    [Fact]
    public void OneButtonAloneNeverOpensTheMenu()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);

        _router.Update(pad, new PadState(PadButtons.Menu));
        _scheduler.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(0, _menuRequests);
        Assert.Equal(0, _scheduler.Pending);
    }

    [Fact]
    public void TheChordCountsFromEveryControllerAndFromTheOnScreenGamepad()
    {
        _router.IsActive = true;
        var first = new object();
        var second = new object();
        _router.Connected(first);
        _router.Connected(second);
        _router.Update(first, new PadState(PadButtons.View));
        _router.Update(second, new PadState(PadButtons.Menu));
        _scheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, _menuRequests);

        _router.Update(second, new PadState(PadButtons.View | PadButtons.Menu));
        _scheduler.Advance(MenuChord.Hold);
        Assert.Equal(1, _menuRequests);

        _router.Disconnected(first);
        _router.Disconnected(second);
        _router.UpdateOnScreen(new PadState(PadButtons.View | PadButtons.Menu));
        _scheduler.Advance(MenuChord.Hold);
        Assert.Equal(2, _menuRequests);
    }

    [Fact]
    public void ADisconnectCancelsAPendingChord()
    {
        _router.IsActive = true;
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));

        _router.Disconnected(pad);
        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(0, _menuRequests);
    }

    [Fact]
    public void TheChordIsNotRaisedWhileNoGameShows()
    {
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.View | PadButtons.Menu));

        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(0, _menuRequests);
    }

    private sealed class ThrowingSink : IInputSink
    {
        public bool Throws { get; set; }

        public InputEvent[] Last { get; private set; } = [];

        public void Submit(ReadOnlySpan<InputEvent> events)
        {
            if (Throws)
            {
                throw new InvalidOperationException();
            }

            Last = events.ToArray();
        }
    }
}
