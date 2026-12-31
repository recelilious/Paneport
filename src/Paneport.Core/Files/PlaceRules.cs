// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Steam;

namespace Paneport.Core.Files;

// An entry of a folder as the disk has it. A link is a symbolic link or a junction.
internal sealed record DiskEntry(string Name, string FullPath, bool IsFolder, bool IsLink, long Size, DateTime Modified)
{
    private static readonly EnumerationOptions s_everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    // The entries of a folder, ordered by name. It follows nothing.
    internal static List<DiskEntry> Read(string folder)
    {
        var entries = new List<DiskEntry>();
        foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", s_everything))
        {
            var isLink = info.LinkTarget is not null;
            var isFolder = info is DirectoryInfo;
            var size = !isLink && info is FileInfo file ? file.Length : 0;
            entries.Add(new DiskEntry(info.Name, info.FullName, isFolder, isLink, size, info.LastWriteTimeUtc));
        }

        entries.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        return entries;
    }
}

// The rules of C-0004 section 4, "File manager", for one place. A path is given as the keys of its
// names, so that names that Windows takes for one name are one name here.
internal sealed class PlaceRules
{
    private static readonly string[] s_clientFolder =
        [.. ClientInstaller.DefaultClientFolder.Split('/').Skip(1).Select(Key)];

    // Valve's client folder, what its installer keeps beside it, and its data folders; null is any
    // one name.
    private static readonly string?[][] s_hidden =
    [
        [.. s_clientFolder],
        [.. s_clientFolder[..^1], s_clientFolder[^1] + Key(ClientInstaller.StagingSuffix)],
        [Key("ProgramData"), Key("Steam")],
        .. ValveCacheTable.UserDataFolders.Select(static folder => (string?[])[Key("users"), null, .. folder.Split('/').Select(Key)]),
    ];

    private static readonly HashSet<string> s_system = new(StringComparer.Ordinal)
    {
        Key("windows"),
        Key("users"),
        Key("users") + "/" + Key("paneport"),
        Key("Program Files"),
        Key("Program Files (x86)"),
        Key("ProgramData"),
    };

    // The files that decide how a game connects to Steam. In the folder of a Steam title, one that comes from
    // elsewhere could let it start without Steam (C-0004 section 4, C-0007 section 5).
    private static readonly HashSet<string> s_connection = new(StringComparer.Ordinal)
    {
        Key("steam_appid.txt"),
        Key("steam_api.dll"),
        Key("steam_api64.dll"),
    };

    private readonly bool _isSteamTitle;
    private readonly HashSet<string> _named;
    private readonly HashSet<string> _programs;
    private readonly HashSet<string> _aboveNamed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _abovePrograms = new(StringComparer.Ordinal);

    // The rules of a place that has no Steam files. isDriveC turns on the rules of a drive C.
    internal PlaceRules(bool isDriveC)
    {
        IsDriveC = isDriveC;
        _named = new(StringComparer.Ordinal);
        _programs = new(StringComparer.Ordinal);
    }

    // The rules of a Steam title's folder. named holds the paths that the installed manifests name, as
    // keys joined by '/'. With unknown set, because a manifest is missing or the title is at work, every
    // file counts as named and every program file as Steam's.
    internal PlaceRules(IEnumerable<string> named, bool unknown)
    {
        _isSteamTitle = true;
        Unknown = unknown;
        _named = new(named, StringComparer.Ordinal);
        _programs = new(_named.Where(IsProgramFile), StringComparer.Ordinal);
        AddParents(_named, _aboveNamed);
        AddParents(_programs, _abovePrograms);
    }

    internal bool IsDriveC { get; }

    // Whether Windows programs write here. Wine keeps a link as a file or folder whose name ends in a
    // question mark (ClientFolderView), so such a one counts as a link there.
    internal bool WineWrites { get; init; } = true;

    internal bool IsLink(DiskEntry entry) => entry.IsLink || (WineWrites && entry.Name.EndsWith('?'));

    internal bool Unknown { get; }

    // The form of a name in which two names that differ only in case, or in the form of their
    // accents, are equal.
    internal static string Key(string name)
    {
        try
        {
            return name.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return name.ToUpperInvariant();
        }
    }

    // Valve's client folder and its data folders, with everything in them.
    internal bool IsHidden(IReadOnlyList<string> path) =>
        IsDriveC && s_hidden.Any(pattern => path.Count >= pattern.Length && Matches(pattern, path, pattern.Length));

    // A folder that could hold one of those.
    internal bool IsAboveHidden(IReadOnlyList<string> path) =>
        IsDriveC && s_hidden.Any(pattern => path.Count < pattern.Length && Matches(pattern, path, path.Count));

    internal bool IsSystemFolder(IReadOnlyList<string> path) => IsDriveC && s_system.Contains(Join(path));

    // What lies below drive_c/windows.
    internal bool IsWindows(IReadOnlyList<string> path) =>
        IsDriveC && path.Count > 1 && path[0] == Key("windows");

    // A path at which no work may put a file, whatever lies there.
    internal bool IsSteamConnection(IReadOnlyList<string> path) => _isSteamTitle && s_connection.Contains(path[^1]);

    // A program file that Steam installed, or the place where its manifest wants one.
    internal bool IsSteamProgram(IReadOnlyList<string> path)
    {
        var joined = Join(path);
        return _programs.Contains(joined) || (Unknown && IsProgramFile(joined));
    }

    internal bool IsSteamFile(IReadOnlyList<string> path) => Unknown || _named.Contains(Join(path));

    // A folder below which a manifest names a program file.
    internal bool IsAboveSteamProgram(IReadOnlyList<string> path) => _abovePrograms.Contains(Join(path));

    internal bool IsAboveSteamFile(IReadOnlyList<string> path) => _aboveNamed.Contains(Join(path));

    // Whether a path, as a key, is named as a program file that a manifest holds.
    internal static bool IsProgramFile(string path) =>
        path.EndsWith(".EXE", StringComparison.Ordinal)
        || path.EndsWith(".DLL", StringComparison.Ordinal)
        || path.EndsWith(".SYS", StringComparison.Ordinal);

    private static string Join(IReadOnlyList<string> path) => string.Join('/', path);

    private static bool Matches(string?[] pattern, IReadOnlyList<string> path, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (pattern[i] is { } name && name != path[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void AddParents(IEnumerable<string> paths, HashSet<string> parents)
    {
        foreach (var path in paths)
        {
            for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
            {
                parents.Add(path[..slash]);
            }
        }
    }
}

// An entry with everything below it that the file manager may see: no link, and nothing of Valve's.
internal sealed class FileNode
{
    private FileNode(string name, string fullPath, bool isFolder, long size, string[] path)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Size = size;
        Path = path;
    }

    internal string Name { get; }

    internal string FullPath { get; }

    internal bool IsFolder { get; }

    internal long Size { get; }

    // The keys of the names from the place's root.
    internal string[] Path { get; }

    internal List<FileNode> Children { get; } = [];

    // True when the folder holds, at any depth, a link or something of Valve's, which is left out.
    internal bool LeftOut { get; private set; }

    internal static FileNode Of(DiskEntry entry, string[] path, PlaceRules rules, CancellationToken cancellationToken)
    {
        var node = new FileNode(entry.Name, entry.FullPath, entry.IsFolder, entry.Size, path);
        if (!entry.IsFolder)
        {
            return node;
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var child in DiskEntry.Read(entry.FullPath))
        {
            string[] childPath = [.. path, PlaceRules.Key(child.Name)];
            if (rules.IsLink(child) || rules.IsHidden(childPath))
            {
                node.LeftOut = true;
                continue;
            }

            var made = Of(child, childPath, rules, cancellationToken);
            node.LeftOut |= made.LeftOut;
            node.Children.Add(made);
        }

        return node;
    }

    // This node and everything below it.
    internal IEnumerable<FileNode> All()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var below in child.All())
            {
                yield return below;
            }
        }
    }

    internal bool HoldsSteamProgram(PlaceRules rules) =>
        rules.IsAboveSteamProgram(Path) || All().Any(node => rules.IsSteamProgram(node.Path));

    internal bool HoldsSteamFile(PlaceRules rules) =>
        All().Any(node => !node.IsFolder && rules.IsSteamFile(node.Path)) || rules.IsAboveSteamFile(Path);
}
