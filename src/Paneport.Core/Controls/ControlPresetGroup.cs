// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The control presets of one kind that a place can use, and which of them it uses.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Presets">The title's own in the order in which they were made, the shared and the shipped ones.</param>
/// <param name="Names">The names that the layers give for the place, the highest layer's first.</param>
/// <param name="TouchMouse">The place's <c>touchMouse</c> for the kind.</param>
public sealed record ControlPresetGroup(
    ControlPresetKind Kind,
    IReadOnlyList<ListedControlPreset> Presets,
    IReadOnlyList<string> Names,
    bool TouchMouse)
{
    /// <summary>Gets the preset in force.</summary>
    public ListedControlPreset InForce => Resolve(Names);

    // The first name that has a preset of the kind here, and at last the shipped one (C-0008 section 7).
    internal ListedControlPreset Resolve(IEnumerable<string?> names) =>
        names.Select(name => Presets.FirstOrDefault(preset => preset.Name == name))
            .FirstOrDefault(found => found is not null)
        ?? Presets.First(preset => preset.Name == ShippedPresets.FallbackOf(Kind));
}
