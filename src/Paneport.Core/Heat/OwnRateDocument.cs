// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Heat;

// The file of the games' own rates: each title's identity and its rate.
internal sealed class OwnRateDocument
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("version")]
    public int Version { get; set; }

    [JsonPropertyName("rates")]
    public SortedDictionary<string, int>? Rates { get; set; }
}
