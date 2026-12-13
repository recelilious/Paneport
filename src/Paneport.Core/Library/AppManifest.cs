// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// What the app manifest of an installed title holds (docs/design/library-and-downloads.md
// section 14). The owner's Steam ID is left out on purpose: it is personal data.
internal sealed record AppManifest(
    uint AppId,
    string Name,
    string InstallFolder,
    uint BuildId,
    string Language,
    bool UpdateNeeded,
    DateTimeOffset LastUpdated,
    ulong SizeOnDisk,
    IReadOnlyList<AppManifestDepot> Depots);
