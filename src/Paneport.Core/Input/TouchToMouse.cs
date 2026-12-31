// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Input;

/// <summary>
/// Turns the touches on the game view into mouse input, as the control preset in use says (<see cref="PresetMouse"/>;
/// docs/design/input.md section 9). It looks only at touches that the game view owns, and talks to the
/// <see cref="GameInputRouter"/>. A position is counted over the game's picture, which may leave a part of the view free
/// on any of its sides. Used from the main thread only.
/// </summary>
/// <remarks>
/// A gesture begins with the first finger and ends when all have lifted. A button that a finger clicks or holds is
/// held together with the controls on the screen, so that neither lets go of the other's, and stays down and up for
/// the shortest press (C-0008 section 7).
/// </remarks>
public sealed class TouchToMouse : ITouchObserver
{
    /// <summary>How far a finger may move, in points, and still be a tap, or not yet a drag.</summary>
    public const double MoveSlop = 10;

    /// <summary>How long a touch of one finger may last and still be a tap.</summary>
    public static readonly TimeSpan TapTime = TimeSpan.FromMilliseconds(250);

    /// <summary>Within which time all fingers of a tap of several come and go.</summary>
    public static readonly TimeSpan SeveralTapTime = TimeSpan.FromMilliseconds(350);

    /// <summary>How long a finger rests until it holds a button.</summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(300);

    /// <summary>How long a finger rests for the right button, where staying clicks it.</summary>
    public static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);

    /// <summary>How soon after a tap a trackpad touch counts as the start of a drag.</summary>
    public static readonly TimeSpan DragWindow = TimeSpan.FromMilliseconds(300);

    /// <summary>The counts that a point of a finger's motion moves the mouse by at the usual speed.</summary>
    public const double CountsPerPoint = 1.5;

    /// <summary>The points that two fingers move for one notch of the wheel.</summary>
    public const double PointsPerNotch = 30;

    private const double UsualSpeed = 50;

    // A finger that is slower than the first speed, in points a second, is aiming at something, and stays exact. From
    // the second one on it wants to cross the screen, and the mouse goes this many times as far.
    private const double FasterFrom = 300;
    private const double FastestFrom = 1800;
    private const double FastestFactor = 2.5;

    // How far above the finger the pointer stands, so that the finger does not hide it. This near the lower edge of the
    // picture it comes closer to the finger, evenly, because it would never get to that edge otherwise.
    private const double AboveTheFinger = 36;
    private const double CloserWithin = 72;

    // A picture is cut in whole pixels, so one that fills the view may end a part of a point before its edge.
    private const double LeastBar = 1;

    // After a tap the next finger holds the button once it has gone this far, or has rested for the time below. Until
    // then a second one may come: two that touch together do not come at the same moment.
    private const double LeastDragAfterATap = 2;
    private static readonly TimeSpan s_together = TimeSpan.FromMilliseconds(80);

    private static readonly ControlAction s_left = ControlAction.Mouse(MousePart.Left);
    private static readonly ControlAction s_right = ControlAction.Mouse(MousePart.Right);
    private static readonly ControlAction s_middle = ControlAction.Mouse(MousePart.Middle);

    private readonly GameInputRouter _router;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, Action, IDisposable> _runLater;
    private readonly ControlOutput _output;
    private readonly List<Finger> _fingers = [];
    private PresetMouse _mouse;
    private PadRect _view;
    private PadRect _picture;
    private IDisposable? _rest;
    private (Finger By, ControlAction Button)? _held;
    private long? _lastTap;

    // How often everything had been let go of when the touches in flight began.
    private int _round;

    // The gesture: its first finger, how many took part, when it began, and what has become of it.
    private Finger? _first;
    private int _count;
    private long _began;
    private bool _moved;
    private bool _spent;
    private bool _lifted;
    private bool _afterATap;
    private bool _bothHalves;
    private Pair _pair;
    private double _wheelOrigin;
    private double _wheelLast;

    /// <summary>Creates the converter.</summary>
    /// <param name="router">Where the mouse input goes.</param>
    /// <param name="view">The game view, in the points that its touches are counted in.</param>
    /// <param name="picture">Where the game's picture stands in it.</param>
    /// <param name="mouse">What a finger does.</param>
    /// <param name="time">The clock, for the duration of a touch.</param>
    /// <param name="runLater">Runs an action on the UI thread after a delay; disposing what it returns cancels it.</param>
    public TouchToMouse(
        GameInputRouter router,
        PadRect view,
        PadRect picture,
        PresetMouse mouse,
        TimeProvider time,
        Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(mouse);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(runLater);
        _router = router;
        _time = time;
        _runLater = runLater;
        _output = router.OutputFor(time, runLater);
        _round = _output.Round;
        _view = view;
        _picture = picture;
        _mouse = mouse;
    }

    // What two fingers turned out to do: nothing yet, turn the wheel, or one rests while the other moves.
    private enum Pair
    {
        Open,
        Wheel,
        Rest,
    }

    /// <summary>
    /// Gets or sets what a finger does. Another value drops the touches in flight and releases a button that they
    /// hold.
    /// </summary>
    public PresetMouse Mouse
    {
        get => _mouse;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value != _mouse)
            {
                ReleaseAll();
                _mouse = value;
            }
        }
    }

    /// <summary>Sets where the game's picture stands in the game view, after either of them has changed.</summary>
    /// <param name="view">The view, in points.</param>
    /// <param name="picture">The picture.</param>
    public void SetPicture(PadRect view, PadRect picture) => (_view, _picture) = (view, picture);

    /// <summary>Drops the touches in flight and releases at once the buttons that they hold or click.</summary>
    public void ReleaseAll()
    {
        StopResting();
        _fingers.Clear();
        _lastTap = null;
        Unhold();
        _output.Hurry(s_left);
        _output.Hurry(s_right);
        _output.Hurry(s_middle);
        _round = _output.Round;
    }

    /// <inheritdoc/>
    public void OnTouch(in TouchSample sample)
    {
        if (sample.Owner != TouchOwner.GameView)
        {
            return;
        }

        if (_mouse.Movement == MouseMovement.Off)
        {
            if (sample.Phase == TouchPhase.Began)
            {
                _router.IgnoreTouch();
            }

            return;
        }

        DropWhatWasLetGo();
        switch (sample.Phase)
        {
            case TouchPhase.Began:
                Begin(sample);
                break;
            case TouchPhase.Moved:
                Move(sample);
                break;
            case TouchPhase.Ended:
                End(sample.Id, cancelled: false);
                break;
            case TouchPhase.Cancelled:
                End(sample.Id, cancelled: true);
                break;
        }
    }

    /// <inheritdoc/>
    public void OnOpenTouches(IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        for (var index = _fingers.Count - 1; index >= 0; index--)
        {
            if (index < _fingers.Count && !ids.Contains(_fingers[index].Id))
            {
                End(_fingers[index].Id, cancelled: true);
            }
        }
    }

    // Whatever let everything go, such as a controller that connects or another preset, ended the touches in flight as
    // well: a finger that is still down counts again only after it was lifted, as on a control.
    private void DropWhatWasLetGo()
    {
        if (_round != _output.Round)
        {
            ReleaseAll();
        }
    }

    // The counts that a point of a finger's motion moves the mouse by. A control that turns the view counts the same.
    internal static double CountsFor(PresetMouse mouse) => CountsPerPoint * mouse.Speed / UsualSpeed;

    private static double Distance(double x0, double y0, double x1, double y1) =>
        Math.Sqrt(((x1 - x0) * (x1 - x0)) + ((y1 - y0) * (y1 - y0)));

    private void Begin(in TouchSample sample)
    {
        if (Find(sample.Id) is not null || _fingers.Count >= 3)
        {
            return;
        }

        // A thumb that misses a button beside the picture must not click at the picture's edge. A
        // trackpad's motion is relative, so there a touch counts wherever it begins.
        if (_mouse.Movement == MouseMovement.Direct && IsOnBar(sample.X, sample.Y))
        {
            return;
        }

        var finger = new Finger(sample.Id, sample.X, sample.Y, _time.GetTimestamp()) { At = sample.TimestampSeconds };
        if (_fingers.Count == 0)
        {
            _fingers.Add(finger);
            BeginFirst(finger);
            return;
        }

        // A second finger turns the touch into a gesture of several, whatever the first one meant.
        StopResting();
        _afterATap = false;
        _bothHalves |= IsInRightHalf(finger) != IsInRightHalf(_first!);
        _fingers.Add(finger);
        _count++;
        foreach (var one in _fingers)
        {
            (one.JoinX, one.JoinY, one.WasPast) = (one.X, one.Y, false);
        }

        if (_count == 2)
        {
            _wheelOrigin = _wheelLast = (_fingers[0].Y + finger.Y) / 2;
        }
    }

    private void BeginFirst(Finger finger)
    {
        _first = finger;
        _count = 1;
        _began = finger.StartStamp;
        _moved = _spent = _lifted = _bothHalves = false;
        _pair = Pair.Open;
        var (movement, clicks) = (_mouse.Movement, _mouse.Clicks);
        if (movement == MouseMovement.Direct)
        {
            Point(finger.X, finger.Y);
        }

        var tapped = _lastTap;
        _lastTap = null;
        _afterATap = tapped is { } at && _time.GetElapsedTime(at) <= DragWindow;
        if (_afterATap)
        {
            // A tap and then a touch that stays down or moves: the button is held for as long as it lasts.
            _rest = _runLater(s_together, () => Rested(finger, clicksRight: false));
        }
        else if (clicks is MouseClicks.TapAndHold or MouseClicks.Halves
            || (clicks == MouseClicks.Fingers && movement == MouseMovement.Direct))
        {
            var staysRight = clicks == MouseClicks.TapAndHold && _mouse.LongPressClicksRight;
            _rest = _runLater(staysRight ? LongPress : HoldTime, () => Rested(finger, staysRight));
        }
    }

    private void Rested(Finger finger, bool clicksRight)
    {
        _rest = null;
        DropWhatWasLetGo();
        if (_count != 1 || !_fingers.Contains(finger) || finger.Exceeded || _held is not null)
        {
            return;
        }

        if (_mouse.Movement == MouseMovement.Direct)
        {
            Point(finger.StartX, finger.StartY);
        }

        if (clicksRight)
        {
            _spent = finger.IsDone = true;
            Click(s_right);
        }
        else
        {
            Hold(finger, ButtonOf(finger));
        }
    }

    private void Move(in TouchSample sample)
    {
        if (Find(sample.Id) is not { } finger)
        {
            return;
        }

        var (dx, dy) = (sample.X - finger.X, sample.Y - finger.Y);
        var factor = FactorOf(dx, dy, sample.TimestampSeconds - finger.At);
        (finger.X, finger.Y, finger.At) = (sample.X, sample.Y, sample.TimestampSeconds);
        finger.Exceeded |= Distance(finger.StartX, finger.StartY, finger.X, finger.Y) >= MoveSlop;
        _moved |= finger.Exceeded;
        if (finger.IsDone)
        {
            return;
        }

        if (_afterATap)
        {
            (dx, dy) = (finger.X - finger.StartX, finger.Y - finger.StartY);
            if (Distance(0, 0, dx, dy) < LeastDragAfterATap)
            {
                return;
            }

            StopResting();
            Hold(finger, s_left);
        }

        if (_mouse.Clicks == MouseClicks.ControlsOnly)
        {
            if (finger == _first)
            {
                Follow(finger, dx, dy, factor);
            }
        }
        else if (_mouse.Movement == MouseMovement.Look)
        {
            Follow(finger, dx, dy, factor);
        }
        else if (_held is { } held)
        {
            // Of two on the halves of the screen, the one that holds the button rests and the other one moves.
            var others = _mouse.Clicks == MouseClicks.Halves && _fingers.Count > 1;
            if (others ? finger != held.By : finger == held.By)
            {
                Follow(finger, dx, dy, factor);
            }
        }
        else if (_count > 1)
        {
            if (_count == 2 && !_lifted)
            {
                MoveTwo(finger);
            }
        }
        else if (_mouse.Movement != MouseMovement.Direct)
        {
            Follow(finger, dx, dy, factor);
        }
        else if (finger.Exceeded)
        {
            StopResting();
            Point(finger.StartX, finger.StartY);
            Hold(finger, s_left);
            Point(finger.X, finger.Y);
        }
    }

    private void MoveTwo(Finger finger)
    {
        var (one, two) = (_fingers[0], _fingers[1]);
        var center = (one.Y + two.Y) / 2;
        if (_pair == Pair.Open)
        {
            var turns = Math.Abs(center - _wheelOrigin) >= MoveSlop;
            if (_mouse.Clicks == MouseClicks.Halves)
            {
                // The samples of two fingers come one after another. So only a finger that was past the slop a sample
                // ago shows that the other one really rests, and the wheel wants both of them to have moved.
                var other = finger == one ? two : one;
                if (finger.WasPast && Distance(other.JoinX, other.JoinY, other.X, other.Y) < MoveSlop / 2)
                {
                    _pair = Pair.Rest;
                    _spent = true;
                    Hold(other, ButtonOf(other));
                    Follow(finger, finger.X - finger.JoinX, finger.Y - finger.JoinY, factor: 1);
                    return;
                }

                finger.WasPast = Distance(finger.JoinX, finger.JoinY, finger.X, finger.Y) >= MoveSlop;
                var (first, second) = (one.Y - one.JoinY, two.Y - two.JoinY);
                turns &= first * second > 0 && Math.Min(Math.Abs(first), Math.Abs(second)) >= MoveSlop / 2;
            }

            if (turns)
            {
                _pair = Pair.Wheel;
                _spent = true;
            }
        }

        if (_pair == Pair.Wheel)
        {
            // Fingers dragged down reveal what lies above, as on the phone, so the wheel turns away.
            var notches = (center - _wheelLast) / PointsPerNotch;
            _router.MouseWheel(0, (float)(_mouse.WheelFollowsFinger ? notches : -notches));
            _wheelLast = center;
        }
    }

    private void End(long id, bool cancelled)
    {
        if (Find(id) is not { } finger)
        {
            return;
        }

        _fingers.Remove(finger);
        _lifted = true;
        _spent |= cancelled;
        if (_held is { } held && held.By == finger)
        {
            if (!cancelled && _mouse.Movement == MouseMovement.Direct)
            {
                Point(finger.X, finger.Y);
            }

            _spent = true;
            Unhold();
        }

        if (_fingers.Count > 0)
        {
            return;
        }

        StopResting();
        if (_spent || _mouse.Clicks == MouseClicks.ControlsOnly)
        {
            return;
        }

        if (_count == 1)
        {
            Tap(finger);
        }
        else if (!_moved && _time.GetElapsedTime(_began) <= SeveralTapTime)
        {
            if (_mouse.Clicks == MouseClicks.Fingers)
            {
                Click(_count == 2 ? s_right : s_middle);
            }
            else if (_mouse.Clicks == MouseClicks.Halves && _count == 2)
            {
                Click(_bothHalves ? s_middle : ButtonOf(finger));
            }
        }
    }

    private void Tap(Finger finger)
    {
        if (_mouse.Movement == MouseMovement.Direct)
        {
            // The touch lifted before it became a drag or held the button, however long it lasted.
            Point(finger.StartX, finger.StartY);
            Click(s_left);
        }
        else if (!finger.Exceeded && _time.GetElapsedTime(finger.StartStamp) <= TapTime)
        {
            Click(ButtonOf(finger));
            if (_mouse.Movement == MouseMovement.Trackpad
                && _mouse.Clicks is MouseClicks.TapAndHold or MouseClicks.Fingers)
            {
                _lastTap = _time.GetTimestamp();
            }
        }
    }

    // With the halves of the screen, the half in which a finger began says which button it is, wherever the picture
    // stands: only a trackpad has them, which goes over all of the view.
    private ControlAction ButtonOf(Finger finger) =>
        _mouse.Clicks == MouseClicks.Halves && IsInRightHalf(finger) ? s_right : s_left;

    private bool IsInRightHalf(Finger finger) => finger.StartX >= _view.Center.X;

    private void Click(ControlAction button)
    {
        _output.Press(button);
        _output.Release(button);
    }

    private void Hold(Finger finger, ControlAction button)
    {
        _afterATap = false;
        _held = (finger, button);
        _output.Press(button);
    }

    // What was let go of with everything else in the meantime is not released a second time.
    private void Unhold()
    {
        if (_held is { } held && _round == _output.Round)
        {
            _output.Release(held.Button);
        }

        _held = null;
    }

    private void StopResting()
    {
        _rest?.Dispose();
        _rest = null;
    }

    // The pointer goes to the finger, or the mouse as far as the finger did.
    private void Follow(Finger finger, double dx, double dy, double factor)
    {
        if (_mouse.Movement == MouseMovement.Direct)
        {
            Point(finger.X, finger.Y);
            return;
        }

        var counts = CountsFor(_mouse) * factor;
        _router.MouseMove((float)(dx * counts), (float)(dy * counts));
    }

    private double FactorOf(double dx, double dy, double seconds)
    {
        if (_mouse.Movement != MouseMovement.Trackpad || !_mouse.FastGoesFurther || !(seconds > 0))
        {
            return 1;
        }

        var speed = Math.Sqrt((dx * dx) + (dy * dy)) / seconds;
        return 1 + ((FastestFactor - 1) * Math.Clamp((speed - FasterFrom) / (FastestFrom - FasterFrom), 0, 1));
    }

    // On a side where the picture reaches the edge of the view, a finger beyond that edge still means the picture.
    private bool IsOnBar(double x, double y)
    {
        return isBeside(x, _view.Left, _picture.Left, _picture.Right, _view.Right)
            || isBeside(y, _view.Top, _picture.Top, _picture.Bottom, _view.Bottom);

        static bool isBeside(double at, double first, double begin, double end, double last) =>
            (at < begin && begin - first >= LeastBar) || (at >= end && last - end >= LeastBar);
    }

    // A drag that leaves the picture stays at its edge.
    private void Point(double x, double y)
    {
        if (_picture.Width <= 0 || _picture.Height <= 0)
        {
            return;
        }

        var above = _mouse.PointerAboveFinger
            ? AboveTheFinger * Math.Clamp((_picture.Bottom - y) / CloserWithin, 0, 1)
            : 0;
        _router.MousePosition(
            (float)Math.Clamp((x - _picture.Left) / _picture.Width, 0, 1),
            (float)Math.Clamp((y - above - _picture.Top) / _picture.Height, 0, 1));
    }

    private Finger? Find(long id) => _fingers.Find(finger => finger.Id == id);

    private sealed class Finger(long id, double x, double y, long stamp)
    {
        public long Id { get; } = id;

        public double StartX { get; } = x;

        public double StartY { get; } = y;

        public long StartStamp { get; } = stamp;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        // When it was at X and Y, by the clock of the touches.
        public double At { get; set; }

        public bool Exceeded { get; set; }

        // It does nothing any more, after it clicked the right button by staying.
        public bool IsDone { get; set; }

        // Where it was when the latest finger joined, and whether it was past the slop from there.
        public double JoinX { get; set; }

        public double JoinY { get; set; }

        public bool WasPast { get; set; }
    }
}
