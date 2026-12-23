// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// What the input events of the router, or of the host, add up to: the gamepads, the keys, mouse
/// buttons and fingers that are down now, and how far the mouse and its wheel went. The pages that show
/// input read it (docs/design/input.md section 11). It keeps no history: a key that was released is gone.
/// Used from one thread.
/// </summary>
public sealed class InputState
{
    private const uint TouchBegan = 1;
    private const uint TouchMoved = 2;

    private readonly PadState?[] _pads = new PadState?[PlayerSlots.Count];
    private readonly List<uint> _keys = [];
    private readonly List<uint> _mouseButtons = [];
    private readonly List<InputTouch> _touches = [];

    /// <summary>Gets the usages of the keys that are down, in the order in which they went down.</summary>
    public IReadOnlyList<uint> Keys => _keys;

    /// <summary>Gets the mouse buttons that are down, in the order in which they went down.</summary>
    public IReadOnlyList<uint> MouseButtons => _mouseButtons;

    /// <summary>Gets the fingers that are down, in the order in which they went down.</summary>
    public IReadOnlyList<InputTouch> Touches => _touches;

    /// <summary>Gets the sum of the mouse's motion in counts, right positive.</summary>
    public long MovedX { get; private set; }

    /// <summary>Gets the sum of the mouse's motion in counts, down positive.</summary>
    public long MovedY { get; private set; }

    /// <summary>Gets the sum of the horizontal wheel, 120 for one notch, right positive.</summary>
    public long WheelX { get; private set; }

    /// <summary>Gets the sum of the wheel, 120 for one notch, away from the user positive.</summary>
    public long WheelY { get; private set; }

    /// <summary>Gets the state of a gamepad.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <returns>The state, or null when the slot is empty.</returns>
    public PadState? Pad(int slot) => _pads[slot];

    /// <summary>Takes an event. An event of an unknown kind, slot or phase changes nothing.</summary>
    /// <param name="inputEvent">The event.</param>
    public void Apply(in InputEvent inputEvent)
    {
        switch (inputEvent.Kind)
        {
            case InputEventKind.Gamepad when inputEvent.Id < PlayerSlots.Count:
                _pads[inputEvent.Id] = inputEvent.State == 0 ? null : ToPad(in inputEvent);
                break;
            case InputEventKind.Key:
                Hold(_keys, inputEvent.Code, inputEvent.State != 0);
                break;
            case InputEventKind.MouseButton:
                Hold(_mouseButtons, inputEvent.Code, inputEvent.State != 0);
                break;
            case InputEventKind.MouseMove:
                MovedX += inputEvent.X;
                MovedY += inputEvent.Y;
                break;
            case InputEventKind.MouseWheel:
                WheelX += inputEvent.X;
                WheelY += inputEvent.Y;
                break;
            case InputEventKind.Touch:
                Touch(in inputEvent);
                break;
        }
    }

    /// <summary>
    /// Lets go of the keys, the mouse buttons and the fingers, for a reader that lost events and
    /// therefore may have missed a release.
    /// </summary>
    public void ReleaseHeld()
    {
        _keys.Clear();
        _mouseButtons.Clear();
        _touches.Clear();
    }

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        ReleaseHeld();
        Array.Clear(_pads);
        MovedX = 0;
        MovedY = 0;
        WheelX = 0;
        WheelY = 0;
    }

    private static PadState ToPad(in InputEvent inputEvent) => new(
        (PadButtons)inputEvent.Code,
        (byte)inputEvent.LeftTrigger,
        (byte)inputEvent.RightTrigger,
        (short)inputEvent.X,
        (short)inputEvent.Y,
        (short)inputEvent.RightX,
        (short)inputEvent.RightY);

    private static void Hold(List<uint> held, uint code, bool down)
    {
        if (!down)
        {
            held.Remove(code);
        }
        else if (!held.Contains(code))
        {
            held.Add(code);
        }
    }

    private void Touch(in InputEvent inputEvent)
    {
        var id = inputEvent.Id;
        var touch = new InputTouch(id, inputEvent.X, inputEvent.Y);
        var index = _touches.FindIndex(open => open.Id == id);
        if (inputEvent.State is not (TouchBegan or TouchMoved))
        {
            if (index >= 0)
            {
                _touches.RemoveAt(index);
            }
        }
        else if (index >= 0)
        {
            _touches[index] = touch;
        }
        else if (inputEvent.State == TouchBegan)
        {
            _touches.Add(touch);
        }
    }
}
