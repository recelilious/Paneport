// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Buttons = Paneport.Core.Input.MouseButton;

namespace Paneport.Core.Controls;

// What the controls and the fingers on the picture hold down, as the title gets it (docs/design/control-presets.md
// sections 9 and 14). A key or button stays down for the shortest press, and up as long before it goes down again, so
// that a title that looks 24 times a second sees each press and each pause. Only what lets everything go does not wait.
// An output with a gamepad of its own serves one real controller, whose parts of the gamepad go to its slot.
// Used from the main thread.
internal sealed class ControlOutput(
    GameInputRouter router, TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater,
    Action<PadState>? toPad = null)
{
    private static readonly TimeSpan s_shortest = TimeSpan.FromMilliseconds(ControlPresetRules.ShortestPressMilliseconds);

    // How often a stick moves the mouse, and the longest time that one move stands for when the app was held up.
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(8);
    private static readonly TimeSpan s_longestStep = TimeSpan.FromMilliseconds(100);

    private readonly Dictionary<ControlAction, Held> _held = [];
    private PadState _pad;
    private (double X, double Y) _motion;
    private long _movedAt;
    private IDisposable? _mover;

    // Counts the times that everything was let go, so that who held something then does not let go of it once more.
    public int Round { get; private set; }

    // One more holds a key or button down, or presses it again and again. Each such call needs one of Release.
    public void Press(ControlAction action, bool repeats = false)
    {
        if (!_held.TryGetValue(action, out var held))
        {
            _held.Add(action, held = new Held());
        }

        // Where nobody holds it, this is a press of its own, also when the last one has not come up yet.
        held.IsDue |= held.Holders + held.Repeaters == 0;
        held.Holders += repeats ? 0 : 1;
        held.Repeaters += repeats ? 1 : 0;
        Play(action, held);
    }

    public void Release(ControlAction action, bool repeats = false)
    {
        if (_held.TryGetValue(action, out var held))
        {
            held.Holders -= repeats ? 0 : 1;
            held.Repeaters -= repeats ? 1 : 0;
            Play(action, held);
        }
    }

    // How far a stick of the gamepad is pushed, from -1 to 1, right and up positive.
    public void Push(PadPart stick, double x, double y)
    {
        var (across, up) = (PadMapping.ToAxis((float)x), PadMapping.ToAxis((float)y));
        SendPad(stick == PadPart.LeftStick
            ? _pad with { LeftX = across, LeftY = up }
            : _pad with { RightX = across, RightY = up });
    }

    // Moves the mouse on and on, in counts a second, right and down positive, until the next call.
    public void Move(double x, double y)
    {
        MoveOn();
        _motion = (x, y);
        if (_motion == default)
        {
            StopMoving();
        }
        else if (_mover is null)
        {
            _movedAt = time.GetTimestamp();
            _mover = runLater(s_step, Step);
        }
    }

    // Turns the wheel, away from the user positive.
    public void Turn(int notches) => router.MouseWheel(0, notches);

    // What nothing holds any more goes up at once, and a press of it that still waits is not made.
    public void Hurry(ControlAction action)
    {
        if (_held.TryGetValue(action, out var held) && held.Holders + held.Repeaters == 0)
        {
            var wasDown = held.IsDown;
            held.End();
            _held.Remove(action);
            if (wasDown)
            {
                Send(action, down: false);
            }
        }
    }

    // How long a press of it would wait now before the title gets it.
    public TimeSpan TimeToPress(ControlAction action)
    {
        if (!_held.TryGetValue(action, out var held) || held.ChangedAt is not { } changedAt
            || (held.IsDown && held.Holders + held.Repeaters > 0))
        {
            return TimeSpan.Zero;
        }

        var wait = s_shortest - time.GetElapsedTime(changedAt);
        wait = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;

        // One that nobody holds and that has yet to go up is up for the shortest press after that.
        return held.IsDown ? wait + s_shortest : wait;
    }

    // How long a key or button that was let go of stays down yet, so that what was held with it can go up after it.
    public TimeSpan TimeLeft(ControlAction action)
    {
        if (!_held.TryGetValue(action, out var held) || !held.IsToChange || held.ChangedAt is not { } changedAt)
        {
            return TimeSpan.Zero;
        }

        var wait = s_shortest - time.GetElapsedTime(changedAt);
        wait = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;

        // One that has yet to go down is down for the shortest press after that.
        return held.IsDown ? wait : wait + s_shortest;
    }

    // Everything goes up at once, and nothing that waited is sent any more.
    public void LetGo()
    {
        Round++;
        var down = _held.Where(pair => pair.Value.IsDown).Select(pair => pair.Key).ToList();
        foreach (var held in _held.Values)
        {
            held.End();
        }

        _held.Clear();
        StopMoving();
        foreach (var action in down.Where(action => action.Kind != ControlActionKind.Pad))
        {
            Send(action, down: false);
        }

        SendPad(PadState.Neutral);

        // What real controllers held here is gone as well. An output with a gamepad of its own has nothing of theirs.
        if (toPad is null)
        {
            router.LetGoOfControllers();
        }
    }

    // Brings a key or button to where it should be, one step at a time, with the shortest time between two steps.
    private void Play(ControlAction action, Held held)
    {
        held.Timer?.Dispose();
        held.Timer = null;
        while (held.IsToChange)
        {
            var wait = held.ChangedAt is { } changedAt ? s_shortest - time.GetElapsedTime(changedAt) : TimeSpan.Zero;
            if (wait > TimeSpan.Zero)
            {
                held.Timer = runLater(wait, () => Play(action, held));
                return;
            }

            held.IsDown = !held.IsDown;
            held.IsDue &= !held.IsDown;
            held.ChangedAt = time.GetTimestamp();

            // Whoever hears of this may let everything go, which ends the loop.
            Send(action, held.IsDown);
        }
    }

    private void Send(ControlAction action, bool down)
    {
        switch (action.Kind)
        {
            case ControlActionKind.Key:
                router.Key(action.Value, down, InputHolders.Screen);
                break;
            case ControlActionKind.Mouse:
                SendMouse((MousePart)action.Value, down);
                break;
            case ControlActionKind.Pad:
                SendPad(With(_pad, (PadPart)action.Value, down));
                break;
        }
    }

    private void SendMouse(MousePart part, bool down)
    {
        switch (part)
        {
            case MousePart.NotchUp or MousePart.NotchDown when down:
                Turn(part == MousePart.NotchUp ? 1 : -1);
                break;
            case >= MousePart.Left and <= MousePart.Extra2:
                router.MouseButton(Buttons.Left + (uint)part, down, InputHolders.Screen);
                break;
        }
    }

    private void SendPad(PadState pad)
    {
        if (pad != _pad)
        {
            _pad = pad;
            (toPad ?? router.UpdateOnScreen)(pad);
        }
    }

    private static PadState With(PadState pad, PadPart part, bool down)
    {
        var button = part switch
        {
            PadPart.A => PadButtons.A,
            PadPart.B => PadButtons.B,
            PadPart.X => PadButtons.X,
            PadPart.Y => PadButtons.Y,
            PadPart.LeftShoulder => PadButtons.LeftShoulder,
            PadPart.RightShoulder => PadButtons.RightShoulder,
            PadPart.LeftThumb => PadButtons.LeftThumb,
            PadPart.RightThumb => PadButtons.RightThumb,
            PadPart.View => PadButtons.View,
            PadPart.Menu => PadButtons.Menu,
            PadPart.DPadUp => PadButtons.DPadUp,
            PadPart.DPadDown => PadButtons.DPadDown,
            PadPart.DPadLeft => PadButtons.DPadLeft,
            PadPart.DPadRight => PadButtons.DPadRight,
            _ => PadButtons.None,
        };
        var trigger = down ? byte.MaxValue : byte.MinValue;
        return part switch
        {
            PadPart.LeftTrigger => pad with { LeftTrigger = trigger },
            PadPart.RightTrigger => pad with { RightTrigger = trigger },
            _ => pad with { Buttons = down ? pad.Buttons | button : pad.Buttons & ~button },
        };
    }

    private void Step()
    {
        _mover = null;
        MoveOn();
        if (_motion != default)
        {
            _mover = runLater(s_step, Step);
        }
    }

    // What the motion made since the last time.
    private void MoveOn()
    {
        if (_motion == default)
        {
            return;
        }

        var passed = time.GetElapsedTime(_movedAt);
        var seconds = (passed < s_longestStep ? passed : s_longestStep).TotalSeconds;
        _movedAt = time.GetTimestamp();
        router.MouseMove((float)(_motion.X * seconds), (float)(_motion.Y * seconds));
    }

    private void StopMoving()
    {
        _mover?.Dispose();
        _mover = null;
        _motion = default;
    }

    // A key or button that something held.
    private sealed class Held
    {
        public int Holders { get; set; }

        public int Repeaters { get; set; }

        // Whether a press has come that the title has not seen yet.
        public bool IsDue { get; set; }

        public bool IsDown { get; set; }

        public long? ChangedAt { get; set; }

        public IDisposable? Timer { get; set; }

        // One that is held stays down, also where another control presses it again and again.
        public bool IsToChange => IsDown
            ? Holders == 0 || IsDue
            : Holders > 0 || Repeaters > 0 || IsDue;

        public void End()
        {
            Timer?.Dispose();
            Timer = null;
            Holders = 0;
            Repeaters = 0;
            IsDue = false;
            IsDown = false;
        }
    }
}
