// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 9: the game view's touches as mouse input, on a view of 800 by 400
// points.
public sealed class TouchToMouseTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingInputSink _sink = new();
    private readonly ManualScheduler _scheduler;
    private readonly GameInputRouter _router;
    private readonly TouchToMouse _touch;

    public TouchToMouseTests()
    {
        _scheduler = new ManualScheduler(_time);
        _router = new GameInputRouter(_sink, _time, _scheduler.Schedule) { IsActive = true, ShowsOnScreenGamepad = false };
        _touch = new TouchToMouse(_router, new PadRect(0, 0, 800, 400), TouchMouseMode.Direct, _time, _scheduler.Schedule);
        _sink.Take();
    }

    [Fact]
    public void DirectModeJumpsThePointerToTheFingerAcrossTheView()
    {
        Send(1, TouchPhase.Began, 400, 200);
        Send(1, TouchPhase.Moved, 402, 200);

        // 400 of 800 and 200 of 400 are exactly halves: 32767.5 rounds away from zero.
        Assert.Equal([InputEvent.MousePosition(32768, 32768)], _sink.Take());
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(800, 400, 65535, 65535)]
    [InlineData(200, 100, 16384, 16384)]
    [InlineData(-30, 900, 0, 65535)]
    [InlineData(2000, -5, 65535, 0)]
    public void PositionsAreFractionsOfTheViewAndClamped(double x, double y, int expectedX, int expectedY)
    {
        Send(1, TouchPhase.Began, x, y);

        Assert.Equal([InputEvent.MousePosition(expectedX, expectedY)], _sink.Take());
    }

    [Fact]
    public void AFingerThatDoesNothingIsToldOfOnce()
    {
        var ignored = 0;
        _router.TouchIgnored += (_, _) => ignored++;
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Ended, 100, 100);
        Assert.Equal(0, ignored);
        _sink.Take();

        _touch.Mode = TouchMouseMode.Off;
        Send(2, TouchPhase.Began, 100, 100);
        Send(2, TouchPhase.Moved, 300, 100);
        Send(2, TouchPhase.Ended, 300, 100);
        _touch.OnTouch(new TouchSample(3, TouchOwner.Overlay, TouchPhase.Began, 100, 100, 0));

        Assert.Equal(1, ignored);
        Assert.Empty(_sink.Take());
    }

    [Fact]
    public void ATapMovesPressesAndReleasesTheLeftButton()
    {
        Send(1, TouchPhase.Began, 100, 100);
        _time.Advance(TimeSpan.FromMilliseconds(80));
        Send(1, TouchPhase.Ended, 103, 100);

        var position = InputEvent.MousePosition(8192, 16384);
        Assert.Equal(
            [position, position, InputEvent.MouseButton(MouseButton.Left, true), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take());
    }

    // A control on the screen, or a mouse, can hold the same button.
    [Fact]
    public void ATapLeavesAButtonDownThatAnotherHolds()
    {
        _router.MouseButton(MouseButton.Left, true, InputHolders.Controls);
        _sink.Take();

        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Ended, 100, 100);

        Assert.DoesNotContain(_sink.Take(), inputEvent => inputEvent.Kind == InputEventKind.MouseButton);
    }

    [Fact]
    public void AFingerThatRestsAndLiftsBeforeAHalfSecondStillClicks()
    {
        Send(1, TouchPhase.Began, 100, 100);
        _scheduler.Advance(TimeSpan.FromMilliseconds(400));
        _sink.Take();

        Send(1, TouchPhase.Ended, 100, 100);

        Assert.Equal(
            [InputEvent.MouseButton(MouseButton.Left, true), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take().Where(inputEvent => inputEvent.Kind == InputEventKind.MouseButton));
    }

    [Fact]
    public void TheLeftButtonGoesDownAtTheStartOnceTheFingerMoved10PointsThenItDrags()
    {
        Send(1, TouchPhase.Began, 100, 100);
        _sink.Take();

        Send(1, TouchPhase.Moved, 105, 104);
        Assert.Empty(_sink.Take());

        Send(1, TouchPhase.Moved, 120, 100);
        Assert.Equal(
            [
                InputEvent.MousePosition(8192, 16384),
                InputEvent.MouseButton(MouseButton.Left, true),
                InputEvent.MousePosition(9830, 16384),
            ],
            _sink.Take());

        Send(1, TouchPhase.Moved, 200, 140);
        Assert.Equal([InputEvent.MousePosition(16384, 22937)], _sink.Take());

        Send(1, TouchPhase.Ended, 200, 140);
        Assert.Equal(
            [InputEvent.MousePosition(16384, 22937), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take());

        // No click comes on top of the drag.
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ALongPressPressesAndReleasesTheRightButtonOnce()
    {
        Send(1, TouchPhase.Began, 300, 100);
        _sink.Take();

        _scheduler.Advance(TouchToMouse.LongPress - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_sink.Events);
        _scheduler.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(
            [
                InputEvent.MousePosition(24576, 16384),
                InputEvent.MouseButton(MouseButton.Right, true),
                InputEvent.MouseButton(MouseButton.Right, false),
            ],
            _sink.Take());

        // Neither small motion nor the lift adds a click.
        Send(1, TouchPhase.Moved, 303, 100);
        Send(1, TouchPhase.Ended, 303, 100);
        Assert.Empty(_sink.Events);
    }

    [Theory]
    [InlineData("moved")]
    [InlineData("lifted")]
    [InlineData("second finger")]
    [InlineData("cancelled")]
    public void ALongPressDoesNotHappenWhenTheFingerMovesLiftsOrIsJoined(string what)
    {
        Send(1, TouchPhase.Began, 300, 100);
        switch (what)
        {
            case "moved":
                Send(1, TouchPhase.Moved, 320, 100);
                break;
            case "lifted":
                Send(1, TouchPhase.Ended, 300, 100);
                break;
            case "second finger":
                Send(2, TouchPhase.Began, 350, 100);
                break;
            default:
                Send(1, TouchPhase.Cancelled, 300, 100);
                break;
        }

        _sink.Take();
        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.DoesNotContain(_sink.Events, inputEvent => inputEvent is { Kind: InputEventKind.MouseButton, Code: 2 });
    }

    [Fact]
    public void ASecondFingerCancelsAPendingClickAndScrollsOneNotchPer30Points()
    {
        Send(1, TouchPhase.Began, 300, 100);
        Send(2, TouchPhase.Began, 400, 100);
        _sink.Take();

        // The fingers go down by 60 points together: two notches, away from the user.
        Send(1, TouchPhase.Moved, 300, 130);
        Send(2, TouchPhase.Moved, 400, 130);
        Send(1, TouchPhase.Moved, 300, 160);
        Send(2, TouchPhase.Moved, 400, 160);

        var wheel = _sink.Take();
        Assert.All(wheel, inputEvent => Assert.Equal(InputEventKind.MouseWheel, inputEvent.Kind));
        Assert.Equal(240, wheel.Sum(inputEvent => inputEvent.Y));

        Send(2, TouchPhase.Ended, 400, 160);
        Send(1, TouchPhase.Ended, 300, 160);
        _scheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ScrollingUpTurnsTheWheelTowardTheUser()
    {
        Send(1, TouchPhase.Began, 300, 300);
        Send(2, TouchPhase.Began, 400, 300);
        _sink.Take();

        Send(1, TouchPhase.Moved, 300, 240);
        Send(2, TouchPhase.Moved, 400, 240);

        Assert.Equal(-240, _sink.Take().Sum(inputEvent => inputEvent.Y));
    }

    [Fact]
    public void ScrollingNeedsA10PointMoveToStart()
    {
        Send(1, TouchPhase.Began, 300, 300);
        Send(2, TouchPhase.Began, 400, 300);
        _sink.Take();

        Send(1, TouchPhase.Moved, 300, 306);
        Send(2, TouchPhase.Moved, 400, 306);
        Assert.Empty(_sink.Events);

        Send(1, TouchPhase.Moved, 300, 330);
        Send(2, TouchPhase.Moved, 400, 330);
        Assert.Equal(120, _sink.Take().Sum(inputEvent => inputEvent.Y));
    }

    [Fact]
    public void TheFingerLeftAfterTwoDoesNotClickOrMoveThePointer()
    {
        Send(1, TouchPhase.Began, 300, 100);
        Send(2, TouchPhase.Began, 400, 100);
        Send(2, TouchPhase.Ended, 400, 100);
        _sink.Take();

        Send(1, TouchPhase.Moved, 380, 160);
        Send(1, TouchPhase.Ended, 380, 160);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ASecondFingerDuringADragLeavesTheDragAlone()
    {
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Moved, 140, 100);
        _sink.Take();

        Send(2, TouchPhase.Began, 400, 100);
        Send(2, TouchPhase.Moved, 400, 200);
        Send(2, TouchPhase.Ended, 400, 200);

        Assert.Empty(_sink.Events);
        Send(1, TouchPhase.Ended, 140, 100);
        Assert.Contains(InputEvent.MouseButton(MouseButton.Left, false), _sink.Take());
    }

    [Fact]
    public void ChangingTheModeDropsTheTouchesAndReleasesAHeldButton()
    {
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Moved, 140, 100);
        _sink.Take();

        _touch.Mode = TouchMouseMode.Trackpad;

        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());
        Send(1, TouchPhase.Moved, 200, 100);
        Send(1, TouchPhase.Ended, 200, 100);
        Assert.Empty(_sink.Events);
        Assert.Equal(TouchMouseMode.Trackpad, _touch.Mode);
    }

    [Fact]
    public void ReleaseAllDropsTheTouchesAndReleasesAHeldButton()
    {
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Moved, 140, 100);
        _sink.Take();

        _touch.ReleaseAll();

        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());
        Send(1, TouchPhase.Ended, 140, 100);
        _scheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_sink.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongPressThatWaitsEndsWithTheTouch(bool modeChanges)
    {
        Send(1, TouchPhase.Began, 100, 100);
        _sink.Take();
        if (modeChanges)
        {
            _touch.Mode = TouchMouseMode.Trackpad;
        }
        else
        {
            _touch.ReleaseAll();
        }

        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ATouchThatTheSystemNoLongerListsIsCancelled()
    {
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Moved, 140, 100);
        _sink.Take();

        _touch.OnOpenTouches([]);

        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());
    }

    [Fact]
    public void ACancelledTouchNeverClicks()
    {
        Send(1, TouchPhase.Began, 100, 100);
        _sink.Take();

        Send(1, TouchPhase.Cancelled, 100, 100);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ModeOffAndTheOverlaysTouchesDoNothing()
    {
        _touch.OnTouch(new TouchSample(1, TouchOwner.Overlay, TouchPhase.Began, 100, 100, 0));
        _touch.OnTouch(new TouchSample(1, TouchOwner.Overlay, TouchPhase.Ended, 100, 100, 0));
        Assert.Empty(_sink.Events);

        _touch.Mode = TouchMouseMode.Off;
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Ended, 100, 100);
        Send(2, TouchPhase.Began, 100, 100);
        Send(3, TouchPhase.Began, 100, 100);
        _scheduler.Advance(TimeSpan.FromSeconds(2));

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void NothingReachesTheGameWhileTheMenuHoldsTheInputBack()
    {
        _router.IsBlocked = true;
        _sink.Take();

        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Ended, 100, 100);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ANewViewSizeChangesWhatAPointMeans()
    {
        _touch.SetPicture(new PadRect(0, 0, 400, 200));

        Send(1, TouchPhase.Began, 100, 100);

        Assert.Equal([InputEvent.MousePosition(16384, 32768)], _sink.Take());
    }

    // S8.4.7: a picture of another shape stands in the middle of the view, and a position counts over it.
    [Theory]
    [InlineData(400, 200, 32768, 32768)]
    [InlineData(100, 0, 0, 0)]
    [InlineData(699, 399, 65426, 65371)]
    public void PositionsCountFromThePicturesOrigin(double x, double y, int expectedX, int expectedY)
    {
        _touch.SetPicture(new PadRect(100, 0, 600, 400));

        Send(1, TouchPhase.Began, x, y);

        Assert.Equal([InputEvent.MousePosition(expectedX, expectedY)], _sink.Take());
    }

    [Theory]
    [InlineData(100, 0, 99, 200)]
    [InlineData(100, 0, 700, 200)]
    [InlineData(0, 50, 400, 49)]
    [InlineData(0, 50, 400, 350)]
    public void ATouchThatBeginsOnABarDoesNothingInDirectMode(double left, double top, double x, double y)
    {
        _touch.SetPicture(new PadRect(left, top, 800 - (2 * left), 400 - (2 * top)));

        // It neither moves, clicks nor presses long, wherever it goes afterwards.
        Send(1, TouchPhase.Began, x, y);
        _scheduler.Advance(TimeSpan.FromSeconds(2));
        Send(1, TouchPhase.Moved, 400, 200);
        Assert.Empty(_sink.Events);

        // Nor does it make a finger on the picture the second of two.
        Send(2, TouchPhase.Began, 400, 200);
        Send(2, TouchPhase.Ended, 400, 200);
        Send(1, TouchPhase.Ended, 400, 200);
        Assert.Equal(
            [InputEvent.MouseButton(MouseButton.Left, true), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take().Where(inputEvent => inputEvent.Kind == InputEventKind.MouseButton));
    }

    [Fact]
    public void ADragThatLeavesThePictureStaysAtItsEdge()
    {
        _touch.SetPicture(new PadRect(100, 0, 600, 400));
        Send(1, TouchPhase.Began, 400, 200);
        _sink.Take();

        Send(1, TouchPhase.Moved, 50, 200);
        Assert.Equal(
            [
                InputEvent.MousePosition(32768, 32768),
                InputEvent.MouseButton(MouseButton.Left, true),
                InputEvent.MousePosition(0, 32768),
            ],
            _sink.Take());

        Send(1, TouchPhase.Moved, 750, 200);
        Send(1, TouchPhase.Ended, 750, 200);
        Assert.Equal(
            [
                InputEvent.MousePosition(65535, 32768),
                InputEvent.MousePosition(65535, 32768),
                InputEvent.MouseButton(MouseButton.Left, false),
            ],
            _sink.Take());
    }

    [Fact]
    public void ANewPictureUnderAFingerCountsFromItsNextMove()
    {
        Send(1, TouchPhase.Began, 400, 200);
        Send(1, TouchPhase.Moved, 500, 200);
        _sink.Take();

        _touch.SetPicture(new PadRect(100, 0, 600, 400));
        Send(1, TouchPhase.Moved, 250, 200);

        Assert.Equal([InputEvent.MousePosition(16384, 32768)], _sink.Take());
    }

    // A trackpad's motion is relative, so where a touch begins does not matter.
    [Fact]
    public void ATrackpadTouchFromABarMovesThePointer()
    {
        _touch.SetPicture(new PadRect(100, 0, 600, 400));
        _touch.Mode = TouchMouseMode.Trackpad;

        Send(1, TouchPhase.Began, 50, 100);
        Send(1, TouchPhase.Moved, 60, 104);

        Assert.Equal([InputEvent.MouseMove(15, 6)], _sink.Take());
    }

    [Fact]
    public void TrackpadModeMovesThePointerByTheMotionTimes1Point5()
    {
        _touch.Mode = TouchMouseMode.Trackpad;

        Send(1, TouchPhase.Began, 100, 100);
        Assert.Empty(_sink.Events);

        Send(1, TouchPhase.Moved, 110, 104);
        Send(1, TouchPhase.Moved, 100, 100);

        Assert.Equal([InputEvent.MouseMove(15, 6), InputEvent.MouseMove(-15, -6)], _sink.Take());
    }

    [Fact]
    public void TrackpadMotionKeepsItsFractions()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);

        Send(1, TouchPhase.Moved, 101, 100);
        Send(1, TouchPhase.Moved, 102, 100);

        // 1.5 counts, and then 1.5 and the 0.5 that was kept.
        Assert.Equal([InputEvent.MouseMove(1, 0), InputEvent.MouseMove(2, 0)], _sink.Take());
    }

    [Fact]
    public void ATapClicksTheLeftButtonWhereThePointerIs()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        _time.Advance(TimeSpan.FromMilliseconds(200));

        Send(1, TouchPhase.Ended, 104, 103);

        Assert.Equal(
            [InputEvent.MouseButton(MouseButton.Left, true), InputEvent.MouseButton(MouseButton.Left, false)],
            _sink.Take());
    }

    [Theory]
    [InlineData(300, 0)]
    [InlineData(100, 12)]
    public void ATouchThatLastsTooLongOrMovesTooFarIsNoTap(int milliseconds, int movedPoints)
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Moved, 100 + movedPoints, 100);
        _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        _sink.Take();

        Send(1, TouchPhase.Ended, 100 + movedPoints, 100);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ATapFollowedByADragHoldsTheLeftButton()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        _time.Advance(TimeSpan.FromMilliseconds(80));
        Send(1, TouchPhase.Ended, 100, 100);
        _sink.Take();

        _time.Advance(TimeSpan.FromMilliseconds(150));
        Send(2, TouchPhase.Began, 300, 300);
        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, true)], _sink.Take());

        Send(2, TouchPhase.Moved, 320, 300);
        Assert.Equal([InputEvent.MouseMove(30, 0)], _sink.Take());

        _time.Advance(TimeSpan.FromSeconds(1));
        Send(2, TouchPhase.Ended, 320, 300);
        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, false)], _sink.Take());
    }

    [Fact]
    public void ATouchLongAfterATapIsNoDrag()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(1, TouchPhase.Ended, 100, 100);
        _sink.Take();

        _time.Advance(TimeSpan.FromMilliseconds(400));
        Send(2, TouchPhase.Began, 300, 300);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void ATapWithTwoFingersClicksTheRightButton()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(2, TouchPhase.Began, 160, 100);
        _time.Advance(TimeSpan.FromMilliseconds(100));

        Send(1, TouchPhase.Ended, 100, 100);
        Send(2, TouchPhase.Ended, 160, 100);

        Assert.Equal(
            [InputEvent.MouseButton(MouseButton.Right, true), InputEvent.MouseButton(MouseButton.Right, false)],
            _sink.Take());
    }

    [Fact]
    public void TwoFingersThatRestTooLongOrMoveAreNoRightClick()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(2, TouchPhase.Began, 160, 100);
        _time.Advance(TimeSpan.FromMilliseconds(400));
        Send(1, TouchPhase.Ended, 100, 100);
        Send(2, TouchPhase.Ended, 160, 100);
        Assert.Empty(_sink.Events);

        Send(3, TouchPhase.Began, 100, 100);
        Send(4, TouchPhase.Began, 160, 100);
        Send(3, TouchPhase.Moved, 100, 125);
        Send(4, TouchPhase.Moved, 160, 125);
        _sink.Take();
        Send(3, TouchPhase.Ended, 100, 125);
        Send(4, TouchPhase.Ended, 160, 125);
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public void TwoFingersScrollInTrackpadModeToo()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(2, TouchPhase.Began, 160, 100);
        _sink.Take();

        Send(1, TouchPhase.Moved, 100, 160);
        Send(2, TouchPhase.Moved, 160, 160);

        var events = _sink.Take();
        Assert.All(events, inputEvent => Assert.Equal(InputEventKind.MouseWheel, inputEvent.Kind));
        Assert.Equal(240, events.Sum(inputEvent => inputEvent.Y));
    }

    [Fact]
    public void ATrackpadFingerLeftAfterTwoDoesNotMoveThePointer()
    {
        _touch.Mode = TouchMouseMode.Trackpad;
        Send(1, TouchPhase.Began, 100, 100);
        Send(2, TouchPhase.Began, 160, 100);
        Send(2, TouchPhase.Ended, 160, 100);
        _sink.Take();

        Send(1, TouchPhase.Moved, 140, 140);
        Send(1, TouchPhase.Ended, 140, 140);

        Assert.Empty(_sink.Events);
    }

    private void Send(long id, TouchPhase phase, double x, double y) =>
        _touch.OnTouch(new TouchSample(id, TouchOwner.GameView, phase, x, y, 0));
}
