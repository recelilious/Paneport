// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;

namespace Paneport.Core.Files;

// The operations by which the file manager writes; a test wraps them to make one fail.
internal interface IFileOps
{
    // Renames a file or a folder in one step. It fails when something is at the destination.
    void Move(string source, string destination);

    // Copies a file to a path that is free, and flushes it to storage.
    long CopyFile(string source, string destination, CancellationToken cancellationToken);

    void CreateDirectory(string path);
}

internal sealed class PhysicalFileOps : IFileOps
{
    private readonly PhysicalPrefixFiles _files = new();

    public void Move(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.Directory) != 0)
        {
            Directory.Move(source, destination);
        }
        else
        {
            File.Move(source, destination, overwrite: false);
        }
    }

    public long CopyFile(string source, string destination, CancellationToken cancellationToken) =>
        _files.CopyFile(source, destination, cancellationToken);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
}
