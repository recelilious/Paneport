// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>What a request to the Steam library lacked, which the player or the app can bring.</summary>
public enum SteamNeed
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>A sign-in. None is kept, so nothing connects by itself.</summary>
    SignIn,

    /// <summary>A connection. A sign-in may be kept, and the session is not logged on with it.</summary>
    Connection,
}
