// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The control preset that a title uses for one kind.</summary>
/// <param name="Name">The name of a shipped preset, or the id of one of the user's own.</param>
/// <param name="Preset">The preset.</param>
/// <param name="TouchMouse">
/// The title's <c>touchMouse</c> for this kind (C-0008 section 2), which counts only while the preset sends gamepad
/// input alone.
/// </param>
public sealed record UsedControlPreset(string Name, ControlPreset Preset, bool TouchMouse)
{
    /// <summary>
    /// Gets whether a touch on the picture is the mouse while the controls are on the screen. While the app's keyboard
    /// is open, or the controls are turned off, it is so in any case.
    /// </summary>
    public bool TouchIsMouse =>
        Preset.Mouse.Movement != MouseMovement.Off && (TouchMouse || !Preset.SendsGamepadAlone);
}
