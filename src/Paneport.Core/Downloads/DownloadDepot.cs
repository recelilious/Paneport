// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Downloads;

// A depot of a download with its version and its size, as download.json keeps it.
internal sealed class DownloadDepot
{
    public DownloadDepot()
    {
    }

    internal DownloadDepot(DepotVersion version, ulong size)
    {
        AppId = version.AppId;
        DepotId = version.DepotId;
        ManifestId = version.ManifestId;
        Size = size;
    }

    public uint AppId { get; set; }

    public uint DepotId { get; set; }

    public ulong ManifestId { get; set; }

    public ulong Size { get; set; }

    // Whether a file of the manifest has the flag CustomExecutable, noted when the manifest arrived
    // from Steam. The kept manifests do not hold it, so null means that it has to be fetched again.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CustomExecutable { get; set; }

    internal DepotVersion Version => new(AppId, DepotId, ManifestId);
}
