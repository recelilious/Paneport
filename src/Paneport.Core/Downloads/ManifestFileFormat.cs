// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Paneport.Core.Downloads;

// Our own binary format for the manifests that a download and an install keep (section 8). It is
// not Steam's format. All numbers are little-endian:
//
//   "PNMF", version 1 (u32), depot ID (u32), manifest ID (u64), file count (u32)
//   per file: name length (u32), name (UTF-8), flags (u8), size (u64), chunk count (u32)
//   per chunk: ID (20 bytes), checksum (u32), offset (u64), compressed and uncompressed length (u32)
//   SHA-256 of everything before it
//
// A reader never trusts a count: it checks each one against the bytes that are left before it
// allocates anything, so a damaged file cannot ask for a large buffer.
internal static class ManifestFileFormat
{
    private const uint Version = 1;
    private const int HeaderLength = 4 + 4 + 4 + 8 + 4;
    private const int FileFixedLength = 4 + 1 + 8 + 4;
    private const int ChunkLength = ManifestChunk.IdLength + 4 + 8 + 4 + 4;
    private const int HashLength = 32;
    private const byte FlagDirectory = 1;
    private const byte FlagLink = 2;
    private const byte FlagUserConfig = 4;

    private static readonly UTF8Encoding s_strictUtf8 = new(false, throwOnInvalidBytes: true);

    private static ReadOnlySpan<byte> Magic => "PNMF"u8;

    // Writes a manifest. The names are written as UTF-8.
    internal static byte[] Write(DepotManifestData manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var names = new byte[manifest.Files.Count][];
        long size = HeaderLength + HashLength;
        for (var i = 0; i < names.Length; i++)
        {
            var file = manifest.Files[i];
            names[i] = Encoding.UTF8.GetBytes(file.Name);
            size += FileFixedLength + names[i].Length + ((long)file.Chunks.Count * ChunkLength);
        }

        var bytes = new byte[checked((int)size)];
        var span = bytes.AsSpan();
        Magic.CopyTo(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], manifest.DepotId);
        BinaryPrimitives.WriteUInt64LittleEndian(span[12..], manifest.ManifestId);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)names.Length);
        var at = HeaderLength;
        for (var i = 0; i < names.Length; i++)
        {
            var file = manifest.Files[i];
            BinaryPrimitives.WriteUInt32LittleEndian(span[at..], (uint)names[i].Length);
            names[i].CopyTo(span[(at + 4)..]);
            at += 4 + names[i].Length;
            span[at++] = (byte)((file.IsDirectory ? FlagDirectory : 0) | (file.IsLink ? FlagLink : 0) | (file.IsUserConfig ? FlagUserConfig : 0));
            BinaryPrimitives.WriteUInt64LittleEndian(span[at..], file.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(at + 8)..], (uint)file.Chunks.Count);
            at += 12;
            foreach (var chunk in file.Chunks)
            {
                chunk.Id.CopyTo(span[at..]);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(at + 20)..], chunk.Checksum);
                BinaryPrimitives.WriteUInt64LittleEndian(span[(at + 24)..], chunk.Offset);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(at + 32)..], chunk.CompressedLength);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(at + 36)..], chunk.UncompressedLength);
                at += ChunkLength;
            }
        }

        SHA256.HashData(span[..at], span[at..]);
        return bytes;
    }

    // Reads a manifest, or returns null when the bytes are damaged, cut short, of another version
    // or for another depot or manifest than the caller asks for.
    internal static DepotManifestData? Read(ReadOnlySpan<byte> bytes, uint depotId, ulong manifestId)
    {
        if (bytes.Length < HeaderLength + HashLength)
        {
            return null;
        }

        var body = bytes[..^HashLength];
        Span<byte> hash = stackalloc byte[HashLength];
        SHA256.HashData(body, hash);
        if (!CryptographicOperations.FixedTimeEquals(hash, bytes[^HashLength..]))
        {
            return null;
        }

        if (!body[..4].SequenceEqual(Magic)
            || BinaryPrimitives.ReadUInt32LittleEndian(body[4..]) != Version
            || BinaryPrimitives.ReadUInt32LittleEndian(body[8..]) != depotId
            || BinaryPrimitives.ReadUInt64LittleEndian(body[12..]) != manifestId)
        {
            return null;
        }

        var fileCount = BinaryPrimitives.ReadUInt32LittleEndian(body[20..]);
        var rest = body[HeaderLength..];
        if (fileCount > (uint)(rest.Length / FileFixedLength))
        {
            return null;
        }

        var files = new ManifestFile[fileCount];
        for (var i = 0; i < files.Length; i++)
        {
            if (rest.Length < 4)
            {
                return null;
            }

            var nameLength = BinaryPrimitives.ReadUInt32LittleEndian(rest);
            if (nameLength > (uint)(rest.Length - 4))
            {
                return null;
            }

            rest = rest[4..];
            string name;
            try
            {
                name = s_strictUtf8.GetString(rest[..(int)nameLength]);
            }
            catch (ArgumentException)
            {
                return null;
            }

            rest = rest[(int)nameLength..];
            if (rest.Length < FileFixedLength - 4)
            {
                return null;
            }

            var flags = rest[0];
            var size = BinaryPrimitives.ReadUInt64LittleEndian(rest[1..]);
            var chunkCount = BinaryPrimitives.ReadUInt32LittleEndian(rest[9..]);
            rest = rest[(FileFixedLength - 4)..];
            if (flags > (FlagDirectory | FlagLink | FlagUserConfig) || chunkCount > (uint)(rest.Length / ChunkLength))
            {
                return null;
            }

            var chunks = new ManifestChunk[chunkCount];
            for (var j = 0; j < chunks.Length; j++)
            {
                chunks[j] = new ManifestChunk(
                    rest[..ManifestChunk.IdLength].ToArray(),
                    BinaryPrimitives.ReadUInt32LittleEndian(rest[20..]),
                    BinaryPrimitives.ReadUInt64LittleEndian(rest[24..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(rest[32..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(rest[36..]));
                rest = rest[ChunkLength..];
            }

            files[i] = new ManifestFile(name, size, (flags & FlagDirectory) != 0, chunks)
            {
                IsLink = (flags & FlagLink) != 0,
                IsUserConfig = (flags & FlagUserConfig) != 0,
            };
        }

        return rest.IsEmpty ? new DepotManifestData(depotId, manifestId, files) : null;
    }
}
