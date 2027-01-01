// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>What of the session with Steam a download waits for before it can go on.</summary>
public enum DownloadWait
{
    /// <summary>Nothing. It fetches, or something else than the session holds it.</summary>
    None,

    /// <summary>A connection, which comes by itself.</summary>
    Connection,

    /// <summary>Another try to connect. Nothing uses the kept sign-in any more until the player asks for it.</summary>
    NewTry,

    /// <summary>A sign-in. None is kept any more, so nothing connects by itself.</summary>
    SignIn,
}
