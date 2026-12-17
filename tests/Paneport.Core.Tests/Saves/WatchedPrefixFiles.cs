// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;

namespace Paneport.Core.Tests.Saves;

// The physical files, recording every call that changes something, running a hook before each copy
// and failing the move of a staging folder when a test says so, as a rename that the system refuses
// would.
internal sealed class WatchedPrefixFiles(Action<int>? beforeCopy = null, int? failMove = null) : IPrefixFiles
{
    private readonly PhysicalPrefixFiles _inner = new();
    private readonly Lock _lock = new();
    private readonly List<string> _changes = [];

    // The paths that the calls changed.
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

    public int Copies { get; private set; }

    public int Moves { get; private set; }

    public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

    public bool FileExists(string path) => _inner.FileExists(path);

    public IReadOnlyList<PrefixEntry> List(string root) => _inner.List(root);

    public IReadOnlyList<string> ListFolders(string path) => _inner.ListFolders(path);

    public void CreateDirectory(string path)
    {
        Record(path);
        _inner.CreateDirectory(path);
    }

    public void CopyFile(string sourcePath, string destinationPath)
    {
        beforeCopy?.Invoke(Copies);
        Copies++;
        Record(destinationPath);
        _inner.CopyFile(sourcePath, destinationPath);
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

    public byte[] ReadAllBytes(string path) => _inner.ReadAllBytes(path);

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
        Record(path);
        _inner.DeleteFile(path);
    }

    public void DeleteDirectoryTree(string path)
    {
        Record(path);
        _inner.DeleteDirectoryTree(path);
    }

    public bool DeleteDirectoryIfEmpty(string path)
    {
        Record(path);
        return _inner.DeleteDirectoryIfEmpty(path);
    }

    private void Record(string path)
    {
        lock (_lock)
        {
            _changes.Add(path);
        }
    }
}
