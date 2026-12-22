// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.Core.Tests.Dock;

// Package files in memory. A file that is being written shows in Files only once its stream is
// disposed, as a file on storage would be complete only then.
internal sealed class FakeClientPackageFiles : IClientPackageFiles
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public List<string> Folders { get; } = [];

    public List<string> Created { get; } = [];

    public bool FailMoves { get; set; }

    public void CreateDirectory(string path) => Folders.Add(path);

    public bool FileExists(string path) => Files.ContainsKey(path);

    public Stream OpenRead(string path) => new MemoryStream(Files[path], writable: false);

    public Stream Create(string path)
    {
        Created.Add(path);
        return new Writer(this, path);
    }

    public void Move(string sourcePath, string destinationPath)
    {
        if (FailMoves)
        {
            throw new IOException("The move failed.");
        }

        if (Files.ContainsKey(destinationPath))
        {
            throw new IOException("The destination exists.");
        }

        Files[destinationPath] = Files[sourcePath];
        Files.Remove(sourcePath);
    }

    public void Delete(string path) => Files.Remove(path);

    private sealed class Writer(FakeClientPackageFiles owner, string path) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                owner.Files[path] = ToArray();
            }

            base.Dispose(disposing);
        }
    }
}
