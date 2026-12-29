// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>What one layer chooses for one kind of control presets. A null member is not set.</summary>
/// <remarks>Each member is a setting of its own, so a layer replaces single members.</remarks>
public sealed record ControlPresetChoice
{
    /// <summary>
    /// Gets the preset: the name of one that the app ships or, on the device only, the id of one of the
    /// user's own (<see cref="Controls.ControlPresetNames"/>).
    /// </summary>
    public string? Preset { get; init; }

    /// <summary>
    /// Gets whether a touch on the picture is the mouse while the preset sends gamepad input alone.
    /// </summary>
    public bool? TouchMouse { get; init; }
}
