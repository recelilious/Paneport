// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// One depot in the file of the library cache.
internal sealed class SteamLibraryCacheDepot
{
    [JsonPropertyName("depotId")]
    public uint DepotId { get; set; }

    [JsonPropertyName("contentAppId")]
    public uint ContentAppId { get; set; }

    [JsonPropertyName("manifestId")]
    public ulong? ManifestId { get; set; }

    [JsonPropertyName("size")]
    public ulong? Size { get; set; }

    [JsonPropertyName("owned")]
    public bool Owned { get; set; }

    [JsonPropertyName("windows")]
    public bool Windows { get; set; }

    [JsonPropertyName("architecture")]
    public int? Architecture { get; set; }

    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("dlcAppId")]
    public uint? DlcAppId { get; set; }

    [JsonPropertyName("lowViolence")]
    public bool LowViolence { get; set; }

    [JsonPropertyName("sharedInstall")]
    public bool SharedInstall { get; set; }
}
