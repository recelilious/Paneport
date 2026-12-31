// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Downloads;

namespace Paneport.Core.Dock;

// One unpacked file: its path in the client folder with '/', its size and SHA-256, whether it starts
// as a Windows program does, and the package that it came from.
internal sealed record ClientFile(string Path, long Size, string Sha256, bool IsProgram, string Package);

// The kept list of the files that a build's packages gave, which lies beside the packages. A Windows
// program can reach that place too, so the pin table states the SHA-256 of the list, and a list that
// does not match it is not used (dock-host.md section 2.5).
//
// The same packages always give the same bytes. The list is UTF-8 text without a byte order mark, and
// every line ends in one line feed:
//
//   paneport-unpacked-files 1
//   build <build id>
//   package <SHA-256> <file name>                                  for each package, in the pins' order
//   file <SHA-256> <size> <program|data> <package file name> <path>   for each file, sorted by path
//
// One space stands between two fields; the path comes last, because only it can hold a space. The
// paths are sorted by their UTF-16 code units. A form of our own and not JSON, so that no change of a
// JSON writer's escapes ever changes the pinned value.
internal sealed class ClientFileList(string buildId, IReadOnlyList<ClientPackageMark> packages, IReadOnlyList<ClientFile> files)
{
    // No pinned package can have this name, because a pin's name holds no '~'.
    internal const string FileName = "~unpacked-files.txt";

    internal const int MaxBytes = 16 * 1024 * 1024;

    private const string Header = "paneport-unpacked-files 1";
    private const string Program = "program";
    private const string Data = "data";

    private static readonly UTF8Encoding s_encoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal string BuildId { get; } = buildId;

    // Each package's SHA-256 and name, in the build's order.
    internal IReadOnlyList<ClientPackageMark> Packages { get; } = packages;

    internal IReadOnlyList<ClientFile> Files { get; } = files;

    internal static ClientFileList Of(ClientBuildPin build, IReadOnlyList<ClientFile> files) =>
        new(build.Id, [.. build.Packages.Select(package => new ClientPackageMark(package.Sha256, package.File))], files);

    // Whether the list came from exactly the packages that the build pins, with the given library. The
    // list's own pin says the same as long as the pins of a build belong together; this refuses a table
    // where one of them was changed alone.
    internal bool Matches(ClientBuildPin build, ClientLibraryPin library) =>
        BuildId == build.Id
        && Packages.SequenceEqual(build.Packages.Select(package => new ClientPackageMark(package.Sha256, package.File)))
        && Files.Any(file => IsLibrary(file) && file.Size == library.Size && file.Sha256 == library.Sha256);

    // The library lies directly in the client folder.
    internal static bool IsLibrary(ClientFile file) => IsLibrary(file.Path);

    internal static bool IsLibrary(string path) =>
        string.Equals(path, ClientLibraryPin.RequiredFile, StringComparison.OrdinalIgnoreCase);

    internal byte[] Write()
    {
        var text = new StringBuilder();
        text.Append(Header).Append('\n');
        text.Append("build ").Append(BuildId).Append('\n');
        foreach (var package in Packages)
        {
            text.Append("package ").Append(package.Sha256).Append(' ').Append(package.File).Append('\n');
        }

        foreach (var file in Files.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            text.Append("file ").Append(file.Sha256)
                .Append(' ').Append(file.Size.ToString(CultureInfo.InvariantCulture))
                .Append(' ').Append(file.IsProgram ? Program : Data)
                .Append(' ').Append(file.Package)
                .Append(' ').Append(file.Path)
                .Append('\n');
        }

        return s_encoding.GetBytes(text.ToString());
    }

    // Reads a list; one that is not in the exact form counts as no list. Its paths are checked again,
    // because files are deleted by them.
    internal static ClientFileList? TryParse(byte[] bytes)
    {
        string text;
        try
        {
            text = s_encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        var lines = text.Split('\n');
        if (lines.Length < 3 || lines[0] != Header || lines[1].Split(' ') is not ["build", var buildId])
        {
            return null;
        }

        var packages = new List<ClientPackageMark>();
        var files = new List<ClientFile>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines[2..^1])
        {
            switch (line.Split(' ', 6))
            {
                case ["package", var hash, var name] when ClientPinReader.IsLowerHex64(hash) && ClientPinReader.IsSafeName(name):
                    packages.Add(new ClientPackageMark(hash, name));
                    break;
                case ["file", var hash, var size, (Program or Data) and var kind, var package, var path]
                    when ClientPinReader.IsLowerHex64(hash)
                        && long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                        && ClientPinReader.IsSafeName(package)
                        && InstallPath.TryParse(path, out var parsed)
                        && parsed == path
                        && !ClientFolderView.IsOwnPath(path)
                        && paths.Add(path):
                    files.Add(new ClientFile(path, length, hash, kind == Program, package));
                    break;
                default:
                    return null;
            }
        }

        // The order, the numbers and the end must be as this class writes them too.
        var list = new ClientFileList(buildId, packages, files);
        return ClientPinReader.IsSafeName(buildId) && list.Write().AsSpan().SequenceEqual(bytes) ? list : null;
    }
}
