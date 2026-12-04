// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Diagnostics;

// The JSON of format 1, for the source-generated writer (C-0010 section 2). The reader checks
// the document by hand instead, so that every problem has a fixed text of its own.
internal sealed class ManagedExceptionDocument
{
    [JsonPropertyName("format")]
    public int Format { get; set; }

    [JsonPropertyName("time")]
    public string Time { get; set; } = string.Empty;

    [JsonPropertyName("build")]
    public string Build { get; set; } = string.Empty;

    [JsonPropertyName("entry")]
    public string Entry { get; set; } = string.Empty;

    [JsonPropertyName("thread")]
    public string Thread { get; set; } = string.Empty;

    [JsonPropertyName("exceptions")]
    public List<ManagedExceptionItem> Exceptions { get; set; } = [];
}

internal sealed class ManagedExceptionItem
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("frames")]
    public List<string> Frames { get; set; } = [];

    [JsonPropertyName("framesLeftOut")]
    public int FramesLeftOut { get; set; }
}

// The default encoder stays: it escapes what could be markup, and the size check counts those escapes.
[JsonSerializable(typeof(ManagedExceptionDocument))]
internal sealed partial class ManagedExceptionJsonContext : JsonSerializerContext;
