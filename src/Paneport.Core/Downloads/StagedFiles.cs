// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using Microsoft.Win32.SafeHandles;

namespace Paneport.Core.Downloads;

// The files under assembly in a download's folder, with the journal that says which chunks are in
// them (section 8). A chunk is written to every place it belongs to and then journalled, so the
// journal never claims a chunk that was not written; but a journal can reach storage before the
// bytes do, so VerifyAsync reads everything back before anything moves to the library.
internal sealed class StagedFiles : IDisposable
{
    private readonly string _root;
    private readonly InstallPlan _plan;
    private readonly ChunkJournal _journal;
    private readonly bool[] _written;
    private readonly Lock _lock = new();
    private long _writtenBytes;

    internal StagedFiles(string filesPath, InstallPlan plan, ChunkJournal journal)
    {
        ArgumentException.ThrowIfNullOrEmpty(filesPath);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(journal);
        _root = filesPath;
        _plan = plan;
        _journal = journal;
        _written = new bool[plan.Chunks.Count];
        foreach (var index in journal.WrittenIndexes())
        {
            _written[index] = true;
            _writtenBytes += plan.Chunks[index].BytesWritten;
        }

        Directory.CreateDirectory(filesPath);
        foreach (var folder in plan.Folders)
        {
            Directory.CreateDirectory(InstallPath.Combine(filesPath, folder));
        }

        foreach (var file in plan.Files)
        {
            var path = InstallPath.Combine(filesPath, file.Path);
            if (!File.Exists(path))
            {
                new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite, 1).Dispose();
            }
        }
    }

    // The sum of the lengths of the written chunks, once for each place they belong to.
    internal long WrittenBytes
    {
        get
        {
            lock (_lock)
            {
                return _writtenBytes;
            }
        }
    }

    internal bool IsWritten(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _written.Length);
        lock (_lock)
        {
            return _written[index];
        }
    }

    // The indexes of the chunks that are not written yet, in ascending order.
    internal IReadOnlyList<int> MissingChunks()
    {
        lock (_lock)
        {
            var missing = new List<int>();
            for (var i = 0; i < _written.Length; i++)
            {
                if (!_written[i])
                {
                    missing.Add(i);
                }
            }

            return missing;
        }
    }

    // Writes a verified chunk to each of its places and then journals it. It may be called from
    // several threads; each call opens and closes the files that it needs.
    internal void WriteChunk(int index, ReadOnlySpan<byte> content)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _written.Length);
        var chunk = _plan.Chunks[index];
        if (content.Length != chunk.Length)
        {
            throw new ArgumentException("The content is not as long as the chunk.", nameof(content));
        }

        foreach (var place in chunk.Places)
        {
            var path = InstallPath.Combine(_root, _plan.Files[place.FileIndex].Path);
            using var handle = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite, FileOptions.None);
            RandomAccess.Write(handle, content, place.Offset);
        }

        _journal.Append(index);
        lock (_lock)
        {
            if (!_written[index])
            {
                _written[index] = true;
                _writtenBytes += chunk.BytesWritten;
            }
        }
    }

    // Reads every file back and checks each written chunk against its manifest entry. A wrong chunk
    // is taken out of the journal, a missing file is created again and counts as all its chunks
    // wrong, and a file longer than its size is cut. It is sequential, uses one buffer and may not
    // run together with WriteChunk. Returns the number of chunks that were taken out. The progress
    // is the number of bytes read so far.
    internal async Task<int> VerifyAsync(IProgress<long>? progress, CancellationToken cancellationToken)
    {
        var wrong = new bool[_written.Length];
        var wrongList = new List<int>();
        var maxLength = 0;
        foreach (var chunk in _plan.Chunks)
        {
            maxLength = Math.Max(maxLength, chunk.Length);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(Math.Max(maxLength, 1));
        long done = 0;
        try
        {
            foreach (var file in _plan.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = InstallPath.Combine(_root, file.Path);
                if (!File.Exists(path))
                {
                    new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite, 1).Dispose();
                    MarkWrongPiecesOf(file, wrong, wrongList);
                    continue;
                }

                var handle = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.Asynchronous);
                using (handle)
                {
                    var length = RandomAccess.GetLength(handle);
                    foreach (var piece in file.Pieces)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!IsWritten(piece.ChunkIndex) || wrong[piece.ChunkIndex])
                        {
                            continue;
                        }

                        var good = piece.Offset + piece.Length <= length
                            && await ReadFullAsync(handle, buffer.AsMemory(0, piece.Length), piece.Offset, cancellationToken).ConfigureAwait(false)
                            && ChunkVerifier.Check(_plan.Chunks[piece.ChunkIndex].Chunk, buffer.AsSpan(0, piece.Length)) == ChunkCheck.Matches;
                        if (!good)
                        {
                            wrong[piece.ChunkIndex] = true;
                            wrongList.Add(piece.ChunkIndex);
                        }

                        done += piece.Length;
                        progress?.Report(done);
                    }

                    if (length > file.Size)
                    {
                        RandomAccess.SetLength(handle, file.Size);
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            ForgetWrong(wrongList);
        }

        return wrongList.Count;
    }

    // Asks the system to write every file of the plan and the journal to storage, once before the
    // commit, so that the read-back is not all that the commit stands on after a power loss. The
    // entries of the folders are not covered; a folder that is lost comes back with the next file
    // that is written (section 8). A file that is missing is left to the read-back, which creates it
    // again. A cancel ends it between two files; the next run flushes them all. flushed is called
    // after each file, because a large title takes long here. The flush is a parameter so that a test
    // can count it.
    internal void FlushToDisk(CancellationToken cancellationToken, Action<SafeFileHandle>? flush = null, Action? flushed = null)
    {
        flush ??= static handle => RandomAccess.FlushToDisk(handle);
        foreach (var file in _plan.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = InstallPath.Combine(_root, file.Path);
            if (!File.Exists(path))
            {
                continue;
            }

            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, FileOptions.None);
            flush(handle);
            flushed?.Invoke();
        }

        _journal.Flush(flush);
    }

    public void Dispose() => _journal.Dispose();

    private void MarkWrongPiecesOf(PlannedFile file, bool[] wrong, List<int> wrongList)
    {
        foreach (var piece in file.Pieces)
        {
            if (IsWritten(piece.ChunkIndex) && !wrong[piece.ChunkIndex])
            {
                wrong[piece.ChunkIndex] = true;
                wrongList.Add(piece.ChunkIndex);
            }
        }
    }

    private void ForgetWrong(List<int> wrongList)
    {
        if (wrongList.Count == 0)
        {
            return;
        }

        _journal.Remove(wrongList);
        lock (_lock)
        {
            foreach (var index in wrongList)
            {
                if (_written[index])
                {
                    _written[index] = false;
                    _writtenBytes -= _plan.Chunks[index].BytesWritten;
                }
            }
        }
    }

    private static async Task<bool> ReadFullAsync(SafeFileHandle handle, Memory<byte> target, long offset, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < target.Length)
        {
            var count = await RandomAccess.ReadAsync(handle, target[read..], offset + read, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return false;
            }

            read += count;
        }

        return true;
    }
}
