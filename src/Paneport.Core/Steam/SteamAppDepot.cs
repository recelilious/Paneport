// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// A depot of an app as Steam's app information describes it, whatever it holds. The library
/// manager decides which depots an install takes
/// (<c>docs/design/library-and-downloads.md</c> section 4).
/// </summary>
/// <param name="DepotId">The depot's ID.</param>
/// <param name="ContentAppId">The app that the depot's key, codes and manifest belong to: the app itself, or the one it takes the depot from.</param>
/// <param name="ManifestId">The public manifest's ID, or null when none is named.</param>
/// <param name="Size">The size of the manifest's files in bytes, or null when it is not given.</param>
public sealed record SteamAppDepot(uint DepotId, uint ContentAppId, ulong? ManifestId, ulong? Size)
{
    /// <summary>Gets whether one of the account's packages holds the depot.</summary>
    public bool IsOwned { get; init; }

    /// <summary>Gets whether the depot holds Windows content.</summary>
    public bool IsWindows { get; init; }

    /// <summary>Gets the word size that the depot is limited to, 32 or 64, or null when it is not limited.</summary>
    public int? Architecture { get; init; }

    /// <summary>Gets the language that the depot is limited to, such as <c>english</c>, or null.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the app ID of the DLC that the depot belongs to, or null.</summary>
    public uint? DlcAppId { get; init; }

    /// <summary>Gets whether the depot holds a low-violence variant.</summary>
    public bool IsLowViolence { get; init; }

    /// <summary>Gets whether the depot is a shared install, such as Microsoft's redistributables.</summary>
    public bool IsSharedInstall { get; init; }
}
