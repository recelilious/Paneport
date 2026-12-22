// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Core.Dock;

// The client folder's files through System.IO.
internal sealed class PhysicalClientFolderFiles : IClientFolderFiles
{
    private const int BufferSize = 81920;

    public ClientFolderKind KindOf(string path)
    {
        try
        {
            return KindOf(File.GetAttributes(path));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return ClientFolderKind.Missing;
        }
    }

    public IReadOnlyList<ClientFolderEntry> List(string folder)
    {
        var entries = new List<ClientFolderEntry>();
        foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            var kind = KindOf(info.Attributes);
            entries.Add(new ClientFolderEntry(info.Name, kind, kind == ClientFolderKind.File && info is FileInfo file ? file.Length : 0));
        }

        return entries;
    }

    public Stream OpenRead(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.None);

    // CreateNew fails on a name that exists, a link among them, so it never writes through one.
    public Stream CreateFile(string path) => new DurableStream(path);

    public void CreateFolder(string path) => Directory.CreateDirectory(path);

    public void MoveFile(string source, string destination)
    {
        try
        {
            File.Move(source, destination, overwrite: true);
        }
        catch (UnauthorizedAccessException) when (KindOf(destination) == ClientFolderKind.File)
        {
            // Windows moves nothing over a read-only file.
            SafeTree.DeleteFile(destination);
            File.Move(source, destination);
        }
    }

    public string? LinkTargetOf(string path) => new FileInfo(path).LinkTarget;

    public void DeleteFile(string path)
    {
        if (KindOf(path) != ClientFolderKind.Missing)
        {
            SafeTree.DeleteFile(path);
        }
    }

    public void DeleteLink(string path)
    {
        if (KindOf(path) == ClientFolderKind.Link)
        {
            SafeTree.DeleteLink(path);
        }
        else
        {
            SafeTree.DeleteTree(path);
        }
    }

    public void DeleteFolder(string path) => Directory.Delete(path, recursive: false);

    public void DeleteTree(string folder) => SafeTree.DeleteTree(folder);

    private static ClientFolderKind KindOf(FileAttributes attributes) =>
        (attributes & FileAttributes.ReparsePoint) != 0 ? ClientFolderKind.Link
        : (attributes & FileAttributes.Directory) != 0 ? ClientFolderKind.Folder
        : ClientFolderKind.File;

    // A move that follows makes the file count, so its content must be on storage when it is flushed.
    private sealed class DurableStream(string path)
        : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.None)
    {
        public override void Flush() => Flush(flushToDisk: true);
    }
}
