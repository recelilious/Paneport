// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Downloads;

namespace Paneport.Core.Dock;

// One unpacked file: its path in the client folder with '/', its size and SHA-256, and the package
// that it came from.
internal sealed record ClientFile(string Path, long Size, string Sha256, string Package);

// The kept list of the files that a build's packages gave, which lies beside the packages and so
// outside the prefix, where a Windows program's changes to the client folder do not reach it.
internal sealed class ClientFileList(string buildId, IReadOnlyList<string> packages, IReadOnlyList<ClientFile> files)
{
    // No pinned package can have this name, because a pin's name holds no '~'.
    internal const string FileName = "~unpacked-files.json";

    internal const int MaxBytes = 16 * 1024 * 1024;

    private const int Schema = 1;

    internal string BuildId { get; } = buildId;

    // The SHA-256 of each package, in the build's order.
    internal IReadOnlyList<string> Packages { get; } = packages;

    internal IReadOnlyList<ClientFile> Files { get; } = files;

    // Whether the list came from exactly the packages that the build pins, with the library that it pins.
    internal bool Matches(ClientBuildPin build) =>
        BuildId == build.Id
        && Packages.SequenceEqual(build.Packages.Select(package => package.Sha256), StringComparer.Ordinal)
        && Files.All(file => build.Packages.Any(package => package.File == file.Package))
        && Files.Any(file => IsLibrary(file, build) && file.Size == build.Library.Size && file.Sha256 == build.Library.Sha256);

    // The library lies directly in the client folder.
    internal static bool IsLibrary(ClientFile file, ClientBuildPin build) =>
        string.Equals(file.Path, build.Library.File, StringComparison.OrdinalIgnoreCase);

    // The same packages give the same bytes, whichever prefix they are unpacked into.
    internal byte[] Write()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", Schema);
            writer.WriteString("build", BuildId);
            writer.WriteStartArray("packages");
            foreach (var package in Packages)
            {
                writer.WriteStringValue(package);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("files");
            foreach (var file in Files.OrderBy(file => file.Path, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("path", file.Path);
                writer.WriteNumber("size", file.Size);
                writer.WriteString("sha256", file.Sha256);
                writer.WriteString("package", file.Package);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    // Reads a list; one with a problem counts as no list. Its paths are checked again, because files are
    // deleted by them.
    internal static ClientFileList? TryParse(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.GetProperty("schema").GetInt32() != Schema || root.GetProperty("build").GetString() is not { } buildId)
            {
                return null;
            }

            var packages = root.GetProperty("packages").EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToList();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<ClientFile>();
            foreach (var item in root.GetProperty("files").EnumerateArray())
            {
                var path = item.GetProperty("path").GetString();
                var size = item.GetProperty("size").GetInt64();
                var hash = item.GetProperty("sha256").GetString();
                var package = item.GetProperty("package").GetString();
                if (path is null
                    || !InstallPath.TryParse(path, out var parsed)
                    || parsed != path
                    || ClientFolderView.IsOwnPath(path)
                    || !paths.Add(path)
                    || size < 0
                    || !ClientPinReader.IsLowerHex64(hash)
                    || !ClientPinReader.IsSafeName(package))
                {
                    return null;
                }

                files.Add(new ClientFile(path, size, hash!, package!));
            }

            return new ClientFileList(buildId, packages, files);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
