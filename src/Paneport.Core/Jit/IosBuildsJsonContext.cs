// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paneport.Core.Jit;

// Source-generated reading of compat/ios-builds.json, with no reflection (C-0010 section 2) and as
// strictly as the repository check reads it: a member that the document does not define, a member
// that appears twice, a comment, a trailing comma, a missing member and a null all fail the read.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    ReadCommentHandling = JsonCommentHandling.Disallow,
    AllowTrailingCommas = false)]
[JsonSerializable(typeof(IosBuildsDocument))]
internal sealed partial class IosBuildsJsonContext : JsonSerializerContext;
