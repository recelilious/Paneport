// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The Steam group of version 1.21 (<c>paneport/steam.h</c>, C-0005 section 2): the app hands the
/// host the saved Steam sign-in, which the Dock host takes once from inside the session. The token is
/// one secret of the account's name and the refresh token, opaque to this class and to the host
/// (<c>docs/design/dock-host.md</c> section 5): it crosses as bytes, never as a string, and no exception of this class holds it or
/// its length.
/// </summary>
public static unsafe class HostSteam
{
    /// <summary>The longest token that the host takes, in bytes (<c>PP_STEAM_TOKEN_MAX_BYTES</c>).</summary>
    public const int MaxTokenBytes = 16384;

    /// <summary>
    /// Gives the host a token (<c>pp_steam_set_token</c>), which replaces the one before it. The host
    /// copies the bytes, and the caller zeroes its own afterwards. The app calls this before
    /// <see cref="HostSession.Start"/>; a start that fails drops the token. Any thread.
    /// </summary>
    /// <param name="token">The token's bytes, 1 to <see cref="MaxTokenBytes"/>.</param>
    /// <exception cref="ArgumentException">The token is empty; <see cref="ClearToken"/> takes one back.</exception>
    /// <exception cref="HostException">
    /// The token is too long (<see cref="HostStatus.InvalidArgument"/>), the launch's session has begun
    /// (<see cref="HostStatus.SessionExists"/>), or the host is not running.
    /// </exception>
    public static void SetToken(ReadOnlySpan<byte> token)
    {
        if (token.IsEmpty)
        {
            throw new ArgumentException("The token is empty.", nameof(token));
        }

        fixed (byte* bytes = token)
        {
            HostCalls.Check(NativeMethods.SteamSetToken(bytes, (uint)token.Length));
        }
    }

    /// <summary>
    /// Zeroes the token that the host keeps (<c>pp_steam_set_token</c> with NULL and 0). It succeeds
    /// whether or not there is one, also while a session runs. Any thread.
    /// </summary>
    /// <exception cref="HostException">The host is not running.</exception>
    public static void ClearToken() => HostCalls.Check(NativeMethods.SteamSetToken(null, 0));
}
