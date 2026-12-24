// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Settings;

/// <summary>Which titles the shelf shows, by where they come from.</summary>
public enum ShelfSource
{
    /// <summary>Every title.</summary>
    All,

    /// <summary>Steam titles only.</summary>
    Steam,

    /// <summary>Programs that the player added from a file only.</summary>
    Files,
}
