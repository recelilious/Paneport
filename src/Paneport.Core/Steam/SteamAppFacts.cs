// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// What Steam's app information says of an app beside what an install needs: the signs of CEG and
/// the launch options (C-0007 section 5). It holds no conclusion, so that a better rule needs no
/// new download.
/// </summary>
/// <param name="MissingToken">Whether Steam marked the app's own information as incomplete.</param>
/// <param name="HasConfig">Whether the app's own information has a <c>config</c> section.</param>
/// <param name="Keys">
/// The keys of the app and of every other app that one of its installable depots comes from.
/// </param>
/// <param name="Launch">The app's launch options, in Steam's order.</param>
public sealed record SteamAppFacts(
    bool MissingToken,
    bool HasConfig,
    SteamCegKeys Keys,
    IReadOnlyList<SteamLaunchOption> Launch)
{
    // False for what a damaged file gives: a member that is missing, or a value that no version
    // wrote. A reader then has no facts, and never half of them.
    internal bool IsWhole() =>
        Keys is not null
        && Enum.IsDefined(Keys.CegPublicKey)
        && Enum.IsDefined(Keys.CheckGuid)
        && Enum.IsDefined(Keys.CheckGuids)
        && Launch is not null
        && Launch.All(static option => option is not null && IsWhole(option.OtherParts) && IsWhole(option.OtherConditions));

    private static bool IsWhole(IReadOnlyList<SteamLaunchPart> parts) =>
        parts is not null && parts.All(static part => part is { Name: not null });
}
