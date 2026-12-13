// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2: the chunk journal of section 8: a header with the plan's fingerprint, then records that a
// stop can tear, which the reader cuts off.
public sealed class ChunkJournalTests
{
    private const int HeaderLength = 40;
    private const int RecordLength = 8;

    private static readonly int[] s_written = [4, 2, 7, 1, 5];

    // The journal is open while the test reads it.
    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static InstallPlan Plan(int seed = 1) =>
        PlanOf(new SyntheticDepot().AddFile("a.bin", 20, seed: seed, chunkSize: 2));

    [Fact]
    public void ANewJournalIsEmptyAndHasOnlyAHeader()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");

        using (var journal = ChunkJournal.Open(path, Plan()))
        {
            Assert.Empty(journal.WrittenIndexes());
            Assert.False(journal.Restarted);
        }

        Assert.Equal(HeaderLength, new FileInfo(path).Length);
    }

    [Fact]
    public void AppendedChunksAreThereAfterReopening()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        var plan = Plan();
        using (var journal = ChunkJournal.Open(path, plan))
        {
            journal.Append(3);
            journal.Append(0);
            journal.Append(9);
        }

        using var reopened = ChunkJournal.Open(path, plan);

        Assert.Equal([0, 3, 9], reopened.WrittenIndexes());
        Assert.Equal(3, reopened.Count);
        Assert.False(reopened.Restarted);
    }

    [Fact]
    public void ADuplicateRecordIsHarmless()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        var plan = Plan();
        using (var journal = ChunkJournal.Open(path, plan))
        {
            journal.Append(1);
            journal.Append(1);
        }

        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, [.. bytes, .. bytes.AsSpan(HeaderLength, RecordLength)]);

        using var reopened = ChunkJournal.Open(path, plan);

        Assert.Equal([1], reopened.WrittenIndexes());
        Assert.Equal(1, reopened.Count);
    }

    [Fact]
    public void AJournalCutAtAnyBytePositionOfItsLastTwoRecordsKeepsTheWholeRecordsBeforeTheCut()
    {
        var plan = Plan();
        using var folder = new TemporaryFolder();
        var source = folder.FileOf("source.journal");
        using (var journal = ChunkJournal.Open(source, plan))
        {
            foreach (var index in s_written)
            {
                journal.Append(index);
            }
        }

        var full = File.ReadAllBytes(source);
        for (var cut = full.Length - (2 * RecordLength); cut <= full.Length; cut++)
        {
            var path = folder.FileOf("cut-" + cut + ".journal");
            File.WriteAllBytes(path, full[..cut]);
            var whole = (cut - HeaderLength) / RecordLength;

            using (var journal = ChunkJournal.Open(path, plan))
            {
                Assert.Equal(s_written.Take(whole).Order(), journal.WrittenIndexes());
                Assert.False(journal.Restarted);
                journal.Append(8);
            }

            Assert.Equal(HeaderLength + ((whole + 1) * RecordLength), new FileInfo(path).Length);
            using var again = ChunkJournal.Open(path, plan);
            Assert.Equal(s_written.Take(whole).Append(8).Order(), again.WrittenIndexes());
        }
    }

    [Fact]
    public void AJournalWithOneFlippedByteInItsLastTwoRecordsEndsBeforeThatRecord()
    {
        var plan = Plan();
        using var folder = new TemporaryFolder();
        var source = folder.FileOf("source.journal");
        using (var journal = ChunkJournal.Open(source, plan))
        {
            foreach (var index in s_written)
            {
                journal.Append(index);
            }
        }

        var full = File.ReadAllBytes(source);
        for (var at = full.Length - (2 * RecordLength); at < full.Length; at++)
        {
            var damaged = (byte[])full.Clone();
            damaged[at] ^= 0x01;
            var path = folder.FileOf("flip-" + at + ".journal");
            File.WriteAllBytes(path, damaged);
            var whole = (at - HeaderLength) / RecordLength;

            using var journal = ChunkJournal.Open(path, plan);

            Assert.Equal(s_written.Take(whole).Order(), journal.WrittenIndexes());
            Assert.Equal(HeaderLength + (whole * RecordLength), new FileInfo(path).Length);
        }
    }

    [Fact]
    public void AFlippedByteInTheMiddleCutsOffEverythingAfterIt()
    {
        var plan = Plan();
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using (var journal = ChunkJournal.Open(path, plan))
        {
            journal.Append(0);
            journal.Append(1);
            journal.Append(2);
        }

        var bytes = File.ReadAllBytes(path);
        bytes[HeaderLength + RecordLength + 5] ^= 0x10;
        File.WriteAllBytes(path, bytes);

        using var reopened = ChunkJournal.Open(path, plan);

        Assert.Equal([0], reopened.WrittenIndexes());
    }

    [Fact]
    public void ARecordWithAnIndexOutsideThePlanEndsTheReading()
    {
        var plan = Plan();
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using (var journal = ChunkJournal.Open(path, plan))
        {
            journal.Append(0);
        }

        File.WriteAllBytes(path, [.. File.ReadAllBytes(path), .. new byte[RecordLength]]);

        using var reopened = ChunkJournal.Open(path, plan);

        Assert.Equal([0], reopened.WrittenIndexes());
        Assert.Equal(HeaderLength + RecordLength, new FileInfo(path).Length);
    }

    [Fact]
    public void AJournalOfAnotherPlanStartsOverAndTellsTheCaller()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using (var journal = ChunkJournal.Open(path, Plan(1)))
        {
            journal.Append(0);
            journal.Append(1);
        }

        var calls = 0;
        using var other = ChunkJournal.Open(path, Plan(2), () => calls++);

        Assert.True(other.Restarted);
        Assert.Equal(1, calls);
        Assert.Empty(other.WrittenIndexes());
        Assert.Equal(HeaderLength, new FileInfo(path).Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(39)]
    public void ATornHeaderStartsOver(int length)
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using (var journal = ChunkJournal.Open(path, Plan()))
        {
            journal.Append(0);
        }

        File.WriteAllBytes(path, File.ReadAllBytes(path)[..length]);

        using var reopened = ChunkJournal.Open(path, Plan());

        Assert.True(reopened.Restarted);
        Assert.Empty(reopened.WrittenIndexes());
    }

    [Fact]
    public void AFileThatIsNotAJournalStartsOver()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        File.WriteAllBytes(path, SyntheticDepot.Bytes(500, 4));

        using var journal = ChunkJournal.Open(path, Plan());

        Assert.True(journal.Restarted);
        Assert.Equal(HeaderLength, new FileInfo(path).Length);
    }

    [Fact]
    public void ManyThreadsCanAppendAtOnce()
    {
        var depot = new SyntheticDepot().AddPieces("a.bin", [.. Enumerable.Range(0, 4000).Select(static i => BitConverter.GetBytes(i))]);
        var plan = PlanOf(depot);
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using (var journal = ChunkJournal.Open(path, plan))
        {
            Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, index => journal.Append(index));
            Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, index => journal.Append(index));
            Assert.Equal(4000, journal.Count);
        }

        Assert.Equal(HeaderLength + (4000 * RecordLength), new FileInfo(path).Length);
        using var reopened = ChunkJournal.Open(path, plan);
        Assert.Equal(Enumerable.Range(0, 4000), reopened.WrittenIndexes());
    }

    [Fact]
    public void RemovingChunksRewritesTheJournalWithoutThem()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        var plan = Plan();
        using (var journal = ChunkJournal.Open(path, plan))
        {
            foreach (var index in new[] { 5, 1, 3, 8 })
            {
                journal.Append(index);
            }

            journal.Remove([3, 8, 99]);

            Assert.Equal([1, 5], journal.WrittenIndexes());
            Assert.False(journal.Contains(3));
            journal.Append(3);
        }

        Assert.False(File.Exists(path + ".tmp"));
        using var reopened = ChunkJournal.Open(path, plan);
        Assert.Equal([1, 3, 5], reopened.WrittenIndexes());
    }

    [Fact]
    public void RemovingNothingLeavesTheFileAlone()
    {
        using var folder = new TemporaryFolder();
        var path = folder.FileOf("chunks.journal");
        using var journal = ChunkJournal.Open(path, Plan());
        journal.Append(2);
        var before = ReadShared(path);

        journal.Remove([5]);

        Assert.Equal(before, ReadShared(path));
    }

    [Fact]
    public void AnIndexOutsideThePlanCannotBeAppended()
    {
        using var folder = new TemporaryFolder();
        using var journal = ChunkJournal.Open(folder.FileOf("chunks.journal"), Plan());

        Assert.Throws<ArgumentOutOfRangeException>(() => journal.Append(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => journal.Append(-1));
    }
}
