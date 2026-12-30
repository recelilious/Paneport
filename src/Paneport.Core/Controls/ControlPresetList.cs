// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>What a place, a title or the user's defaults, has of control presets.</summary>
/// <param name="Kind">The kind in use.</param>
/// <param name="Gamepad">The presets of the kind <see cref="ControlPresetKind.Gamepad"/>.</param>
/// <param name="KeyboardMouse">The presets of the kind <see cref="ControlPresetKind.KeyboardMouse"/>.</param>
/// <param name="AreControlsShown">Whether the on-screen controls are not turned off.</param>
public sealed record ControlPresetList(
    ControlPresetKind Kind, ControlPresetGroup Gamepad, ControlPresetGroup KeyboardMouse, bool AreControlsShown)
{
    // The names of what belongs to other titles, as ControlPresetRules.SeenOf gives them, where there is a shared
    // preset. A shared one stands in their lists too, so it can have none of these.
    internal IReadOnlySet<string> NamesOfOthers { get; init; } = new HashSet<string>();

    /// <summary>Gets the presets of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The presets.</returns>
    public ControlPresetGroup Of(ControlPresetKind kind) =>
        kind == ControlPresetKind.Gamepad ? Gamepad : KeyboardMouse;

    // A preset of the list by its name, of whatever kind.
    internal ListedControlPreset? Find(string name) =>
        Gamepad.Presets.Concat(KeyboardMouse.Presets).FirstOrDefault(preset => preset.Name == name);
}
