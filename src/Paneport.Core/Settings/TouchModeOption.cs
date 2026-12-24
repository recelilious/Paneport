// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Settings;

/// <summary>
/// A way of turning touches on the game into mouse input that the Settings page offers, with its
/// name and what it does in plain words (docs/design/input.md section 9).
/// </summary>
/// <param name="Mode">The mode.</param>
/// <param name="Name">The short name.</param>
/// <param name="Description">What it does.</param>
public sealed record TouchModeOption(TouchMouseMode Mode, string Name, string Description)
{
    /// <summary>Gets the modes that the Settings page offers, in the order of the setting.</summary>
    public static IReadOnlyList<TouchModeOption> Supported =>
    [
        new(TouchMouseMode.Direct, SettingsTexts.TouchDirect, SettingsTexts.TouchDirectExplained),
        new(TouchMouseMode.Trackpad, SettingsTexts.TouchTrackpad, SettingsTexts.TouchTrackpadExplained),
        new(TouchMouseMode.Off, SettingsTexts.TouchOff, SettingsTexts.TouchOffExplained),
    ];

    /// <summary>Finds the option of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The option, or the first one when the mode is not one of the three.</returns>
    public static TouchModeOption Find(TouchMouseMode mode)
    {
        var options = Supported;
        foreach (var option in options)
        {
            if (option.Mode == mode)
            {
                return option;
            }
        }

        return options[0];
    }
}
