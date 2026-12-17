// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paneport.Core.About;

// Source-generated reading of licenses/index.json, with no reflection (C-0010 section 2). A member
// that format 1 does not define is skipped, so that the generator can add one without a new format;
// a missing member, a null where none is allowed, a member that appears twice, a comment and a
// trailing comma fail the read.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    ReadCommentHandling = JsonCommentHandling.Disallow,
    AllowTrailingCommas = false)]
[JsonSerializable(typeof(NoticeIndex))]
internal sealed partial class NoticeIndexJsonContext : JsonSerializerContext;
