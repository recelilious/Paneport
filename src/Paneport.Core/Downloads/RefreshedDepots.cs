// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The depots and the build that Steam gives for an app now, for a download whose manifests Steam no
// longer gives.
internal sealed record RefreshedDepots(IReadOnlyList<DownloadDepot> Depots, ulong BuildId)
{
    // What Steam's app information says with them.
    public SteamAppFacts? SteamFacts { get; init; }
}
