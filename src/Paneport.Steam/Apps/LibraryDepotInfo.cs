// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Apps;

// A depot as the library reads it from an app's information, with every field that the depot
// choice needs. DepotFromApp is the app that holds the depot's manifest when this app does not.
internal sealed record LibraryDepotInfo(
    uint DepotId,
    ulong? ManifestId,
    ulong? Size,
    bool IsWindows,
    int? Architecture,
    string? Language,
    uint? DlcAppId,
    bool IsLowViolence,
    bool IsSharedInstall,
    uint? DepotFromApp);
