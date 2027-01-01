// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;

namespace Paneport.Core.Tests.Saves;

// The physical files, recording every call that changes something or tries to delete, running a hook
// before each copy and each rename (with the number of the rename and its final path), failing the
// move of a staging folder when a test says so, as a rename that the system refuses would, and failing
// the delete of a folder with the exception that a test gives for its path, as a folder with a file
// that is in use would. A read fails in the same way.
internal sealed class WatchedPrefixFiles(
    Action<int>? beforeCopy = null,
    int? failMove = null,
    Func<string, Exception?>? failDelete = null,
    Action<int, string>? beforeMove = null,
    Action<string>? beforeCopyOf = null,
    Func<string, Exception?>? failRead = null) : IPrefixFiles
{
    private readonly PhysicalPrefixFiles _inner = new();
    private readonly Lock _lock = new();
    private readonly List<string> _changes = [];
    private readonly List<string> _deletes = [];

    // The paths that the calls changed, or tried to.
    public IReadOnlyList<string> Changes
    {
        get
        {
            lock (_lock)
            {
                return [.. _changes];
            }
        }
    }

    // The paths that a call tried to delete, whether or not the delete worked.
    public IReadOnlyList<string> Deletes
    {
        get
        {
            lock (_lock)
            {
                return [.. _deletes];
            }
        }
    }

    public int Copies { get; private set; }

    // True when a copy itself ended in a cancel, whatever the caller does afterwards.
    public bool CopyWasCancelled { get; private set; }

    // True when a copy that ended in a cancel left a file under its destination.
    public bool CancelledCopyLeftFile { get; private set; }

    public int Moves { get; private set; }

    public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

    public bool FileExists(string path) => _inner.FileExists(path);

    public IReadOnlyList<PrefixEntry> List(string root, bool isDeep = true) => _inner.List(root, isDeep);

    public IReadOnlyList<string> ListFolders(string path) => _inner.ListFolders(path);

    public void CreateDirectory(string path)
    {
        Record(path);
        _inner.CreateDirectory(path);
    }

    public long CopyFile(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        beforeCopy?.Invoke(Copies);
        beforeCopyOf?.Invoke(sourcePath);
        Copies++;
        Record(destinationPath);
        try
        {
            return _inner.CopyFile(sourcePath, destinationPath, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            CopyWasCancelled = true;
            CancelledCopyLeftFile = File.Exists(destinationPath);
            throw;
        }
    }

    public void CloneFile(string sourcePath, string destinationPath)
    {
        Record(destinationPath);
        _inner.CloneFile(sourcePath, destinationPath);
    }

    public void CreateSymbolicLink(string path, string target)
    {
        Record(path);
        _inner.CreateSymbolicLink(path, target);
    }

    public byte[] ReadAllBytes(string path) =>
        failRead?.Invoke(path) is { } failure ? throw failure : _inner.ReadAllBytes(path);

    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        Record(path);
        _inner.WriteAllBytes(path, bytes);
    }

    public void ReplaceFile(string sourcePath, string destinationPath)
    {
        Record(sourcePath);
        Record(destinationPath);
        _inner.ReplaceFile(sourcePath, destinationPath);
    }

    public void MoveDirectory(string sourcePath, string destinationPath)
    {
        Moves++;
        beforeMove?.Invoke(Moves, destinationPath);
        if (Moves == failMove)
        {
            throw new IOException("The folder could not be renamed.");
        }

        Record(sourcePath);
        Record(destinationPath);
        _inner.MoveDirectory(sourcePath, destinationPath);
    }

    public void DeleteFile(string path)
    {
        RecordDelete(path);
        _inner.DeleteFile(path);
    }

    public void DeleteDirectoryTree(string path)
    {
        RecordDelete(path);
        if (failDelete?.Invoke(path) is { } failure)
        {
            throw failure;
        }

        _inner.DeleteDirectoryTree(path);
    }

    public bool DeleteDirectoryIfEmpty(string path)
    {
        RecordDelete(path);
        return _inner.DeleteDirectoryIfEmpty(path);
    }

    private void Record(string path)
    {
        lock (_lock)
        {
            _changes.Add(path);
        }
    }

    private void RecordDelete(string path)
    {
        lock (_lock)
        {
            _changes.Add(path);
            _deletes.Add(path);
        }
    }
}
