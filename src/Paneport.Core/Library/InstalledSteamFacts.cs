// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// What facts.json holds of one installed Steam title: what Steam said of the installed build, and
// no conclusion, so that `ceg` and the program are worked out when it is read (C-0007 section 5).
//
// Depots are the manifests that it belongs to; CustomExecutable says whether a file of one has
// that flag, and null that the manifest was not read. Steam holds the keys and the launch options.
// Programs and Folders are the programs and working folders that the options name, in the spelling
// that they have on the disk, for those that fit exactly one installed one. For the program,
// SteamProgramRule.Choose takes Steam.Launch and Installed.
internal sealed record InstalledSteamFacts(
    int Format,
    IReadOnlyList<InstalledSteamDepot> Depots,
    SteamAppFacts Steam,
    IReadOnlyList<string> Programs,
    IReadOnlyList<string> Folders)
{
    internal SteamInstalledPaths Installed => new(Programs, Folders);
}

// One installed depot's manifest and its answer to the file flag CustomExecutable.
internal sealed record InstalledSteamDepot(uint DepotId, ulong ManifestId, bool? CustomExecutable);
