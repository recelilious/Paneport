// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// A depot of an installed title, as the app manifest lists it.
internal sealed record AppManifestDepot(uint DepotId, ulong ManifestId, ulong Size);
