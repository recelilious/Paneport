// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Gives each file and folder of a plan one spelling. Windows treats "Data" and "data" as one
// folder and the file system of iOS does not, so the first spelling that is met is used for all
// later ones, and a table can be seeded with the spellings of an installed tree (section 9). A
// path that is a file in one place and a folder in another is refused.
internal sealed class PathTable
{
    private readonly Dictionary<string, Node> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Node>.AlternateLookup<ReadOnlySpan<char>> _lookup;
    private readonly PathTable? _seeds;
    private readonly List<string> _folders = [];

    internal PathTable(PathTable? seeds)
    {
        _seeds = seeds;
        _lookup = _nodes.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    // The folders in the order they were met, each after its parent.
    internal IReadOnlyList<string> Folders => _folders;

    internal Node? Find(ReadOnlySpan<char> path) => _lookup.TryGetValue(path, out var node) ? node : null;

    internal string AddFolder(string path) => EnsureFolder(path.AsSpan());

    // Registers a file and its folders. An existing file of the same path in any letter case is
    // the same file.
    internal Node AddFile(string path, out bool existed)
    {
        var cut = path.LastIndexOf('/');
        var parent = cut < 0 ? string.Empty : EnsureFolder(path.AsSpan(0, cut));
        if (_nodes.TryGetValue(path, out var node))
        {
            if (!node.IsFile)
            {
                throw new DownloadRefusedException(DownloadRefusal.PathConflict);
            }

            existed = true;
            return node;
        }

        node = new Node(Spell(path, cut, parent), isFile: true);
        _nodes.Add(path, node);
        existed = false;
        return node;
    }

    private string EnsureFolder(ReadOnlySpan<char> path)
    {
        if (_lookup.TryGetValue(path, out var node))
        {
            return node.IsFile ? throw new DownloadRefusedException(DownloadRefusal.PathConflict) : node.Canonical;
        }

        var cut = path.LastIndexOf('/');
        var parent = cut < 0 ? string.Empty : EnsureFolder(path[..cut]);
        var text = path.ToString();
        node = new Node(Spell(text, cut, parent), isFile: false);
        _nodes.Add(text, node);
        _folders.Add(node.Canonical);
        return node.Canonical;
    }

    private string Spell(string path, int cut, string parent)
    {
        var seed = _seeds?.Find(path.AsSpan());
        if (seed is not null)
        {
            return seed.Canonical;
        }

        var name = path.AsSpan(cut + 1);
        return parent.Length == 0 ? name.ToString() : string.Concat(parent, "/", name);
    }

    internal sealed class Node(string canonical, bool isFile)
    {
        internal string Canonical { get; } = canonical;

        internal bool IsFile { get; } = isFile;

        // The place of the file in the list that the caller keeps.
        internal int Slot { get; set; }
    }
}
