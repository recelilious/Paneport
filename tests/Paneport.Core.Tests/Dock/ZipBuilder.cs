// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Paneport.Core.Tests.Dock;

// Makes package zip files in the test, also ones that no well-behaved program would write.
internal sealed class ZipBuilder
{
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
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content, attributes, level) in _entries)
            {
                var entry = archive.CreateEntry(name, level);
                entry.ExternalAttributes = (int)attributes;
                using var output = entry.Open();
                output.Write(content);
            }
        }

        return stream.ToArray();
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
