// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Paneport.Core.Tests.Dock;

// Makes the entry of client-pins.json for a set of packages, by the rules of dock-host.md section 2.5
// and without the code of the app, so that the tests check the one against the other.
internal static class ClientPinMaker
{
    private static readonly string[] s_neverUnpacked = ["steam.exe", "steamwebhelper.exe"];

    private static readonly string[] s_ownFolders = ["userdata", "steamapps"];

    // The entry of a build, with the packages in the given order.
    public static string BuildOf(string id, IReadOnlyList<(string File, byte[] Bytes)> packages, string libraryFile)
    {
        var library = packages.SelectMany(package => FilesOf(package.File, package.Bytes))
            .FirstOrDefault(file => file.Path.Equals(libraryFile, StringComparison.OrdinalIgnoreCase)).Content
            ?? throw new InvalidOperationException("No package holds the library.");
        return BuildOf(id, packages, libraryFile, library);
    }

    public static string BuildOf(string id, IReadOnlyList<(string File, byte[] Bytes)> packages, string libraryFile, byte[] library)
    {
        var pins = packages.Select(package => FilePin(package.File, package.Bytes));
        return $$"""{"id":"{{id}}","packages":[{{string.Join(",", pins)}}],"library":{{FilePin(libraryFile, library)}},"unpackedListSha256":"{{Hash(ListOf(id, packages))}}"}""";
    }

    // The kept list of a build. A package that cannot be read gives none, and the app refuses such a
    // build before it looks at the list's pin.
    public static byte[] ListOf(string id, IReadOnlyList<(string File, byte[] Bytes)> packages)
    {
        List<(string Path, string Line)> files;
        try
        {
            files = [.. packages.SelectMany(package => FilesOf(package.File, package.Bytes), (package, file) => (file.Path, LineOf(package.File, file.Path, file.Content)))];
        }
        catch (InvalidDataException)
        {
            return [];
        }

        files.Sort((left, right) => string.CompareOrdinal(left.Path, right.Path));
        return Encoding.UTF8.GetBytes(string.Concat(
        [
            "paneport-unpacked-files 1\n",
            $"build {id}\n",
            .. packages.Select(package => $"package {Hash(package.Bytes)} {package.File}\n"),
            .. files.Select(file => file.Line),
        ]));
    }

    public static string ListHashOf(byte[] list) => Hash(list);

    private static string LineOf(string package, string path, byte[] content) =>
        $"file {Hash(content)} {content.Length} {(content is [(byte)'M', (byte)'Z', ..] ? "program" : "data")} {package} {path}\n";

    private static IEnumerable<(string Path, byte[] Content)> FilesOf(string package, byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            var path = entry.FullName;
            if (path.EndsWith('/')
                || s_ownFolders.Contains(path.Split('/')[0], StringComparer.OrdinalIgnoreCase)
                || s_neverUnpacked.Contains(path.Split('/')[^1], StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            using var input = entry.Open();
            using var content = new MemoryStream();
            input.CopyTo(content);
            yield return (path, content.ToArray());
        }
    }

    private static string FilePin(string file, byte[] bytes) =>
        $$"""{"file":"{{file}}","size":{{bytes.Length}},"sha256":"{{Hash(bytes)}}"}""";

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
