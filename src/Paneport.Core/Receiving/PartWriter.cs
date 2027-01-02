// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

// Writes the bytes of one part where they belong in the line of all files. A file stays open until its last byte
// or the end of the part.
internal sealed class PartWriter(TransferFolder folder, TransferPositions positions, long at) : IDisposable
{
    // A file of this size or more is on storage before its last byte counts.
    private const long FlushFrom = 256L * 1024 * 1024;

    private FileStream? _file;
    private int _index = positions.FileAt(at);
    private long _at = at;

    // Each file counts what of it was written whole, so that after a failure only the rest is sent again.
    internal void Write(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            var list = positions.List;
            while (_at >= positions.StartOf(_index) + list.Files[_index].Size)
            {
                _index++;
            }

            var size = list.Files[_index].Size;
            var offset = _at - positions.StartOf(_index);
            _file ??= folder.Open(list.PathInNew(list.Files[_index]), offset, size);
            var count = (int)Math.Min(bytes.Length, size - offset);
            _file.Write(bytes[..count]);
            var end = offset + count;
            if (end == size)
            {
                if (size >= FlushFrom)
                {
                    _file.Flush(flushToDisk: true);
                }

                Dispose();
            }

            positions.Wrote(_index, end);
            _at += count;
            bytes = bytes[count..];
        }
    }

    public void Dispose()
    {
        var file = _file;
        _file = null;
        file?.Dispose();
    }
}
