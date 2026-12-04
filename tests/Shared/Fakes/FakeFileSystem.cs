// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Storage;

namespace Paneport.Tests.Fakes;

// A file system in memory, with forward-slash paths as the tests build them. A test can make the
// next write fail halfway, after it wrote part of the file, as a crash or a full disk would; can
// hold a write open until it releases it; and can make reads or folder creation fail.
internal sealed class FakeFileSystem : IFileSystem
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private readonly List<string> _writeSteps = [];

    public bool FailNextWrite { get; set; }

    public bool FailReads { get; set; }

    // Makes every replacement, or every deletion, fail.
    public bool FailReplacements { get; set; }

    public bool FailDeletes { get; set; }

    // Called with the path when a synchronous write starts, before it waits for HoldWrites.
    public Action<string>? OnWriteStart { get; set; }

    public HashSet<string> FoldersThatFail { get; } = new(StringComparer.Ordinal);

    public TaskCompletionSource? HoldWrites { get; set; }

    public List<string> Replacements { get; } = [];

    // The start and the end of every write, a failed one too, and every replacement, in their order.
    public IReadOnlyList<string> WriteSteps
    {
        get
        {
            lock (_lock)
            {
                return [.. _writeSteps];
            }
        }
    }

    public IReadOnlyCollection<string> Folders
    {
        get
        {
            lock (_lock)
            {
                return [.. _folders];
            }
        }
    }

    public bool DirectoryExists(string path)
    {
        lock (_lock)
        {
            return _folders.Contains(Normalize(path));
        }
    }

    public void CreateDirectory(string path)
    {
        var normalized = Normalize(path);
        if (FoldersThatFail.Contains(normalized))
        {
            throw new IOException("The test fails this folder.");
        }

        lock (_lock)
        {
            _folders.Add(normalized);
        }
    }

    public bool FileExists(string path)
    {
        lock (_lock)
        {
            return _files.ContainsKey(Normalize(path));
        }
    }

    public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (FailReads)
        {
            throw new IOException("The test fails reads.");
        }

        lock (_lock)
        {
            return _files.TryGetValue(Normalize(path), out var bytes)
                ? Task.FromResult(bytes.ToArray())
                : throw new FileNotFoundException("The test has no such file.");
        }
    }

    public async Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        AddStep($"start {Normalize(path)}");
        try
        {
            await WriteAsync(path, bytes, cancellationToken);
        }
        finally
        {
            AddStep($"end {Normalize(path)}");
        }
    }

    // The synchronous write: the same steps, hold and half-write failure as the asynchronous one.
    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        AddStep($"start {Normalize(path)}");
        try
        {
            OnWriteStart?.Invoke(path);
            HoldWrites?.Task.Wait();
            Store(path, bytes.ToArray());
        }
        finally
        {
            AddStep($"end {Normalize(path)}");
        }
    }

    private void AddStep(string step)
    {
        lock (_lock)
        {
            _writeSteps.Add(step);
        }
    }

    private async Task WriteAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (HoldWrites is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Store(path, bytes.ToArray());
    }

    // Stores a file, or half of it and then fails when the test asked for an interrupted write.
    private void Store(string path, byte[] bytes)
    {
        var normalized = Normalize(path);
        if (FailNextWrite)
        {
            FailNextWrite = false;
            lock (_lock)
            {
                _files[normalized] = bytes[..(bytes.Length / 2)];
            }

            throw new IOException("The test interrupts this write.");
        }

        lock (_lock)
        {
            _files[normalized] = bytes;
        }
    }

    public void ReplaceFile(string sourcePath, string destinationPath)
    {
        if (FailReplacements)
        {
            throw new IOException("The test fails replacements.");
        }

        lock (_lock)
        {
            var source = Normalize(sourcePath);
            var bytes = _files[source];
            _files.Remove(source);
            _files[Normalize(destinationPath)] = bytes;
            Replacements.Add(Normalize(destinationPath));
            _writeSteps.Add($"replace {Normalize(destinationPath)}");
        }
    }

    public void DeleteFile(string path)
    {
        if (FailDeletes)
        {
            throw new IOException("The test fails deletions.");
        }

        lock (_lock)
        {
            _files.Remove(Normalize(path));
        }
    }

    public byte[]? Content(string path)
    {
        lock (_lock)
        {
            return _files.TryGetValue(Normalize(path), out var bytes) ? bytes : null;
        }
    }

    public void SetContent(string path, byte[] bytes)
    {
        lock (_lock)
        {
            _files[Normalize(path)] = bytes;
        }
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
}
