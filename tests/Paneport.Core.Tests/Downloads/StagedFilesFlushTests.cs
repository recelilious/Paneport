// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2 and S7.1.3: what the journal says without opening staging, and the single flush of the
// files and the journal before the phase `committing` (section 8).
public sealed class StagedFilesFlushTests
{
    private static SyntheticDepot Game() =>
        new SyntheticDepot()
            .AddFile("bin\\game.exe", 3000, seed: 1)
            .AddFile("data\\a.pak", 2000, seed: 2)
            .AddFile("empty.bin", 0, seed: 3);

    [Fact]
    public void EveryFileOfThePlanAndTheJournalAreFlushedOnce()
    {
        using var folder = new TemporaryFolder();
        var plan = PlanOf(Game());
        using var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan);
        WriteAll(staged, plan, Game());
        var flushed = 0;

        var told = 0;
        staged.FlushToDisk(CancellationToken.None, _ => flushed++, () => told++);

        Assert.Equal(plan.Files.Count + 1, flushed);
        Assert.Equal(plan.Files.Count, told);
    }

    [Fact]
    public void ACancelEndsTheFlushBetweenTwoFiles()
    {
        using var folder = new TemporaryFolder();
        var plan = PlanOf(Game());
        using var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan);
        WriteAll(staged, plan, Game());
        using var cancel = new CancellationTokenSource();
        var flushed = 0;

        Assert.Throws<OperationCanceledException>(() => staged.FlushToDisk(cancel.Token, _ =>
        {
            flushed++;
            cancel.Cancel();
        }));

        Assert.Equal(1, flushed);
    }

    [Fact]
    public void ThePlainFlushWorksOnRealFiles()
    {
        using var folder = new TemporaryFolder();
        var plan = PlanOf(Game());
        using var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan);
        WriteAll(staged, plan, Game());

        staged.FlushToDisk(CancellationToken.None);

        Assert.True(File.Exists(folder.FileOf("dl/chunks.journal")));
    }

    [Fact]
    public void TheJournalledBytesAreReadWithoutCreatingAnything()
    {
        using var folder = new TemporaryFolder();
        var depot = Game();
        var plan = PlanOf(depot);
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl"));

        Assert.Equal(0, download.JournalledBytes(plan));
        Assert.False(Directory.Exists(folder.FileOf("dl")));

        using (var staged = download.OpenStaging(plan))
        {
            staged.WriteChunk(0, ContentOf(plan.Chunks[0], depot));
            staged.WriteChunk(2, ContentOf(plan.Chunks[2], depot));
        }

        Assert.Equal(plan.Chunks[0].BytesWritten + plan.Chunks[2].BytesWritten, download.JournalledBytes(plan));
    }

    [Fact]
    public void AJournalOfAnotherPlanCountsForNothing()
    {
        using var folder = new TemporaryFolder();
        var depot = Game();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl"));
        var plan = PlanOf(depot);
        using (var staged = download.OpenStaging(plan))
        {
            WriteAll(staged, plan, depot);
        }

        var other = PlanOf(new SyntheticDepot().AddFile("x.bin", 100, seed: 9));

        Assert.Equal(0, download.JournalledBytes(other));
        Assert.True(File.Exists(folder.FileOf("dl/chunks.journal")));
        Assert.Equal(plan.TotalBytes, download.JournalledBytes(plan));
    }
}
