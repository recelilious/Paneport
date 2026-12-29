// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>
/// Turns touches on the controls of a preset into what the title gets (docs/design/control-presets.md section 9).
/// </summary>
/// <remarks>
/// <para>
/// A finger belongs to the control on which it began until it lifts. Only between A, B, X and Y may it slide.
/// </para>
/// <para>
/// While a finger on the picture turns the view (<see cref="MouseMovement.Look"/>), one that began on a button turns
/// it as well as it moves, keeps holding its button and does not slide.
/// </para>
/// <para>
/// Everything is let go when <see cref="LetGo"/> or <see cref="Show"/> is called, and whenever the router lets go of
/// what the title holds or the controls come or go: when the menu or the app's keyboard opens, a controller connects,
/// the app is no longer active or the title ends (C-0008 section 7). A finger that is still down then counts again only
/// after it was lifted.
/// </para>
/// <para>Used from the main thread.</para>
/// </remarks>
public sealed class ControlTouches : IDisposable
{
    /// <summary>
    /// The way of a stick from its middle to where it is pushed all the way, as a part of its width. A stick that only
    /// tries the feel counts the same way.
    /// </summary>
    public const double WayOfAStick = 0.38;

    // From how far around its place a stick is taken up that has its middle where the finger lands.
    private const double ReachOfAFollower = 120;

    // From which part of its way on a stick or a d-pad presses a direction, and how much further back it lets go of it.
    private const double DirectionFrom = 0.25;
    private const double DirectionKeeps = 0.05;

    // Where a stick counts as pushed to its edge, and until where it still does, so that a finger that rests there
    // does not press and let go again and again.
    private const double EdgeFrom = 0.97;
    private const double EdgeUntil = 0.9;

    private const double PointsOfANotch = 13;

    // What a stick that is pushed all the way moves the mouse in a second, at the usual speed.
    private const double CountsOfASecond = 900;
    private const double UsualSpeed = 50;

    private static readonly TimeSpan s_doubleTap = TimeSpan.FromMilliseconds(320);

    private readonly GameInputRouter _router;
    private readonly TimeProvider _time;
    private readonly ControlOutput _output;
    private readonly List<Finger> _fingers = [];
    private readonly HashSet<int> _locked = [];
    private ControlShown[] _shown = [];
    private (int Control, long At)? _lastTouch;

    /// <summary>Starts to take touches for a title.</summary>
    /// <param name="router">Where the input goes.</param>
    /// <param name="places">The controls on the screen.</param>
    /// <param name="time">The clock.</param>
    /// <param name="runLater">Runs an action on the main thread after a time. Disposing what it returns cancels it.</param>
    public ControlTouches(
        GameInputRouter router, ControlPlaces places, TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(runLater);
        _router = router;
        _time = time;
        _output = router.OutputFor(time, runLater);
        Places = places;
        Show(places);
        router.Released += OnReleased;
        router.OnScreenGamepadChanged += OnReleased;
    }

    /// <summary>Raised after some controls show something else, once for each call.</summary>
    public event EventHandler<ControlsChangedEventArgs>? ControlsChanged;

    /// <summary>Raised when the user taps a control that does something in the app itself.</summary>
    public event EventHandler<AppControlEventArgs>? AppAsked;

    /// <summary>Gets the controls on the screen.</summary>
    public ControlPlaces Places { get; private set; }

    /// <summary>Shows other controls, for another preset or another size of the screen, and lets everything go.</summary>
    /// <param name="places">The controls on the screen.</param>
    public void Show(ControlPlaces places)
    {
        ArgumentNullException.ThrowIfNull(places);
        LetGo();
        Places = places;
        _shown = new ControlShown[places.All.Count];
        _router.OnScreenSendsGamepad = places.Preset.SendsGamepad;
    }

    /// <summary>Gets what a control shows.</summary>
    /// <param name="control">Its place in the preset's list.</param>
    /// <returns>What it shows.</returns>
    public ControlShown ShownBy(int control) => _shown[control];

    /// <summary>Tells whether a finger that touches the screen there would be on a control.</summary>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    /// <returns>Whether <see cref="Began"/> would take it.</returns>
    public bool IsOnControl(double x, double y) => ControlUnder(x, y) >= 0;

    /// <summary>Takes a finger that touches the screen.</summary>
    /// <param name="id">The finger, for as long as it is down.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    /// <returns>Whether it is on a control. Otherwise it is on the picture, and not known here any more.</returns>
    public bool Began(long id, double x, double y)
    {
        if (Find(id) is not null)
        {
            return true;
        }

        var at = ControlUnder(x, y);
        if (at < 0)
        {
            return false;
        }

        var finger = new Finger(id, x, y)
        {
            Slides = IsSlidOver(Places.Preset.Controls[at]),
            CanAim = Places.Preset.Controls[at].Face.Gesture() == ControlGesture.Press,
        };
        _fingers.Add(finger);

        // A second finger on a stick or a wheel would fight with the first one.
        if (Places.Preset.Controls[at].Face.Gesture() == ControlGesture.Press || FingerOn(at) is null)
        {
            Take(finger, at);
        }

        Announce();
        return true;
    }

    /// <summary>Takes a finger that moved. One that is not on a control is ignored.</summary>
    /// <param name="id">The finger.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    public void Moved(long id, double x, double y)
    {
        if (Find(id) is not { } finger)
        {
            return;
        }

        var (dx, dy) = (x - finger.X, y - finger.Y);
        (finger.X, finger.Y) = (x, y);
        var mouse = _router.TouchMouse;
        if (finger.CanAim && mouse.Movement == MouseMovement.Look)
        {
            var counts = TouchToMouse.CountsFor(mouse);
            _router.MouseMove((float)(dx * counts), (float)(dy * counts));
        }
        else if (finger.Slides)
        {
            var at = Places.At(x, y, IsSlidOver);
            if (at != finger.Control)
            {
                Leave(finger);
                Take(finger, at);
            }
        }
        else if (finger.Control >= 0)
        {
            var control = Places.Preset.Controls[finger.Control];
            switch (control.Face.Gesture())
            {
                case ControlGesture.Direction:
                    Push(finger, control);
                    break;
                case ControlGesture.Turn:
                    Turn(finger, control);
                    break;
            }
        }

        Announce();
    }

    /// <summary>Takes a finger that was lifted.</summary>
    /// <param name="id">The finger.</param>
    public void Ended(long id) => Lift(id, isTap: true);

    /// <summary>Takes a finger that iOS took back. It asks nothing of the app.</summary>
    /// <param name="id">The finger.</param>
    public void Cancelled(long id) => Lift(id, isTap: false);

    /// <summary>
    /// Lets everything go at once, also what is locked, and forgets the fingers that are down. Whoever opens the
    /// adjusting of the controls calls this (C-0008 section 7). What the router knows of needs no call.
    /// </summary>
    public void LetGo()
    {
        _fingers.Clear();
        _locked.Clear();
        _lastTouch = null;
        _output.LetGo();
        Announce();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _router.Released -= OnReleased;
        _router.OnScreenGamepadChanged -= OnReleased;
        LetGo();
        _router.OnScreenSendsGamepad = true;
    }

    private static bool IsSlidOver(PresetControl control) =>
        control.Face <= ControlFace.Y && control.Press != PressMode.Lock && control.Action.CanBeHeld;

    // The button that a double tap presses on a stick that sends one of the gamepad's.
    private static ControlAction? ThumbOf(ControlAction action) =>
        action == ControlAction.Pad(PadPart.LeftStick) ? ControlAction.Pad(PadPart.LeftThumb)
        : action == ControlAction.Pad(PadPart.RightStick) ? ControlAction.Pad(PadPart.RightThumb)
        : null;

    private StickFeel FeelOf(ControlFace face) =>
        face == ControlFace.RightStick ? Places.Preset.RightStick : Places.Preset.LeftStick;

    private void OnReleased(object? sender, EventArgs e) => LetGo();

    private Finger? Find(long id) => _fingers.Find(finger => finger.Id == id);

    // Whatever is sent may open the menu, which lets everything go. What the same finger would press after that would
    // stay down, because nobody would let it go.
    private bool Counts(Finger finger) => _fingers.Contains(finger);

    private Finger? FingerOn(int control)
    {
        foreach (var finger in _fingers)
        {
            if (finger.Control == control)
            {
                return finger;
            }
        }

        return null;
    }

    private int ControlUnder(double x, double y)
    {
        if (!_router.IsOnScreenGamepadVisible || _router.IsBlocked || _router.IsTyping)
        {
            return -1;
        }

        var at = Places.At(x, y);
        return at >= 0 ? at : FollowerNear(x, y);
    }

    // A free stick near the finger that has its middle where the finger lands.
    private int FollowerNear(double x, double y)
    {
        var (found, nearest) = (-1, ReachOfAFollower);
        for (var at = 0; at < Places.All.Count; at++)
        {
            var face = Places.Preset.Controls[at].Face;
            var distance = Math.Sqrt(Math.Pow(x - Places.All[at].X, 2) + Math.Pow(y - Places.All[at].Y, 2));
            if (distance <= nearest && face.IsStick() && FeelOf(face).FollowsFinger && FingerOn(at) is null)
            {
                (found, nearest) = (at, distance);
            }
        }

        return found;
    }

    private void Take(Finger finger, int at)
    {
        if (at < 0 || !Counts(finger))
        {
            return;
        }

        finger.Control = at;
        var control = Places.Preset.Controls[at];
        switch (control.Face.Gesture())
        {
            case ControlGesture.Direction:
                Grip(finger, control);
                break;
            case ControlGesture.Turn:
                finger.TurnedAt = finger.Y;
                break;
            case var _ when !control.Action.CanBeHeld:
                break;
            case var _ when control.Press != PressMode.Lock:
                _output.Press(control.Action, control.Press == PressMode.Repeat);
                break;
            case var _ when _locked.Add(at):
                _output.Press(control.Action);
                break;
            default:
                _locked.Remove(at);
                _output.Release(control.Action);
                break;
        }
    }

    private void Leave(Finger finger)
    {
        if (finger.Control < 0)
        {
            return;
        }

        var control = Places.Preset.Controls[finger.Control];
        finger.Control = -1;
        switch (control.Face.Gesture())
        {
            case ControlGesture.Direction:
                HoldDirections(finger, []);
                Steer(control.Action);
                break;
            case ControlGesture.Press when control.Action.CanBeHeld && control.Press != PressMode.Lock:
                _output.Release(control.Action, control.Press == PressMode.Repeat);
                break;
        }
    }

    private void Lift(long id, bool isTap)
    {
        if (Find(id) is not { } finger)
        {
            return;
        }

        // As with any button of iOS, a finger that lifts elsewhere has changed its mind.
        var asked = isTap && finger.Control >= 0 && Places.At(finger.X, finger.Y) == finger.Control
            ? Places.Preset.Controls[finger.Control].Action
            : ControlAction.None;
        _fingers.Remove(finger);
        Leave(finger);
        Announce();
        if (asked.Kind == ControlActionKind.App)
        {
            AppAsked?.Invoke(this, new AppControlEventArgs((AppControl)asked.Value));
        }
    }

    private void Grip(Finger finger, PresetControl control)
    {
        var place = Places.All[finger.Control];
        var feel = FeelOf(control.Face);
        finger.Follows = control.Face.IsStick() && feel.FollowsFinger;
        finger.Middle = finger.Follows ? new PadPoint(finger.X, finger.Y) : new PadPoint(place.X, place.Y);
        if (control.Face.IsStick() && feel.DoubleTapPresses && ThumbOf(control.Action) is { } thumb)
        {
            if (_lastTouch is { } last && last.Control == finger.Control && _time.GetElapsedTime(last.At) < s_doubleTap)
            {
                _lastTouch = null;
                _output.Press(thumb);
                _output.Release(thumb);

                // The button can be what opens the menu, and other controls may show by now.
                if (!Counts(finger))
                {
                    return;
                }
            }
            else
            {
                _lastTouch = (finger.Control, _time.GetTimestamp());
            }
        }

        Push(finger, control);
    }

    private void Push(Finger finger, PresetControl control)
    {
        var way = WayOfAStick * Places.All[finger.Control].Width;
        var (x, y) = ((finger.X - finger.Middle.X) / way, (finger.Middle.Y - finger.Y) / way);
        var length = Math.Sqrt((x * x) + (y * y));
        if (length > 1)
        {
            (x, y, length) = (x / length, y / length, 1);
        }

        (finger.PushX, finger.PushY) = (x, y);
        var feel = control.Face.IsStick() ? FeelOf(control.Face) : null;

        // The curve of a stick has no say in this, because a key is down or up.
        var from = Math.Max(DirectionFrom, (feel?.DeadZone.Inner ?? 0) / 100.0);
        finger.Way = length >= (finger.Way == ControlDirections.NoWay ? from : from - DirectionKeeps)
            ? ControlDirections.WayOf(x, y, finger.Way)
            : ControlDirections.NoWay;
        if (ControlDirections.Of(control.Action) is { } directions)
        {
            finger.IsAtEdge = length >= (finger.IsAtEdge ? EdgeUntil : EdgeFrom);
            var wanted = ControlDirections.At(directions, finger.Way);
            HoldDirections(
                finger, finger.IsAtEdge && control.EdgeAction != ControlAction.None ? [.. wanted, control.EdgeAction] : wanted);
            return;
        }

        var answer = feel?.AnswerTo(length) ?? (finger.Way == ControlDirections.NoWay ? 0 : 1);
        var share = length > 0 ? answer / length : 0;
        (finger.SentX, finger.SentY) = (x * share, y * share);
        Steer(control.Action);
    }

    // The keys or buttons that a finger on a stick or d-pad holds, each of them once.
    private void HoldDirections(Finger finger, ControlAction[] wanted)
    {
        var before = finger.Directions;
        finger.Directions = [.. wanted.Distinct()];
        foreach (var action in before.Except(finger.Directions))
        {
            _output.Release(action);
        }

        foreach (var action in finger.Directions.Except(before))
        {
            if (Counts(finger))
            {
                _output.Press(action);
            }
        }
    }

    // A stick of the gamepad, or the mouse, goes where the finger pushes that came last.
    private void Steer(ControlAction action)
    {
        var last = _fingers.FindLast(
            finger => finger.Control >= 0 && Places.Preset.Controls[finger.Control].Action == action);
        var (x, y) = last is null ? (0, 0) : (last.SentX, last.SentY);
        if (action == ControlAction.Mouse(MousePart.Move))
        {
            var speed = CountsOfASecond * Places.Preset.Mouse.Speed / UsualSpeed;
            _output.Move(x * speed, -y * speed);
        }
        else if (ThumbOf(action) is not null)
        {
            _output.Push((PadPart)action.Value, x, y);
        }
    }

    private void Turn(Finger finger, PresetControl control)
    {
        finger.Turned = finger.StartY - finger.Y;
        var notches = (int)((finger.TurnedAt - finger.Y) / PointsOfANotch);
        finger.TurnedAt -= notches * PointsOfANotch;
        if (notches != 0 && control.Action == ControlAction.Mouse(MousePart.Wheel))
        {
            _output.Turn(Places.Preset.Mouse.WheelFollowsFinger ? notches : -notches);
        }
    }

    private void Announce()
    {
        List<int>? changed = null;
        for (var at = 0; at < _shown.Length; at++)
        {
            var finger = FingerOn(at);
            var shown = new ControlShown(
                finger is not null,
                _locked.Contains(at),
                finger is { Follows: true } ? finger.Middle : null,
                finger?.PushX ?? 0,
                finger?.PushY ?? 0,
                finger?.Turned ?? 0,
                ControlDirections.ArmsOf(finger?.Way ?? ControlDirections.NoWay));
            if (shown != _shown[at])
            {
                _shown[at] = shown;
                (changed ??= []).Add(at);
            }
        }

        if (changed is not null)
        {
            ControlsChanged?.Invoke(this, new ControlsChangedEventArgs(changed));
        }
    }

    private sealed class Finger(long id, double x, double y)
    {
        public long Id { get; } = id;

        public double StartY { get; } = y;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        // The control that it is on, or -1 where it slid off, or where another finger has the control.
        public int Control { get; set; } = -1;

        public bool Slides { get; init; }

        // Whether it began on a button, from which the view can be turned.
        public bool CanAim { get; init; }

        // On a stick or a d-pad: from where it is pushed, how far, what the title gets of it, and what it holds.
        public bool Follows { get; set; }

        public PadPoint Middle { get; set; }

        public double PushX { get; set; }

        public double PushY { get; set; }

        public double SentX { get; set; }

        public double SentY { get; set; }

        public int Way { get; set; } = ControlDirections.NoWay;

        public bool IsAtEdge { get; set; }

        public ControlAction[] Directions { get; set; } = [];

        // On the wheel: where the last notch was, and how far it was turned in all.
        public double TurnedAt { get; set; }

        public double Turned { get; set; }
    }
}
