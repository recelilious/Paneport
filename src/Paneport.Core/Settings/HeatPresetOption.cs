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
    public static IReadOnlyList<HeatPresetOption> Supported =>
    [
        new(HeatPreset.Saving, SettingsTexts.HeatSaving, SettingsTexts.HeatSavingExplained),
        new(HeatPreset.Balanced, SettingsTexts.HeatBalanced, SettingsTexts.HeatBalancedExplained),
        new(HeatPreset.Performance, SettingsTexts.HeatPerformance, SettingsTexts.HeatPerformanceExplained),
        new(HeatPreset.Custom, SettingsTexts.HeatCustom, SettingsTexts.HeatCustomExplained),
    ];

    /// <summary>Finds the option of a preset.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The option, or Balanced when the preset is not one of the four.</returns>
    public static HeatPresetOption Find(HeatPreset preset)
    {
        var options = Supported;
        foreach (var option in options)
        {
            if (option.Preset == preset)
            {
                return option;
            }
        }

        return options[1];
    }
}
