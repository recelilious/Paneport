// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Library;

// Source-generated serialization of the library cache, with no reflection (C-0010 section 2).
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(SteamLibraryCacheDocument))]
internal sealed partial class SteamLibraryCacheJsonContext : JsonSerializerContext;
