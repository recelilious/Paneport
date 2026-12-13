// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3: the plan of an install: files, folders, distinct chunks and the refusals of sections 8 and 9.
public sealed class InstallPlanTests
{
    [Fact]
    public void AFileIsCutIntoItsChunksInTheOrderOfTheirOffsets()
    {
        var depot = new SyntheticDepot().AddFile("Data\\a.bin", 2500, chunkSize: 1000);

        var plan = PlanOf(depot);

        var file = Assert.Single(plan.Files);
        Assert.Equal("Data/a.bin", file.Path);
        Assert.Equal(2500, file.Size);
        Assert.Equal([1000, 1000, 500], file.Pieces.Select(static p => p.Length));
        Assert.Equal([0L, 1000, 2000], file.Pieces.Select(static p => p.Offset));
        Assert.Equal(3, plan.Chunks.Count);
        Assert.Equal(2500, plan.TotalBytes);
        Assert.Equal(["Data"], plan.Folders);
        Assert.Equal(plan.Chunks.Select(static c => c.Index), [0, 1, 2]);
        Assert.All(plan.Chunks, chunk => Assert.Equal([new ChunkPlace(0, (long)chunk.Chunk.Offset)], chunk.Places));
        Assert.Equal(PlanDeletionsOf(plan), (0, 0));
    }

    [Fact]
    public void ChunksOutOfOrderInTheManifestAreSortedByOffset()
    {
        var a = SyntheticDepot.Bytes(10, 1);
        var b = SyntheticDepot.Bytes(10, 2);
        var c = SyntheticDepot.Bytes(5, 3);
        var chunks = new[]
        {
            SyntheticDepot.MakeChunk(c, 20),
            SyntheticDepot.MakeChunk(a, 0),
            SyntheticDepot.MakeChunk(b, 10),
        };

        var plan = PlanOfRaw(RawFile("f.bin", 25, chunks));

        Assert.Equal([0L, 10, 20], plan.Files[0].Pieces.Select(static p => p.Offset));
        Assert.Equal([0, 1, 2], plan.Files[0].Pieces.Select(static p => p.ChunkIndex));
    }

    [Fact]
    public void FoldersIncludeEmptyOnesAndTheParentsOfFiles()
    {
        var depot = new SyntheticDepot()
            .AddFolder("Empty\\Deeper")
            .AddFile("A\\B\\c.bin", 10);

        var plan = PlanOf(depot);

        Assert.Equal(["Empty", "Empty/Deeper", "A", "A/B"], plan.Folders);
    }

    [Fact]
    public void AFileOfSizeZeroHasNoChunks()
    {
        var plan = PlanOf(new SyntheticDepot().AddFile("empty.dat", 0));

        Assert.Empty(plan.Files[0].Pieces);
        Assert.Empty(plan.Chunks);
    }

    [Fact]
    public void LinksAreSkippedAndCountedButTheirPathsAreChecked()
    {
        var plan = PlanOf(new SyntheticDepot().AddLink("a\\link").AddLink("b").AddFile("c.bin", 5));

        Assert.Equal(2, plan.SkippedLinks);
        Assert.Single(plan.Files);
        Assert.Empty(plan.Folders);

        var bad = new SyntheticDepot().AddLink("..\\outside");
        Assert.Equal(DownloadRefusal.UnsafePath, Assert.Throws<DownloadRefusedException>(() => PlanOf(bad)).Reason);
    }

    [Theory]
    [InlineData("..\\x")]
    [InlineData("a\\..\\b")]
    [InlineData("C:\\x")]
    [InlineData("\\\\" + "server\\share")]
    [InlineData("/etc/x")]
    [InlineData("trailing.")]
    [InlineData("a\\nul.txt")]
    [InlineData("")]
    public void APathAttackRefusesTheWholeDownload(string name)
    {
        var depot = new SyntheticDepot().AddFile("fine.bin", 5).AddFile(name, 5);

        var exception = Assert.Throws<DownloadRefusedException>(() => PlanOf(depot));

        Assert.Equal(DownloadRefusal.UnsafePath, exception.Reason);
        Assert.DoesNotContain("fine", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(name.Length == 0 ? "\0" : name, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderEntryWithAnUnsafePathIsRefused()
    {
        var depot = new SyntheticDepot().AddFolder("a\\..\\b");

        Assert.Throws<DownloadRefusedException>(() => PlanOf(depot));
    }

    [Fact]
    public void TheFirstSpellingOfAFolderIsUsedForAllFilesOfADepot()
    {
        var depot = new SyntheticDepot()
            .AddFile("Data\\a.bin", 5, seed: 1)
            .AddFile("data\\b.bin", 5, seed: 2)
            .AddFile("DATA\\Sub\\c.bin", 5, seed: 3)
            .AddFile("data\\sub\\d.bin", 5, seed: 4);

        var plan = PlanOf(depot);

        Assert.Equal(["Data", "Data/Sub"], plan.Folders);
        Assert.Equal(["Data/a.bin", "Data/b.bin", "Data/Sub/c.bin", "Data/Sub/d.bin"], plan.Files.Select(static f => f.Path));
    }

    [Fact]
    public void TwoPathsThatDifferOnlyInCaseAreOneFileAndTheLastEntryWins()
    {
        var depot = new SyntheticDepot()
            .AddFile("Readme.TXT", 5, seed: 1)
            .AddFile("readme.txt", 8, seed: 2);

        var plan = PlanOf(depot);

        var file = Assert.Single(plan.Files);
        Assert.Equal("Readme.TXT", file.Path);
        Assert.Equal(8, file.Size);
        Assert.Equal(8, plan.TotalBytes);
        Assert.Equal(depot.ContentOf("readme.txt"), ContentOf(plan.Chunks[0], depot));
    }

    [Fact]
    public void ALaterDepotReplacesTheFileOfAnEarlierOneAndKeepsItsSpelling()
    {
        var first = new SyntheticDepot(4_100_000_101).AddFile("Bin\\Game.EXE", 50, seed: 1).AddFile("Bin\\keep.bin", 9, seed: 5);
        var second = new SyntheticDepot(4_100_000_102).AddFile("bin\\game.exe", 70, seed: 2).AddFile("BIN\\new.bin", 3, seed: 6);

        var plan = PlanOf(first, second);

        Assert.Equal(["Bin/Game.EXE", "Bin/keep.bin", "Bin/new.bin"], plan.Files.Select(static f => f.Path));
        Assert.Equal(["Bin"], plan.Folders);
        Assert.Equal(70, plan.Files[0].Size);
        var gameChunks = plan.Files[0].Pieces.Select(p => plan.Chunks[p.ChunkIndex]).ToList();
        Assert.All(gameChunks, chunk => Assert.Equal(1, chunk.DepotIndex));
        Assert.Equal(1, plan.Chunks.Single(c => c.Chunk.UncompressedLength == 3).DepotIndex);
        Assert.Equal(0, plan.Chunks.Single(c => c.Chunk.UncompressedLength == 9).DepotIndex);
        Assert.Equal(70 + 9 + 3, plan.TotalBytes);
    }

    [Fact]
    public void AReplacedFilesChunksAreNotFetched()
    {
        var first = new SyntheticDepot(4_100_000_101).AddFile("a.bin", 5000, seed: 1);
        var second = new SyntheticDepot(4_100_000_102).AddFile("A.BIN", 10, seed: 2);

        var plan = PlanOf(first, second);

        Assert.Single(plan.Chunks);
        Assert.Equal(1, plan.Chunks[0].DepotIndex);
    }

    [Fact]
    public void APathThatIsAFileAndAFolderIsRefusedInEveryOrder()
    {
        refused(new SyntheticDepot().AddFile("a", 5).AddFile("a\\b", 5));
        refused(new SyntheticDepot().AddFile("a\\b", 5).AddFile("a", 5));
        refused(new SyntheticDepot().AddFile("a", 5).AddFolder("A"));
        refused(new SyntheticDepot().AddFolder("a").AddFile("A", 5));
        refused(new SyntheticDepot(4_100_000_101).AddFile("a", 5), new SyntheticDepot(4_100_000_102).AddFile("A\\x", 5));

        static void refused(params SyntheticDepot[] depots) =>
            Assert.Equal(DownloadRefusal.PathConflict, Assert.Throws<DownloadRefusedException>(() => PlanOf(depots)).Reason);
    }

    [Fact]
    public void ChunksThatLeaveAGapAreRefused()
    {
        var plan = Record.Exception(() => PlanOfRaw(RawFile("f", 20, RawChunk(0, 10), RawChunk(11, 9, 2))));

        Assert.Equal(DownloadRefusal.BadChunkLayout, Assert.IsType<DownloadRefusedException>(plan).Reason);
    }

    [Fact]
    public void ChunksThatDoNotReachTheEndOfTheFileAreRefused() =>
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 20, RawChunk(0, 10)))));

    [Fact]
    public void ChunksThatOverlapAreRefused() =>
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 20, RawChunk(0, 10), RawChunk(5, 15, 2)))));

    [Fact]
    public void TwoChunksAtTheSameOffsetAreRefused() =>
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 10, RawChunk(0, 10), RawChunk(0, 10, 2)))));

    [Fact]
    public void AChunkThatPassesTheEndOfTheFileIsRefused()
    {
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 15, RawChunk(0, 10), RawChunk(10, 10, 2)))));
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 5, RawChunk(0, 10)))));
    }

    [Fact]
    public void AFileOfSizeZeroWithAChunkIsRefused() =>
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 0, RawChunk(0, 10)))));

    [Fact]
    public void AChunkOfLengthZeroIsRefused() =>
        Assert.IsType<DownloadRefusedException>(Record.Exception(() => PlanOfRaw(RawFile("f", 10, RawChunk(0, 0), RawChunk(0, 10, 2)))));

    [Theory]
    [InlineData(ulong.MaxValue)]
    [InlineData(ulong.MaxValue - 5)]
    [InlineData(ulong.MaxValue - 9)]
    [InlineData((ulong)long.MaxValue)]
    [InlineData((ulong)long.MaxValue + 1)]
    public void OffsetsNearTheEndOfTheNumberRangeAreRefusedWithoutOverflow(ulong offset)
    {
        var exception = Record.Exception(() => PlanOfRaw(RawFile("f", 20, RawChunk(0, 10), RawChunk(offset, 10, 2))));

        Assert.IsType<DownloadRefusedException>(exception);
    }

    [Fact]
    public void ASizeThatNoFileCanHaveIsRefused()
    {
        var exception = Assert.Throws<DownloadRefusedException>(() => PlanOfRaw(RawFile("f", ulong.MaxValue, RawChunk(0, 10))));

        Assert.Equal(DownloadRefusal.TooLarge, exception.Reason);
    }

    [Fact]
    public void SizesThatAddUpPastTheNumberRangeAreRefused()
    {
        var chunk = RawChunk(0, 10);
        var big = (ulong)long.MaxValue;
        var exception = Record.Exception(() => PlanOfRaw(
            new ManifestFile("a", big, false, [RawChunk(0, 16 * 1024 * 1024)]),
            new ManifestFile("b", big, false, [chunk])));

        Assert.IsType<DownloadRefusedException>(exception);
    }

    [Fact]
    public void AChunkOfMoreThan16MiBIsRefusedAndOneOf16MiBIsNot()
    {
        const uint Limit = 16 * 1024 * 1024;

        var plan = PlanOfRaw(RawFile("f", Limit, RawChunk(0, Limit)));
        var exception = Assert.Throws<DownloadRefusedException>(() => PlanOfRaw(RawFile("g", Limit + 1, RawChunk(0, Limit + 1))));

        Assert.Equal(Limit, (uint)plan.Chunks[0].Length);
        Assert.Equal(DownloadRefusal.ChunkTooLarge, exception.Reason);
    }

    [Fact]
    public void ChunksThatTwoFilesShareAreOneChunkWithTwoPlaces()
    {
        var shared = SyntheticDepot.Bytes(100, 9);
        var depot = new SyntheticDepot()
            .AddPieces("a.bin", shared, SyntheticDepot.Bytes(50, 1))
            .AddPieces("b\\c.bin", SyntheticDepot.Bytes(70, 2), shared);

        var plan = PlanOf(depot);

        Assert.Equal(3, plan.Chunks.Count);
        var chunk = plan.Chunks[0];
        Assert.Equal([new ChunkPlace(0, 0), new ChunkPlace(1, 70)], chunk.Places);
        Assert.Equal(plan.Files[0].Pieces[0].ChunkIndex, plan.Files[1].Pieces[1].ChunkIndex);
        Assert.Equal(100 + 50 + 70 + 100, plan.TotalBytes);
    }

    [Fact]
    public void ThePlaceOfAChunkSharedByManyFilesIsFoundWithoutQuadraticWork()
    {
        var shared = SyntheticDepot.Bytes(10, 9);
        var depot = new SyntheticDepot();
        for (var i = 0; i < 5000; i++)
        {
            depot.AddPieces("f" + i + ".bin", shared);
        }

        var plan = PlanOf(depot);

        Assert.Single(plan.Chunks);
        Assert.Equal(5000, plan.Chunks[0].Places.Count);
    }

    [Fact]
    public void TheSameChunkInTwoDepotsIsFetchedFromTheFirst()
    {
        var shared = SyntheticDepot.Bytes(100, 9);
        var first = new SyntheticDepot(4_100_000_101).AddPieces("a.bin", shared);
        var second = new SyntheticDepot(4_100_000_102).AddPieces("b.bin", shared);

        var plan = PlanOf(first, second);

        var chunk = Assert.Single(plan.Chunks);
        Assert.Equal(0, chunk.DepotIndex);
        Assert.Equal(2, chunk.Places.Count);
    }

    [Fact]
    public void TheSameIdWithAnotherLengthIsRefused()
    {
        var id = new byte[ManifestChunk.IdLength];
        id[0] = 7;
        var a = new ManifestChunk(id, 0, 0, 10, 10);
        var b = new ManifestChunk(id, 0, 0, 12, 12);

        var exception = Record.Exception(() => PlanOfRaw(RawFile("a", 10, a), RawFile("b", 12, b)));

        Assert.IsType<DownloadRefusedException>(exception);
    }

    [Fact]
    public void ThePlanAndItsFingerprintDoNotDependOnTheRun()
    {
        DepotManifestData make() => new SyntheticDepot().AddFolder("E").AddFile("A\\a.bin", 3000).AddFile("b", 10).Manifest();

        var one = InstallPlan.Create([make()], null);
        var two = InstallPlan.Create([make()], null);

        Assert.Equal(32, one.Fingerprint.Length);
        Assert.True(one.Fingerprint.Span.SequenceEqual(two.Fingerprint.Span));
        Assert.Equal(one.Chunks.Select(static c => c.Chunk.IdText), two.Chunks.Select(static c => c.Chunk.IdText));
    }

    [Fact]
    public void TheFingerprintChangesWithAnythingTheWriterDependsOn()
    {
        var baseline = PlanOf(new SyntheticDepot().AddFile("a.bin", 3000, seed: 1).AddFolder("e"));
        var variants = new[]
        {
            PlanOf(new SyntheticDepot().AddFile("a.bin", 3000, seed: 2).AddFolder("e")),
            PlanOf(new SyntheticDepot().AddFile("a.bin", 3001, seed: 1).AddFolder("e")),
            PlanOf(new SyntheticDepot().AddFile("b.bin", 3000, seed: 1).AddFolder("e")),
            PlanOf(new SyntheticDepot().AddFile("a.bin", 3000, seed: 1, chunkSize: 500).AddFolder("e")),
            PlanOf(new SyntheticDepot().AddFile("a.bin", 3000, seed: 1).AddFolder("f")),
            PlanOf(new SyntheticDepot().AddFile("a.bin", 3000, seed: 1)),
            PlanOf(new SyntheticDepot(4_100_000_105).AddFile("x", 1), new SyntheticDepot().AddFile("a.bin", 3000, seed: 1).AddFolder("e")),
        };

        foreach (var variant in variants)
        {
            Assert.False(baseline.Fingerprint.Span.SequenceEqual(variant.Fingerprint.Span));
        }
    }

    [Fact]
    public void ADepotThatChangesWhichDepotAChunkComesFromChangesTheFingerprint()
    {
        var content = SyntheticDepot.Bytes(100, 3);
        var inFirst = PlanOf(new SyntheticDepot(4_100_000_101).AddPieces("a", content), new SyntheticDepot(4_100_000_102).AddFile("z", 1));
        var inSecond = PlanOf(new SyntheticDepot(4_100_000_101).AddFile("q", 1), new SyntheticDepot(4_100_000_102).AddPieces("a", content));

        Assert.False(inFirst.Fingerprint.Span.SequenceEqual(inSecond.Fingerprint.Span));
    }

    [Fact]
    public void ManyFilesAndChunksArePlannedQuickly()
    {
        var depot = new SyntheticDepot();
        for (var i = 0; i < 20000; i++)
        {
            depot.AddFile("d" + (i % 100) + "\\f" + i + ".bin", 20, seed: i, chunkSize: 7);
        }

        var plan = PlanOf(depot);

        Assert.Equal(20000, plan.Files.Count);
        Assert.Equal(60000, plan.Chunks.Count);
        Assert.Equal(100, plan.Folders.Count);
    }

    private static (int Files, int Folders) PlanDeletionsOf(InstallPlan plan) => (plan.Deletions.Files.Count, plan.Deletions.Folders.Count);
}
