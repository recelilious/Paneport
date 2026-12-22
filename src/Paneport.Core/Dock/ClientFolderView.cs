// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What the client folder holds, read once without following a link. The client's own data folders
// are not read at all. Names are found as Wine finds them: the exact name first, and else one that
// differs in case only, because the device's file system tells such names apart and Windows does not.
internal sealed class ClientFolderView
{
    // The folders at the top of the client folder that hold the client's data and games. Nothing in
    // them is ever read, written or deleted (dock-host.md section 1.2).
    private static readonly string[] s_ownFolders = ["userdata", "steamapps"];

    private ClientFolderView(Node root) => Root = root;

    internal Node Root { get; }

    internal static ClientFolderView Read(IClientFolderFiles files, string folder)
    {
        var root = new Node(new ClientFolderEntry(Path.GetFileName(folder), files.KindOf(folder), 0), folder);
        if (root.Entry.Kind == ClientFolderKind.Folder)
        {
            Fill(files, root, isTop: true);
        }

        return new ClientFolderView(root);
    }

    // Whether a path relative to the client folder is one of the client's data folders or lies in one.
    internal static bool IsOwnPath(string path)
    {
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        return IsOwnName(slash < 0 ? path : path[..slash]);
    }

    // Every entry that Wine may find under a name: in any case, and as a link that Wine keeps.
    internal static List<ClientFolderEntry> Matches(IEnumerable<ClientFolderEntry> entries, string name) =>
        [.. entries.Where(entry => string.Equals(entry.WindowsName, name, StringComparison.OrdinalIgnoreCase))];

    // The entry with a name, or null: the exact one first, and else the first in ordinal order.
    internal static T? Pick<T>(IEnumerable<T> entries, Func<T, string> nameOf, string name)
        where T : class
    {
        T? found = null;
        foreach (var entry in entries)
        {
            var candidate = nameOf(entry);
            if (string.Equals(candidate, name, StringComparison.Ordinal))
            {
                return entry;
            }

            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)
                && (found is null || string.CompareOrdinal(candidate, nameOf(found)) < 0))
            {
                found = entry;
            }
        }

        return found;
    }

    // Finds the place of a relative path. When a link lies anywhere on it, its end included, or a file
    // where the path needs a folder, the place is that of what is in the way.
    internal Place Find(string path)
    {
        var parts = path.Split('/');
        var node = Root.Entry.Kind == ClientFolderKind.Folder ? Root : null;
        var current = Root.FullPath;
        for (var i = 0; i < parts.Length; i++)
        {
            node = node is null ? null : Pick(node.Children, child => child.Entry.Name, parts[i]);
            current = Path.Combine(current, node?.Entry.Name ?? parts[i]);
            if (node?.Entry.Kind == ClientFolderKind.Link || (node?.Entry.Kind == ClientFolderKind.File && i < parts.Length - 1))
            {
                return new Place(current, node, IsBlocked: true);
            }
        }

        return new Place(current, node, IsBlocked: false);
    }

    // Every file and link, at any depth.
    internal IEnumerable<Node> Leaves()
    {
        var open = new Stack<Node>([Root]);
        while (open.TryPop(out var node))
        {
            foreach (var child in node.Children)
            {
                if (child.Entry.Kind == ClientFolderKind.Folder)
                {
                    open.Push(child);
                }
                else
                {
                    yield return child;
                }
            }
        }
    }

    private static bool IsOwnName(string name) => s_ownFolders.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static void Fill(IClientFolderFiles files, Node folder, bool isTop)
    {
        foreach (var entry in files.List(folder.FullPath))
        {
            if (isTop && IsOwnName(entry.WindowsName))
            {
                continue;
            }

            var child = new Node(entry, Path.Combine(folder.FullPath, entry.Name), folder);
            folder.Children.Add(child);
            if (entry.Kind == ClientFolderKind.Folder)
            {
                Fill(files, child, isTop: false);
            }
        }
    }

    internal sealed class Node(ClientFolderEntry entry, string fullPath, Node? parent = null)
    {
        internal ClientFolderEntry Entry { get; } = entry;

        internal string FullPath { get; } = fullPath;

        internal Node? Parent { get; } = parent;

        internal List<Node> Children { get; } = [];

        // Takes an entry that is about to be deleted out of the view.
        internal void Remove() => Parent?.Children.Remove(this);
    }

    // Where a relative path lies on storage, and what is there, if anything; or what is on the way to
    // it, when that blocks the path.
    internal sealed record Place(string FullPath, Node? Node, bool IsBlocked)
    {
        internal ClientFolderKind Kind => Node?.Entry.Kind ?? ClientFolderKind.Missing;
    }
}
