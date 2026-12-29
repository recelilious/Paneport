// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>What a title runs with for one kind of control presets.</summary>
public sealed record EffectiveControlPreset
{
    /// <summary>
    /// Gets the presets that the layers name, the highest layer's first, each once. A preset that is missing
    /// or damaged counts as not set, and the next one applies then (C-0008 section 7). When none is left, or
    /// no layer names one, one that the app ships applies.
    /// </summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>
    /// Gets whether a touch on the picture is the mouse while the preset sends gamepad input alone.
    /// </summary>
    public bool TouchMouse { get; init; }
}
