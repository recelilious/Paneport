// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Compat;

/// <summary>
/// The <c>controlPresets</c> object of a title entry (C-0008 sections 2 and 7): how the title is operated.
/// A null member is not set.
/// </summary>
public sealed record ControlPresetSettings
{
    /// <summary>Gets the kind in use.</summary>
    public ControlPresetKind? Kind { get; init; }

    /// <summary>Gets what is chosen for the kind <see cref="ControlPresetKind.Gamepad"/>.</summary>
    public ControlPresetChoice? Gamepad { get; init; }

    /// <summary>Gets what is chosen for the kind <see cref="ControlPresetKind.KeyboardMouse"/>.</summary>
    public ControlPresetChoice? KeyboardMouse { get; init; }

    /// <summary>Gets what is chosen for a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The choice, or null when nothing is set for the kind.</returns>
    public ControlPresetChoice? Of(ControlPresetKind kind) =>
        kind == ControlPresetKind.Gamepad ? Gamepad : KeyboardMouse;
}
