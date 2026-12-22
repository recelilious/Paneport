// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.Core.Tests.Dock;

// The physical files, with entries in one folder that this machine cannot make: names that Windows
// does not allow, names that differ only in case, and links with a target of one's choice.
internal sealed class ExtraClientFolderFiles(string folder, params (string Name, ClientFolderKind Kind, string? Target)[] extras) : IClientFolderFiles
{
    private readonly PhysicalClientFolderFiles _inner = new();
    private readonly List<(string Name, ClientFolderKind Kind, string? Target)> _extras = [.. extras];

    // The names of the extra entries that were deleted, with the operation.
    public List<string> Deleted { get; } = [];

    public ClientFolderKind KindOf(string path) => Find(path)?.Kind ?? _inner.KindOf(path);

    public IReadOnlyList<ClientFolderEntry> List(string path) =>
        Find(path) is not null ? []
        : path == folder ? [.. _inner.List(path), .. _extras.Select(extra => new ClientFolderEntry(extra.Name, extra.Kind, 0))]
        : _inner.List(path);

    public Stream OpenRead(string path) => Find(path) is null ? _inner.OpenRead(path) : new MemoryStream([]);

    public Stream CreateFile(string path) => _inner.CreateFile(path);

    public void CreateFolder(string path) => _inner.CreateFolder(path);

    public void MoveFile(string source, string destination) => _inner.MoveFile(source, destination);

    public string? LinkTargetOf(string path) => Find(path) is { } extra ? extra.Target : _inner.LinkTargetOf(path);

    public void DeleteFile(string path) => Delete("file", path, _inner.DeleteFile);

    public void DeleteLink(string path) => Delete("link", path, _inner.DeleteLink);

    public void DeleteFolder(string path) => Delete("folder", path, _inner.DeleteFolder);

    public void DeleteTree(string path) => Delete("tree", path, _inner.DeleteTree);

    private (string Name, ClientFolderKind Kind, string? Target)? Find(string path) =>
        _extras.FindIndex(extra => path == Path.Combine(folder, extra.Name)) is >= 0 and var index ? _extras[index] : null;

    private void Delete(string operation, string path, Action<string> inner)
    {
        if (Find(path) is { } extra)
        {
            _extras.Remove(extra);
            Deleted.Add($"{operation} {extra.Name}");
        }
        else
        {
            inner(path);
        }
    }
}
