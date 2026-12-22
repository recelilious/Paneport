// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;

namespace Paneport.Core.Tests.Prefixes;

// A made-up prefix in memory, for names that this system does not allow, links that it cannot make and
// entries that are locked or gone. Paths are relative to Root, with "/" between names.
internal sealed class FakePrefixFolderReader : IPrefixFolderReader
{
    public const string Root = "prefix";

    public static readonly DateTimeOffset Written = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<string, PrefixEntryFacts?> _entries = new(StringComparer.Ordinal)
    {
        [string.Empty] = new(true, false, 0, Written),
    };

    // Folders whose names cannot be read.
    public HashSet<string> LockedFolders { get; } = [];

    // Entries whose attributes cannot be read.
    public HashSet<string> LockedEntries { get; } = [];

    // Names that a folder gives twice.
    public HashSet<string> Repeated { get; } = [];

    public List<string> Opened { get; } = [];

    // Paneport's list of the template's files, and whether another program locks it.
    public byte[]? TemplateList { get; private set; }

    public bool TemplateListIsLocked { get; set; }

    public Action<string>? OnRead { get; set; }

    public FakePrefixFolderReader File(string path, long size = 1) => Add(path, new(false, false, size, Written));

    public FakePrefixFolderReader Link(string path) => Add(path, new(false, true, 0, Written));

    public FakePrefixFolderReader Folder(string path) => Add(path, new(true, false, 0, Written));

    public FakePrefixFolderReader Template(params string[] paths) => TemplateBytes(TemplateFileList.Write(paths));

    public FakePrefixFolderReader TemplateBytes(byte[] content, long? size = null)
    {
        TemplateList = content;
        return File(TemplateFileList.FileName, size ?? content.Length);
    }

    // An entry whose name is still given and which is not there any more.
    public FakePrefixFolderReader Gone(string path) => Add(path, null);

    public PrefixFileList List(int maxEntries = PrefixFileLister.MaxEntries) =>
        new PrefixFileLister(this, TimeProvider.System, maxEntries).List(Root, CancellationToken.None);

    public IEnumerable<string> NamesIn(string folder)
    {
        var parent = Relative(folder);
        if (LockedFolders.Contains(parent))
        {
            throw new UnauthorizedAccessException();
        }

        var start = parent.Length == 0 ? string.Empty : parent + "/";
        return [.. _entries.Keys
            .Where(path => path.Length > start.Length && path.StartsWith(start, StringComparison.Ordinal))
            .Select(path => path[start.Length..])
            .Where(name => !name.Contains('/', StringComparison.Ordinal))
            .SelectMany(name => Repeated.Contains(start + name) ? new[] { name, name } : [name])];
    }

    public byte[] ContentOf(string path)
    {
        Opened.Add(Relative(path));
        return TemplateListIsLocked ? throw new IOException() : TemplateList!;
    }

    public PrefixEntryFacts? Read(string path)
    {
        var relative = Relative(path);
        OnRead?.Invoke(relative);
        return LockedEntries.Contains(relative) ? throw new IOException() : _entries.GetValueOrDefault(relative);
    }

    private static string Relative(string path) => path.Replace('\\', '/')[Root.Length..].Trim('/');

    private FakePrefixFolderReader Add(string path, PrefixEntryFacts? facts)
    {
        for (var slash = path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = path.IndexOf('/', slash + 1))
        {
            _entries.TryAdd(path[..slash], new PrefixEntryFacts(true, false, 0, Written));
        }

        _entries[path] = facts;
        return this;
    }
}
