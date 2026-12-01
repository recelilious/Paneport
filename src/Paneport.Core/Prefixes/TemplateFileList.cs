// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace Paneport.Core.Prefixes;

/// <summary>
/// The list of the paths that the installer put into a prefix from the template and the marker's
/// materialize list, <c>paneport-template-files.json</c> at the prefix's root (docs/design/runtime-ios.md
/// section 7). An update removes only paths that this list holds, so a file that a guest or a runtime
/// component installed under a replaced folder survives it.
/// </summary>
public static class TemplateFileList
{
    /// <summary>The list's file name, at the root of an installed prefix. A template does not hold it.</summary>
    public const string FileName = "paneport-template-files.json";

    /// <summary>The only schema that exists.</summary>
    public const int CurrentSchema = 1;

    /// <summary>Writes a list.</summary>
    /// <param name="paths">
    /// Relative paths with forward slashes; a folder ends in a slash, a file or a link does not.
    /// </param>
    /// <returns>The file's bytes, as UTF-8 JSON, the paths in ordinal order.</returns>
    public static byte[] Write(IEnumerable<string> paths)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", CurrentSchema);
            writer.WriteStartArray("paths");
            foreach (var path in paths.Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal))
            {
                writer.WriteStringValue(path);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Reads a list, strictly: a list with a problem is refused and counts as no list.</summary>
    /// <param name="json">The file's bytes.</param>
    /// <param name="paths">The paths, when the file is valid.</param>
    /// <returns>True when the file is a valid list.</returns>
    public static bool TryParse(ReadOnlySpan<byte> json, out HashSet<string> paths)
    {
        paths = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var reader = new Utf8JsonReader(json);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schema", out var schema)
                || !schema.TryGetInt32(out var number)
                || number != CurrentSchema
                || !root.TryGetProperty("paths", out var list)
                || list.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in list.EnumerateArray())
            {
                var path = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (path is null || !IsSafe(path))
                {
                    return false;
                }

                found.Add(path);
            }

            paths = found;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // A path inside the prefix: forward slashes, no empty, "." or ".." segment (one trailing slash is
    // allowed, for a folder), so that no entry can reach outside the prefix.
    private static bool IsSafe(string path)
    {
        var trimmed = path.EndsWith('/') ? path[..^1] : path;
        return trimmed.Length > 0
            && !trimmed.Contains('\\', StringComparison.Ordinal)
            && !trimmed.Contains(':', StringComparison.Ordinal)
            && trimmed.Split('/').All(segment => segment.Length > 0 && segment is not "." and not "..");
    }
}
