// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>One step of a <see cref="ControlMacro"/>.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Action">The key or button, which is <see cref="ControlAction.None"/> for a wait.</param>
/// <param name="Milliseconds">How long a wait is, and 0 for any other step.</param>
public readonly record struct MacroStep(MacroStepKind Kind, ControlAction Action, int Milliseconds)
{
    /// <summary>Presses a key or button and lets it go.</summary>
    /// <param name="action">The key or button.</param>
    /// <returns>The step.</returns>
    public static MacroStep Tap(ControlAction action) => new(MacroStepKind.Tap, action, 0);

    /// <summary>Presses a key or button and keeps it down.</summary>
    /// <param name="action">The key or button.</param>
    /// <returns>The step.</returns>
    public static MacroStep Down(ControlAction action) => new(MacroStepKind.Down, action, 0);

    /// <summary>Lets a key or button go.</summary>
    /// <param name="action">The key or button.</param>
    /// <returns>The step.</returns>
    public static MacroStep Up(ControlAction action) => new(MacroStepKind.Up, action, 0);

    /// <summary>Waits.</summary>
    /// <param name="milliseconds">How long.</param>
    /// <returns>The step.</returns>
    public static MacroStep Wait(int milliseconds) => new(MacroStepKind.Wait, ControlAction.None, milliseconds);
}
