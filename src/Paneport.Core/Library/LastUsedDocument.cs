// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// The file of the times as JSON: a version, and one entry for each title under its identity.
internal sealed class LastUsedDocument
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("version")]
    public int Version { get; set; }

    [JsonPropertyName("titles")]
    public SortedDictionary<string, LastUsedEntry>? Titles { get; set; }
}
