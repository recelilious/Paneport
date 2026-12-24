// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>
/// Which frame rate cap applies in each thermal state of the device (docs/design/memory.md section 4).
/// </summary>
public enum HeatPreset
{
    /// <summary>60 frames per second when cool, 30 when hot.</summary>
    Saving,

    /// <summary>80 frames per second when cool, 40 when hot. The default.</summary>
    Balanced,

    /// <summary>120 frames per second when cool, 60 when hot.</summary>
    Performance,

    /// <summary>The user's own two points.</summary>
    Custom,
}
