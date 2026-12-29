// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Input;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Controls;

// Not a test. A title with the controls of a preset on the screen of an iPhone, and what it got: "120 +A" is a button
// that went down after 120 ms. The router is the app's own, and the clock moves only when a test says so.
internal sealed class ControlPlay : IInputSink, IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly DateTimeOffset _start;
    private readonly List<string> _got = [];
    private PadState? _pad;

    public ControlPlay(ControlPreset preset)
    {
        _start = _time.GetUtcNow();
        Later = new ManualScheduler(_time);
        Router = new GameInputRouter(this, _time, Later.Schedule) { IsActive = true };
        Touches = new ControlTouches(Router, On(preset), _time, Later.Schedule);
        Touches.AppAsked += (_, e) => Asked.Add(e.Control);
        Take();
    }

    public GameInputRouter Router { get; }

    public ControlTouches Touches { get; }

    public ManualScheduler Later { get; }

    public List<AppControl> Asked { get; } = [];

    // What the title holds down now.
    public SortedSet<string> Down { get; } = new(StringComparer.Ordinal);

    public PadState? Pad => _pad;

    public (int X, int Y) Moved { get; private set; }

    // The controls on an iPhone 18 Pro that lies on its side.
    public static ControlPlaces On(ControlPreset preset) => new(preset, 874, 402, left: 62, right: 62, bottom: 21);

    public void Submit(ReadOnlySpan<InputEvent> events)
    {
        foreach (var input in events)
        {
            Got(input);
        }
    }

    // What the title got since the last call.
    public string[] Take()
    {
        string[] taken = [.. _got];
        _got.Clear();
        return taken;
    }

    public void After(double milliseconds) => Later.Advance(TimeSpan.FromMilliseconds(milliseconds));

    // The same while the main thread is busy, so that no timer runs.
    public void Stall(double milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));

    // A finger on a control's middle, or beside it by so many points, right and down positive.
    public bool Touch(int control, long finger = 1, double x = 0, double y = 0)
    {
        var place = Touches.Places.All[control];
        var isOnControl = Touches.IsOnControl(place.X + x, place.Y + y);
        var began = Touches.Began(finger, place.X + x, place.Y + y);
        return began == isOnControl ? began : throw new InvalidOperationException($"It began: {began}.");
    }

    public void Move(int control, long finger = 1, double x = 0, double y = 0) =>
        Touches.Moved(finger, Touches.Places.All[control].X + x, Touches.Places.All[control].Y + y);

    public void Lift(long finger = 1) => Touches.Ended(finger);

    public void Dispose() => Touches.Dispose();

    private void Got(InputEvent input)
    {
        switch (input.Kind)
        {
            case InputEventKind.Key:
                Turned($"key {input.Code:x2}", input.State == 1);
                break;
            case InputEventKind.MouseButton:
                Turned($"mouse {(MouseButton)input.Code}", input.State == 1);
                break;
            case InputEventKind.MouseWheel:
                Say($"wheel {input.Y / 120.0:0.##}");
                break;
            case InputEventKind.MouseMove:
                Moved = (Moved.X + input.X, Moved.Y + input.Y);
                Say($"move {input.X} {input.Y}");
                break;
            case InputEventKind.Gamepad when input == InputEvent.GamepadGone((int)input.Id):
                // Whatever it held is let go with it.
                Got(PadState.Neutral);
                _pad = null;
                Say("no gamepad");
                break;
            case InputEventKind.Gamepad:
                Got(new PadState(
                    (PadButtons)input.Code,
                    (byte)input.LeftTrigger,
                    (byte)input.RightTrigger,
                    (short)input.X,
                    (short)input.Y,
                    (short)input.RightX,
                    (short)input.RightY));
                break;
        }
    }

    private void Got(PadState pad)
    {
        var before = _pad ?? PadState.Neutral;
        if (_pad is null)
        {
            Say("gamepad");
        }

        _pad = pad;
        foreach (var button in Enum.GetValues<PadButtons>().Where(button => button != PadButtons.None))
        {
            if ((before.Buttons & button) != (pad.Buttons & button))
            {
                Turned($"{button}", (pad.Buttons & button) != 0);
            }
        }

        foreach (var (name, old, now) in new[] { ("LT", before.LeftTrigger, pad.LeftTrigger), ("RT", before.RightTrigger, pad.RightTrigger) })
        {
            if (old != now)
            {
                Turned(name, now == byte.MaxValue);
            }
        }

        if ((before.LeftX, before.LeftY) != (pad.LeftX, pad.LeftY))
        {
            Say($"left {pad.LeftX / 32767.0:0.##} {pad.LeftY / 32767.0:0.##}");
        }

        if ((before.RightX, before.RightY) != (pad.RightX, pad.RightY))
        {
            Say($"right {pad.RightX / 32767.0:0.##} {pad.RightY / 32767.0:0.##}");
        }
    }

    private void Turned(string name, bool down)
    {
        // The router sends no second press of what is down, and no second release.
        if (!(down ? Down.Add(name) : Down.Remove(name)))
        {
            throw new InvalidOperationException($"{name} was {(down ? "down" : "up")} already.");
        }

        Say((down ? "+" : "-") + name);
    }

    private void Say(FormattableString what) => Say(what.ToString(CultureInfo.InvariantCulture));

    private void Say(string what) =>
        _got.Add(string.Create(CultureInfo.InvariantCulture, $"{(_time.GetUtcNow() - _start).TotalMilliseconds:0.#} {what}"));
}
