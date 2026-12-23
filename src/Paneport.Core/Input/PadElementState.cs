// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>What one on-screen control shows.</summary>
/// <param name="Pressed">Whether a finger holds it.</param>
/// <param name="Buttons">The buttons that it presses now: the d-pad's directions, or a button's own.</param>
/// <param name="DeflectionX">
/// For a stick, how far its knob sits from the center to the right, as a fraction of its radius,
/// without the dead zone, so that the knob follows the finger; the circle limits the length to 1.
/// </param>
/// <param name="DeflectionY">For a stick, the same upward, as the sticks of XInput have it. A drawing flips it.</param>
/// <param name="Fill">
/// For a trigger that is partly down, how far, from 0 to 1. The on-screen gamepad's own triggers are up
/// or <paramref name="Pressed"/> and leave it 0.
/// </param>
public readonly record struct PadElementState(
    bool Pressed = false,
    PadButtons Buttons = PadButtons.None,
    double DeflectionX = 0,
    double DeflectionY = 0,
    double Fill = 0)
{
    private const PadButtons Directions =
        PadButtons.DPadUp | PadButtons.DPadDown | PadButtons.DPadLeft | PadButtons.DPadRight;

    /// <summary>Makes what a control shows of a gamepad's state, for a drawing of a real controller.</summary>
    /// <param name="element">The control.</param>
    /// <param name="state">The gamepad's state.</param>
    /// <returns>What the control shows.</returns>
    public static PadElementState Of(PadElement element, PadState state)
    {
        ArgumentNullException.ThrowIfNull(element);
        switch (element.Kind)
        {
            case PadElementKind.Trigger:
                var trigger = element.Side == PadSide.Left ? state.LeftTrigger : state.RightTrigger;
                return new PadElementState(trigger == byte.MaxValue, Fill: (double)trigger / byte.MaxValue);
            case PadElementKind.Stick:
                var (x, y) = element.Side == PadSide.Left ? (state.LeftX, state.LeftY) : (state.RightX, state.RightY);
                return OfStick((double)x / short.MaxValue, (double)y / short.MaxValue);
            default:
                var held = state.Buttons & (element.Kind == PadElementKind.DPad ? Directions : element.Buttons);
                return new PadElementState(held != PadButtons.None, held);
        }
    }

    // A real stick can reach a corner outside the circle, where its knob would leave the ring.
    private static PadElementState OfStick(double x, double y)
    {
        var scale = Math.Max(1, Math.Sqrt((x * x) + (y * y)));
        return new PadElementState(DeflectionX: x / scale, DeflectionY: y / scale);
    }
}
