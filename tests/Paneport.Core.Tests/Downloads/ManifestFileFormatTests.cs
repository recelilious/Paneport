// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2: our own manifest format (section 8) reads back what it wrote and returns null for anything
// else, without throwing and without allocating from a count that the bytes cannot hold.
public sealed class ManifestFileFormatTests
{
    private const uint Depot = SyntheticDepot.DefaultDepotId;

    [Fact]
    public void AManifestReadsBackAsItWasWritten()
    {
        var depot = Small();
        var original = depot.Manifest();

        var read = ManifestFileFormat.Read(ManifestFileFormat.Write(original), Depot, 7);

        Assert.NotNull(read);
        Assert.Equal(original.DepotId, read.DepotId);
        Assert.Equal(original.ManifestId, read.ManifestId);
        Assert.Equal(original.Files.Count, read.Files.Count);
        for (var i = 0; i < original.Files.Count; i++)
        {
            var a = original.Files[i];
            var b = read.Files[i];
            Assert.Equal(a.Name, b.Name);
            Assert.Equal(a.Size, b.Size);
            Assert.Equal(a.IsDirectory, b.IsDirectory);
            Assert.Equal(a.IsLink, b.IsLink);
            Assert.Equal(a.IsUserConfig, b.IsUserConfig);
            Assert.Equal(a.Chunks.Count, b.Chunks.Count);
            for (var j = 0; j < a.Chunks.Count; j++)
            {
                Assert.Equal(a.Chunks[j].Id, b.Chunks[j].Id);
                Assert.Equal(a.Chunks[j].Checksum, b.Chunks[j].Checksum);
                Assert.Equal(a.Chunks[j].Offset, b.Chunks[j].Offset);
                Assert.Equal(a.Chunks[j].CompressedLength, b.Chunks[j].CompressedLength);
                Assert.Equal(a.Chunks[j].UncompressedLength, b.Chunks[j].UncompressedLength);
            }
        }
    }

    [Fact]
    public void AnEmptyManifestReadsBack()
    {
        var bytes = ManifestFileFormat.Write(new DepotManifestData(Depot, 7, []));

        var read = ManifestFileFormat.Read(bytes, Depot, 7);

        Assert.NotNull(read);
        Assert.Empty(read.Files);
    }

    [Fact]
    public void ANonAsciiNameSurvives()
    {
        var name = "Data\\" + (char)0xE9 + (char)0x4E2D + (char)0xD83D + (char)0xDE00 + ".bin";
        var bytes = ManifestFileFormat.Write(new SyntheticDepot(Depot, 7).AddFile(name, 10).Manifest());

        Assert.Equal(name, ManifestFileFormat.Read(bytes, Depot, 7)!.Files[0].Name);
    }

    [Fact]
    public void AManifestForAnotherDepotOrManifestIsNull()
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());

        Assert.Null(ManifestFileFormat.Read(bytes, Depot + 1, 7));
        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 8));
    }

    [Fact]
    public void EveryTruncationIsNull()
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());

        for (var length = 0; length < bytes.Length; length++)
        {
            Assert.Null(ManifestFileFormat.Read(bytes.AsSpan(0, length), Depot, 7));
        }
    }

    [Fact]
    public void EveryChangedByteIsNull()
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());

        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = (byte[])bytes.Clone();
            changed[i] ^= 0x40;
            Assert.Null(ManifestFileFormat.Read(changed, Depot, 7));
        }
    }

    [Fact]
    public void ExtraBytesAfterTheEndAreNull()
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());

        Assert.Null(ManifestFileFormat.Read([.. bytes, 0], Depot, 7));
    }

    [Fact]
    public void AnotherVersionIsNullEvenWithAValidHash()
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 2);
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Theory]
    [InlineData(20, uint.MaxValue)]
    [InlineData(20, 1_000_000u)]
    public void ACountThatTheBytesCannotHoldIsNullWithAValidHash(int at, uint count)
    {
        var bytes = ManifestFileFormat.Write(Small().Manifest());
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), count);
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Fact]
    public void AChunkCountThatTheBytesCannotHoldIsNullWithAValidHash()
    {
        var bytes = ManifestFileFormat.Write(new SyntheticDepot(Depot, 7).AddFile("a", 10).Manifest());

        // 24 bytes of header, 4 of name length, 1 of name, 1 of flags and 8 of size, then the count.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24 + 4 + 1 + 1 + 8), uint.MaxValue);
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Fact]
    public void ANameLengthPastTheEndIsNullWithAValidHash()
    {
        var bytes = ManifestFileFormat.Write(new SyntheticDepot(Depot, 7).AddFile("a", 10).Manifest());
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), uint.MaxValue);
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Fact]
    public void ANameThatIsNotUtf8IsNullWithAValidHash()
    {
        var bytes = ManifestFileFormat.Write(new SyntheticDepot(Depot, 7).AddFile("a", 10).Manifest());
        bytes[28] = 0xFF;
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Fact]
    public void AnUnknownFlagIsNullWithAValidHash()
    {
        var bytes = ManifestFileFormat.Write(new SyntheticDepot(Depot, 7).AddFile("a", 10).Manifest());
        bytes[24 + 4 + 1] = 0x80;
        Rehash(bytes);

        Assert.Null(ManifestFileFormat.Read(bytes, Depot, 7));
    }

    [Fact]
    public void AFileWithManyEntriesReadsBack()
    {
        var depot = new SyntheticDepot(Depot, 7);
        for (var i = 0; i < 2000; i++)
        {
            depot.AddFile("dir" + (i % 20) + "\\file" + i + ".bin", 30 + (i % 7), seed: i, chunkSize: 10);
        }

        var read = ManifestFileFormat.Read(ManifestFileFormat.Write(depot.Manifest()), Depot, 7);

        Assert.NotNull(read);
        Assert.Equal(2000, read.Files.Count);
        Assert.Equal(depot.Manifest().Files.Sum(static f => f.Chunks.Count), read.Files.Sum(static f => f.Chunks.Count));
    }

    private static SyntheticDepot Small() =>
        new SyntheticDepot(Depot, 7)
            .AddFolder("Data\\Empty")
            .AddFile("Data\\a.bin", 100, seed: 1, chunkSize: 40)
            .AddFile("config.ini", 20, seed: 2, userConfig: true)
            .AddFile("empty.dat", 0)
            .AddLink("Data\\link");

    private static void Rehash(byte[] bytes) =>
        SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32), bytes.AsSpan(bytes.Length - 32));
}
