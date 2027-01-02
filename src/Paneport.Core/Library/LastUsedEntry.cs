// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;
using Paneport.Core.Settings;

namespace Paneport.Core.Library;

// One title's times in the file, and the Windows files of a removed program; what is not known is left out.
internal sealed class LastUsedEntry
{
    [JsonPropertyName("played")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Played { get; set; }

    [JsonPropertyName("arrived")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Arrived { get; set; }

    [JsonPropertyName("arrivedUncertain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ArrivedIsUncertain { get; set; }

    [JsonPropertyName("prefix")]
    [JsonConverter(typeof(LenientStringConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Prefix { get; set; }
}
