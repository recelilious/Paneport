// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The three keys of the <c>config</c> section of an app's information that can mark CEG (C-0007
/// section 5). A key counts by its whole name, letter case ignored.
/// </summary>
/// <param name="CegPublicKey">The key <c>cegpublickey</c>.</param>
/// <param name="CheckGuid">The key <c>checkguid</c>.</param>
/// <param name="CheckGuids">The key <c>checkguids</c>.</param>
public sealed record SteamCegKeys(SteamKeyState CegPublicKey, SteamKeyState CheckGuid, SteamKeyState CheckGuids)
{
    /// <summary>Gets the answer for information that did not come.</summary>
    public static SteamCegKeys NotRead { get; } = new(SteamKeyState.NotRead, SteamKeyState.NotRead, SteamKeyState.NotRead);

    /// <summary>
    /// The answer for two apps together, such as a title and an app that one of its depots comes
    /// from: a key that either holds is found, and a key is not found only when both say so.
    /// </summary>
    /// <param name="other">The other app's answer.</param>
    /// <returns>The answer for both.</returns>
    public SteamCegKeys CombineWith(SteamCegKeys other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new SteamCegKeys(
            Both(CegPublicKey, other.CegPublicKey),
            Both(CheckGuid, other.CheckGuid),
            Both(CheckGuids, other.CheckGuids));
    }

    private static SteamKeyState Both(SteamKeyState left, SteamKeyState right) =>
        left == SteamKeyState.Found || right == SteamKeyState.Found ? SteamKeyState.Found
        : left == SteamKeyState.NotFound && right == SteamKeyState.NotFound ? SteamKeyState.NotFound
        : SteamKeyState.NotRead;
}
