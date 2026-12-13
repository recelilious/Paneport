// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 8, "Touches": which finger belongs to which control, and what each
// control makes of its finger.
public sealed class PadTouchesTests
{
    private readonly PadLayoutFrame _frame = new(PadLayout.Standard, 874, 402, insetLeft: 62, insetRight: 62, insetBottom: 20);
    private readonly PadTouches _touches;
    private readonly List<string[]> _changes = [];

    public PadTouchesTests()
    {
        _touches = new PadTouches(_frame);
        _touches.ElementsChanged += (_, args) => _changes.Add([.. args.Elements.Select(element => element.Id)]);
    }

    public static TheoryData<string, PadButtons> ButtonsById() => new()
    {
        { "a", PadButtons.A },
        { "b", PadButtons.B },
        { "x", PadButtons.X },
        { "y", PadButtons.Y },
        { "lb", PadButtons.LeftShoulder },
        { "rb", PadButtons.RightShoulder },
        { "view", PadButtons.View },
        { "menu", PadButtons.Menu },
        { "l3", PadButtons.LeftThumb },
        { "r3", PadButtons.RightThumb },
    };

    public static TheoryData<double, double, PadButtons> DPadDirections() => new()
    {
        { 1, 0, PadButtons.DPadRight },
        { 1, -1, PadButtons.DPadRight | PadButtons.DPadUp },
        { 0, -1, PadButtons.DPadUp },
        { -1, -1, PadButtons.DPadLeft | PadButtons.DPadUp },
        { -1, 0, PadButtons.DPadLeft },
        { -1, 1, PadButtons.DPadLeft | PadButtons.DPadDown },
        { 0, 1, PadButtons.DPadDown },
        { 1, 1, PadButtons.DPadRight | PadButtons.DPadDown },
    };

    [Theory]
    [MemberData(nameof(ButtonsById))]
    public void EachButtonPressesItsBitForAsLongAsItsFingerIsDown(string id, PadButtons expected)
    {
        var center = CenterOf(id);

        Assert.True(_touches.Began(1, center.X, center.Y));
        Assert.Equal(new PadState(expected), _touches.State);

        // A finger that wanders off keeps these pressed, except for the face buttons.
        if (id is not ("a" or "b" or "x" or "y"))
        {
            _touches.Moved(1, 437, 20);
            Assert.Equal(new PadState(expected), _touches.State);
        }

        _touches.Ended(1);
        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Fact]
    public void ATriggerIsFullyDownOrUp()
    {
        var left = CenterOf("lt");
        var right = CenterOf("rt");

        _touches.Began(1, left.X, left.Y);
        Assert.Equal(new PadState(LeftTrigger: 255), _touches.State);
        _touches.Began(2, right.X, right.Y);
        Assert.Equal(new PadState(LeftTrigger: 255, RightTrigger: 255), _touches.State);
        _touches.Ended(1);
        Assert.Equal(new PadState(RightTrigger: 255), _touches.State);
        _touches.Ended(2);
        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Theory]
    [InlineData(0.00, 0.0)]
    [InlineData(0.05, 0.0)]
    [InlineData(0.10, 0.0)]
    [InlineData(0.55, 0.5)]
    [InlineData(1.00, 1.0)]
    [InlineData(3.00, 1.0)]
    [InlineData(-0.55, -0.5)]
    [InlineData(-9.00, -1.0)]
    public void AStickHasADeadZoneOf10PercentThatItsDeflectionStartsAfter(double offset, double expected)
    {
        var stick = Place("left-stick");
        var radius = stick.Drawn.Width / 2;

        _touches.Began(1, stick.Center.X, stick.Center.Y);
        _touches.Moved(1, stick.Center.X + (offset * radius), stick.Center.Y);

        Assert.Equal(PadMapping.ToAxis((float)expected), _touches.State.LeftX);
        Assert.Equal(0, _touches.State.LeftY);
        Assert.Equal(0, _touches.State.RightX);
    }

    [Fact]
    public void UpIsPositiveForAStick()
    {
        var stick = Place("left-stick");
        var radius = stick.Drawn.Width / 2;

        _touches.Began(1, stick.Center.X, stick.Center.Y);
        _touches.Moved(1, stick.Center.X, stick.Center.Y - radius);
        Assert.Equal(new PadState(LeftY: 32767), _touches.State);

        _touches.Moved(1, stick.Center.X, stick.Center.Y + radius);
        Assert.Equal(new PadState(LeftY: -32767), _touches.State);
    }

    [Fact]
    public void AStickIsLimitedToACircleNotASquare()
    {
        var stick = Place("right-stick");
        var radius = stick.Drawn.Width / 2;

        _touches.Began(1, stick.Center.X, stick.Center.Y);
        _touches.Moved(1, stick.Center.X + (3 * radius), stick.Center.Y - (3 * radius));

        var diagonal = PadMapping.ToAxis(MathF.Sqrt(0.5f));
        Assert.Equal(new PadState(RightX: diagonal, RightY: diagonal), _touches.State);
        var shown = _touches.ShownBy(stick.Element);
        Assert.Equal(1, Math.Sqrt((shown.DeflectionX * shown.DeflectionX) + (shown.DeflectionY * shown.DeflectionY)), 6);
    }

    [Fact]
    public void AStickShowsItsKnobWithoutTheDeadZoneAndFollowsTheFinger()
    {
        var stick = Place("left-stick");
        var radius = stick.Drawn.Width / 2;

        _touches.Began(1, stick.Center.X - (0.05 * radius), stick.Center.Y);

        var shown = _touches.ShownBy(stick.Element);
        Assert.True(shown.Pressed);
        Assert.Equal(-0.05, shown.DeflectionX, 6);
        Assert.Equal(0, shown.DeflectionY, 6);
        Assert.Equal(PadState.Neutral, _touches.State);

        _touches.Ended(1);
        Assert.Equal(default, _touches.ShownBy(stick.Element));
    }

    [Fact]
    public void TwoSticksWorkAtTheSameTime()
    {
        var left = Place("left-stick");
        var right = Place("right-stick");

        _touches.Began(1, left.Center.X, left.Center.Y);
        _touches.Began(2, right.Center.X, right.Center.Y);
        _touches.Moved(1, left.Center.X + left.Drawn.Width, left.Center.Y);
        _touches.Moved(2, right.Center.X, right.Center.Y + right.Drawn.Width);

        Assert.Equal(new PadState(LeftX: 32767, RightY: -32767), _touches.State);
    }

    [Fact]
    public void TwoFingersOnOneStickCountOnce()
    {
        var stick = Place("left-stick");
        var radius = stick.Drawn.Width / 2;

        _touches.Began(1, stick.Center.X, stick.Center.Y);
        _touches.Began(2, stick.Center.X, stick.Center.Y);
        _touches.Moved(1, stick.Center.X + radius, stick.Center.Y);
        _touches.Moved(2, stick.Center.X - radius, stick.Center.Y);
        Assert.Equal(32767, _touches.State.LeftX);

        // The older finger counts, and when it lifts the other one takes over.
        _touches.Ended(1);
        Assert.Equal(-32767, _touches.State.LeftX);
    }

    [Theory]
    [MemberData(nameof(DPadDirections))]
    public void TheDPadHasEightDirections(double right, double down, PadButtons expected)
    {
        var dpad = Place("dpad");
        var radius = dpad.Drawn.Width / 2;
        var scale = 0.6 * radius / Math.Sqrt((right * right) + (down * down));

        _touches.Began(1, dpad.Center.X + (right * scale), dpad.Center.Y + (down * scale));

        Assert.Equal(new PadState(expected), _touches.State);
        Assert.Equal(expected, _touches.ShownBy(dpad.Element).Buttons);
    }

    [Fact]
    public void TheDPadHasADeadCenterOf20PercentOfItsRadius()
    {
        var dpad = Place("dpad");
        var radius = dpad.Drawn.Width / 2;

        _touches.Began(1, dpad.Center.X + (0.19 * radius), dpad.Center.Y);
        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.True(_touches.ShownBy(dpad.Element).Pressed);

        _touches.Moved(1, dpad.Center.X + (0.21 * radius), dpad.Center.Y);
        Assert.Equal(new PadState(PadButtons.DPadRight), _touches.State);
    }

    [Fact]
    public void ADiagonalBeginsAt22AndAHalfDegrees()
    {
        var dpad = Place("dpad");
        var radius = 0.8 * dpad.Drawn.Width / 2;
        _touches.Began(1, dpad.Center.X + radius, dpad.Center.Y);

        _touches.Moved(1, dpad.Center.X + (radius * Math.Cos(20 * Math.PI / 180)), dpad.Center.Y - (radius * Math.Sin(20 * Math.PI / 180)));
        Assert.Equal(PadButtons.DPadRight, _touches.State.Buttons);

        _touches.Moved(1, dpad.Center.X + (radius * Math.Cos(25 * Math.PI / 180)), dpad.Center.Y - (radius * Math.Sin(25 * Math.PI / 180)));
        Assert.Equal(PadButtons.DPadRight | PadButtons.DPadUp, _touches.State.Buttons);
    }

    [Fact]
    public void AThumbSlidesBetweenTheFaceButtons()
    {
        var a = CenterOf("a");
        var b = CenterOf("b");
        var y = CenterOf("y");
        _touches.Began(1, a.X, a.Y);
        Assert.Equal(PadButtons.A, _touches.State.Buttons);

        _touches.Moved(1, b.X, b.Y);
        Assert.Equal(PadButtons.B, _touches.State.Buttons);

        _touches.Moved(1, y.X, y.Y);
        Assert.Equal(PadButtons.Y, _touches.State.Buttons);

        // Off every face button it presses none, and it can come back.
        _touches.Moved(1, 437, 20);
        Assert.Equal(PadState.Neutral, _touches.State);
        _touches.Moved(1, a.X, a.Y);
        Assert.Equal(PadButtons.A, _touches.State.Buttons);

        _touches.Ended(1);
        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Fact]
    public void AFaceButtonIsNotTakenByAnotherKindOfControlOnTheWay()
    {
        var a = CenterOf("a");
        var stick = CenterOf("right-stick");
        _touches.Began(1, a.X, a.Y);

        _touches.Moved(1, stick.X, stick.Y);

        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Fact]
    public void AFingerThatBeganOnAShoulderStaysOnItWhereverItGoes()
    {
        var shoulder = CenterOf("lb");
        var a = CenterOf("a");
        _touches.Began(1, shoulder.X, shoulder.Y);

        _touches.Moved(1, a.X, a.Y);

        Assert.Equal(PadButtons.LeftShoulder, _touches.State.Buttons);
    }

    [Fact]
    public void TwoFingersOnTwoControlsPressBoth()
    {
        var a = CenterOf("a");
        var trigger = CenterOf("rt");
        var stick = Place("left-stick");

        _touches.Began(1, a.X, a.Y);
        _touches.Began(2, trigger.X, trigger.Y);
        _touches.Began(3, stick.Center.X, stick.Center.Y);
        _touches.Moved(3, stick.Center.X + stick.Drawn.Width, stick.Center.Y);

        Assert.Equal(new PadState(PadButtons.A, 0, 255, 32767), _touches.State);

        _touches.Ended(2);
        Assert.Equal(new PadState(PadButtons.A, 0, 0, 32767), _touches.State);
    }

    [Fact]
    public void TwoFingersOnOneButtonCountOnce()
    {
        var a = CenterOf("a");
        _touches.Began(1, a.X, a.Y);
        _changes.Clear();

        Assert.True(_touches.Began(2, a.X + 3, a.Y));
        Assert.Empty(_changes);
        Assert.Equal(PadButtons.A, _touches.State.Buttons);

        _touches.Ended(1);
        Assert.Equal(PadButtons.A, _touches.State.Buttons);
        Assert.Empty(_changes);

        _touches.Ended(2);
        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.Equal([["a"]], _changes);
    }

    [Fact]
    public void ATouchOutsideEveryControlPassesToTheGame()
    {
        Assert.False(_touches.Began(1, 437, 134));

        // Nothing follows from it.
        _touches.Moved(1, CenterOf("a").X, CenterOf("a").Y);
        _touches.Ended(1);

        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.Empty(_changes);
    }

    [Fact]
    public void ACancelledTouchCountsAsLifted()
    {
        var a = CenterOf("a");
        _touches.Began(1, a.X, a.Y);

        _touches.Cancelled(1);

        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.Equal(default, _touches.ShownBy(Find("a")));
    }

    [Fact]
    public void ResetLiftsEveryTouchAndTellsWhatChanged()
    {
        var a = CenterOf("a");
        var trigger = CenterOf("lt");
        _touches.Began(1, a.X, a.Y);
        _touches.Began(2, trigger.X, trigger.Y);
        _changes.Clear();

        _touches.Reset();

        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.Equal([["a", "lt"]], _changes);

        // A touch that was lifted by the reset does nothing when it ends.
        _touches.Ended(1);
        Assert.Equal([["a", "lt"]], _changes);
    }

    [Fact]
    public void TheEventNamesTheControlsThatChanged()
    {
        var a = CenterOf("a");
        var b = CenterOf("b");
        var stick = Place("left-stick");

        _touches.Began(1, a.X, a.Y);
        Assert.Equal([["a"]], _changes);

        // A move inside the same button changes nothing that is shown.
        _touches.Moved(1, a.X + 2, a.Y);
        Assert.Single(_changes);

        _touches.Moved(1, b.X, b.Y);
        Assert.Equal(["a", "b"], _changes[^1]);

        _touches.Began(2, stick.Center.X + 10, stick.Center.Y);
        Assert.Equal(["left-stick"], _changes[^1]);
        _touches.Moved(2, stick.Center.X + 20, stick.Center.Y);
        Assert.Equal(["left-stick"], _changes[^1]);
        Assert.Equal(4, _changes.Count);
    }

    [Fact]
    public void AnEventForAnUnknownTouchChangesNothing()
    {
        _touches.Moved(9, 100, 100);
        _touches.Ended(9);
        _touches.Cancelled(9);

        Assert.Empty(_changes);
        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Fact]
    public void ABeganOfAnOpenTouchIsNotCountedTwice()
    {
        var a = CenterOf("a");
        Assert.True(_touches.Began(1, a.X, a.Y));

        Assert.True(_touches.Began(1, a.X, a.Y));
        _touches.Ended(1);

        Assert.Equal(PadState.Neutral, _touches.State);
    }

    [Fact]
    public void ANewFrameDropsTheTouchesInFlight()
    {
        var a = CenterOf("a");
        _touches.Began(1, a.X, a.Y);

        var larger = new PadLayoutFrame(PadLayout.Standard, 956, 440, 62, 0, 62, 20);
        _touches.SetFrame(larger);

        Assert.Equal(PadState.Neutral, _touches.State);
        Assert.Same(larger, _touches.Frame);
        Assert.True(_touches.Began(2, larger.Of(Find("b")).Center.X, larger.Of(Find("b")).Center.Y));
        Assert.Equal(PadButtons.B, _touches.State.Buttons);
    }

    private static PadElement Find(string id) => PadLayout.Standard.Elements.Single(element => element.Id == id);

    private PadElementFrame Place(string id) => _frame.Of(Find(id));

    private PadPoint CenterOf(string id) => Place(id).Center;
}
