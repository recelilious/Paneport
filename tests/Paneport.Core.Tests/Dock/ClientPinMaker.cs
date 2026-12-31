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
        var library = FilesOf(packages)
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
            files = [.. FilesOf(packages).Select(file => (file.Path, LineOf(file.Package, file.Path, file.Content)))];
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

    // The files that a build gives. A backslash separates names like a slash, a folder keeps the spelling
    // in which it came first, and a file that comes again is taken once.
    private static List<(string Package, string Path, byte[] Content)> FilesOf(IReadOnlyList<(string File, byte[] Bytes)> packages)
    {
        var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<(string, string, byte[])>();
        foreach (var (package, zip) in packages)
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                var names = entry.FullName.Replace('\\', '/').TrimEnd('/').Split('/');
                var path = string.Empty;
                var isNew = false;
                foreach (var name in names)
                {
                    var wanted = path.Length == 0 ? name : $"{path}/{name}";
                    isNew = spellings.TryAdd(wanted, wanted);
                    path = spellings[wanted];
                }

                if (!isNew
                    || entry.FullName[^1] is '/' or '\\'
                    || (entry.ExternalAttributes & (int)FileAttributes.Directory) != 0
                    || s_ownFolders.Contains(names[0], StringComparer.OrdinalIgnoreCase)
                    || s_neverUnpacked.Contains(names[^1], StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var input = entry.Open();
                using var content = new MemoryStream();
                input.CopyTo(content);
                files.Add((package, path, content.ToArray()));
            }
        }

        return files;
    }

    private static string FilePin(string file, byte[] bytes) =>
        $$"""{"file":"{{file}}","size":{{bytes.Length}},"sha256":"{{Hash(bytes)}}"}""";

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
