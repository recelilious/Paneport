// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>Whether the app is in front of the player (docs/design/session-flow.md section 8).</summary>
public enum AppPresence
{
    /// <summary>The app is in front and gets the touches.</summary>
    Active,

    /// <summary>The app is still on the screen, under a call, Control Center or the app switcher.</summary>
    Inactive,

    /// <summary>The app is in the background.</summary>
    Background,
}
