// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;
using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The source-generated JSON of download.json, so that nothing reflects at run time.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(DownloadRecord))]
[JsonSerializable(typeof(SteamAppFacts))]
internal sealed partial class DownloadRecordJsonContext : JsonSerializerContext;
