// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// One app in the file of the library cache.
internal sealed class SteamLibraryCacheApp
{
    [JsonPropertyName("appId")]
    public uint AppId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("installFolder")]
    public string? InstallFolder { get; set; }

    [JsonPropertyName("buildId")]
    public uint? BuildId { get; set; }

    [JsonPropertyName("depots")]
    public List<SteamLibraryCacheDepot>? Depots { get; set; }

    [JsonPropertyName("cover")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Cover { get; set; }
}
