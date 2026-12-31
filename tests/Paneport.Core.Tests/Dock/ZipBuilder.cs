// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Paneport.Core.Tests.Dock;

// Makes package zip files in the test, also ones that no well-behaved program would write.
internal sealed class ZipBuilder
{
    private static readonly DateTimeOffset s_written = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly List<(string Name, byte[] Content, uint Attributes, CompressionLevel Level)> _entries = [];

    public ZipBuilder Add(string name, byte[] content, uint attributes = 0, CompressionLevel level = CompressionLevel.Optimal)
    {
        _entries.Add((name, content, attributes, level));
        return this;
    }

    public ZipBuilder Add(string name, string content, uint attributes = 0) => Add(name, Encoding.UTF8.GetBytes(content), attributes);

    // The Unix file type and mode go into the upper half of the external attributes.
    public ZipBuilder AddUnix(string name, string content, uint mode) => Add(name, content, mode << 16);

    public byte[] Build()
    {
        using var stream = new MemoryStream();
        Write(stream);
        return stream.ToArray();
    }

    private void Write(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (name, content, attributes, level) in _entries)
        {
            var entry = archive.CreateEntry(name, level);
            entry.ExternalAttributes = (int)attributes;

            // The zip writer puts the present time into each entry, in steps of two seconds, so the same
            // content built twice would now and then have two hashes.
            entry.LastWriteTime = s_written;
            using var output = entry.Open();
            output.Write(content);
        }
    }

    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }

    // The zip with another uncompressed size in the headers of its one entry.
    public byte[] BuildWithStatedSize(uint size)
    {
        var bytes = Build();
        Patch(bytes, 0x04034b50, 22, size);
        Patch(bytes, 0x02014b50, 24, size);
        return bytes;
    }

    // The zip with another checksum in the headers of its one entry.
    public byte[] BuildWithStatedChecksum(uint checksum)
    {
        var bytes = Build();
        Patch(bytes, 0x04034b50, 14, checksum);
        Patch(bytes, 0x02014b50, 16, checksum);
        return bytes;
    }

    // The zip with another compression method in the headers of its one entry.
    public byte[] BuildWithStatedMethod(ushort method)
    {
        var bytes = Build();
        foreach (var (signature, offset) in new[] { (0x04034b50u, 8), (0x02014b50u, 10) })
        {
            for (var i = 0; i + offset + 2 <= bytes.Length - 4; i++)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i)) == signature)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i + offset), method);
                }
            }
        }

        return bytes;
    }

    // The zip as a program writes it that cannot go back in its output: each entry's size and checksum
    // follow its data, in a data descriptor.
    public byte[] BuildWithDataDescriptors()
    {
        using var stream = new MemoryStream();
        using (var forward = new ForwardOnlyStream(stream))
        {
            Write(forward);
        }

        return stream.ToArray();
    }

    // The zip with the flag of an encrypted entry on every entry.
    public byte[] BuildEncrypted()
    {
        var bytes = Build();
        PatchFlags(bytes, 0x04034b50, 6);
        PatchFlags(bytes, 0x02014b50, 8);
        return bytes;
    }

    // The zip with the large end record of the zip64 form, which holds the numbers in place of the
    // small one.
    public byte[] BuildZip64() => WithZip64End(Build(), _entries.Count);

    // Many copies of the smallest header in a central directory of its own, without any data. The end
    // record states another number when one is given.
    public static byte[] ManyHeaders(int count, int? stated = null)
    {
        var header = new byte[47];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 0x02014b50);
        header[28] = 1;
        header[46] = (byte)'a';
        var bytes = new byte[(count * header.Length) + 22];
        for (var i = 0; i < count; i++)
        {
            header.CopyTo(bytes, i * header.Length);
        }

        var end = bytes.AsSpan(count * header.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(end, 0x06054b50);
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], (uint)(count * header.Length));
        return WithZip64End(bytes, stated ?? count);
    }

    private static byte[] WithZip64End(byte[] zip, int count)
    {
        var end = zip.AsSpan(zip.Length - 22);
        var large = new byte[56 + 20];
        BinaryPrimitives.WriteUInt32LittleEndian(large, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(4), 44);
        BinaryPrimitives.WriteUInt16LittleEndian(large.AsSpan(12), 45);
        BinaryPrimitives.WriteUInt16LittleEndian(large.AsSpan(14), 45);
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(24), (ulong)count);
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(32), (ulong)count);
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(40), BinaryPrimitives.ReadUInt32LittleEndian(end[12..]));
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(48), BinaryPrimitives.ReadUInt32LittleEndian(end[16..]));
        BinaryPrimitives.WriteUInt32LittleEndian(large.AsSpan(56), 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(large.AsSpan(64), (ulong)(zip.Length - 22));
        BinaryPrimitives.WriteUInt32LittleEndian(large.AsSpan(72), 1);
        end[8..20].Fill(0xFF);
        return [.. zip[..^22], .. large, .. zip[^22..]];
    }

    private static void PatchFlags(byte[] zip, uint signature, int offset)
    {
        for (var i = 0; i + offset < zip.Length - 4; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == signature)
            {
                zip[i + offset] |= 1;
            }
        }
    }

    private static void Patch(byte[] zip, uint signature, int offset, uint value)
    {
        for (var i = 0; i + offset + 4 <= zip.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == signature)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(i + offset), value);
            }
        }
    }
}
