// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The way of the token out of the app: the native host keeps it in memory until the Dock host takes it,
/// once (C-0005 section 2). The token is one secret of the account's name and the Steam refresh token
/// (<c>docs/design/dock-host.md</c> section 5), and it is opaque to the channel. It never goes to a command line, an environment
/// variable, the registry, a file or the log.
/// </summary>
/// <remarks>
/// The iOS head implements it over the native host; <see cref="NoDockTokenChannel"/> stands in where
/// none can run a Dock host.
/// </remarks>
public interface IDockTokenChannel
{
    /// <summary>
    /// Keeps a token for the Dock host of the Wine session that starts next, in place of any token before
    /// it. It has to come before the session starts.
    /// </summary>
    /// <param name="token">
    /// The token's bytes. They are valid during the call only: the channel copies them, and the
    /// caller zeroes them afterwards.
    /// </param>
    /// <returns>True when the channel keeps the token; false when there is no Dock host to give it to.</returns>
    /// <exception cref="Exception">
    /// The channel refused the token, such as when a session has begun. No message holds the token or its
    /// length.
    /// </exception>
    bool SetToken(ReadOnlyMemory<byte> token);

    /// <summary>
    /// Drops the token, whether or not there is one: the way out of a launch that does not come to a
    /// session. It never throws.
    /// </summary>
    void Clear();
}
