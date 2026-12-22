// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>What one sync of the library found.</summary>
/// <param name="Apps">The owned apps that have Windows depots, in no particular order.</param>
/// <param name="Unreadable">How many owned apps gave no information that could be read.</param>
public sealed record SteamLibrarySnapshot(IReadOnlyList<SteamOwnedApp> Apps, int Unreadable)
{
    /// <summary>
    /// Gets how many of the unreadable apps Steam does have information for, which this sync could not
    /// fetch. A later sync may find them, so the page says that games may be missing.
    /// </summary>
    public int NotFetched { get; init; }
}
