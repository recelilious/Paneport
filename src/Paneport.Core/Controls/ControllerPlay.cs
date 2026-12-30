// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

// What one real controller does by the title's gamepad preset (docs/design/control-presets.md). It takes the parts
// that do something else than their own; those that do their own go through the router as they are. Parts of the
// gamepad go to this controller's own slot, keys and the mouse to the output that all share. Used from the main thread.
internal sealed class ControllerPlay
{
    private readonly ControlOutput _shared;
    private readonly ControlOutput _own;
    private readonly ControllerMouse _mouse;
    private readonly MacroPlayer _macros;
    private readonly HashSet<ControlFace> _locked = [];

    // The keys and buttons that each stick and the d-pad hold, the way that it goes, and whether it is at its edge.
    private readonly ControlAction[]?[] _directions = new ControlAction[]?[ControllerParts.Count];
    private readonly int[] _ways = [.. Enumerable.Repeat(ControlDirections.NoWay, ControllerParts.Count)];
    private readonly bool[] _isAtEdge = new bool[ControllerParts.Count];

    // The parts that push a stick of the gamepad that is not theirs, in the order in which they began.
    private readonly List<(ControlFace Part, PadPart Stick, double X, double Y)> _sticks = [];

    private readonly HashSet<ControlAction> _touched = [];
    private ControllerParts _parts = new(null);
    private PadState _made;

    // The digital inputs that are down, those that count only after they were up, and the buttons that were taken.
    private uint _held;
    private uint _ignored;
    private uint _taken;

    // Counts the times that everything was let go, so that what goes on after one holds nothing.
    private int _round;

    // The changed action runs when what this controller makes of the gamepad changed.
    public ControllerPlay(
        GameInputRouter router, TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater,
        ControlOutput shared, ControllerMouse mouse, Action changed)
    {
        _shared = shared;
        _mouse = mouse;
        _own = new ControlOutput(router, time, runLater, pad =>
        {
            _made = pad;
            changed();
        });
        _macros = new(time, runLater, OutputOf, Note);
    }

    public bool HoldsAnything =>
        _taken != 0 || _locked.Count > 0 || _sticks.Count > 0 || _made != PadState.Neutral || _macros.IsAnyRunning
        || _directions.Any(held => held is { Length: > 0 });

    // A new state of the controller. What it asks of the app is added to the list.
    public void Take(PadState state, ControllerParts parts, List<AppControl> asked)
    {
        _parts = parts;
        _held = ControllerParts.Pressed(state, _held);
        _ignored &= _held;
        var round = _round;
        for (var at = 0; at < ControllerParts.Count && round == _round; at++)
        {
            var face = (ControlFace)at;
            if (parts.IsPlain(face) || parts.Of(face) is not { } control)
            {
                continue;
            }

            if (face.IsStick())
            {
                var (x, y) = face == ControlFace.LeftStick
                    ? (state.LeftX, state.LeftY)
                    : (state.RightX, state.RightY);
                Push(face, control, x / (double)short.MaxValue, y / (double)short.MaxValue, parts.FeelOf(face));
            }
            else if (face == ControlFace.DPad)
            {
                var down = (PadButtons)(_held & ~_ignored);
                Push(
                    face,
                    control,
                    Way(down, PadButtons.DPadRight, PadButtons.DPadLeft),
                    Way(down, PadButtons.DPadUp, PadButtons.DPadDown),
                    feel: null);
            }
            else
            {
                Button(face, control, asked);
            }
        }

        if (round == _round)
        {
            _mouse.Apply(_shared);
        }
    }

    // Lets go of everything at once, ends the locks, and takes what is down only after it was up.
    public void LetGo(PadState state)
    {
        _round++;
        List<(ControlAction Action, bool Repeats)> releases = [.. _macros.Stop().Select(action => (action, false))];
        for (var at = 0; at < ControllerParts.Count; at++)
        {
            var face = (ControlFace)at;
            var control = _parts.Of(face);
            if (control is not null && _locked.Contains(face))
            {
                releases.Add((control.Action, false));
            }
            else if (control is { Press: not PressMode.Lock } && control.Action.CanBeHeld
                && (_taken & ControllerParts.BitsOf(face)) != 0)
            {
                releases.Add((control.Action, control.Press == PressMode.Repeat));
            }

            releases.AddRange((_directions[at] ?? []).Select(action => (action, false)));
            _directions[at] = null;
            _ways[at] = ControlDirections.NoWay;
            _isAtEdge[at] = false;
        }

        ControlAction[] touched = [.. _touched];
        _touched.Clear();
        _locked.Clear();
        _taken = 0;
        _sticks.Clear();
        _held = ControllerParts.Pressed(state, _held);
        _ignored = _held;
        _mouse.Remove(this);

        // Only now that nothing is held here, because what hears of a release may ask to let go once more.
        _mouse.Apply(_shared);
        foreach (var (action, repeats) in releases)
        {
            OutputOf(action).Release(action, repeats);
        }

        foreach (var action in touched)
        {
            _shared.Hurry(action);
        }

        _own.LetGo();
    }

    // What the title gets of the gamepad: the parts that do their own as they are, with what the others make.
    public PadState Compose(PadState state, ControllerParts parts)
    {
        var left = StickOf(PadPart.LeftStick, ControlFace.LeftStick, state.LeftX, state.LeftY, parts);
        var right = StickOf(PadPart.RightStick, ControlFace.RightStick, state.RightX, state.RightY, parts);
        var leftTrigger = parts.IsPlain(ControlFace.LeftTrigger) ? state.LeftTrigger : (byte)0;
        var rightTrigger = parts.IsPlain(ControlFace.RightTrigger) ? state.RightTrigger : (byte)0;
        return new PadState(
            (state.Buttons & (PadButtons)parts.Plain) | _made.Buttons,
            Math.Max(leftTrigger, _made.LeftTrigger),
            Math.Max(rightTrigger, _made.RightTrigger),
            left.X,
            left.Y,
            right.X,
            right.Y);
    }

    private static int Way(PadButtons down, PadButtons plus, PadButtons minus) =>
        ((down & plus) != 0 ? 1 : 0) - ((down & minus) != 0 ? 1 : 0);

    // What another part pushes goes before the stick's own, which never rests quite in its middle.
    private (short X, short Y) StickOf(PadPart stick, ControlFace own, short x, short y, ControllerParts parts)
    {
        for (var at = _sticks.Count - 1; at >= 0; at--)
        {
            if (_sticks[at].Stick == stick)
            {
                return (PadMapping.ToAxis((float)_sticks[at].X), PadMapping.ToAxis((float)_sticks[at].Y));
            }
        }

        return parts.IsPlain(own) ? parts.Shape(own, x, y) : default;
    }

    private void Button(ControlFace face, PresetControl control, List<AppControl> asked)
    {
        var bit = ControllerParts.BitsOf(face);
        var isDown = (_held & ~_ignored & bit) != 0;
        if (isDown == ((_taken & bit) != 0))
        {
            return;
        }

        _taken ^= bit;
        var action = control.Action;
        if (action.Kind == ControlActionKind.Macro)
        {
            if (isDown)
            {
                _macros.Press((int)face, _parts.Preset!.Macros[action.Value]);
            }
            else
            {
                _macros.Lift((int)face);
            }
        }
        else if (!action.CanBeHeld)
        {
            if (!isDown && action.Kind == ControlActionKind.App)
            {
                asked.Add((AppControl)action.Value);
            }
        }
        else if (control.Press != PressMode.Lock)
        {
            if (isDown)
            {
                Press(action, control.Press == PressMode.Repeat);
            }
            else
            {
                OutputOf(action).Release(action, control.Press == PressMode.Repeat);
            }
        }
        else if (isDown && _locked.Add(face))
        {
            Press(action);
        }
        else if (isDown)
        {
            _locked.Remove(face);
            OutputOf(action).Release(action);
        }
    }

    private void Push(ControlFace face, PresetControl control, double x, double y, StickFeel? feel)
    {
        var push = StickPush.Within(x, y);
        var at = (int)face;
        _ways[at] = StickPush.WayOf(push, feel, _ways[at]);
        if (ControlDirections.Of(control.Action) is { } directions)
        {
            Hold(at, StickPush.Held(directions, control.EdgeAction, push.Length, _ways[at], ref _isAtEdge[at]));
            return;
        }

        var sent = StickPush.Sent(push.X, push.Y, push.Length, StickPush.Answer(feel, push.Length, _ways[at]));
        if (control.Action == ControlAction.Mouse(MousePart.Move))
        {
            var (across, down) = StickPush.MouseSpeed(sent.X, sent.Y, _parts.Preset!.Mouse);
            _mouse.Set(this, face, across, down);
        }
        else if (control.Action.Kind == ControlActionKind.Pad
            && (PadPart)control.Action.Value is PadPart.LeftStick or PadPart.RightStick)
        {
            var index = _sticks.FindIndex(source => source.Part == face);
            if (sent == default)
            {
                if (index >= 0)
                {
                    _sticks.RemoveAt(index);
                }
            }
            else if (index >= 0)
            {
                _sticks[index] = (face, (PadPart)control.Action.Value, sent.X, sent.Y);
            }
            else
            {
                _sticks.Add((face, (PadPart)control.Action.Value, sent.X, sent.Y));
            }
        }
    }

    private void Hold(int at, ControlAction[] wanted)
    {
        var before = _directions[at] ?? [];
        var round = _round;

        // The list has at every moment what is held, so that letting go in the middle of this releases no more.
        foreach (var action in before.Except(wanted))
        {
            if (round == _round)
            {
                _directions[at] = [.. _directions[at]!.Where(held => held != action)];
                OutputOf(action).Release(action);
            }
        }

        foreach (var action in wanted.Except(before))
        {
            if (round == _round)
            {
                _directions[at] = [.. _directions[at] ?? [], action];
                Press(action);
            }
        }
    }

    private ControlOutput OutputOf(ControlAction action) => action.Kind == ControlActionKind.Pad ? _own : _shared;

    private void Press(ControlAction action, bool repeats = false)
    {
        Note(action);
        OutputOf(action).Press(action, repeats);
    }

    // What the shared output may still have to press when everything is let go.
    private void Note(ControlAction action)
    {
        if (action.Kind != ControlActionKind.Pad)
        {
            _touched.Add(action);
        }
    }
}
