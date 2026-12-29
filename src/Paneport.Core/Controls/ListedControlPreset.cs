// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>A control preset in the list of a place (<see cref="ControlPresetLibrary"/>).</summary>
/// <param name="Name">The name by which settings name it: that of a shipped one, or an id.</param>
/// <param name="Preset">The preset.</param>
/// <param name="Origin">Where it comes from.</param>
public sealed record ListedControlPreset(string Name, ControlPreset Preset, ControlPresetOrigin Origin)
{
    /// <summary>Gets how many titles name a shared preset in their own settings.</summary>
    public int Titles { get; init; }

    /// <summary>Gets whether the user's defaults name a shared preset.</summary>
    public bool IsInDefaults { get; init; }

    /// <summary>Gets how many places use a shared preset: the titles, and the defaults as one.</summary>
    public int Uses => Titles + (IsInDefaults ? 1 : 0);
}
