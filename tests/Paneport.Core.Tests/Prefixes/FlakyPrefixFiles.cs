// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;

namespace Paneport.Core.Tests.Prefixes;

// The physical files, counting each copy and failing after a number of copies, as a copy that the
// system interrupts would, and the same for the clones of the materialized files.
internal sealed class FlakyPrefixFiles(int? failAfterCopies = null, int? failAfterClones = null, string? failReplacing = null) : IPrefixFiles
{
    private readonly PhysicalPrefixFiles _inner = new();

    public int Copies { get; private set; }

    public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

    public bool FileExists(string path) => _inner.FileExists(path);

    public IReadOnlyList<PrefixEntry> List(string root, bool isDeep = true) => _inner.List(root, isDeep);

    public IReadOnlyList<string> ListFolders(string path) => _inner.ListFolders(path);

    public void CreateDirectory(string path) => _inner.CreateDirectory(path);

    public long CopyFile(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        if (Copies >= failAfterCopies)
        {
            throw new IOException("The copy was interrupted.");
        }

        Copies++;
        return _inner.CopyFile(sourcePath, destinationPath, cancellationToken);
    }

    public int Clones { get; private set; }

    public void CloneFile(string sourcePath, string destinationPath)
    {
        if (Clones >= failAfterClones)
        {
            throw new IOException("The clone was interrupted.");
        }

        Clones++;
        _inner.CloneFile(sourcePath, destinationPath);
    }

    public void CreateSymbolicLink(string path, string target) => _inner.CreateSymbolicLink(path, target);

    public byte[] ReadAllBytes(string path) => _inner.ReadAllBytes(path);

    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes) => _inner.WriteAllBytes(path, bytes);

    public void ReplaceFile(string sourcePath, string destinationPath)
    {
        if (Path.GetFileName(destinationPath) == failReplacing)
        {
            throw new IOException("The rename was interrupted.");
        }

        _inner.ReplaceFile(sourcePath, destinationPath);
    }

    public void MoveDirectory(string sourcePath, string destinationPath) => _inner.MoveDirectory(sourcePath, destinationPath);

    public void DeleteFile(string path) => _inner.DeleteFile(path);

    public void DeleteDirectoryTree(string path) => _inner.DeleteDirectoryTree(path);

    public bool DeleteDirectoryIfEmpty(string path) => _inner.DeleteDirectoryIfEmpty(path);
}
