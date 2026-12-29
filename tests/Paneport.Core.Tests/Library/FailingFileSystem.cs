// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Storage;

namespace Paneport.Core.Tests.Library;

// The physical file system, except that a test can look at each read, write and delete before it
// happens and make it fail, as a locked or read-only file does. Not a test itself.
internal sealed class FailingFileSystem : IFileSystem
{
    private readonly PhysicalFileSystem _inner = new();

    // Called with the path before each delete; it may throw.
    public Action<string>? BeforeDelete { get; set; }

    // Called with the path before each write; it may throw.
    public Action<string>? BeforeWrite { get; set; }

    // Called with the path before each read of a whole file; it may throw.
    public Action<string>? BeforeRead { get; set; }

    public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

    public void CreateDirectory(string path) => _inner.CreateDirectory(path);

    public bool FileExists(string path) => _inner.FileExists(path);

    public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken)
    {
        BeforeRead?.Invoke(path);
        return await _inner.ReadAllBytesAsync(path, cancellationToken);
    }

    public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        BeforeWrite?.Invoke(path);
        return _inner.WriteAllBytesAsync(path, bytes, cancellationToken);
    }

    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        BeforeWrite?.Invoke(path);
        _inner.WriteAllBytes(path, bytes);
    }

    public void ReplaceFile(string sourcePath, string destinationPath) => _inner.ReplaceFile(sourcePath, destinationPath);

    public void DeleteFile(string path)
    {
        BeforeDelete?.Invoke(path);
        _inner.DeleteFile(path);
    }
}
