// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// The file of the library cache, in format 1. It holds what a sync read from Steam's app
// information and nothing about the account.
internal sealed class SteamLibraryCacheDocument
{
    [JsonPropertyName("format")]
    public int Format { get; set; }

    [JsonPropertyName("syncedAt")]
    public DateTimeOffset SyncedAt { get; set; }

    [JsonPropertyName("unreadable")]
    public int Unreadable { get; set; }

    [JsonPropertyName("apps")]
    public List<SteamLibraryCacheApp>? Apps { get; set; }
}
