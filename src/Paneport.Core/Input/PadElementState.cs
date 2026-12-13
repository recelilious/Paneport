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
public readonly record struct PadElementState(
    bool Pressed = false,
    PadButtons Buttons = PadButtons.None,
    double DeflectionX = 0,
    double DeflectionY = 0);
