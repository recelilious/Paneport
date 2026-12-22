// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>What can start the one Windows session of a launch of the app.</summary>
public enum SessionUser
{
    /// <summary>A game, through the launch flow.</summary>
    Game,

    /// <summary>The first try of Valve's client, in the device test flavor.</summary>
    FirstTry,

    /// <summary>The Console page of the device test flavor.</summary>
    Console,
}
