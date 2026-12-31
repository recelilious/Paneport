// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;
using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// Reads what download.json keeps of Steam's app information apart from the rest of the file, so
// that what this build cannot read, such as a state that a later one wrote, costs the facts and
// not the download.
internal sealed class SteamAppFactsConverter : JsonConverter<SteamAppFacts?>
{
    public override SteamAppFacts? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = JsonElement.ParseValue(ref reader);
        try
        {
            return value.Deserialize(DownloadRecordJsonContext.Default.SteamAppFacts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, SteamAppFacts? value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value!, DownloadRecordJsonContext.Default.SteamAppFacts);
}
