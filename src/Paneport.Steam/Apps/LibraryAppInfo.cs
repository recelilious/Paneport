// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Steam.Apps;

// What the library keeps of one app's information: small values only, so that the key-value tree
// can be dropped before the next batch is read.
internal sealed record LibraryAppInfo(
    uint AppId,
    string Name,
    string Type,
    string? InstallFolder,
    uint? BuildId,
    IReadOnlyList<LibraryDepotInfo> Depots,
    string? Cover,
    SteamAppFacts Facts);
