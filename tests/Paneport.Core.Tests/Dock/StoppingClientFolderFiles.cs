// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.Core.Tests.Dock;

// The physical files, with a record of every step that changes something. After a number of steps the
// app is gone: that step and every later call fails, the cleanup's calls too, so that what stays on
// storage is what an end of the app at that point leaves.
internal sealed class StoppingClientFolderFiles(int? stopAfter = null, Action<int>? onStep = null) : IClientFolderFiles
{
    private readonly PhysicalClientFolderFiles _inner = new();

    // Below this folder nothing is made, for a test of so many files that writing them would take long.
    public string? Discard { get; init; }

    // Each step's operation and full path.
    public List<(string Operation, string Path)> Steps { get; } = [];

    public bool Stopped { get; private set; }

    public ClientFolderKind KindOf(string path)
    {
        ThrowIfStopped();
        return _inner.KindOf(path);
    }

    public IReadOnlyList<ClientFolderEntry> List(string folder)
    {
        ThrowIfStopped();
        return _inner.List(folder);
    }

    public Stream OpenRead(string path)
    {
        ThrowIfStopped();
        return _inner.OpenRead(path);
    }

    public Stream CreateFile(string path)
    {
        if (IsDiscarded(path))
        {
            return Stream.Null;
        }

        Step("create", path);
        return new StoppingStream(this, _inner.CreateFile(path), path);
    }

    public void CreateFolder(string path)
    {
        if (IsDiscarded(path))
        {
            return;
        }

        if (_inner.KindOf(path) != ClientFolderKind.Folder)
        {
            Step("folder", path);
        }

        _inner.CreateFolder(path);
    }

    public void MoveFile(string source, string destination)
    {
        Step("move", destination);
        _inner.MoveFile(source, destination);
    }

    public void DeleteFile(string path)
    {
        if (_inner.KindOf(path) != ClientFolderKind.Missing)
        {
            Step("delete", path);
        }

        _inner.DeleteFile(path);
    }

    public string? LinkTargetOf(string path)
    {
        ThrowIfStopped();
        return _inner.LinkTargetOf(path);
    }

    public void DeleteLink(string path)
    {
        if (_inner.KindOf(path) != ClientFolderKind.Missing)
        {
            Step("link", path);
        }

        _inner.DeleteLink(path);
    }

    public void DeleteFolder(string path)
    {
        Step("empty", path);
        _inner.DeleteFolder(path);
    }

    public void DeleteTree(string folder)
    {
        if (_inner.KindOf(folder) != ClientFolderKind.Missing)
        {
            Step("tree", folder);
        }

        _inner.DeleteTree(folder);
    }

    private bool IsDiscarded(string path) => Discard is not null && path.StartsWith(Discard, StringComparison.Ordinal);

    private void Step(string operation, string path)
    {
        ThrowIfStopped();
        if (Steps.Count >= stopAfter)
        {
            Stopped = true;
            ThrowIfStopped();
        }

        Steps.Add((operation, path));
        onStep?.Invoke(Steps.Count);
    }

    private void ThrowIfStopped()
    {
        if (Stopped)
        {
            throw new IOException("The app is gone.");
        }
    }

    // A write that the end of the app meets leaves half of its bytes.
    private sealed class StoppingStream(StoppingClientFolderFiles owner, Stream inner, string path) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            try
            {
                owner.Step("write", path);
            }
            catch (IOException)
            {
                inner.Write(buffer[..(buffer.Length / 2)]);
                throw;
            }

            inner.Write(buffer);
        }

        // Bringing each small file to storage is slow and shows nothing here, so it is left out; the
        // tests that name the physical files do it.
        public override void Flush() => owner.ThrowIfStopped();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
