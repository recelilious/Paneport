// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>The names of the presets in the settings file and in the session record.</summary>
public static class HeatPresetNames
{
    /// <summary>Gets the name of a preset.</summary>
    /// <param name="preset">The preset; a value that is none of the four counts as Balanced.</param>
    /// <returns><c>saving</c>, <c>balanced</c>, <c>performance</c> or <c>custom</c>.</returns>
    public static string NameOf(HeatPreset preset) => preset switch
    {
        HeatPreset.Saving => "saving",
        HeatPreset.Performance => "performance",
        HeatPreset.Custom => "custom",
        _ => "balanced",
    };

    /// <summary>Finds the preset of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The preset, or null for a name that this version does not know.</returns>
    public static HeatPreset? Find(string? name) => name switch
    {
        "saving" => HeatPreset.Saving,
        "balanced" => HeatPreset.Balanced,
        "performance" => HeatPreset.Performance,
        "custom" => HeatPreset.Custom,
        _ => null,
    };
}
