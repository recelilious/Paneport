// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Compat;

/// <summary>
/// The control presets that a title runs with, merged from the layers member by member.
/// <see cref="CompatPrecedence.Merge"/> makes them.
/// </summary>
public sealed record EffectiveControlPresets
{
    /// <summary>Gets the control presets when no layer sets anything.</summary>
    public static EffectiveControlPresets Default { get; } = new();

    /// <summary>Gets the kind in use.</summary>
    public ControlPresetKind Kind { get; init; } = ControlPresetKind.Gamepad;

    /// <summary>Gets the preset of the kind <see cref="ControlPresetKind.Gamepad"/>.</summary>
    public EffectiveControlPreset Gamepad { get; init; } = new() { TouchMouse = false };

    /// <summary>Gets the preset of the kind <see cref="ControlPresetKind.KeyboardMouse"/>.</summary>
    public EffectiveControlPreset KeyboardMouse { get; init; } = new() { TouchMouse = true };

    /// <summary>Gets the preset of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The preset.</returns>
    public EffectiveControlPreset Of(ControlPresetKind kind) =>
        kind == ControlPresetKind.Gamepad ? Gamepad : KeyboardMouse;
}
