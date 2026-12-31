// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// One launch option of an app, as Steam's app information gives it. A part that Steam does not
/// give is null. Nothing is judged here, so that a later rule finds what it needs.
/// </summary>
/// <param name="Executable">The program, relative to the install folder.</param>
/// <param name="Arguments">The arguments.</param>
/// <param name="WorkingDirectory">The folder to start in.</param>
/// <param name="Type">The type of the option.</param>
/// <param name="Description">The words that describe the option.</param>
/// <param name="OsList">The condition <c>oslist</c>: the systems, separated by commas.</param>
/// <param name="Architecture">The condition <c>osarch</c>.</param>
/// <param name="BetaKey">The condition <c>betakey</c>.</param>
/// <param name="OwnsDlc">The condition <c>ownsdlc</c>.</param>
/// <param name="OtherParts">The other parts of the option.</param>
/// <param name="OtherConditions">
/// The conditions that Paneport does not know, and a known one that Steam gives as a section.
/// </param>
public sealed record SteamLaunchOption(
    string? Executable,
    string? Arguments,
    string? WorkingDirectory,
    string? Type,
    string? Description,
    string? OsList,
    string? Architecture,
    string? BetaKey,
    string? OwnsDlc,
    IReadOnlyList<SteamLaunchPart> OtherParts,
    IReadOnlyList<SteamLaunchPart> OtherConditions);
