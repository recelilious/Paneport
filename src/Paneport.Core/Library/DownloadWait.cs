// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>What a download waits for before it can go on: something of the session with Steam, or Wi-Fi.</summary>
public enum DownloadWait
{
    /// <summary>Nothing. It fetches, or something else holds it.</summary>
    None,

    /// <summary>A connection, which comes by itself.</summary>
    Connection,

    /// <summary>Another try to connect. Nothing uses the kept sign-in any more until the player asks for it.</summary>
    NewTry,

    /// <summary>A sign-in. None is kept any more, so nothing connects by itself.</summary>
    SignIn,

    /// <summary>Wi-Fi, because the phone uses its cellular data and the player lets downloads run on Wi-Fi only.</summary>
    Wifi,
}
