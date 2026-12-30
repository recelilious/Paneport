// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// Changes the controls of a preset in a game: fingers choose a control, drag it and size it, other calls change what
/// belongs to all controls or to the chosen one, and every change can be undone.
/// </summary>
/// <remarks>
/// A change that would break a limit of a preset is not taken (C-0008 section 7). Used from one thread.
/// </remarks>
public sealed class ControlsEditor
{
    // How near its handle a finger takes the size of the chosen control, and how far around the control the frame
    // lies at whose corner that handle is.
    private const double ReachOfTheHandle = 22;
    private const double Frame = 7;

    // A finger that moves less than this only chooses.
    private const double LeastDrag = 4;

    private const double SnapWithin = 5;

    // Two fingers nearer than this count as this far apart, so that a small movement does not change the size much.
    private const double LeastApart = 22;

    // What counts of a control's size when it is asked whether two lie on each other. A stick's ring is faint.
    private const double Solid = 0.94;
    private const double SolidStick = 0.84;

    private const double Step = 24;
    private const int MostSteps = 100;
    private const int MinSizeOfOne = 50;
    private const int MaxSizeOfOne = 200;

    private readonly List<(ControlPreset Preset, int Chosen)> _undo = [];
    private readonly List<(ControlPreset Preset, int Chosen)> _redo = [];
    private readonly List<Finger> _fingers = [];
    private ControlGuide[] _guides = [];
    private ControlScreen _screen;

    // What the latest step was made by, so that the next change of the same goes into it.
    private string? _what;

    // Whether the fingers that are down have made their step.
    private bool _hasStepped;

    // What could be redone before the latest step, which comes back when the step turns out to change nothing.
    private (ControlPreset Preset, int Chosen)[] _forgotten = [];

    // The distance of the two fingers when they began, and the size then.
    private double _apart;
    private int _sizeThen;

    /// <summary>Begins to change a preset.</summary>
    /// <param name="preset">The preset.</param>
    public ControlsEditor(ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Preset = preset;
        Places = new ControlPlaces(preset, 0, 0);
    }

    private enum Role
    {
        Drag,
        Handle,
        Pinch,
    }

    /// <summary>Raised after a call that changed something here, once for each call.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the preset as it is now.</summary>
    public ControlPreset Preset { get; private set; }

    /// <summary>Gets where the controls of <see cref="Preset"/> stand on the screen of <see cref="Fit"/>.</summary>
    public ControlPlaces Places { get; private set; }

    /// <summary>Gets the chosen control's place in the list, or -1.</summary>
    public int Chosen { get; private set; } = -1;

    /// <summary>Gets whether the chosen control lies on another one.</summary>
    public bool IsCrowded => Chosen >= 0 && LiesOnAnother(Places.All[Chosen], Preset.Controls[Chosen].Face, Chosen);

    /// <summary>Gets whether a finger is on the chosen control or on its handle.</summary>
    public bool IsTouched => _fingers.Count > 0;

    /// <summary>Gets the lines that a dragged control stands on, while a finger drags; else none.</summary>
    public IReadOnlyList<ControlGuide> Guides => _guides;

    /// <summary>Gets the dot that a finger drags for the size of the chosen control, or null.</summary>
    public (double X, double Y)? Handle => Chosen < 0
        ? null
        : (Places.All[Chosen].X + (Places.All[Chosen].Width / 2) + Frame,
            Places.All[Chosen].Y + (Places.All[Chosen].Height / 2) + Frame);

    /// <summary>Gets whether there is a step to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Gets whether there is an undone step to do again.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Gets whether the preset has room for another control.</summary>
    public bool CanAdd => Preset.Controls.Count < ControlPresetRules.MaxControls;

    /// <summary>Takes the screen that the controls stand on.</summary>
    /// <param name="width">The width of the screen in points.</param>
    /// <param name="height">Its height.</param>
    /// <param name="left">How far the safe area begins from the left edge.</param>
    /// <param name="top">How far it begins from the upper edge.</param>
    /// <param name="right">How far it ends from the right edge.</param>
    /// <param name="bottom">How far it ends from the lower edge.</param>
    public void Fit(double width, double height, double left, double top, double right, double bottom) => Tell(() =>
    {
        _screen = new(width, height, left, top, right, bottom);
        Place();
    });

    /// <summary>Begins anew with a preset: no steps, no choice, no fingers.</summary>
    /// <param name="preset">The preset.</param>
    public void Take(ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Tell(() =>
        {
            ForgetFingers();
            _undo.Clear();
            _redo.Clear();
            _what = null;
            Chosen = -1;
            Preset = preset;
            Place();
        });
    }

    /// <summary>Takes a finger that touches the screen.</summary>
    /// <param name="finger">The finger, for as long as it is down.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    public void Began(long finger, double x, double y) => Tell(() =>
    {
        if (Find(finger) is not null)
        {
            return;
        }

        _what = null;
        var down = new Finger(finger, x, y);
        if (_fingers.Count == 0 && IsOnTheHandle(x, y))
        {
            down.Role = Role.Handle;
            Grip(down);
        }
        else if (_fingers is [{ Role: Role.Drag } first])
        {
            first.Role = down.Role = Role.Pinch;
            _apart = Math.Max(LeastApart, Distance(first.X, first.Y, x, y));
            _sizeThen = Preset.Controls[Chosen].Size;
            _guides = [];
        }
        else if (_fingers.Count == 0)
        {
            Chosen = Places.At(x, y);
            if (Chosen < 0)
            {
                return;
            }

            Grip(down);
        }
        else
        {
            return;
        }

        _fingers.Add(down);
    });

    /// <summary>Takes a finger that moved.</summary>
    /// <param name="finger">The finger.</param>
    /// <param name="x">Its place from the left edge, in points.</param>
    /// <param name="y">Its place from the upper edge.</param>
    public void Moved(long finger, double x, double y) => Tell(() =>
    {
        if (Find(finger) is not { } moved)
        {
            return;
        }

        (moved.X, moved.Y) = (x, y);
        switch (moved.Role)
        {
            case Role.Drag:
                Drag(moved);
                break;
            case Role.Handle:
                SizeByHandle(moved);
                break;
            default:
                var apart = Distance(_fingers[0].X, _fingers[0].Y, _fingers[1].X, _fingers[1].Y);
                SizeChosen(_sizeThen * Math.Max(LeastApart, apart) / _apart);
                break;
        }
    });

    /// <summary>Takes a finger that was lifted, or that iOS took back.</summary>
    /// <param name="finger">The finger.</param>
    public void Ended(long finger) => Tell(() =>
    {
        if (Find(finger) is not { } ended)
        {
            return;
        }

        _fingers.Remove(ended);
        _guides = [];
        if (_fingers is [{ Role: Role.Pinch } left])
        {
            // It drags on from where it is, so that the control does not jump.
            (left.Role, left.StartX, left.StartY, left.IsDragging) = (Role.Drag, left.X, left.Y, true);
            Grip(left);
        }
        else if (_fingers.Count == 0)
        {
            ForgetFingers();
        }
    });

    /// <summary>Forgets all fingers.</summary>
    public void LetGo() => Tell(ForgetFingers);

    /// <summary>Chooses a control.</summary>
    /// <param name="control">Its place in the list, or -1 for none. A number outside the list is none.</param>
    public void Choose(int control) => Tell(() =>
    {
        var chosen = (uint)control < (uint)Preset.Controls.Count ? control : -1;
        if (chosen != Chosen)
        {
            ForgetFingers();
            _what = null;
            Chosen = chosen;
        }
    });

    /// <summary>Changes the preset. Changes of the same thing that follow each other are one step.</summary>
    /// <param name="what">What is changed.</param>
    /// <param name="change">Gives the changed preset.</param>
    public void Change(string what, Func<ControlPreset, ControlPreset> change)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(change);
        Tell(() => Commit(what, change(Preset), Chosen));
    }

    /// <summary>Changes the chosen control, if there is one.</summary>
    /// <param name="what">What is changed.</param>
    /// <param name="change">Gives the changed control.</param>
    public void ChangeChosen(string what, Func<PresetControl, PresetControl> change)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(change);
        if (Chosen >= 0)
        {
            Change(what, preset => With(preset, Chosen, change(preset.Controls[Chosen])));
        }
    }

    /// <summary>
    /// Adds a control with its own action and chooses it. It goes to the place nearest to the middle of the screen
    /// where it lies on no other control.
    /// </summary>
    /// <param name="face">Its face, one of the preset's kind.</param>
    public void Add(ControlFace face) => Add(face, face.OwnAction());

    // The same with something else to send, and with a change of the preset that goes into the same step.
    internal void Add(ControlFace face, ControlAction action, Func<ControlPreset, ControlPreset>? first = null) =>
        Tell(() =>
        {
            if (CanAdd && Enum.IsDefined(face) && face.BelongsTo(Preset.Kind))
            {
                var control = FreePlaceFor(new(face, ControlAnchor.BottomMiddle, 0, 0, action));
                var next = first?.Invoke(Preset) ?? Preset;
                Commit(null, next with { Controls = [.. next.Controls, control] }, next.Controls.Count);
            }
        });

    /// <summary>Copies the chosen control beside itself and chooses the copy, which lies above all others.</summary>
    public void Duplicate() => Tell(() =>
    {
        if (Chosen < 0 || !CanAdd)
        {
            return;
        }

        var place = Places.All[Chosen];
        var (x, y) = (place.X + Step, place.Y + Step);
        var kept = _screen.Keep(x, y, place.Width, place.Height);
        x = kept.X == x ? x : place.X - Step;
        y = kept.Y == y ? y : place.Y - Step;
        var copy = _screen.Put(Preset.Controls[Chosen], x, y);
        Commit(null, Preset with { Controls = [.. Preset.Controls, copy] }, Preset.Controls.Count);
    });

    /// <summary>Takes the chosen control away.</summary>
    public void Remove() => Tell(() =>
    {
        if (Chosen >= 0)
        {
            Commit(null, Preset with { Controls = [.. Preset.Controls.Where((_, at) => at != Chosen)] }, -1);
        }
    });

    /// <summary>Lets every control change sides.</summary>
    public void Mirror() => Tell(() =>
        Commit(null, Preset with { Controls = [.. Preset.Controls.Select(Mirrored)] }, Chosen));

    /// <summary>Brings back the preset and the choice as they were before the latest step.</summary>
    public void Undo() => Tell(() => Travel(_undo, _redo));

    /// <summary>Does the latest undone step again.</summary>
    public void Redo() => Tell(() => Travel(_redo, _undo));

    // Ends the step of the latest change, so that the next one is a step of its own.
    internal void EndStep() => _what = null;

    // Whether two presets hold the same. The records' own comparison takes lists for different that hold the same.
    internal static bool Same(ControlPreset one, ControlPreset other) =>
        ReferenceEquals(one, other)
        || (one with { Controls = [], Macros = [] } == other with { Controls = [], Macros = [] }
            && one.Controls.SequenceEqual(other.Controls)
            && one.Macros.Count == other.Macros.Count
            && one.Macros.Zip(other.Macros).All(pair => pair.First.Name == pair.Second.Name
                && pair.First.Play == pair.Second.Play
                && pair.First.Steps.SequenceEqual(pair.Second.Steps)));

    private static ControlPreset With(ControlPreset preset, int at, PresetControl control) =>
        preset with { Controls = [.. preset.Controls.Select((one, index) => index == at ? control : one)] };

    private static PresetControl Mirrored(PresetControl control) => control.Anchor switch
    {
        ControlAnchor.BottomLeft => control with { Anchor = ControlAnchor.BottomRight },
        ControlAnchor.BottomRight => control with { Anchor = ControlAnchor.BottomLeft },
        ControlAnchor.TopLeft => control with { Anchor = ControlAnchor.TopRight },
        ControlAnchor.TopRight => control with { Anchor = ControlAnchor.TopLeft },
        _ => control with { X = -control.X },
    };

    private static double Distance(double x, double y, double toX, double toY) =>
        Math.Sqrt(((x - toX) * (x - toX)) + ((y - toY) * (y - toY)));

    private Finger? Find(long id) => _fingers.Find(finger => finger.Id == id);

    private void Place() => Places = new ControlPlaces(
        Preset, _screen.Width, _screen.Height, _screen.Left, _screen.Top, _screen.Right, _screen.Bottom);

    // Raises the event once if the call changed anything that can be seen from outside.
    private void Tell(Action call)
    {
        var (preset, chosen, screen, guides) = (Preset, Chosen, _screen, _guides);
        var (undo, redo, touched) = (CanUndo, CanRedo, IsTouched);
        call();
        if (!Same(preset, Preset) || chosen != Chosen || screen != _screen || !guides.SequenceEqual(_guides)
            || (undo, redo, touched) != (CanUndo, CanRedo, IsTouched))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // A change from outside the fingers. One that changes nothing or breaks a limit is none.
    private void Commit(string? what, ControlPreset next, int chosen)
    {
        ArgumentNullException.ThrowIfNull(next);
        next = WithAMouseThatFits(Preset, next);
        if (Same(Preset, next) || ControlPresetRules.BrokenBy(next) is not null)
        {
            return;
        }

        ForgetFingers();
        if (what is null || what != _what)
        {
            Remember();
        }

        _what = what;
        Preset = next;
        Chosen = chosen < next.Controls.Count ? chosen : -1;
        Place();
        DropEmptyStep();
    }

    // A preset that sends a gamepad alone has a switch for the mouse instead of the mouse turned off. Where a change of
    // what is sent leaves such a preset behind, the mouse goes to the finger again in the same step.
    private static ControlPreset WithAMouseThatFits(ControlPreset before, ControlPreset next) =>
        next.Mouse == before.Mouse && next.Mouse.Movement == MouseMovement.Off && next.SendsGamepadAlone
            ? next with { Mouse = next.Mouse.With(MouseMovement.Direct) }
            : next;

    private void Remember()
    {
        _forgotten = [.. _redo];
        _redo.Clear();
        _undo.Add((Preset, Chosen));
        if (_undo.Count > MostSteps)
        {
            _undo.RemoveAt(0);
        }
    }

    // A step that ended where it began is none.
    private void DropEmptyStep()
    {
        if (_undo.Count > 0 && Same(_undo[^1].Preset, Preset))
        {
            _undo.RemoveAt(_undo.Count - 1);
            _redo.AddRange(_forgotten);
            _forgotten = [];
            _what = null;
        }
    }

    private void Travel(List<(ControlPreset Preset, int Chosen)> from, List<(ControlPreset Preset, int Chosen)> to)
    {
        ForgetFingers();
        _what = null;
        if (from.Count == 0)
        {
            return;
        }

        var (preset, chosen) = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add((Preset, Chosen));
        Preset = preset;
        Chosen = chosen < preset.Controls.Count ? chosen : -1;
        Place();
    }

    private void ForgetFingers()
    {
        _fingers.Clear();
        _guides = [];
        if (_hasStepped)
        {
            _hasStepped = false;
            DropEmptyStep();
        }
    }

    // What the fingers change. All of it, from the first finger down to the last one up, is one step.
    private void ChangeByFinger(PresetControl control)
    {
        var next = With(Preset, Chosen, control);
        if (Same(Preset, next) || ControlPresetRules.BrokenBy(next) is not null)
        {
            return;
        }

        if (!_hasStepped)
        {
            Remember();
            _hasStepped = true;
        }

        Preset = next;
        Place();
    }

    // What a finger counts from: the chosen control as it is now.
    private void Grip(Finger finger)
    {
        finger.Control = Preset.Controls[Chosen];
        finger.Place = Places.All[Chosen];
    }

    private void SizeChosen(double size) => ChangeByFinger(Preset.Controls[Chosen] with
    {
        Size = (int)Math.Clamp(Math.Round(size, MidpointRounding.AwayFromZero), MinSizeOfOne, MaxSizeOfOne),
    });

    // The handle of a small control reaches past the middle of the control. A finger that is nearer to that means the
    // control, which could not be dragged otherwise.
    private bool IsOnTheHandle(double x, double y) =>
        Handle is { } handle
        && Places.All[Chosen] is var place
        && Distance(x, y, handle.X, handle.Y) is var away
        && away <= ReachOfTheHandle
        && away < Distance(x, y, place.X, place.Y);

    private void SizeByHandle(Finger finger)
    {
        var place = finger.Place;
        var (across, down) = ((place.Width / 2) + Frame, (place.Height / 2) + Frame);

        // Nearer to the handle than to the middle, a finger begins at half of the way or further out.
        SizeChosen(finger.Control.Size * reach(finger.X, finger.Y) / reach(finger.StartX, finger.StartY));

        double reach(double x, double y) => Math.Max(Math.Abs(x - place.X) / across, Math.Abs(y - place.Y) / down);
    }

    private void Drag(Finger finger)
    {
        if (!finger.IsDragging && Distance(finger.X, finger.Y, finger.StartX, finger.StartY) < LeastDrag)
        {
            return;
        }

        finger.IsDragging = true;
        var place = finger.Place;
        var wanted = _screen.Keep(
            place.X + finger.X - finger.StartX, place.Y + finger.Y - finger.StartY, place.Width, place.Height);
        var others = Places.All.Where((_, at) => at != Chosen).ToList();
        var lineAcross = Nearest(wanted.X, [_screen.Middle, .. others.Select(other => other.X)]);
        var lineDown = Nearest(wanted.Y, others.Select(other => other.Y));
        var (x, y) = _screen.Keep(lineAcross ?? wanted.X, lineDown ?? wanted.Y, place.Width, place.Height);

        // A line that the control cannot reach without leaving the screen is none.
        List<ControlGuide> guides = [];
        if (lineAcross == x)
        {
            guides.Add(new(true, x));
        }

        if (lineDown == y)
        {
            guides.Add(new(false, y));
        }

        _guides = [.. guides];

        // Back where it began, it is written as it was.
        ChangeByFinger(Math.Abs(x - place.X) < 0.5 && Math.Abs(y - place.Y) < 0.5
            ? finger.Control
            : _screen.Put(Preset.Controls[Chosen], x, y));
    }

    private static double? Nearest(double at, IEnumerable<double> lines) => lines
        .Where(line => Math.Abs(line - at) <= SnapWithin)
        .Select(line => (double?)line)
        .MinBy(line => Math.Abs(line!.Value - at));

    private bool LiesOnAnother(ControlPlace place, ControlFace face, int self)
    {
        for (var at = 0; at < Places.All.Count; at++)
        {
            if (at != self && LieOnEachOther(place, face, Places.All[at], Preset.Controls[at].Face))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LieOnEachOther(
        ControlPlace one, ControlFace oneFace, ControlPlace other, ControlFace otherFace)
    {
        var (first, second) = (oneFace.IsStick() ? SolidStick : Solid, otherFace.IsStick() ? SolidStick : Solid);
        if (one.IsRound && other.IsRound)
        {
            return Distance(one.X, one.Y, other.X, other.Y) < ((one.Width * first) + (other.Width * second)) / 2;
        }

        return Math.Abs(one.X - other.X) < ((one.Width * first) + (other.Width * second)) / 2
            && Math.Abs(one.Y - other.Y) < ((one.Height * first) + (other.Height * second)) / 2;
    }

    // Tries the places of a grid around the middle of the screen, the nearest first.
    private PresetControl FreePlaceFor(PresetControl control)
    {
        var (middleX, middleY) = (_screen.Middle, _screen.Height / 2);
        var size = _screen.Place(Preset, control);
        var (columns, rows) = ((int)(_screen.Width / Step) + 1, (int)(_screen.Height / Step) + 1);
        var grid =
            from row in Enumerable.Range(-rows, (2 * rows) + 1)
            from column in Enumerable.Range(-columns, (2 * columns) + 1)
            orderby (row * row) + (column * column), row, column
            select (X: middleX + (column * Step), Y: middleY + (row * Step));
        foreach (var (x, y) in grid)
        {
            if (_screen.Keep(x, y, size.Width, size.Height) != (x, y))
            {
                continue;
            }

            var put = _screen.Put(control, x, y);
            if (!LiesOnAnother(_screen.Place(Preset, put), put.Face, -1))
            {
                return put;
            }
        }

        return _screen.Put(control, middleX, middleY);
    }

    private sealed class Finger(long id, double x, double y)
    {
        public long Id { get; } = id;

        public Role Role { get; set; }

        public double StartX { get; set; } = x;

        public double StartY { get; set; } = y;

        public double X { get; set; } = x;

        public double Y { get; set; } = y;

        // The chosen control and its place when the finger began to count from them.
        public PresetControl Control { get; set; } = null!;

        public ControlPlace Place { get; set; }

        // Whether it has moved far enough to drag.
        public bool IsDragging { get; set; }
    }
}
