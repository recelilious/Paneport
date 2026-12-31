// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Steam;

namespace Paneport.Core.Compat;

// What the phone works out of a Steam title's facts.json (C-0007 section 5). CompatDatabase reads
// the facts and hands this layer to CompatPrecedence. None of it is ever written into the device
// entry, whose rules allow a Steam title no other ceg than unknown, and where a program would count
// as another one than the reviewed one.
//
// FileFlag says that a file of an installed manifest has CustomExecutable, which also counts
// against a reviewed ceg of no. Program is the one that Steam's launch options leave, or null.
internal sealed record SteamFactsLayer(CegStatus Ceg, bool FileFlag, ExecutableSpec? Program)
{
    internal static SteamFactsLayer Of(InstalledSteamFacts facts)
    {
        var program = SteamProgramRule.Choose(facts.Steam.Launch, facts.Installed).Program;
        return new SteamFactsLayer(
            CegOf(facts),
            HasFileFlag(facts),
            program is null ? null : new ExecutableSpec { Path = program.Path, WorkingDirectory = program.Folder });
    }

    // The value ceg of the installed build (start-without-steam.md section 3). A sign of CEG counts
    // however much else was not read. No takes an answer to everything that could hold one, so any
    // gap leaves unknown, and so does a title without facts.
    internal static CegStatus CegOf(InstalledSteamFacts? facts)
    {
        if (facts is null)
        {
            return CegStatus.Unknown;
        }

        var keys = facts.Steam.Keys;
        SteamKeyState[] states = [keys.CegPublicKey, keys.CheckGuid, keys.CheckGuids];
        if (HasFileFlag(facts) || states.Contains(SteamKeyState.Found))
        {
            return CegStatus.Yes;
        }

        // A title without any depot had no manifest read, which answers nothing.
        var whole = facts.Depots.Count > 0
            && facts.Depots.All(static depot => depot.CustomExecutable == false)
            && !facts.Steam.MissingToken
            && facts.Steam.HasConfig
            && states.All(static state => state == SteamKeyState.NotFound);
        return whole ? CegStatus.No : CegStatus.Unknown;
    }

    private static bool HasFileFlag(InstalledSteamFacts facts) =>
        facts.Depots.Any(static depot => depot.CustomExecutable == true);
}
