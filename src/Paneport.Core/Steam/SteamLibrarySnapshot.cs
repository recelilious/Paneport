// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>What one sync of the library found.</summary>
/// <param name="Apps">The owned apps that have Windows depots, in no particular order.</param>
/// <param name="Unreadable">How many owned apps gave no information that could be read.</param>
public sealed record SteamLibrarySnapshot(IReadOnlyList<SteamOwnedApp> Apps, int Unreadable)
{
    /// <summary>
    /// Gets the IDs of those unreadable apps that Steam does have information for, which this sync could
    /// not fetch. The library keeps what it knew of them, and a later sync may read them again.
    /// </summary>
    public IReadOnlyList<uint> NotFetched { get; init; } = [];
}
