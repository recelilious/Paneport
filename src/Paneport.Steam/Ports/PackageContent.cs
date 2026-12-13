// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Ports;

// What PICS says a package holds: the apps and the depots that a license of it gives access to.
internal sealed record PackageContent(uint PackageId, IReadOnlyList<uint> AppIds, IReadOnlyList<uint> DepotIds);
