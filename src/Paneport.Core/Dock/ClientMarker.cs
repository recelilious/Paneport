// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace Paneport.Core.Dock;

// The marker in the client folder, which is written last: the build that is unpacked there, and the
// SHA-256 of the kept list that it was unpacked with, so that the two always belong together.
internal static class ClientMarker
{
    internal const string FileName = "paneport-client.json";

    internal const int MaxBytes = 4096;

    private const int Schema = 1;

    internal static byte[] Write(string buildId, string listSha256)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", Schema);
            writer.WriteString("build", buildId);
            writer.WriteString("list", listSha256);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    // The app writes the marker, so only its own bytes count as one.
    internal static bool Matches(ReadOnlySpan<byte> marker, string buildId, string listSha256) =>
        marker.SequenceEqual(Write(buildId, listSha256));
}
