// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;

namespace Paneport.Core.Settings;

/// <summary>
/// A preset of the frame rate caps that the Settings page offers, with its name and what it does in plain
/// words (docs/design/memory.md section 4).
/// </summary>
/// <param name="Preset">The preset.</param>
/// <param name="Name">The short name.</param>
/// <param name="Description">What it does.</param>
public sealed record HeatPresetOption(HeatPreset Preset, string Name, string Description)
{
    /// <summary>Gets the presets that the Settings page offers, in the order of the setting.</summary>
    public static IReadOnlyList<HeatPresetOption> Supported { get; } =
    [
        new(HeatPreset.Saving, "Power saving", "60 fps when cool, 30 when hot"),
        new(HeatPreset.Balanced, "Balanced", "80 fps when cool, 40 when hot"),
        new(HeatPreset.Performance, "Performance", "120 fps when cool, 60 when hot"),
        new(HeatPreset.Custom, "Custom", "Your own two numbers"),
    ];

    /// <summary>Finds the option of a preset.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The option, or Balanced when the preset is not one of the four.</returns>
    public static HeatPresetOption Find(HeatPreset preset)
    {
        foreach (var option in Supported)
        {
            if (option.Preset == preset)
            {
                return option;
            }
        }

        return Supported[1];
    }
}
