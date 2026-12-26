// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// One title's times in the file; a time that is not known is left out.
internal sealed class LastUsedEntry
{
    [JsonPropertyName("played")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Played { get; set; }

    [JsonPropertyName("arrived")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Arrived { get; set; }
}
