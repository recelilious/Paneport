// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Controls;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 9: the game view's touches as mouse input, on a view of 800 by 400 points. What the
// title got is written as "+L" and "-L" for a button, "to 400 200" for the pointer at that point of the view,
// "move 15 0" for counts of motion and "wheel 1" for a notch away from the user.
public sealed class TouchToMouseTests : IInputSink
{
    private const MouseMovement Direct = MouseMovement.Direct;
    private const MouseMovement Trackpad = MouseMovement.Trackpad;
    private const MouseMovement Look = MouseMovement.Look;
    private const MouseClicks TapAndHold = MouseClicks.TapAndHold;
    private const MouseClicks Fingers = MouseClicks.Fingers;
    private const MouseClicks Halves = MouseClicks.Halves;
    private const MouseClicks ControlsOnly = MouseClicks.ControlsOnly;

    private static readonly PadRect s_whole = new(0, 0, 800, 400);

    private readonly FakeTimeProvider _time = new();
    private readonly DateTimeOffset _start;
    private readonly ManualScheduler _scheduler;
    private readonly GameInputRouter _router;
    private readonly TouchToMouse _touch;
    private readonly List<string> _got = [];
    private readonly HashSet<string> _down = [];
    private readonly Dictionary<string, double> _changed = [];
    private double _shortest = double.MaxValue;
    private (double Width, double Height) _view = (800, 400);

    public TouchToMouseTests()
    {
        _start = _time.GetUtcNow();
        _scheduler = new ManualScheduler(_time);
        _router = new GameInputRouter(this, _time, _scheduler.Schedule) { IsActive = true, ShowsOnScreenGamepad = false };
        _touch = new TouchToMouse(_router, s_whole, s_whole, new PresetMouse(), _time, _scheduler.Schedule);
        _got.Clear();
    }

    void IInputSink.Submit(ReadOnlySpan<InputEvent> events)
    {
        foreach (var input in events)
        {
            switch (input.Kind)
            {
                case InputEventKind.MouseButton:
                    var name = ((MouseButton)input.Code).ToString()[..1];
                    var down = input.State == 1;
                    Assert.True(down ? _down.Add(name) : _down.Remove(name), $"{name} was there already");
                    var now = (_time.GetUtcNow() - _start).TotalMilliseconds;
                    if (_changed.TryGetValue(name, out var before))
                    {
                        _shortest = Math.Min(_shortest, now - before);
                    }

                    _changed[name] = now;
                    _got.Add((down ? "+" : "-") + name);
                    break;
                case InputEventKind.MousePosition:
                    _got.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"to {input.X * _view.Width / 65535:0} {input.Y * _view.Height / 65535:0}"));
                    break;
                case InputEventKind.MouseMove:
                    _got.Add($"move {input.X} {input.Y}");
                    break;
                case InputEventKind.MouseWheel:
                    _got.Add(string.Create(CultureInfo.InvariantCulture, $"wheel {input.Y / 120.0:0.##}"));
                    break;
            }
        }
    }

    // A tap of one finger, in every pair that clicks: one left click, after the pointer where it points.
    [Theory]
    [InlineData(Direct, TapAndHold, "to 100 100", "to 100 100", "+L", "-L")]
    [InlineData(Direct, Fingers, "to 100 100", "to 100 100", "+L", "-L")]
    [InlineData(Trackpad, TapAndHold, "+L", "-L")]
    [InlineData(Trackpad, Fingers, "+L", "-L")]
    [InlineData(Trackpad, Halves, "+L", "-L")]
    [InlineData(Look, TapAndHold, "+L", "-L")]
    [InlineData(Direct, ControlsOnly, "to 100 100")]
    [InlineData(Trackpad, ControlsOnly)]
    [InlineData(Look, ControlsOnly)]
    public void ATap(MouseMovement movement, MouseClicks clicks, params string[] got)
    {
        Use(movement, clicks);

        Began(1, 100, 100);
        Wait(80);
        Ended(1);
        Wait(100);

        Assert.Equal(got, _got);
    }

    // A finger that moves past the slop: it drags where it points, and else only moves.
    [Theory]
    [InlineData(Direct, TapAndHold, "to 100 100", "to 100 100", "+L", "to 140 100", "to 140 100", "-L")]
    [InlineData(Direct, Fingers, "to 100 100", "to 100 100", "+L", "to 140 100", "to 140 100", "-L")]
    [InlineData(Direct, ControlsOnly, "to 100 100", "to 109 100", "to 140 100")]
    [InlineData(Trackpad, TapAndHold, "move 13 0", "move 47 0")]
    [InlineData(Trackpad, Fingers, "move 13 0", "move 47 0")]
    [InlineData(Trackpad, Halves, "move 13 0", "move 47 0")]
    [InlineData(Trackpad, ControlsOnly, "move 13 0", "move 47 0")]
    [InlineData(Look, TapAndHold, "move 13 0", "move 47 0")]
    [InlineData(Look, ControlsOnly, "move 13 0", "move 47 0")]
    public void ADrag(MouseMovement movement, MouseClicks clicks, params string[] got)
    {
        Use(movement, clicks);

        Began(1, 100, 100);
        Moved(1, 109, 100);
        Moved(1, 140, 100);
        Wait(600);
        Ended(1);

        Assert.Equal(got, _got);
    }

    // A finger that stays holds a button from the hold time on, where staying does anything.
    [Theory]
    [InlineData(Direct, TapAndHold, 100, "+L", "-L")]
    [InlineData(Direct, Fingers, 100, "+L", "-L")]
    [InlineData(Trackpad, TapAndHold, 100, "+L", "-L")]
    [InlineData(Trackpad, Fingers, 100)]
    [InlineData(Trackpad, Halves, 100, "+L", "-L")]
    [InlineData(Trackpad, Halves, 500, "+R", "-R")]
    [InlineData(Look, TapAndHold, 100, "+L", "-L")]
    [InlineData(Trackpad, ControlsOnly, 100)]
    public void Staying(MouseMovement movement, MouseClicks clicks, double x, params string[] got)
    {
        Use(movement, clicks);
        Began(1, x, 100);
        _got.Clear();

        Wait(299);
        Assert.Empty(_got);
        Wait(1);
        Assert.Equal(got.Take(1), Buttons());
        Wait(1000);
        Ended(1);

        Assert.Equal(got, Buttons());
    }

    [Fact]
    public void AHeldButtonDragsAndTurnsOn()
    {
        Use(Look, TapAndHold);
        Began(1, 100, 100);
        Wait(300);

        Moved(1, 120, 100);
        Began(2, 300, 100);
        Moved(2, 300, 120);
        Ended(2);
        Wait(50);
        Ended(1);

        Assert.Equal(["+L", "move 30 0", "move 0 30", "-L"], _got);
    }

    [Theory]
    [InlineData(Direct, TapAndHold)]
    [InlineData(Trackpad, TapAndHold)]
    [InlineData(Look, TapAndHold)]
    public void StayingClicksRightAfterHalfASecondAndDoesNothingMore(MouseMovement movement, MouseClicks clicks)
    {
        _touch.Mouse = new() { Movement = movement, Clicks = clicks, LongPressClicksRight = true };
        Began(1, 100, 100);
        _got.Clear();

        Wait(499);
        Assert.Empty(_got);
        Wait(1);
        Moved(1, 200, 100);
        Wait(100);
        Ended(1);

        Assert.Equal(["+R", "-R"], Buttons());
        Assert.DoesNotContain(_got, one => one.StartsWith("move", StringComparison.Ordinal));
    }

    // A rest that ends before the right button clicks left where the finger points.
    [Fact]
    public void ARestThatIsTooShortForTheRightButtonStillClicksLeft()
    {
        _touch.Mouse = new() { LongPressClicksRight = true };
        Began(1, 100, 100);
        Wait(450);

        Ended(1);
        Wait(100);

        Assert.Equal(["to 100 100", "to 100 100", "+L", "-L"], _got);
    }

    [Theory]
    [InlineData(9, 250, true)]
    [InlineData(10, 100, false)]
    [InlineData(0, 251, false)]
    public void ATrackpadTapHasASlopAndATime(double moved, int milliseconds, bool clicks)
    {
        Use(Trackpad, Fingers);
        Began(1, 100, 100);
        Moved(1, 100 + moved, 100);
        Wait(milliseconds);
        Ended(1);

        Assert.Equal(clicks, _got.Contains("+L"));
    }

    [Theory]
    [InlineData(Trackpad, TapAndHold, 300, true)]
    [InlineData(Trackpad, Fingers, 300, true)]
    [InlineData(Trackpad, Fingers, 301, false)]
    [InlineData(Trackpad, Halves, 100, false)]
    [InlineData(Look, TapAndHold, 100, false)]
    public void ATapAndThenATouchHoldsTheButton(MouseMovement movement, MouseClicks clicks, int after, bool holds)
    {
        Use(movement, clicks);
        Began(1, 100, 100);
        Ended(1);
        Wait(after);
        _got.Clear();

        Began(2, 100, 100);
        Wait(79);
        Assert.Empty(_got);
        Wait(1);

        Assert.Equal(holds ? ["+L"] : [], _got);
    }

    // The button goes down before the motion, and what the finger went until then is not lost.
    [Fact]
    public void ATapAndThenATouchThatMovesDragsAtOnce()
    {
        Use(Trackpad, Fingers);
        Began(1, 100, 100);
        Ended(1);
        Wait(100);
        _got.Clear();

        Began(2, 100, 100);
        Moved(2, 101, 100);
        Assert.Empty(_got);
        Moved(2, 102, 100);
        Moved(2, 110, 100);
        Wait(50);
        Ended(2);

        Assert.Equal(["+L", "move 3 0", "move 12 0", "-L"], _got);
    }

    // Two fingers that come together right after a tap mean what they always mean, and hold nothing.
    [Theory]
    [InlineData(Fingers, false, "+L", "-L", "+R", "-R")]
    [InlineData(TapAndHold, false, "+L", "-L")]
    [InlineData(Fingers, true, "+L", "-L", "wheel 1", "wheel 1")]
    [InlineData(TapAndHold, true, "+L", "-L", "wheel 1", "wheel 1")]
    public void ATapAndThenTwoFingersIsNoDrag(MouseClicks clicks, bool slides, params string[] got)
    {
        Use(Trackpad, clicks);
        Began(1, 100, 100);
        Ended(1);
        Wait(100);

        Began(2, 100, 100);
        Wait(30);
        Began(3, 160, 100);
        if (slides)
        {
            Moved(2, 100, 160);
            Moved(3, 160, 160);
        }

        Wait(100);
        Ended(2);
        Ended(3);
        Wait(100);

        Assert.Equal(got, _got);
    }

    // Both taps arrive, each down and up for the shortest press.
    [Theory]
    [InlineData(Direct)]
    [InlineData(Trackpad)]
    public void TwoQuickTapsBothArrive(MouseMovement movement)
    {
        Use(movement, TapAndHold);
        for (var tap = 0; tap < 2; tap++)
        {
            Began(tap, 100, 100);
            Wait(20);
            Ended(tap);
            Wait(10);
        }

        Wait(300);

        Assert.Equal(["+L", "-L", "+L", "-L"], Buttons());
        Assert.Equal(50, _shortest, 3);
    }

    [Fact]
    public void LettingEverythingGoDoesNotWaitForTheShortestPress()
    {
        Use(Trackpad, TapAndHold);
        Began(1, 100, 100);
        Ended(1);
        Wait(10);

        _touch.ReleaseAll();

        Assert.Equal(["+L", "-L"], _got);
        Wait(500);
        Assert.Equal(2, _got.Count);
    }

    // Two and three fingers that tap, per pair. The first one begins in the left half.
    [Theory]
    [InlineData(Direct, Fingers, 2, 160, "+R", "-R")]
    [InlineData(Direct, Fingers, 3, 160, "+M", "-M")]
    [InlineData(Trackpad, Fingers, 2, 160, "+R", "-R")]
    [InlineData(Trackpad, Fingers, 3, 160, "+M", "-M")]
    [InlineData(Trackpad, Halves, 2, 500, "+M", "-M")]
    [InlineData(Trackpad, Halves, 2, 160, "+L", "-L")]
    [InlineData(Trackpad, Halves, 3, 500)]
    [InlineData(Direct, TapAndHold, 2, 160)]
    [InlineData(Trackpad, TapAndHold, 2, 160)]
    [InlineData(Look, TapAndHold, 2, 160)]
    [InlineData(Trackpad, ControlsOnly, 2, 160)]
    public void ATapOfSeveral(MouseMovement movement, MouseClicks clicks, int fingers, double x, params string[] got)
    {
        Use(movement, clicks);
        for (var finger = 0; finger < fingers; finger++)
        {
            Began(finger, finger == 0 ? 100 : x, 100);
        }

        Wait(350);
        for (var finger = 0; finger < fingers; finger++)
        {
            Ended(finger);
        }

        Wait(100);

        Assert.Equal(got, Buttons());
        if (movement == Direct)
        {
            Assert.Equal("to 100 100", _got[0]);
        }
    }

    [Theory]
    [InlineData("late")]
    [InlineData("moved")]
    [InlineData("cancelled")]
    public void ATapOfSeveralThatIsNoneClicksNothing(string why)
    {
        Use(Trackpad, Fingers);
        Began(1, 100, 100);
        Began(2, 160, 100);
        switch (why)
        {
            case "late":
                Wait(351);
                break;
            case "moved":
                Moved(2, 171, 100);
                break;
            default:
                Send(2, TouchPhase.Cancelled, 160, 100);
                break;
        }

        Ended(2);
        Ended(1);

        Assert.Empty(_got);
    }

    [Theory]
    [InlineData(Direct, TapAndHold, true)]
    [InlineData(Direct, Fingers, true)]
    [InlineData(Trackpad, TapAndHold, true)]
    [InlineData(Trackpad, Fingers, true)]
    [InlineData(Trackpad, Halves, true)]
    [InlineData(Direct, ControlsOnly, false)]
    [InlineData(Trackpad, ControlsOnly, false)]
    [InlineData(Look, TapAndHold, false)]
    [InlineData(Look, ControlsOnly, false)]
    public void TwoFingersThatSlideTurnTheWheel(MouseMovement movement, MouseClicks clicks, bool turns)
    {
        Use(movement, clicks);
        Began(1, 300, 100);
        Began(2, 500, 100);

        Moved(1, 300, 130);
        Moved(2, 500, 130);
        Moved(1, 300, 160);
        Moved(2, 500, 160);
        Ended(2);
        Moved(1, 300, 300);
        Ended(1);
        Wait(1000);

        var wheel = _got.Where(one => one.StartsWith("wheel", StringComparison.Ordinal))
            .Sum(one => double.Parse(one[6..], CultureInfo.InvariantCulture));
        Assert.Equal(turns ? 2 : 0, wheel, 1);
        Assert.DoesNotContain(_got, one => one[0] is '+' or '-');
    }

    [Theory]
    [InlineData(true, "wheel -0.5", "wheel -1")]
    [InlineData(false, "wheel 0.5", "wheel 1")]
    public void TheWheelCanBeTurnedRound(bool follows, string first, string second)
    {
        _touch.Mouse = new() { Movement = Trackpad, Clicks = Fingers, WheelFollowsFinger = follows };
        Began(1, 300, 300);
        Began(2, 400, 300);

        Moved(1, 300, 270);
        Moved(2, 400, 270);

        Assert.Equal([first, first], _got);
        _got.Clear();
        Moved(1, 300, 210);
        Assert.Equal([second], _got);
    }

    // With the halves, one that rests while another moves holds its button at once, until it lifts.
    [Theory]
    [InlineData(100, "L")]
    [InlineData(700, "R")]
    public void AFingerThatRestsHoldsItsButtonWhileTheOtherMoves(double x, string button)
    {
        Use(Trackpad, Halves);
        Began(1, x, 100);
        Began(2, 800 - x, 100);

        Moved(2, 800 - x, 120);
        Moved(2, 800 - x, 140);
        Moved(2, 800 - x + 10, 140);
        Moved(1, x + 3, 100);
        Wait(50);
        Ended(1);
        Moved(2, 800 - x + 90, 140);
        Ended(2);

        Assert.Equal(["+" + button, "move 0 60", "move 15 0", "-" + button], _got);
    }

    // Two that go apart, up and down, neither turn the wheel nor hold a button, although one of them goes further.
    [Fact]
    public void TwoFingersOnTheHalvesThatGoApartDoNothing()
    {
        Use(Trackpad, Halves);
        Began(1, 100, 200);
        Began(2, 700, 200);

        for (var step = 1; step <= 10; step++)
        {
            Moved(1, 100, 200 - (6 * step));
            Moved(2, 700, 200 + (12 * step));
        }

        Ended(1);
        Ended(2);
        Wait(1000);

        Assert.Empty(_got);
    }

    // The one that rested may have held its button before the other one came.
    [Fact]
    public void AnotherFingerMovesThePointerWhileARestingOneHolds()
    {
        Use(Trackpad, Halves);
        Began(1, 700, 100);
        Wait(300);
        Began(2, 100, 100);

        Moved(2, 120, 100);
        Ended(2);
        Began(3, 100, 100);
        Moved(3, 100, 120);
        Ended(3);
        Wait(50);
        Ended(1);

        Assert.Equal(["+R", "move 30 0", "move 0 30", "-R"], _got);
    }

    [Fact]
    public void ASecondFingerLeavesADragAlone()
    {
        Began(1, 100, 100);
        Moved(1, 140, 100);
        _got.Clear();

        Began(2, 400, 100);
        Moved(2, 400, 200);
        Ended(2);
        Assert.Empty(_got);

        Ended(1);
        Assert.Equal(["to 140 100"], _got);
        Wait(50);
        Assert.Equal(["to 140 100", "-L"], _got);
    }

    [Fact]
    public void TheFingersThatAreLeftDoNothingNew()
    {
        Use(Trackpad, TapAndHold);
        Began(1, 300, 100);
        Began(2, 400, 100);
        Ended(2);

        Began(3, 100, 100);
        Moved(1, 380, 160);
        Moved(3, 100, 160);
        Wait(1000);
        Ended(3);
        Ended(1);

        Assert.Empty(_got);
    }

    // With a look each finger turns the view by itself; where only controls click, the first one alone does anything.
    [Theory]
    [InlineData(TapAndHold, "move 30 0", "move 30 0", "move 30 0")]
    [InlineData(ControlsOnly, "move 30 0")]
    public void SeveralFingersOfALook(MouseClicks clicks, params string[] got)
    {
        Use(Look, clicks);
        Began(1, 100, 100);
        Began(2, 400, 100);

        Moved(1, 120, 100);
        Moved(2, 420, 100);
        Ended(1);
        Moved(2, 440, 100);

        Assert.Equal(got, _got);
    }

    [Theory]
    [InlineData(5, "move 3 0")]
    [InlineData(50, "move 30 0")]
    [InlineData(100, "move 60 0")]
    public void TheSpeedSaysHowFarTheMouseGoes(int speed, string got)
    {
        _touch.Mouse = new() { Movement = Look, Speed = speed };
        Began(1, 100, 100);

        Moved(1, 120, 100);

        Assert.Equal([got], _got);
    }

    [Fact]
    public void MotionKeepsItsFractions()
    {
        Use(Look, TapAndHold);
        Began(1, 100, 100);

        Moved(1, 101, 100);
        Moved(1, 102, 100);

        Assert.Equal(["move 1 0", "move 2 0"], _got);
    }

    // 100 points in the time that makes the speed: 1.5 counts a point, up to 2.5 times as many.
    [Theory]
    [InlineData(Trackpad, true, 300, "move 150 0")]
    [InlineData(Trackpad, true, 1050, "move 262 0")]
    [InlineData(Trackpad, true, 1800, "move 375 0")]
    [InlineData(Trackpad, true, 9000, "move 375 0")]
    [InlineData(Trackpad, false, 1800, "move 150 0")]
    [InlineData(Look, true, 1800, "move 150 0")]
    public void AFastFingerGoesFurtherOnATrackpad(MouseMovement movement, bool goes, double speed, string got)
    {
        _touch.Mouse = new() { Movement = movement, FastGoesFurther = goes };
        Send(1, TouchPhase.Began, 100, 100, seconds: 1);

        Send(1, TouchPhase.Moved, 200, 100, seconds: 1 + (100 / speed));

        Assert.Equal([got], _got);
    }

    [Fact]
    public void ThePointerStandsAboveTheFingerAndStaysInThePicture()
    {
        _touch.Mouse = new() { PointerAboveFinger = true };

        Began(1, 100, 100);
        Ended(1);
        Wait(100);
        Began(2, 200, 20);

        Assert.Equal(["to 100 64", "to 100 64", "+L", "-L", "to 200 0"], _got);
    }

    // With a pointer that kept its distance no finger would get to what stands at the lower edge of the picture.
    [Theory]
    [InlineData(328, "to 100 292")]
    [InlineData(364, "to 100 346")]
    [InlineData(388, "to 100 382")]
    [InlineData(400, "to 100 400")]
    [InlineData(420, "to 100 400")]
    public void ThePointerAboveTheFingerGetsToTheLowerEdge(double y, string got)
    {
        _touch.Mouse = new() { PointerAboveFinger = true };

        Began(1, 100, y);

        Assert.Equal([got], _got);
    }

    // Bars on two sides of a picture in the middle, and then on the other sides of one that the player has dragged to
    // the left, the right, the upper and the lower edge, and into a corner.
    [Theory]
    [InlineData(100, 0, 600, 400, 99, 200)]
    [InlineData(100, 0, 600, 400, 700, 200)]
    [InlineData(0, 50, 800, 300, 400, 49)]
    [InlineData(0, 50, 800, 300, 400, 350)]
    [InlineData(0, 100, 400, 200, 400, 200)]
    [InlineData(0, 100, 400, 200, 790, 200)]
    [InlineData(400, 100, 400, 200, 399, 200)]
    [InlineData(200, 0, 400, 200, 400, 200)]
    [InlineData(200, 200, 400, 200, 400, 199)]
    [InlineData(0, 0, 320, 240, 780, 380)]
    [InlineData(480, 160, 320, 240, 20, 20)]
    public void ATouchThatBeginsOnABarDoesNothingWhereTheFingerPoints(
        double left, double top, double width, double height, double x, double y)
    {
        _touch.SetPicture(s_whole, new PadRect(left, top, width, height));

        Began(1, x, y);
        Wait(2000);
        Moved(1, 400, 200);
        Ended(1);
        Assert.Empty(_got);

        // A trackpad's motion is relative, so there it counts.
        Use(Trackpad, TapAndHold);
        Began(2, x, y);
        Moved(2, x + 10, y);
        Assert.Equal(["move 15 0"], _got);
    }

    // Where the picture reaches the edge of the view there is no bar, and a part of a point is none either.
    [Theory]
    [InlineData(0, 0, 320, 240, 0, 0, "to 0 0")]
    [InlineData(480, 160, 320, 240, 800, 400, "to 320 240")]
    [InlineData(0, 0, 800, 399.67, 400, 399.8, "to 400 400")]
    [InlineData(0.33, 0, 799.34, 400, 799.9, 200, "to 799 200")]
    public void ATouchAtTheEdgeOfTheViewCountsWhereThePictureEndsThere(
        double left, double top, double width, double height, double x, double y, string got)
    {
        _view = (Math.Round(width), Math.Round(height));
        _touch.SetPicture(s_whole, new PadRect(left, top, width, height));

        Began(1, x, y);

        Assert.Equal([got], _got);
    }

    // The trackpad goes over all of the view, so a picture that stands at one side does not move its halves.
    [Theory]
    [InlineData(300, "+L")]
    [InlineData(500, "+R")]
    public void TheHalvesAreThoseOfTheScreenWhereverThePictureStands(double x, string clicked)
    {
        Use(Trackpad, Halves);
        _touch.SetPicture(s_whole, new PadRect(0, 0, 320, 240));

        Began(1, x, 100);
        Ended(1);
        Wait(100);

        Assert.Equal([clicked, clicked.Replace('+', '-')], _got);
    }

    [Fact]
    public void APositionCountsOverThePictureAndStaysAtItsEdge()
    {
        _view = (600, 400);
        _touch.SetPicture(s_whole, new PadRect(100, 0, 600, 400));
        Began(1, 250, 100);
        Assert.Equal(["to 150 100"], _got);
        _got.Clear();

        Moved(1, 50, 100);
        Assert.Equal(["to 150 100", "+L", "to 0 100"], _got);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherWayOrLettingGoDropsTheTouchesAndTheButton(bool changes)
    {
        Began(1, 100, 100);
        Moved(1, 140, 100);
        Began(2, 200, 100);
        _got.Clear();

        if (changes)
        {
            _touch.Mouse = new() { Movement = Trackpad };
        }
        else
        {
            _touch.ReleaseAll();
        }

        Assert.Equal(["-L"], _got);
        Moved(1, 200, 100);
        Ended(1);
        Wait(2000);
        Assert.Single(_got);
    }

    [Fact]
    public void ACancelledFingerNeverClicksAndLetsGo()
    {
        Began(1, 100, 100);
        Send(1, TouchPhase.Cancelled, 100, 100);
        Assert.Equal(["to 100 100"], _got);

        Began(2, 100, 100);
        Wait(300);
        _got.Clear();
        _touch.OnOpenTouches([]);
        Wait(50);
        Assert.Equal(["-L"], _got);
    }

    [Fact]
    public void AControlAndAFingerDoNotLetGoOfEachOthersButton()
    {
        using var controls = new ControlTouches(
            _router,
            ControlPlay.On(TestPresets.With(TestPresets.Control(ControlFace.Blank, ControlAction.Mouse(MousePart.Left)))),
            _time,
            _scheduler.Schedule);
        _router.ShowsOnScreenGamepad = true;
        Use(Trackpad, TapAndHold);
        _got.Clear();
        var place = controls.Places.All[0];
        controls.Began(9, place.X, place.Y);

        Began(1, 100, 100);
        Wait(300);
        Ended(1);
        Wait(100);
        Assert.Equal(["+L"], _got);

        Began(2, 100, 100);
        Wait(300);
        controls.Ended(9);
        Wait(100);
        Assert.Equal(["+L"], _got);
        Ended(2);

        Assert.Equal(["+L", "-L"], _got);

        // What the controls let go of with everything else is not released a second time.
        Began(3, 100, 100);
        Wait(300);
        controls.LetGo();
        controls.Began(9, place.X, place.Y);
        Ended(3);
        Wait(100);
        Assert.Equal(["+L", "-L", "+L", "-L", "+L"], _got);
    }

    // A controller that connects lets everything go, and so does another preset. What a finger does that was down then
    // counts again only after it was lifted, and nothing goes down under one that only rests.
    [Theory]
    [InlineData(100, "controller")]
    [InlineData(400, "controller")]
    [InlineData(100, "preset")]
    [InlineData(400, "preset")]
    public void AFingerThatWasDownWhenEverythingWasLetGoDoesNothingMore(int before, string why)
    {
        using var controls = new ControlTouches(_router, ControlPlay.On(TestPresets.Orchard), _time, _scheduler.Schedule);
        _router.ShowsOnScreenGamepad = true;
        Use(Trackpad, TapAndHold);
        Began(1, 100, 100);
        Wait(before);
        Assert.Equal(before < 300 ? [] : ["+L"], _got);

        if (why == "controller")
        {
            _router.Connected(new object());
        }
        else
        {
            controls.Show(controls.Places);
        }

        Assert.Empty(_down);
        _got.Clear();
        Wait(1000);
        Moved(1, 200, 100);
        Ended(1);
        Wait(1000);
        Assert.Empty(_got);

        Began(2, 100, 100);
        Wait(300);
        Assert.Equal(["+L"], _got);
    }

    [Fact]
    public void AFingerThatDoesNothingIsToldOfOnce()
    {
        var ignored = 0;
        _router.TouchIgnored += (_, _) => ignored++;
        Use(MouseMovement.Off, ControlsOnly);

        Began(1, 100, 100);
        Moved(1, 300, 100);
        Ended(1);
        _touch.OnTouch(new TouchSample(2, TouchOwner.Overlay, TouchPhase.Began, 100, 100, 0));

        Assert.Equal(1, ignored);
        Assert.Empty(_got);
    }

    [Fact]
    public void NothingReachesTheGameWhileTheMenuHoldsTheInputBack()
    {
        _router.IsBlocked = true;

        Began(1, 100, 100);
        Ended(1);

        Assert.Empty(_got);
    }

    // Whatever the fingers did, in every pair that a preset allows: nothing stays down, and no timer is left.
    [Fact]
    public void WhateverTheFingersDoNothingStaysPressed()
    {
        var ways = Enum.GetValues<MouseMovement>().SelectMany(movement => PresetMouse.ClicksFor(movement)
            .Select(clicks => new PresetMouse { Movement = movement, Clicks = clicks })).ToList();
        for (var seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            _touch.ReleaseAll();
            _touch.Mouse = ways[seed % ways.Count] with { LongPressClicksRight = random.Next(2) == 0 };
            _changed.Clear();
            _shortest = double.MaxValue;
            for (var step = 0; step < 80; step++)
            {
                var finger = random.Next(4);
                var (x, y) = (random.Next(0, 8) * 100, random.Next(0, 40) * 10);
                switch (random.Next(8))
                {
                    case 0 or 1:
                        Began(finger, x, y);
                        break;
                    case 2 or 3:
                        Moved(finger, x, y);
                        break;
                    case 4:
                        Ended(finger);
                        break;
                    case 5:
                        Send(finger, TouchPhase.Cancelled, x, y);
                        break;
                    default:
                        Wait(random.Next(1, 200));
                        break;
                }
            }

            for (var finger = 0; finger < 4; finger++)
            {
                Ended(finger);
            }

            Wait(1000);
            Assert.True(_down.Count == 0, $"{seed}: {string.Join(' ', _down)}");
            Assert.Equal(0, _scheduler.Pending);
            Assert.True(_shortest > 49.9, $"{seed}: {_shortest}");
        }
    }

    private IEnumerable<string> Buttons() => _got.Where(one => one[0] is '+' or '-');

    private void Use(MouseMovement movement, MouseClicks clicks)
    {
        _touch.Mouse = new() { Movement = movement, Clicks = clicks };
        _got.Clear();
    }

    private void Wait(int milliseconds) => _scheduler.Advance(TimeSpan.FromMilliseconds(milliseconds));

    private void Began(long id, double x, double y) => Send(id, TouchPhase.Began, x, y);

    private void Moved(long id, double x, double y) => Send(id, TouchPhase.Moved, x, y);

    // A finger lifts where it was last.
    private void Ended(long id) => Send(id, TouchPhase.Ended, 0, 0);

    private void Send(long id, TouchPhase phase, double x, double y, double seconds = 0) =>
        _touch.OnTouch(new TouchSample(id, TouchOwner.GameView, phase, x, y, seconds));
}
