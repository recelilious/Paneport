// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Compat;

/// <summary>
/// The <c>play</c> object of a title entry (C-0008 section 2): how the title is shown and controlled.
/// A null member is not set.
/// </summary>
/// <remarks>Each member is a setting of its own, so a layer replaces single members.</remarks>
public sealed record PlaySettings
{
    /// <summary>Gets how the picture is laid out on the screen.</summary>
    public DisplayMode? Display { get; init; }

    /// <summary>Gets which controls the player uses.</summary>
    public ControlsMode? Controls { get; init; }

    /// <summary>Gets how touches on the game view become mouse input (docs/design/input.md section 9).</summary>
    public TouchMouseMode? Touch { get; init; }

    /// <summary>Gets the language, one of the tags of <see cref="Settings.LocaleOption.Supported"/>.</summary>
    public string? Locale { get; init; }
}
