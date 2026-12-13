// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S2.3.6: a chunk passes only with the length and the SHA-1 hash of its manifest entry.
public sealed class ChunkVerifierTests
{
    private static readonly byte[] s_content = [.. Enumerable.Range(0, 100).Select(i => (byte)(7 + (i * 31)))];

    [Fact]
    public void AChunkWithItsEntrysLengthAndHashMatches() =>
        Assert.Equal(ChunkCheck.Matches, ChunkVerifier.Check(Entry(), s_content));

    [Fact]
    public void AChunkWithAnotherLengthDoesNotMatch()
    {
        Assert.Equal(ChunkCheck.WrongLength, ChunkVerifier.Check(Entry(), s_content.AsSpan(1)));
        Assert.Equal(ChunkCheck.WrongLength, ChunkVerifier.Check(Entry(), [.. s_content, 0]));
    }

    [Fact]
    public void AChunkWithOneChangedBitDoesNotMatch()
    {
        byte[] changed = [.. s_content];
        changed[50] ^= 0x01;

        Assert.Equal(ChunkCheck.WrongHash, ChunkVerifier.Check(Entry(), changed));
    }

    [Fact]
    public void AChunkIdHasTwentyBytes() =>
        Assert.Throws<ArgumentException>(() => new ManifestChunk(new byte[19], 0, 0, 1, 1));

    [SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "A manifest names each chunk by the SHA-1 hash of its content; the test makes such an ID.")]
    private static ManifestChunk Entry() =>
        new(SHA1.HashData(s_content), checksum: 0, offset: 0, compressedLength: 50, uncompressedLength: (uint)s_content.Length);
}
