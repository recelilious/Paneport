// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Paneport.Core.Downloads;

/// <summary>
/// Checks a chunk's content against its manifest entry before anything uses it (C-0007 section 4,
/// <c>docs/design/steam-service.md</c> section 7).
/// </summary>
public static class ChunkVerifier
{
    /// <summary>Compares the content's length and its SHA-1 hash with the entry.</summary>
    /// <param name="entry">The manifest entry.</param>
    /// <param name="content">The content after decryption and decompression.</param>
    /// <returns>How the content compares.</returns>
    [SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "Steam's manifests name each chunk by the SHA-1 hash of its content, so the check must compute SHA-1; it protects no secret.")]
    public static ChunkCheck Check(ManifestChunk entry, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if ((ulong)content.Length != entry.UncompressedLength)
        {
            return ChunkCheck.WrongLength;
        }

        Span<byte> hash = stackalloc byte[ManifestChunk.IdLength];
        SHA1.HashData(content, hash);
        return CryptographicOperations.FixedTimeEquals(hash, entry.Id) ? ChunkCheck.Matches : ChunkCheck.WrongHash;
    }
}
