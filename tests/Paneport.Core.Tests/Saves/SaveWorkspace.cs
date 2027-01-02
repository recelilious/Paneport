// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Prefixes;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Saves;

// A container in a temporary folder, with prefixes that hold synthetic save files. Its Documents/Saves
// folder stands in for the one that the Files app shows. Not a test.
internal sealed class SaveWorkspace : IDisposable
{
    public const string User = "drive_c/users/paneport/";

    // The path of the first slot, relative to the user folder, for a test that changes it.
    public const string SlotPath = "Documents/My Games/Some Game/slot1.sav";

    // The number of files that AddUserFiles writes.
    public const int UserFileCount = 7;

    public SaveWorkspace()
    {
        Prefixes = new PrefixWorkspace();
    }

    // The container of the prefix tests, which also installs a prefix from a template.
    public PrefixWorkspace Prefixes { get; }

    public string Container => Prefixes.Container;

    public string PrefixesFolder => Prefixes.PrefixesFolder;

    public string SavesFolder => StorageLayout.PathOf(Container, StorageLayout.Saves);

    // The folder of the staging folders, written out here so that a change of its name is a change of
    // the tests too: Library/Caches/Paneport/save-export.
    public string StagingFolder => Path.Combine(Container, "Library", "Caches", "Paneport", "save-export");

    public FakeTimeProvider Clock { get; } = new();

    public RecordingLog Log => Prefixes.Log;

    // The free space that the exporter sees; null for unknown.
    public long? FreeBytes { get; set; } = long.MaxValue / 2;

    public string PrefixOf(string name) => Path.Combine(PrefixesFolder, name);

    public string UserFolderOf(string name) =>
        Path.Combine(PrefixOf(name), "drive_c", "users", "paneport");

    public SaveExporter Exporter(
        IPrefixFiles? files = null,
        Func<string>? runName = null,
        FileWorkGate? work = null,
        IWrittenFiles? written = null,
        ISteamLibrary? downloads = null,
        ICopyHold? copyHold = null,
        bool withTemplate = false) =>
        new(
            Container, files ?? new PhysicalPrefixFiles(), _ => FreeBytes, Clock, Log, runName, work, written, downloads,
            copyHold, withTemplate ? Prefixes.Template : null);

    // The folders and files of a save game: text, a binary file with every byte value, a file of 1.5
    // MiB, a name that is not ASCII, an empty file, a dot file and an empty folder.
    public void AddUserFiles(string prefix)
    {
        Write(prefix, User + "Desktop/readme.txt", "hello");
        WriteBytes(prefix, User + SlotPath, [.. Enumerable.Range(0, 300).Select(number => (byte)number)]);
        var large = new byte[1536 * 1024];
        new Random(7).NextBytes(large);
        WriteBytes(prefix, User + "Documents/My Games/Some Game/slot2.sav", large);
        Write(prefix, User + "AppData/Roaming/Some Game/settings.ini", "volume=7\r\n");
        Write(prefix, User + "AppData/Local/Some Game/.paneport-keep", string.Empty);
        Write(prefix, User + "empty.bin", string.Empty);

        // Written as characters, because the tools turn escapes in source into the characters.
        var name = "slot-" + (char)0x00E9 + (char)0x4E2D + ".sav";
        Write(prefix, User + "Saved Games/" + name, "unicode name");
        Directory.CreateDirectory(Path.Combine(UserFolderOf(prefix), "Saved Games", "Empty Folder"));
    }

    // Files outside the user folder, which an export leaves out.
    public void AddSystemFiles(string prefix)
    {
        Write(prefix, "drive_c/windows/system32/a.dll", "dll");
        Write(prefix, "drive_c/users/Public/Desktop/shared.txt", "public");
        Write(prefix, "user.reg", "registry");
    }

    public void Write(string prefix, string relative, string content) =>
        PrefixWorkspace.Write(PrefixOf(prefix), relative, content);

    public void WriteBytes(string prefix, string relative, byte[] content)
    {
        var path = Path.Combine(PrefixOf(prefix), relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    // A staging folder that an earlier run left: a folder of that run, with a copy of a prefix's user
    // folder that holds a file that is in no prefix. Returns the run's folder.
    public string AddStagingLeftover(string run, string name)
    {
        var folder = Path.Combine(StagingFolder, run, name);
        Directory.CreateDirectory(Path.Combine(folder, "Desktop"));
        File.WriteAllText(Path.Combine(folder, "Desktop", "half.txt"), "half a copy");
        return Path.Combine(StagingFolder, run);
    }

    // The names in the Saves folder, in order; none while the folder does not exist.
    public IReadOnlyList<string> SavesEntries() =>
        Directory.Exists(SavesFolder)
            ? [.. Directory.EnumerateFileSystemEntries(SavesFolder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
            : [];

    // The paths below the staging folder at any depth, relative to it and in order; none while the
    // folder does not exist.
    public IReadOnlyList<string> StagingEntries() =>
        Directory.Exists(StagingFolder)
            ? [.. Directory.EnumerateFileSystemEntries(StagingFolder, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(StagingFolder, path).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)]
            : [];

    // The size of the files below a folder.
    public static long SizeOf(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);

    // Every entry of a tree with its size and the SHA-256 of its content, so that two trees with the
    // same lines hold the same files, byte by byte, under the same names.
    public static IReadOnlyList<string> Describe(string root) =>
    [
        .. new PhysicalPrefixFiles().List(root).Select(entry => entry.Kind switch
        {
            PrefixEntryKind.File => $"{entry.Path} {entry.Length} "
                + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar))))),
            PrefixEntryKind.Symlink => $"{entry.Path} -> {entry.LinkTarget}",
            _ => entry.Path + "/",
        }),
    ];

    public void Dispose() => Prefixes.Dispose();
}

// A progress that runs its handler where it is told, unlike Progress<T>, which posts it.
internal sealed class ImmediateProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}
