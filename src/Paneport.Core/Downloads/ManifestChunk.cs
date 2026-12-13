// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// A chunk's entry in a manifest: its ID, which is the SHA-1 hash of its content after decryption
/// and decompression (<c>docs/design/steam-service.md</c> section 7), its Adler-32 checksum, where
/// it sits in its file and its two lengths.
/// </summary>
public sealed class ManifestChunk
{
    /// <summary>The number of bytes of a chunk's ID.</summary>
    public const int IdLength = 20;

    /// <summary>Creates an entry.</summary>
    /// <param name="id">The SHA-1 hash of the chunk's content.</param>
    /// <param name="checksum">The content's Adler-32 checksum.</param>
    /// <param name="offset">Where the chunk starts in its file.</param>
    /// <param name="compressedLength">The length as the servers send it.</param>
    /// <param name="uncompressedLength">The length of the content.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> has another length.</exception>
    public ManifestChunk(byte[] id, uint checksum, ulong offset, uint compressedLength, uint uncompressedLength)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Length != IdLength)
        {
            throw new ArgumentException($"A chunk ID has {IdLength} bytes.", nameof(id));
        }

        Id = id;
        Checksum = checksum;
        Offset = offset;
        CompressedLength = compressedLength;
        UncompressedLength = uncompressedLength;
    }

    /// <summary>Gets the SHA-1 hash of the chunk's content.</summary>
    public byte[] Id { get; }

    /// <summary>Gets the content's Adler-32 checksum.</summary>
    public uint Checksum { get; }

    /// <summary>Gets where the chunk starts in its file.</summary>
    public ulong Offset { get; }

    /// <summary>Gets the length as the servers send it.</summary>
    public uint CompressedLength { get; }

    /// <summary>Gets the length of the content.</summary>
    public uint UncompressedLength { get; }

    /// <summary>Gets the ID in lowercase hexadecimal.</summary>
    public string IdText => Convert.ToHexStringLower(Id);
}
