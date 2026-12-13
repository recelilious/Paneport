// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3: the staged files and their journal: chunks reach every place they belong to, a stop at any
// moment is recoverable, and VerifyAsync finds what the journal wrongly claims (section 8).
public sealed class StagedFilesTests
{
    private static SyntheticDepot Depot()
    {
        var shared = SyntheticDepot.Bytes(300, 50);
        return new SyntheticDepot()
            .AddFolder("Empty")
            .AddFile("Data\\a.bin", 2500, seed: 1, chunkSize: 1000)
            .AddPieces("Data\\b.bin", SyntheticDepot.Bytes(120, 2), shared)
            .AddPieces("c.bin", shared)
            .AddFile("zero.dat", 0);
    }

    private static StagedFiles Open(TemporaryFolder folder, InstallPlan plan) =>
        new DownloadFolder(new PhysicalFileSystem(), folder.Path).OpenStaging(plan);

    private static string FileOf(TemporaryFolder folder, string path) =>
        InstallPath.Combine(Path.Combine(folder.Path, "files"), path);

    [Fact]
    public void OpeningCreatesTheFoldersAndTheEmptyFiles()
    {
        using var folder = new TemporaryFolder();
        var plan = PlanOf(Depot());

        using var staged = Open(folder, plan);

        Assert.True(Directory.Exists(FileOf(folder, "Empty")));
        Assert.True(File.Exists(FileOf(folder, "zero.dat")));
        Assert.Equal(0, new FileInfo(FileOf(folder, "Data/a.bin")).Length);
        Assert.Equal(plan.Chunks.Count, staged.MissingChunks().Count);
        Assert.Equal(0, staged.WrittenBytes);
    }

    [Fact]
    public void ChunksWrittenToEveryPlaceMakeTheFiles()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);

        using (var staged = Open(folder, plan))
        {
            WriteAll(staged, plan, depot);

            Assert.Empty(staged.MissingChunks());
            Assert.Equal(2500 + 420 + 300, staged.WrittenBytes);
        }

        var tree = ReadTree(Path.Combine(folder.Path, "files"));
        Assert.Equal(depot.ContentOf("Data\\a.bin"), tree["Data/a.bin"]);
        Assert.Equal(depot.ContentOf("Data\\b.bin"), tree["Data/b.bin"]);
        Assert.Equal(depot.ContentOf("c.bin"), tree["c.bin"]);
        Assert.Empty(tree["zero.dat"]);
    }

    [Fact]
    public void ChunksInAnyOrderGiveTheSameFiles()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);

        using (var staged = Open(folder, plan))
        {
            foreach (var chunk in plan.Chunks.Reverse())
            {
                staged.WriteChunk(chunk.Index, ContentOf(chunk, depot));
            }
        }

        Assert.Equal(depot.ContentOf("Data\\a.bin"), File.ReadAllBytes(FileOf(folder, "Data/a.bin")));
    }

    [Fact]
    public void TheJournalSurvivesACloseAndAReopen()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
            staged.WriteChunk(2, ContentOf(plan.Chunks[2], depot));
        }

        using var again = Open(folder, plan);

        Assert.True(again.IsWritten(0));
        Assert.False(again.IsWritten(1));
        Assert.True(again.IsWritten(2));
        Assert.Equal([1, 3, 4], again.MissingChunks());
        Assert.Equal(plan.Chunks[0].Length + plan.Chunks[2].Length, again.WrittenBytes);
    }

    [Fact]
    public void AStopBetweenWritingAndJournallingCostsOnlyThatChunk()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
        }

        // The bytes of chunk 1 are in the file, but no record was appended.
        using (var handle = File.OpenHandle(FileOf(folder, "Data/a.bin"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            RandomAccess.Write(handle, ContentOf(plan.Chunks[1], depot), 1000);
        }

        using var again = Open(folder, plan);

        Assert.True(again.IsWritten(0));
        Assert.False(again.IsWritten(1));
        Assert.Contains(1, again.MissingChunks());
        again.WriteChunk(1, ContentOf(plan.Chunks[1], depot));
        Assert.True(again.IsWritten(1));
    }

    [Fact]
    public async Task AChunkThatTheJournalHasButTheFileDoesNotIsFoundByVerify()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            WriteAll(staged, plan, depot);
        }

        // Power loss: the journal reached the disk, the middle chunk of a.bin did not.
        using (var handle = File.OpenHandle(FileOf(folder, "Data/a.bin"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            RandomAccess.Write(handle, new byte[1000], 1000);
        }

        using var again = Open(folder, plan);
        Assert.Empty(again.MissingChunks());

        var wrong = await again.VerifyAsync(null, CancellationToken.None);

        Assert.Equal(1, wrong);
        Assert.Equal([1], again.MissingChunks());
        Assert.False(again.IsWritten(1));
        Assert.Equal(2500 + 420 + 300 - 1000, again.WrittenBytes);
        again.WriteChunk(1, ContentOf(plan.Chunks[1], depot));
        Assert.Equal(0, await again.VerifyAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task ATakenOutChunkStaysOutAfterAReopen()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            WriteAll(staged, plan, depot);
        }

        File.WriteAllBytes(FileOf(folder, "c.bin"), new byte[300]);
        using (var staged = Open(folder, plan))
        {
            Assert.Equal(1, await staged.VerifyAsync(null, CancellationToken.None));
        }

        using var again = Open(folder, plan);

        Assert.Single(again.MissingChunks());
    }

    [Fact]
    public async Task AChunkThatIsWrongInOnlyOneOfItsPlacesIsWrong()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        WriteAll(staged, plan, depot);
        var bytes = File.ReadAllBytes(FileOf(folder, "Data/b.bin"));
        bytes[200] ^= 0xFF;
        File.WriteAllBytes(FileOf(folder, "Data/b.bin"), bytes);

        var wrong = await staged.VerifyAsync(null, CancellationToken.None);

        Assert.Equal(1, wrong);
        Assert.Single(staged.MissingChunks());
    }

    [Fact]
    public async Task AMissingFileCountsAsAllItsChunksWrongAndIsCreatedAgain()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        WriteAll(staged, plan, depot);
        File.Delete(FileOf(folder, "Data/a.bin"));

        var wrong = await staged.VerifyAsync(null, CancellationToken.None);

        Assert.Equal(3, wrong);
        Assert.True(File.Exists(FileOf(folder, "Data/a.bin")));
        Assert.Equal(3, staged.MissingChunks().Count);
        staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
    }

    [Fact]
    public async Task AFileThatIsTooShortOrTooLongIsMadeRight()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        WriteAll(staged, plan, depot);
        File.AppendAllText(FileOf(folder, "c.bin"), "extra");
        using (var handle = File.OpenHandle(FileOf(folder, "Data/a.bin"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            RandomAccess.SetLength(handle, 1500);
        }

        var wrong = await staged.VerifyAsync(null, CancellationToken.None);

        Assert.Equal(2, wrong);
        Assert.Equal(300, new FileInfo(FileOf(folder, "c.bin")).Length);
        Assert.Equal([1, 2], staged.MissingChunks().Take(2));
    }

    [Fact]
    public async Task VerifyReportsTheBytesItReadAndFindsNothingInGoodFiles()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        WriteAll(staged, plan, depot);
        var progress = new RecordingProgress();

        var wrong = await staged.VerifyAsync(progress, CancellationToken.None);

        Assert.Equal(0, wrong);
        Assert.Equal(2500 + 420 + 300, progress.Last);
    }

    [Fact]
    public async Task VerifyDoesNotReadChunksThatAreNotWritten()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
        var progress = new RecordingProgress();

        Assert.Equal(0, await staged.VerifyAsync(progress, CancellationToken.None));

        Assert.Equal(1000, progress.Last);
    }

    [Fact]
    public async Task VerifyStopsWhenItIsCancelled()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);
        WriteAll(staged, plan, depot);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => staged.VerifyAsync(null, cancel.Token));
    }

    [Fact]
    public void ManyThreadsCanWriteChunksAtOnceAndTheCountsStayRight()
    {
        using var folder = new TemporaryFolder();
        var shared = SyntheticDepot.Bytes(64, 7);
        var depot = new SyntheticDepot();
        for (var i = 0; i < 40; i++)
        {
            depot.AddFile("f" + i + ".bin", 3000, seed: i, chunkSize: 256);
            depot.AddPieces("s" + i + ".bin", shared, SyntheticDepot.Bytes(100, 1000 + i));
        }

        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);

        Parallel.ForEach(
            Enumerable.Range(0, plan.Chunks.Count).Concat(Enumerable.Range(0, plan.Chunks.Count)),
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            index =>
            {
                staged.WriteChunk(index, ContentOf(plan.Chunks[index], depot));
                Assert.True(staged.WrittenBytes <= plan.TotalBytes);
            });

        Assert.Empty(staged.MissingChunks());
        Assert.Equal(plan.TotalBytes, staged.WrittenBytes);
        foreach (var name in depot.FileNames)
        {
            Assert.Equal(depot.ContentOf(name), File.ReadAllBytes(FileOf(folder, name)));
        }
    }

    [Fact]
    public void NoFileStaysOpenAfterAWrite()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);

        WriteAll(staged, plan, depot);

        // Windows refuses to delete a file that a handle holds open.
        File.Delete(FileOf(folder, "Data/a.bin"));
        File.Delete(FileOf(folder, "c.bin"));
    }

    [Fact]
    public void AChunkOfAnotherLengthOrIndexIsRefused()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);

        Assert.Throws<ArgumentException>(() => staged.WriteChunk(0, new byte[5]));
        Assert.Throws<ArgumentOutOfRangeException>(() => staged.WriteChunk(plan.Chunks.Count, new byte[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => staged.WriteChunk(-1, new byte[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => staged.IsWritten(plan.Chunks.Count));
        Assert.False(staged.IsWritten(0));
    }

    [Fact]
    public void WritingAChunkTwiceCountsItsBytesOnce()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using var staged = Open(folder, plan);

        staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
        staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));

        Assert.Equal(1000, staged.WrittenBytes);
    }

    [Fact]
    public void ADifferentPlanDeletesTheOldFilesBeforeItStarts()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            WriteAll(staged, plan, depot);
        }

        var other = new SyntheticDepot().AddFile("other.bin", 100, seed: 77);
        var otherPlan = PlanOf(other);

        using var again = Open(folder, otherPlan);

        Assert.Equal(["other.bin"], ReadTree(Path.Combine(folder.Path, "files")).Keys);
        Assert.Single(again.MissingChunks());
        Assert.Equal(0, again.WrittenBytes);
    }

    [Fact]
    public void FilesWithoutAJournalAreNotTrusted()
    {
        using var folder = new TemporaryFolder();
        var depot = Depot();
        var plan = PlanOf(depot);
        using (var staged = Open(folder, plan))
        {
            WriteAll(staged, plan, depot);
        }

        File.Delete(Path.Combine(folder.Path, "chunks.journal"));
        Directory.CreateDirectory(FileOf(folder, "stale"));
        File.WriteAllText(FileOf(folder, "stale/leftover.bin"), "x");

        using var again = Open(folder, plan);

        Assert.False(File.Exists(FileOf(folder, "stale/leftover.bin")));
        Assert.Equal(plan.Chunks.Count, again.MissingChunks().Count);
    }

    private sealed class RecordingProgress : IProgress<long>
    {
        public long Last { get; private set; }

        public void Report(long value) => Last = value;
    }
}
