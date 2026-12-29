// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Buttons = Paneport.Core.Input.MouseButton;

namespace Paneport.Core.Input;

/// <summary>
/// Turns the touches on the game view into mouse input (docs/design/input.md section 9). It looks
/// only at touches that the game view owns, and talks to the <see cref="GameInputRouter"/>. A position
/// is counted over the game's picture, which may stand in the middle of the view with a bar on two sides.
/// Used from the main thread only.
/// </summary>
public sealed class TouchToMouse : ITouchObserver
{
    /// <summary>How far a finger may move, in points, and still be a tap, or not yet a drag.</summary>
    public const double MoveSlop = 10;

    /// <summary>How long a touch may last and still be a tap.</summary>
    public static readonly TimeSpan TapTime = TimeSpan.FromMilliseconds(250);

    /// <summary>How long a finger rests, in direct mode, for the right button.</summary>
    public static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);

    /// <summary>How soon after a tap a trackpad touch counts as the start of a drag.</summary>
    public static readonly TimeSpan DragWindow = TimeSpan.FromMilliseconds(300);

    /// <summary>The counts that a point of a finger's motion moves the pointer by in trackpad mode.</summary>
    public const double CountsPerPoint = 1.5;

    /// <summary>The points that two fingers move for one notch of the wheel.</summary>
    public const double PointsPerNotch = 30;

    private readonly GameInputRouter _router;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, Action, IDisposable> _runLater;
    private readonly List<Finger> _fingers = [];
    private TouchMouseMode _mode;
    private PadRect _picture;
    private IDisposable? _longPress;
    private bool _leftHeld;
    private bool _consumed;
    private bool _scrolling;
    private bool _rightDone;
    private long _twoFingerStart;
    private double _scrollOrigin;
    private double _scrollLast;
    private long? _lastTap;

    /// <summary>Creates the converter.</summary>
    /// <param name="router">Where the mouse input goes.</param>
    /// <param name="picture">Where the game's picture stands in the game view, in points.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="time">The clock, for the duration of a touch.</param>
    /// <param name="runLater">Runs an action on the UI thread after a delay; disposing what it returns cancels it.</param>
    public TouchToMouse(
        GameInputRouter router,
        PadRect picture,
        TouchMouseMode mode,
        TimeProvider time,
        Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(runLater);
        _router = router;
        _time = time;
        _runLater = runLater;
        _picture = picture;
        _mode = mode;
    }

    /// <summary>
    /// Gets or sets the mode. A change drops the touches in flight and releases a button that they
    /// hold.
    /// </summary>
    public TouchMouseMode Mode
    {
        get => _mode;
        set
        {
            if (value != _mode)
            {
                ReleaseAll();
                _mode = value;
            }
        }
    }

    /// <summary>Sets where the game's picture stands in the game view, after a rotation or a resize.</summary>
    /// <param name="picture">The picture, in points.</param>
    public void SetPicture(PadRect picture) => _picture = picture;

    /// <summary>Drops the touches in flight and releases the button that they hold.</summary>
    public void ReleaseAll()
    {
        _longPress?.Dispose();
        _longPress = null;
        _fingers.Clear();
        if (_leftHeld)
        {
            _leftHeld = false;
            _router.MouseButton(Buttons.Left, false);
        }

        _consumed = false;
        _scrolling = false;
        _rightDone = false;
        _lastTap = null;
    }

    /// <inheritdoc/>
    public void OnTouch(in TouchSample sample)
    {
        if (sample.Owner != TouchOwner.GameView)
        {
            return;
        }

        if (_mode == TouchMouseMode.Off)
        {
            if (sample.Phase == TouchPhase.Began)
            {
                _router.IgnoreTouch();
            }

            return;
        }

        switch (sample.Phase)
        {
            case TouchPhase.Began:
                Begin(sample);
                break;
            case TouchPhase.Moved:
                Move(sample);
                break;
            case TouchPhase.Ended:
                End(sample, cancelled: false);
                break;
            case TouchPhase.Cancelled:
                End(sample, cancelled: true);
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
                var lost = _fingers[index];
                End(new TouchSample(lost.Id, TouchOwner.GameView, TouchPhase.Cancelled, lost.X, lost.Y, 0), cancelled: true);
            }
        }
    }

    private static double Distance(double x0, double y0, double x1, double y1) =>
        Math.Sqrt(((x1 - x0) * (x1 - x0)) + ((y1 - y0) * (y1 - y0)));

    private void Begin(in TouchSample sample)
    {
        if (Find(sample.Id) is not null || _fingers.Count >= 2)
        {
            return;
        }

        // A thumb that misses a button beside the picture must not click at the picture's edge. A
        // trackpad's motion is relative, so there a touch counts wherever it begins.
        if (_mode == TouchMouseMode.Direct && IsOnBar(sample.X, sample.Y))
        {
            return;
        }

        var finger = new Finger(sample.Id, sample.X, sample.Y, _time.GetTimestamp());
        if (_fingers.Count == 0)
        {
            _consumed = false;
            _scrolling = false;
            _rightDone = false;
            _fingers.Add(finger);
            BeginFirst(finger);
            return;
        }

        if (_leftHeld)
        {
            // A drag is under way, and a second finger must not let go of it.
            return;
        }

        // A second finger turns the touch into a gesture of two, whatever the first one meant.
        _longPress?.Dispose();
        _longPress = null;
        _fingers.Add(finger);
        _consumed = true;
        _twoFingerStart = finger.StartStamp;
        _scrollOrigin = (_fingers[0].Y + finger.Y) / 2;
        _scrollLast = _scrollOrigin;
    }

    private void BeginFirst(Finger finger)
    {
        if (_mode == TouchMouseMode.Direct)
        {
            Position(finger.StartX, finger.StartY);
            _longPress = _runLater(LongPress, () => FireLongPress(finger));
            return;
        }

        if (_lastTap is { } tapped && _time.GetElapsedTime(tapped) <= DragWindow)
        {
            // A tap and then a touch that stays down: the button is held for as long as it lasts.
            _leftHeld = true;
            _router.MouseButton(Buttons.Left, true);
        }

        _lastTap = null;
    }

    private void FireLongPress(Finger finger)
    {
        _longPress = null;
        if (_fingers.Count != 1 || _fingers[0] != finger || finger.Exceeded || _leftHeld || _consumed)
        {
            return;
        }

        _rightDone = true;
        Position(finger.StartX, finger.StartY);
        _router.MouseButton(Buttons.Right, true);
        _router.MouseButton(Buttons.Right, false);
    }

    private void Move(in TouchSample sample)
    {
        if (Find(sample.Id) is not { } finger)
        {
            return;
        }

        var previousX = finger.X;
        var previousY = finger.Y;
        finger.X = sample.X;
        finger.Y = sample.Y;
        finger.Exceeded |= Distance(finger.StartX, finger.StartY, finger.X, finger.Y) >= MoveSlop;
        if (_fingers.Count == 2)
        {
            Scroll();
            return;
        }

        if (_consumed || _rightDone)
        {
            return;
        }

        if (_mode == TouchMouseMode.Trackpad)
        {
            _router.MouseMove((float)((finger.X - previousX) * CountsPerPoint), (float)((finger.Y - previousY) * CountsPerPoint));
            return;
        }

        if (!_leftHeld && finger.Exceeded)
        {
            _longPress?.Dispose();
            _longPress = null;
            _leftHeld = true;
            Position(finger.StartX, finger.StartY);
            _router.MouseButton(Buttons.Left, true);
        }

        if (_leftHeld)
        {
            Position(finger.X, finger.Y);
        }
    }

    private void Scroll()
    {
        var centerY = (_fingers[0].Y + _fingers[1].Y) / 2;
        if (!_scrolling)
        {
            if (Math.Abs(centerY - _scrollOrigin) < MoveSlop)
            {
                return;
            }

            _scrolling = true;
        }

        // Fingers dragged down reveal what lies above, as on the phone, so the wheel turns away.
        _router.MouseWheel(0, (float)((centerY - _scrollLast) / PointsPerNotch));
        _scrollLast = centerY;
    }

    private void End(in TouchSample sample, bool cancelled)
    {
        if (Find(sample.Id) is not { } finger)
        {
            return;
        }

        var wasTwo = _fingers.Count == 2;
        _fingers.Remove(finger);
        if (wasTwo)
        {
            // Only a trackpad has a right button for two fingers, and only a quick, still tap counts.
            if (!cancelled && _mode == TouchMouseMode.Trackpad && !_scrolling && !finger.Exceeded && !_fingers[0].Exceeded
                && _time.GetElapsedTime(_twoFingerStart) <= TapTime)
            {
                _router.MouseButton(Buttons.Right, true);
                _router.MouseButton(Buttons.Right, false);
            }

            _scrolling = false;
            return;
        }

        _longPress?.Dispose();
        _longPress = null;
        if (_leftHeld)
        {
            if (!cancelled && _mode == TouchMouseMode.Direct)
            {
                Position(finger.X, finger.Y);
            }

            _leftHeld = false;
            _router.MouseButton(Buttons.Left, false);
            return;
        }

        if (cancelled || _consumed || _rightDone)
        {
            return;
        }

        if (_mode == TouchMouseMode.Direct)
        {
            // The touch lifted before it became a drag, however long it lasted.
            Position(finger.StartX, finger.StartY);
            Click(Buttons.Left);
        }
        else if (!finger.Exceeded && _time.GetElapsedTime(finger.StartStamp) <= TapTime)
        {
            Click(Buttons.Left);
            _lastTap = _time.GetTimestamp();
        }
    }

    private void Click(Buttons button)
    {
        _router.MouseButton(button, true);
        _router.MouseButton(button, false);
    }

    // The view begins at 0, so a picture that begins further in has a bar on that side, and one on the
    // other side, since it stands in the middle. Without bars no touch is on one.
    private bool IsOnBar(double x, double y) =>
        (_picture.Left > 0 && (x < _picture.Left || x >= _picture.Right))
        || (_picture.Top > 0 && (y < _picture.Top || y >= _picture.Bottom));

    // A drag that leaves the picture stays at its edge.
    private void Position(double x, double y)
    {
        if (_picture.Width <= 0 || _picture.Height <= 0)
        {
            return;
        }

        _router.MousePosition(
            (float)Math.Clamp((x - _picture.Left) / _picture.Width, 0, 1),
            (float)Math.Clamp((y - _picture.Top) / _picture.Height, 0, 1));
    }

    private Finger? Find(long id)
    {
        foreach (var finger in _fingers)
        {
            if (finger.Id == id)
            {
                return finger;
            }
        }

        return null;
    }

    private sealed class Finger(long id, double x, double y, long stamp)
    {
        public long Id { get; } = id;

        public double StartX { get; } = x;

        public double StartY { get; } = y;

        public long StartStamp { get; } = stamp;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        public bool Exceeded { get; set; }
    }
}
