// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

namespace Paneport.Core.Downloads;

// The file that only grows: which chunks of a plan are written (section 8). A header with the
// plan's fingerprint is followed by one record of eight bytes per chunk, its index and a check
// value that depends on the index and the fingerprint. A record is appended after the chunk's bytes
// are in their files, so a stop between the two costs one chunk. A torn or wrong record ends the
// reading and the rest is cut off. Duplicate records are harmless.
internal sealed class ChunkJournal : IDisposable
{
    private const int HeaderLength = 4 + 4 + 32;
    private const int RecordLength = 8;
    private const uint Version = 1;

    private readonly string _path;
    private readonly byte[] _fingerprint;
    private readonly uint[] _words = new uint[4];
    private readonly bool[] _present;
    private readonly Lock _lock = new();
    private SafeFileHandle _handle = new();
    private long _length;
    private int _count;

    private ChunkJournal(string path, InstallPlan plan)
    {
        _path = path;
        _fingerprint = plan.Fingerprint.ToArray();
        for (var i = 0; i < _words.Length; i++)
        {
            _words[i] = BinaryPrimitives.ReadUInt32LittleEndian(_fingerprint.AsSpan(i * 4));
        }

        _present = new bool[plan.Chunks.Count];
    }

    private static ReadOnlySpan<byte> Magic => "PNCJ"u8;

    // True when the file was there but belonged to another plan or could not be read as a journal,
    // so that it was started over. The caller's files are then not to be trusted.
    internal bool Restarted { get; private set; }

    // The number of distinct chunks that the journal holds.
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    // Opens the journal of a plan, creating it when it is missing. When an existing file belongs
    // to another plan, it is deleted, onRestart runs (the caller deletes the files that it
    // assembled), and a new journal starts. A torn tail is cut off.
    internal static ChunkJournal Open(string path, InstallPlan plan, Action? onRestart = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(plan);
        var journal = new ChunkJournal(path, plan);
        try
        {
            journal.Load(onRestart);
        }
        catch
        {
            journal.Dispose();
            throw;
        }

        return journal;
    }

    // The chunks that the journal at a path holds for a plan, without creating or changing
    // anything: none when the file is missing, belongs to another plan or cannot be read.
    internal static int[] Peek(string path, InstallPlan plan)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(plan);
        using var journal = new ChunkJournal(path, plan);
        if (!File.Exists(path))
        {
            return [];
        }

        var data = File.ReadAllBytes(path);
        if (!journal.HeaderIsMine(data))
        {
            return [];
        }

        journal.ReadRecords(data);
        return journal.WrittenIndexes();
    }

    // The indexes of the written chunks, in ascending order.
    internal int[] WrittenIndexes()
    {
        lock (_lock)
        {
            var result = new int[_count];
            var at = 0;
            for (var i = 0; i < _present.Length; i++)
            {
                if (_present[i])
                {
                    result[at++] = i;
                }
            }

            return result;
        }
    }

    internal bool Contains(int index)
    {
        lock (_lock)
        {
            return (uint)index < (uint)_present.Length && _present[index];
        }
    }

    // Appends a record in one write, from any number of threads.
    internal void Append(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _present.Length);
        lock (_lock)
        {
            if (_present[index])
            {
                return;
            }

            Span<byte> record = stackalloc byte[RecordLength];
            WriteRecord(record, index);
            RandomAccess.Write(_handle, record, _length);
            _length += RecordLength;
            _present[index] = true;
            _count++;
        }
    }

    // Takes chunks out of the journal by writing the journal again through a temporary file.
    internal void Remove(IReadOnlyCollection<int> indexes)
    {
        ArgumentNullException.ThrowIfNull(indexes);
        lock (_lock)
        {
            var keep = (bool[])_present.Clone();
            var kept = _count;
            foreach (var index in indexes)
            {
                if ((uint)index < (uint)keep.Length && keep[index])
                {
                    keep[index] = false;
                    kept--;
                }
            }

            if (kept == _count)
            {
                return;
            }

            var bytes = new byte[HeaderLength + (kept * RecordLength)];
            WriteHeader(bytes);
            var at = HeaderLength;
            for (var i = 0; i < keep.Length; i++)
            {
                if (keep[i])
                {
                    WriteRecord(bytes.AsSpan(at), i);
                    at += RecordLength;
                }
            }

            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            _handle.Dispose();
            try
            {
                File.Move(temporary, _path, overwrite: true);
                Array.Copy(keep, _present, keep.Length);
                _count = kept;
                _length = bytes.Length;
            }
            finally
            {
                _handle = OpenHandle(FileMode.Open);
            }
        }
    }

    // Asks the system to write the journal to storage.
    internal void Flush(Action<SafeFileHandle> flush)
    {
        ArgumentNullException.ThrowIfNull(flush);
        lock (_lock)
        {
            flush(_handle);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _handle.Dispose();
        }
    }

    private void Load(Action? onRestart)
    {
        if (!File.Exists(_path))
        {
            Create();
            return;
        }

        var data = File.ReadAllBytes(_path);
        if (!HeaderIsMine(data))
        {
            File.Delete(_path);
            Restarted = true;
            onRestart?.Invoke();
            Create();
            return;
        }

        var end = ReadRecords(data);

        _handle = OpenHandle(FileMode.Open);
        if (data.Length != end)
        {
            RandomAccess.SetLength(_handle, end);
        }

        _length = end;
    }

    // Reads the valid records after the header and returns where they end.
    private int ReadRecords(byte[] data)
    {
        var end = HeaderLength;
        while (end + RecordLength <= data.Length)
        {
            var index = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(end));
            var check = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(end + 4));
            if (index >= (uint)_present.Length || check != CheckOf(index))
            {
                break;
            }

            if (!_present[index])
            {
                _present[index] = true;
                _count++;
            }

            end += RecordLength;
        }

        return end;
    }

    private void Create()
    {
        _handle = OpenHandle(FileMode.Create);
        var header = new byte[HeaderLength];
        WriteHeader(header);
        RandomAccess.Write(_handle, header, 0);
        _length = HeaderLength;
    }

    private SafeFileHandle OpenHandle(FileMode mode) =>
        File.OpenHandle(_path, mode, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.None);

    private bool HeaderIsMine(byte[] data) =>
        data.Length >= HeaderLength
        && data.AsSpan(0, 4).SequenceEqual(Magic)
        && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) == Version
        && data.AsSpan(8, 32).SequenceEqual(_fingerprint);

    private void WriteHeader(Span<byte> target)
    {
        Magic.CopyTo(target);
        BinaryPrimitives.WriteUInt32LittleEndian(target[4..], Version);
        _fingerprint.CopyTo(target[8..]);
    }

    private void WriteRecord(Span<byte> target, int index)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(target, (uint)index);
        BinaryPrimitives.WriteUInt32LittleEndian(target[4..], CheckOf((uint)index));
    }

    // A mix that is one-to-one in the index for a given fingerprint, so that a changed byte in
    // either half of a record can never pass.
    private uint CheckOf(uint index)
    {
        var h = index ^ _words[0];
        h *= 0x9E3779B1;
        h ^= h >> 15;
        h ^= _words[1];
        h *= 0x85EBCA6B;
        h ^= h >> 13;
        h ^= _words[2];
        h *= 0xC2B2AE35;
        h ^= h >> 16;
        return h ^ _words[3];
    }
}
