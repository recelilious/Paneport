// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>
/// What the launch decision makes of a Steam title (docs/design/steam-classification.md section 8).
/// </summary>
public enum SteamLaunchVerdict
{
    /// <summary>The title is not installed, or a download of it is not finished.</summary>
    NotInstalled,

    /// <summary>An update is pending, so the title does not start (C-0007 section 4).</summary>
    UpdatePending,

    /// <summary>The title is not classified yet, or its files could not be read.</summary>
    NotClassified,

    /// <summary>The title needs the Dock path; whether it can start now is <see cref="Dock.DockReadinessCheck"/>'s answer.</summary>
    Dock,

    /// <summary>The title's program starts directly in the Wine session.</summary>
    Direct,

    /// <summary>
    /// The title's classification sends it to the Dock path and the player chose to start it
    /// without Steam (C-0007 section 5). It takes the Direct path, after checks that
    /// <see cref="ISteamLaunchSource"/> makes before each start. It declares nothing about the
    /// title, and a copy protection stays in the program and runs with it.
    /// </summary>
    WithoutSteam,
}
