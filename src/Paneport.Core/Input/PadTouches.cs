// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Turns the touches on the on-screen gamepad into a gamepad state (docs/design/input.md section 8).
/// A finger belongs to the control on which it began until it lifts, except that a finger on a face
/// button may slide to another face button. Used from one thread.
/// </summary>
public sealed class PadTouches
{
    private const double StickDeadZone = 0.10;
    private const double DPadDeadCenter = 0.20;

    private readonly List<Finger> _fingers = [];
    private Dictionary<PadElement, PadElementState> _shown = [];

    /// <summary>Creates the touch mapper for a placed layout.</summary>
    /// <param name="frame">The layout on the screen.</param>
    public PadTouches(PadLayoutFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Frame = frame;
    }

    /// <summary>Raised after a touch changed what some controls show, once per call, with the controls that changed.</summary>
    public event EventHandler<PadElementsChangedEventArgs>? ElementsChanged;

    /// <summary>Gets the layout on the screen.</summary>
    public PadLayoutFrame Frame { get; private set; }

    /// <summary>Gets the state of the gamepad that the touches make.</summary>
    public PadState State { get; private set; }

    /// <summary>Puts the controls somewhere else, for a new screen size. Touches in flight are dropped.</summary>
    /// <param name="frame">The layout on the screen.</param>
    public void SetFrame(PadLayoutFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _fingers.Clear();
        Refresh();
        Frame = frame;
    }

    /// <summary>Gets what a control shows.</summary>
    /// <param name="element">A control of the layout.</param>
    /// <returns>Its state, which is idle when no finger holds it.</returns>
    public PadElementState ShownBy(PadElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _shown.TryGetValue(element, out var state) ? state : default;
    }

    /// <summary>Starts a touch.</summary>
    /// <param name="id">The finger's number, unique among the open touches.</param>
    /// <param name="x">The x in points.</param>
    /// <param name="y">The y in points.</param>
    /// <returns>True when a control took it; false when it lies outside every hit area and belongs to the game.</returns>
    public bool Began(long id, double x, double y)
    {
        if (Find(id) is { } open)
        {
            return open.Element is not null;
        }

        if (Frame.ElementAt(x, y) is not { } element)
        {
            return false;
        }

        _fingers.Add(new Finger(id, x, y, element) { SlidesBetweenFaceButtons = element.Kind == PadElementKind.FaceButton });
        Refresh();
        return true;
    }

    /// <summary>Moves a touch. A touch that no control took, or that is not open, changes nothing.</summary>
    /// <param name="id">The finger's number.</param>
    /// <param name="x">The x in points.</param>
    /// <param name="y">The y in points.</param>
    public void Moved(long id, double x, double y)
    {
        if (Find(id) is not { } finger)
        {
            return;
        }

        finger.X = x;
        finger.Y = y;
        if (finger.SlidesBetweenFaceButtons)
        {
            // A thumb slides between the face buttons; off all of them, it presses none.
            finger.Element = Frame.ElementAt(x, y, PadElementKind.FaceButton);
        }

        Refresh();
    }

    /// <summary>Lifts a touch.</summary>
    /// <param name="id">The finger's number.</param>
    public void Ended(long id)
    {
        if (Find(id) is { } finger)
        {
            _fingers.Remove(finger);
            Refresh();
        }
    }

    /// <summary>Takes a touch away, which counts as lifted.</summary>
    /// <param name="id">The finger's number.</param>
    public void Cancelled(long id) => Ended(id);

    /// <summary>Lifts every touch.</summary>
    public void Reset()
    {
        _fingers.Clear();
        Refresh();
    }

    private static double Limit(double x, double y, out double scaledX, out double scaledY)
    {
        var length = Math.Sqrt((x * x) + (y * y));
        if (length > 1)
        {
            x /= length;
            y /= length;
            length = 1;
        }

        scaledX = x;
        scaledY = y;
        return length;
    }

    private static PadButtons DirectionOf(double dx, double dy)
    {
        // Eight sectors of 45 degrees, centered on the axes, counted from the right and up.
        var angle = Math.Atan2(-dy, dx);
        var sector = (int)Math.Round(angle / (Math.PI / 4), MidpointRounding.AwayFromZero);
        var index = ((sector % 8) + 8) % 8;
        return index switch
        {
            0 => PadButtons.DPadRight,
            1 => PadButtons.DPadRight | PadButtons.DPadUp,
            2 => PadButtons.DPadUp,
            3 => PadButtons.DPadLeft | PadButtons.DPadUp,
            4 => PadButtons.DPadLeft,
            5 => PadButtons.DPadLeft | PadButtons.DPadDown,
            6 => PadButtons.DPadDown,
            _ => PadButtons.DPadRight | PadButtons.DPadDown,
        };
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

    // Works the whole state out again from the open fingers. A control belongs to the oldest finger
    // that is on it, so that two fingers on one control count once.
    private void Refresh()
    {
        var shown = new Dictionary<PadElement, PadElementState>();
        var buttons = PadButtons.None;
        byte leftTrigger = 0;
        byte rightTrigger = 0;
        short leftX = 0;
        short leftY = 0;
        short rightX = 0;
        short rightY = 0;
        foreach (var finger in _fingers)
        {
            if (finger.Element is not { } element || shown.ContainsKey(element))
            {
                continue;
            }

            var place = Frame.Of(element);
            var center = place.Center;
            switch (element.Kind)
            {
                case PadElementKind.Button or PadElementKind.FaceButton:
                    buttons |= element.Buttons;
                    shown[element] = new PadElementState(true, element.Buttons);
                    break;
                case PadElementKind.Trigger:
                    if (element.Side == PadSide.Left)
                    {
                        leftTrigger = byte.MaxValue;
                    }
                    else
                    {
                        rightTrigger = byte.MaxValue;
                    }

                    shown[element] = new PadElementState(true);
                    break;
                case PadElementKind.Stick:
                    var radius = Math.Max(place.Drawn.Width / 2, 1);
                    var length = Limit((finger.X - center.X) / radius, (center.Y - finger.Y) / radius, out var sx, out var sy);
                    shown[element] = new PadElementState(true, PadButtons.None, sx, sy);
                    var factor = length <= StickDeadZone ? 0 : (length - StickDeadZone) / (1 - StickDeadZone) / length;
                    var axisX = PadMapping.ToAxis((float)(sx * factor));
                    var axisY = PadMapping.ToAxis((float)(sy * factor));
                    if (element.Side == PadSide.Left)
                    {
                        leftX = axisX;
                        leftY = axisY;
                    }
                    else
                    {
                        rightX = axisX;
                        rightY = axisY;
                    }

                    break;
                case PadElementKind.DPad:
                    var dpadRadius = Math.Max(place.Drawn.Width / 2, 1);
                    var dx = finger.X - center.X;
                    var dy = finger.Y - center.Y;
                    var directions = Math.Sqrt((dx * dx) + (dy * dy)) < DPadDeadCenter * dpadRadius
                        ? PadButtons.None
                        : DirectionOf(dx, dy);
                    buttons |= directions;
                    shown[element] = new PadElementState(true, directions);
                    break;
            }
        }

        State = new PadState(buttons, leftTrigger, rightTrigger, leftX, leftY, rightX, rightY);
        var changed = new List<PadElement>();
        foreach (var element in Frame.Layout.Elements)
        {
            var before = _shown.TryGetValue(element, out var old) ? old : default;
            var after = shown.TryGetValue(element, out var now) ? now : default;
            if (before != after)
            {
                changed.Add(element);
            }
        }

        _shown = shown;
        if (changed.Count > 0)
        {
            ElementsChanged?.Invoke(this, new PadElementsChangedEventArgs(changed));
        }
    }

    private sealed class Finger(long id, double x, double y, PadElement? element)
    {
        public long Id { get; } = id;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        public PadElement? Element { get; set; } = element;

        public bool SlidesBetweenFaceButtons { get; init; }
    }
}
