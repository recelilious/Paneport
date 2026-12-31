// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;

namespace Paneport.Core.ViewModels;

// What the page of a Steam title offers where its classification sends it to Steam's software and
// this build cannot start it through that (docs/design/start-without-steam.md section 6). The page
// only offers and asks: whether the game starts is what its preparation decides. IsOn is the
// player's choice, IsInLibrary whether the account's latest list has the game, CanStart whether the
// launch flow would take a start now, and Protection what the player is told of a copy protection.
internal sealed record WithoutSteamOffer(bool IsOn, bool IsInLibrary, bool CanStart, SteamProtection Protection);

// The programs of a title's folder that the player may choose from, and the one that would start,
// or null where none is known.
internal sealed record ProgramsOffer(IReadOnlyList<string> Programs, string? InForce)
{
    public bool Equals(ProgramsOffer? other) =>
        other is not null
        && string.Equals(InForce, other.InForce, StringComparison.Ordinal)
        && Programs.SequenceEqual(other.Programs, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(InForce, Programs.Count);
}
