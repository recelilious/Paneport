// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Tests.Launch;

// Invented facts of an app, as the tests of the marks of CEG and of the program need them. Not a
// test itself.
internal static class SteamFactsSamples
{
    public static SteamLaunchOption Option(
        string? executable = "bin/lantern.exe",
        string? arguments = null,
        string? workingDirectory = null,
        string? type = null,
        string? description = null,
        string? osList = null,
        string? architecture = null,
        string? betaKey = null,
        string? ownsDlc = null,
        SteamLaunchPart[]? otherParts = null,
        SteamLaunchPart[]? otherConditions = null) =>
        new(executable, arguments, workingDirectory, type, description, osList, architecture, betaKey, ownsDlc, otherParts ?? [], otherConditions ?? []);

    public static SteamCegKeys NoKeys { get; } = new(SteamKeyState.NotFound, SteamKeyState.NotFound, SteamKeyState.NotFound);

    public static SteamAppFacts Facts(params SteamLaunchOption[] launch) => new(false, true, NoKeys, launch);
}
