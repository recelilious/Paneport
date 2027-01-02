// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Receiving;
using Paneport.Core.Tests.Downloads;
using Xunit;
using static Paneport.Core.Tests.Receiving.TransferWorkspace;

namespace Paneport.Core.Tests.Receiving;

// What is left when a connection or the app ends, and how a transfer goes on from there
// (docs/design/receiving.md section 6).
public sealed class TransferRecoveryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACutAtEveryByteGoesOnWithTheSameObject()
    {
        var sent = Sent.Orchard();
        for (var cut = 0; cut < sent.Line.Length; cut++)
        {
            using var workspace = new TransferWorkspace();
            using var transfer = workspace.Create();
            await ListAsync(transfer, sent);

            await CutAsync(transfer, sent, cut);

            Assert.Equal(TransferStep.Receiving, transfer.Status.Step);
            Assert.Equal((cut, cut), (transfer.Status.At, transfer.Status.Have));
            Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
            await FinishAsync(transfer, sent);
            workspace.AssertArrived(sent);
            workspace.AssertNothingLeft();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(long.MaxValue)]
    public async Task ACutAtEveryByteGoesOnInTheNextRunOfTheApp(long takenAgain)
    {
        var sent = Sent.Orchard();
        for (var cut = 0; cut < sent.Line.Length; cut++)
        {
            using var workspace = new TransferWorkspace { TakenAgain = takenAgain };
            using (var first = workspace.Create())
            {
                await ListAsync(first, sent);
                await CutAsync(first, sent, cut);
            }

            using var transfer = workspace.Create();
            await transfer.RecoverAsync();
            // A transfer of which nothing has arrived is not spoken of.
            var expected = cut > 0 ? ("Orchard", (long)sent.Line.Length) : ((string?)null, 0L);
            Assert.Equal(
                (TransferStep.None, expected.Item1, (long)cut, expected.Item2),
                (transfer.Status.Step, transfer.Status.Name, transfer.Status.Have, transfer.Status.Total));

            var reply = await ListAsync(transfer, sent);

            Assert.Null(reply.Refusal);
            Assert.Equal(cut - Math.Min(cut, takenAgain), reply.Status.Have);
            await FinishAsync(transfer, sent);
            workspace.AssertArrived(sent);
            workspace.AssertNothingLeft();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEndOfTheAppAtEveryChangeOfAFirstTransferLosesNothing(bool after)
    {
        var sent = Sent.Orchard();
        var changes = await EndAtEveryChangeAsync(after, sent, async (_, transfer, stop) =>
            await BrowseAsync(transfer, sent, stop, most: 11));

        // The list, the folders, the empty files and the end are all among the changes that were ended at.
        Assert.True(changes > 12, $"{changes} changes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEndOfTheAppAtEveryChangeLosesNoEmptyFolder(bool after)
    {
        var sent = Sent.Orchard().As(null, "saves", "data/slots");
        var changes = await EndAtEveryChangeAsync(after, sent, async (_, transfer, stop) =>
            await BrowseAsync(transfer, sent, stop));

        Assert.True(changes > 12, $"{changes} changes");
    }

    // The number of the choice is kept with a transfer that the next run brings to its end.
    [Fact]
    public async Task WhatTheNextRunMovesIsKnownByItsChoice()
    {
        var sent = Sent.Orchard().As("0123456789abcdef", "saves");
        using var workspace = new TransferWorkspace();
        await LeaveWholeAsync(workspace, sent);
        using var transfer = workspace.Create();
        await transfer.RecoverAsync();
        transfer.ForgetArrival();

        var reply = await ListAsync(transfer, sent);

        Assert.Equal(TransferStep.Done, reply.Status.Step);
        workspace.AssertArrived(sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEndOfTheAppAtEveryChangeOfAChangedListLosesNothing(bool after)
    {
        var (before, now) = Changed();
        var changes = await EndAtEveryChangeAsync(
            after,
            now,
            async (_, transfer, stop) => await BrowseAsync(transfer, now, stop),
            workspace => SendAllButAsync(workspace, before, 10));

        Assert.True(changes > 10, $"{changes} changes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEndOfTheAppAtEveryChangeOfADeletionLosesNoMoreThanAsked(bool after)
    {
        var sent = Sent.Orchard();
        var changes = await EndAtEveryChangeAsync(
            after,
            sent,
            async (_, transfer, _) => await transfer.DeleteAsync(),
            workspace => SendAllButAsync(workspace, sent, 10));

        Assert.True(changes > 5, $"{changes} changes");
    }

    // The recovery changes the disk too, and can be ended at each of its changes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEndOfTheAppAtEveryChangeOfARecoveryLosesNothing(bool after)
    {
        var sent = Sent.Orchard();
        var changes = await EndAtEveryChangeAsync(
            after,
            sent,
            async (_, transfer, _) => await transfer.RecoverAsync(),
            workspace => LeaveWholeAsync(workspace, sent));

        Assert.True(changes >= 3, $"{changes} changes");
    }

    // A change that fails once, such as on a full phone: the same object goes on, as the page asks again.
    [Fact]
    public async Task AChangeThatFailsOnceIsGotOverByTheSameObject()
    {
        var (before, now) = Changed();
        for (var at = 1; ; at++)
        {
            using var workspace = new TransferWorkspace();
            await SendAllButAsync(workspace, before, 10);
            var files = new EndingTransferOps(at, once: true);
            using var transfer = workspace.Create(files);

            await BrowseAsync(transfer, now);

            workspace.AssertArrived(now);
            if (!files.Reached)
            {
                Assert.True(at > 10, $"{at} changes");
                return;
            }
        }
    }

    // A new list must never take an old file of the same size for its own: the files go before the list comes.
    [Fact]
    public async Task TheOldFilesOfAChangedListGoBeforeTheNewListComes()
    {
        var (before, now) = Changed();
        using var workspace = new TransferWorkspace();
        await SendAllButAsync(workspace, before, 10);
        var files = new EndingTransferOps();
        using var transfer = workspace.Create(files);
        Assert.Equal(TransferStep.Asking, (await ListAsync(transfer, now)).Status.Step);
        Assert.Empty(files.Changes);

        await transfer.AnswerAsync(sendAgain: true);

        var list = files.Changes.IndexOf("replace draft list.json");
        Assert.True(list > 0, string.Join('\n', files.Changes));
        foreach (var stale in (string[])["delete old.bin", "delete swap", "delete x", "delete y"])
        {
            var deleted = files.Changes.IndexOf(stale);
            Assert.True(deleted >= 0 && deleted < list, string.Join('\n', files.Changes));
        }

        await FinishAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    [Fact]
    public async Task TheNextRunTakesTheNewestBytesAgainWithoutCuttingAFile()
    {
        var sent = new Sent(
            "Orchard", [Sent.File("game.exe", 10), Sent.File("b", 10), Sent.File("c", 10), Sent.File("d", 10)]);
        using var workspace = new TransferWorkspace { TakenAgain = 13 };
        await SendAllButAsync(workspace, sent, 12);

        // The second file is the newest one, then the first, whatever the order of the list says.
        var now = DateTime.UtcNow;
        File.SetLastWriteTimeUtc(workspace.InNew("Orchard/b"), now);
        File.SetLastWriteTimeUtc(workspace.InNew("Orchard/game.exe"), now.AddMinutes(-1));
        File.SetLastWriteTimeUtc(workspace.InNew("Orchard/c"), now.AddMinutes(-2));
        using var transfer = workspace.Create();
        await transfer.RecoverAsync();
        Assert.Equal(28, transfer.Status.Have);

        var status = (await ListAsync(transfer, sent)).Status;

        // All of the second file and the last 3 bytes of the first. The part ends where the third one begins,
        // which has its 8 bytes still.
        Assert.Equal((15L, 7L, 20L), (status.Have, status.At, status.Until));
        Assert.Equal([10L, 10L, 8L], LengthsIn(workspace, "Orchard/game.exe", "Orchard/b", "Orchard/c"));

        // The same list once more, as after a reload of the page, forgets none of it.
        status = (await ListAsync(transfer, sent)).Status;
        Assert.Equal((15L, 7L, 20L), (status.Have, status.At, status.Until));
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AListThatCannotBeReadAsksBeforeAnythingGoes()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await SendAllButAsync(workspace, sent, 10);
        File.WriteAllText(Path.Combine(workspace.Receiving, "list.json"), "{\"format\":1,");
        var bytes = sent.Line.Length - 10L;

        using var transfer = workspace.Create();
        await transfer.RecoverAsync();

        Assert.Equal(("Orchard", bytes, bytes), (transfer.Status.Name, transfer.Status.Have, transfer.Status.Total));
        var other = new Sent("Meadow", sent.Files);
        Assert.Equal(TransferRefusal.OtherFolder, (await ListAsync(transfer, other)).Refusal);
        var asked = (await ListAsync(transfer, sent)).Status;
        Assert.Equal((TransferStep.Asking, bytes), (asked.Step, asked.Lost));
        await transfer.AnswerAsync(sendAgain: false);
        Assert.Equal(bytes, Directory.GetFiles(workspace.New, "*", SearchOption.AllDirectories).Sum(Length));

        await BrowseAsync(transfer, sent);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task ADamagedListOverNoFileGoesByItself()
    {
        using var workspace = new TransferWorkspace();
        File.WriteAllText(Path.Combine(workspace.Receiving, "list.json"), "nothing");
        File.WriteAllText(Path.Combine(workspace.Receiving, "draft"), "nothing");
        Directory.CreateDirectory(workspace.InNew("Orchard/data"));
        using var transfer = workspace.Create();

        await transfer.RecoverAsync();

        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        Assert.DoesNotContain(
            Directory.GetFileSystemEntries(workspace.Receiving), entry => Path.GetFileName(entry) != "new");
    }

    [Fact]
    public async Task WhatWasAlmostMovedIsMovedByTheNextRun()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await LeaveWholeAsync(workspace, sent);
        using var transfer = workspace.Create();

        await transfer.RecoverAsync();

        Assert.Equal(TransferStep.Done, transfer.Status.Step);
        Assert.Equal(Path.Combine(workspace.Imported, "Orchard"), transfer.Status.ArrivedAt);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task WhatWasAlmostMovedStaysUnfinishedWhileAProgramRuns()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await LeaveWholeAsync(workspace, sent);
        workspace.GameRuns = true;
        using var transfer = workspace.Create();

        await transfer.RecoverAsync();

        Assert.Equal((TransferStep.None, (long)sent.Line.Length), (transfer.Status.Step, transfer.Status.Have));
        Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
        Assert.True(File.Exists(Path.Combine(workspace.Receiving, "list.json")));
        workspace.GameRuns = false;
        await BrowseAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AWholeListOverAFileThatIsShortDoesNotMoveHalfAFolder()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await LeaveWholeAsync(workspace, sent);
        File.Delete(workspace.InNew("Orchard/last.dat"));
        using var transfer = workspace.Create();

        await transfer.RecoverAsync();

        Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
        Assert.Equal(sent.Line.Length - 21, transfer.Status.Have);
        await BrowseAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AWholeListWithoutItsFolderIsWhatADoneTransferLeft()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await LeaveWholeAsync(workspace, sent);
        Directory.Move(workspace.InNew("Orchard"), Path.Combine(workspace.Imported, "Orchard"));
        using var transfer = workspace.Create();

        await transfer.RecoverAsync();

        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        workspace.AssertArrived(sent);
        Assert.DoesNotContain(Directory.GetFiles(workspace.Receiving), _ => true);
    }

    // A whole.json that could not be deleted must never move the files of a later transfer of the same name.
    [Fact]
    public async Task AWholeListThatStayedBehindMovesNothingOfALaterTransfer()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        var whole = Path.Combine(workspace.Receiving, "whole.json");
        await LeaveWholeAsync(workspace, sent);
        var kept = File.ReadAllBytes(whole);
        using (var first = workspace.Create())
        {
            await first.RecoverAsync();
        }

        Directory.Delete(Path.Combine(workspace.Imported, "Orchard"), recursive: true);
        using (var second = workspace.Create())
        {
            await ListAsync(second, sent);
            File.WriteAllBytes(whole, kept);
            await CutAsync(second, sent, 30);
        }

        using var transfer = workspace.Create();
        await transfer.RecoverAsync();

        Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
        Assert.Equal(30, transfer.Status.Have);
        Assert.False(File.Exists(whole));
    }

    // A link is never followed, neither to read what is there nor to write or delete through it.
    [Theory]
    [InlineData("Orchard/data")]
    [InlineData("Orchard")]
    public async Task ALinkWhereAFolderBelongsGoesAndWhatItLeadsToStays(string at)
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        await SendAllButAsync(workspace, sent, sent.Line.Length - 5);
        var outside = Path.Combine(workspace.Container, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "the player's");
        var link = workspace.InNew(at);
        if (Directory.Exists(link))
        {
            Directory.Delete(link, recursive: true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Assert.True(LinkSupport.TryCreateFolderLink(link, outside), "No link could be made.");
        using var transfer = workspace.Create();

        await BrowseAsync(transfer, sent);

        workspace.AssertArrived(sent);
        Assert.Equal(["keep.txt"], Directory.GetFileSystemEntries(outside).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AFolderAndAFileThatStandInTheWayGo()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);

        // Where "game.exe" belongs there is a folder, and where the folder "data" belongs a file.
        Directory.CreateDirectory(workspace.InNew("Orchard/game.exe/inside"));
        File.WriteAllText(workspace.InNew("Orchard/data"), "in the way");

        await BrowseAsync(transfer, sent);

        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task AFileThatLostBytesIsSentAgainFromItsNewEnd()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        await CutAsync(transfer, sent, 15);

        // 12 bytes of "game.exe" and 3 of "data/a.bin" are there; the latter shrinks behind the app's back.
        using (var file = File.OpenWrite(workspace.InNew("Orchard/data/a.bin")))
        {
            file.SetLength(1);
        }

        var reply = await PartAsync(transfer, sent);

        Assert.Equal(TransferRefusal.Failed, reply.Refusal);
        Assert.Equal((13L, 13L), (reply.Status.At, reply.Status.Have));
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task ACancelledListLeavesWhatTheMemorySaysTrue()
    {
        var (before, now) = Changed();
        using var workspace = new TransferWorkspace();
        await SendAllButAsync(workspace, before, 10);
        using var transfer = workspace.Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => transfer.TakeListAsync(now.Json, cancelled.Token));
        await transfer.RecoverAsync();

        Assert.Equal(before.Line.Length - 10, transfer.Status.Have);
        await BrowseAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    // Ends the app at each change that the work makes, one after the other, and lets a new object finish.
    private static async Task<int> EndAtEveryChangeAsync(
        bool after,
        Sent sent,
        Func<TransferWorkspace, Transfer, Func<bool>, Task> work,
        Func<TransferWorkspace, Task>? prepare = null)
    {
        for (var at = 1; ; at++)
        {
            using var workspace = new TransferWorkspace();
            if (prepare is not null)
            {
                await prepare(workspace);
            }

            var files = new EndingTransferOps(at, after);
            using (var transfer = workspace.Create(files))
            {
                await work(workspace, transfer, () => files.Ended);
            }

            workspace.AssertImportWholeOrEmpty(sent);
            using var next = workspace.Create();
            await next.RecoverAsync();
            workspace.AssertImportWholeOrEmpty(sent);
            if (!workspace.HasArrived(sent))
            {
                await BrowseAsync(next, sent);
            }

            workspace.AssertArrived(sent);
            Assert.DoesNotContain(
                Directory.GetFileSystemEntries(workspace.Receiving, "*", SearchOption.AllDirectories),
                entry => Path.GetFileName(entry) != "new");
            if (!files.Reached)
            {
                return at - 1;
            }
        }
    }

    private static async Task CutAsync(Transfer transfer, Sent sent, long after) =>
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PartAsync(transfer, sent, stopAfter: after));

    // Sends a transfer but its last bytes, and ends the run of the app.
    private static async Task SendAllButAsync(TransferWorkspace workspace, Sent sent, long missing)
    {
        using var transfer = workspace.Create();
        var reply = await ListAsync(transfer, sent);
        Assert.Null(reply.Refusal);
        await CutAsync(transfer, sent, sent.Line.Length - missing);
    }

    // What is on the disk when the app ends between the last byte and the move into the Import folder.
    private static async Task LeaveWholeAsync(TransferWorkspace workspace, Sent sent)
    {
        workspace.GameRuns = false;
        var files = new EndingTransferOps();
        using (var probe = workspace.Create(files))
        {
            await BrowseAsync(probe, sent);
        }

        var move = files.Changes.IndexOf("move Orchard Orchard") + 1;
        Assert.True(move > 0, string.Join('\n', files.Changes));
        Directory.Delete(Path.Combine(workspace.Imported, "Orchard"), recursive: true);
        using var transfer = workspace.Create(new EndingTransferOps(move));
        await ListAsync(transfer, sent);
        var reply = await PartAsync(transfer, sent);
        Assert.Equal(TransferRefusal.Failed, reply.Refusal);
        Assert.True(File.Exists(Path.Combine(workspace.Receiving, "whole.json")));
    }

    // A folder as it was, and as it is now: a file of the same size with another content, one more, one less, a
    // file that became a folder and a folder that became a file.
    private static (Sent Before, Sent Now) Changed()
    {
        var before = new Sent(
            "Orchard",
            [
                Sent.File("game.exe", 12),
                Sent.File("data/old.bin", 8),
                Sent.File("data/same.bin", 9),
                Sent.File("data/swap", 5),
                Sent.File("dir/x", 4),
                Sent.File("dir/y", 3),
                Sent.File("empty", 0),
                Sent.File("tail.dat", 20),
            ]);
        var now = new Sent(
            "Orchard",
            [
                Sent.File("game.exe", 12),
                Sent.File("data/old.bin", 8, time: 2_000, version: 1),
                Sent.File("data/same.bin", 9),
                Sent.File("data/swap/in.bin", 6),
                Sent.File("dir", 7),
                Sent.File("new.bin", 5),
                Sent.File("empty", 0),
                Sent.File("tail.dat", 20),
            ]);
        return (before, now);
    }

    private static long Length(string path) => new FileInfo(path).Length;

    private static long[] LengthsIn(TransferWorkspace workspace, params string[] paths) =>
        [.. paths.Select(path => Length(workspace.InNew(path)))];
}
