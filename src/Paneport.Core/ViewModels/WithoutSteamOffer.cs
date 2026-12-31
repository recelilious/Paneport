// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;

namespace Paneport.Core.ViewModels;

// What the page of a Steam title offers where its classification sends it to Steam's software and
// this build cannot start it through that (docs/design/start-without-steam.md section 6). The page
// only offers and asks: whether the game starts is what its preparation decides. IsOn is the
// player's choice, List what the account's list says of the game, CanStart whether the launch flow
// would take a start now, and Protection what the player is told of a copy protection.
internal sealed record WithoutSteamOffer(bool IsOn, ListAnswer List, bool CanStart, SteamProtection Protection)
{
    public bool IsInLibrary => List == ListAnswer.HasTitle;
}

// What the account's list says of a title, or why there is no list to look at.
internal enum ListAnswer
{
    // The latest list has the title. It counts without a connection too.
    HasTitle,

    // No sign-in is kept, so only the player can bring the list.
    SignedOut,

    // The app connects by itself with the sign-in that is kept, or has yet to look for one.
    Connecting,

    // The list is on its way, as after a sign-in.
    Reading,

    // Steam could not be reached with the sign-in that is kept, or the list not be read.
    OutOfReach,

    // The list was read and does not have the title.
    LacksTitle,
}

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
