// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Receiving;
using Paneport.Core.Storage;
using Xunit;
using static Paneport.Core.Tests.Receiving.TransferWorkspace;

namespace Paneport.Core.Tests.Receiving;

// The transfer itself: lists, parts, the question, the room on the phone, sessions and deletion.
public sealed class TransferTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFolderArrivesInOneStepByteForByte()
    {
        var sent = new Sent(
            "果园 Orchard",
            [
                Sent.File("game.exe", 700_000),
                Sent.File(new string('n', 200) + ".dat", 5),
                Sent.File("数据/子目录/文件.bin", 300_000),
            ]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();

        var status = (await ListAsync(transfer, sent)).Status;

        Assert.Equal((TransferStep.Receiving, 1, "果园 Orchard"), (status.Step, status.List, status.Name));
        Assert.Equal((0L, 1_000_005L, 0L, 1_000_005L), (status.At, status.Until, status.Have, status.Total));
        Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
        Assert.True(workspace.Marks.IsExcluded(workspace.Receiving));

        // Pieces that are larger than those between two looks for a session.
        var bytes = new PartOf(sent.Line, 0, sent.Line.Length) { Piece = 600_000 };
        var reply = await transfer.TakePartAsync(1, 0, sent.Line.Length, bytes, Token);

        Assert.Null(reply.Refusal);
        Assert.Equal(TransferStep.Done, reply.Status.Step);
        Assert.Equal((sent.Line.Length, sent.Line.Length), (reply.Status.Have, reply.Status.Total));
        Assert.Equal(Path.Combine(workspace.Imported, sent.Name), reply.Status.ArrivedAt);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task PartsOfEveryLengthBringTheSameFiles()
    {
        var sent = Sent.Orchard();
        for (var most = 1; most <= sent.Line.Length; most++)
        {
            using var workspace = new TransferWorkspace();
            using var transfer = workspace.Create();
            await ListAsync(transfer, sent);

            await FinishAsync(transfer, sent, most);

            workspace.AssertArrived(sent);
        }
    }

    [Fact]
    public async Task AFolderOfEmptyFilesIsDoneWithItsList()
    {
        var sent = new Sent("Orchard", [Sent.File("game.exe", 0), Sent.File("data/empty", 0)]);
        using var workspace = new TransferWorkspace { FreeBytes = 0 };
        using var transfer = workspace.Create();

        var reply = await ListAsync(transfer, sent);

        // Nothing has to find room, so a full phone is no reason to refuse it.
        Assert.Null(reply.Refusal);
        Assert.Equal(TransferStep.Done, reply.Status.Step);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Theory]
    [InlineData(false, "Orchard", "Orchard 2")]
    [InlineData(true, "Orchard.zip", "Orchard 2.zip")]
    public async Task WhatIsInTheImportFolderAlreadyIsNotReplaced(bool isZip, string name, string second)
    {
        var sent = new Sent(name, [Sent.File(isZip ? name : "game.exe", 30)], isZip);
        using var workspace = new TransferWorkspace();
        var there = Path.Combine(workspace.Imported, name.ToUpperInvariant());
        File.WriteAllText(there, "the player's");
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);

        var status = await FinishAsync(transfer, sent);

        Assert.Equal(isZip, status.IsZip);
        Assert.Equal(Path.Combine(workspace.Imported, second), status.ArrivedAt);
        Assert.Equal("the player's", File.ReadAllText(there));
        AssertHolds(status.ArrivedAt!, sent);
    }

    [Fact]
    public async Task TheImportFolderIsMadeWhenItHasGone()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        Directory.Delete(workspace.Imported);
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);

        await FinishAsync(transfer, sent);

        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task APartThatIsNotTheNextOneIsRefusedUnread()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        await PartAsync(transfer, sent, most: 5);
        var total = sent.Line.Length;

        foreach (var (list, at, length, refusal) in new[]
        {
            (1, 0L, 5L, TransferRefusal.Position),
            (1, 6L, 5L, TransferRefusal.Position),
            (1, 5L, 0L, TransferRefusal.Position),
            (1, 5L, total - 4L, TransferRefusal.Position),
            (1, 5L, long.MaxValue, TransferRefusal.Position),
            (0, 5L, 5L, TransferRefusal.NoList),
            (2, 5L, 5L, TransferRefusal.NoList),
        })
        {
            var bytes = new PartOf(sent.Line, 0, total);

            var reply = await transfer.TakePartAsync(list, at, length, bytes, Token);

            Assert.Equal(refusal, reply.Refusal);
            Assert.Equal((5L, (long)total, 5L), (reply.Status.At, reply.Status.Until, reply.Status.Have));
            Assert.Equal(0, bytes.Given);
        }
    }

    [Fact]
    public async Task TwoPartsAtOnceAreTakenOneAfterTheOther()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new PartOf(sent.Line, 0, 20)
        {
            Before = async (given, token) =>
            {
                if (given == 14)
                {
                    reached.TrySetResult();
                    await go.Task.WaitAsync(token);
                }
            },
        };
        var first = transfer.TakePartAsync(1, 0, 20, waiting, Token);
        await reached.Task.WaitAsync(Token);

        var second = transfer.TakePartAsync(1, 0, 20, new PartOf(sent.Line, 0, 20), Token);

        // What has arrived counts while the part is still under way.
        Assert.Equal((14L, 14L), (transfer.Status.At, transfer.Status.Have));
        go.SetResult();
        Assert.Null((await first).Refusal);
        var reply = await second;
        Assert.Equal(TransferRefusal.Position, reply.Refusal);
        Assert.Equal(20, reply.Status.At);
    }

    [Fact]
    public async Task ACancelledPartKeepsWhatWasWritten()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var bytes = new PartOf(sent.Line, 0, 30)
        {
            Before = async (given, _) =>
            {
                if (given == 14)
                {
                    await cancelled.CancelAsync();
                }
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => transfer.TakePartAsync(1, 0, 30, bytes, cancelled.Token));

        Assert.Equal((14L, 14L), (transfer.Status.At, transfer.Status.Have));
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task TheSameListInAnotherOrderKeepsEverything()
    {
        var sent = Sent.Orchard();
        var turned = new Sent("Orchard", [.. sent.Files.Reverse()]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        await PartAsync(transfer, sent, most: 40);

        var status = (await ListAsync(transfer, turned)).Status;

        Assert.Equal((TransferStep.Receiving, 2, 40L), (status.Step, status.List, status.Have));
        await FinishAsync(transfer, turned);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AGameOfFilesAndEmptyFoldersArrivesWithThem()
    {
        var sent = Sent.Orchard().As(null, "saves", "data/deep/slots", "果园/空", "logs/old/2026");
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();

        await BrowseAsync(transfer, sent);

        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    // A change of the empty folders alone loses nothing, so nothing is asked.
    [Fact]
    public async Task AnUnfinishedTransferTakesOtherEmptyFoldersWithoutAQuestion()
    {
        var before = Sent.Orchard().As(null, "saves", "logs");
        var now = before.As(null, "saves", "dumps");
        using var workspace = new TransferWorkspace();
        using (var first = workspace.Create())
        {
            await ListAsync(first, before);
            await PartAsync(first, before, most: 40);

            var status = (await ListAsync(first, now)).Status;

            Assert.Equal((TransferStep.Receiving, 40L), (status.Step, status.Have));
        }

        // The list on the disk is the new one, also for the next run.
        using var transfer = workspace.Create();
        await BrowseAsync(transfer, now);
        workspace.AssertArrived(now);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task OneEmptyFolderMoreThanLastTimeIsATransferOfItsOwn()
    {
        var before = Sent.Orchard().As("00000000000000a1");
        var now = before.As("00000000000000a2", "saves");
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await BrowseAsync(transfer, before);

        await ListAsync(transfer, now);
        await FinishAsync(transfer, now);

        TransferWorkspace.AssertHolds(Path.Combine(workspace.Imported, "Orchard"), before);
        TransferWorkspace.AssertHolds(Path.Combine(workspace.Imported, "Orchard 2"), now);
    }

    // The browser's page did not hear that all had arrived, and sends its list again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheListOfWhatArrivedLastIsAnsweredWithDone(bool wentOn)
    {
        var sent = Sent.Orchard().As("0123456789abcdef");
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await BrowseAsync(transfer, sent);
        if (wentOn)
        {
            transfer.ForgetArrival();
        }

        var seen = transfer.Status;
        workspace.GameRuns = true;

        var reply = await ListAsync(transfer, sent);

        Assert.Null(reply.Refusal);
        Assert.Equal(
            (TransferStep.Done, "Orchard", (long)sent.Line.Length),
            (reply.Status.Step, reply.Status.Name, reply.Status.Have));
        Assert.Equal(seen, transfer.Status);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Theory]
    [InlineData("0000000000000002")]
    [InlineData(null)]
    public async Task TheSameListOfAnotherChoiceIsANewTransfer(string? choice)
    {
        var sent = Sent.Orchard().As("0000000000000001");
        var again = sent.As(choice);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await BrowseAsync(transfer, sent);

        var reply = await ListAsync(transfer, again);

        Assert.Equal((TransferStep.Receiving, 0L), (reply.Status.Step, reply.Status.Have));
        await FinishAsync(transfer, again);
        TransferWorkspace.AssertHolds(Path.Combine(workspace.Imported, "Orchard"), sent);
        TransferWorkspace.AssertHolds(Path.Combine(workspace.Imported, "Orchard 2"), again);
    }

    // The page can let a folder go while its list is on its way, which leaves a transfer with nothing in it.
    [Theory]
    [InlineData("Meadow", false)]
    [InlineData("orchard", false)]
    [InlineData("Orchard", true)]
    public async Task ATransferOfWhichNothingHasArrivedGivesWay(string name, bool isZip)
    {
        var other = new Sent(
            isZip ? name + ".zip" : name, [Sent.File(isZip ? name + ".zip" : "game.exe", 8)], isZip);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, Sent.Orchard());

        var reply = await ListAsync(transfer, other);

        Assert.Equal((null, TransferStep.Receiving, other.Name), (reply.Refusal, reply.Status.Step, reply.Status.Name));
        await FinishAsync(transfer, other);
        workspace.AssertArrived(other);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task ATransferOfWhichNothingHasArrivedIsNotSpokenOf()
    {
        using var workspace = new TransferWorkspace();
        using (var first = workspace.Create())
        {
            await ListAsync(first, Sent.Orchard());
        }

        using var transfer = workspace.Create();
        await transfer.RecoverAsync();
        Assert.Equal(TransferStatus.Nothing, transfer.Status);

        // Nor does a list for which there is no room name it.
        workspace.FreeBytes = 0;
        var reply = await ListAsync(transfer, new Sent("Meadow", [Sent.File("game.exe", 8)]));

        Assert.Equal((TransferRefusal.NoSpace, (string?)null), (reply.Refusal, reply.Status.Name));
    }

    // After a new start the last bytes are taken again, which can be all of them. They are on the phone still.
    [Fact]
    public async Task ATransferWhoseBytesAreAllTakenAgainDoesNotGiveWay()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace { TakenAgain = long.MaxValue };
        using (var first = workspace.Create())
        {
            await ListAsync(first, sent);
            await PartAsync(first, sent, most: 15);
        }

        using var transfer = workspace.Create();
        Assert.Equal(0L, (await ListAsync(transfer, sent)).Status.Have);

        var reply = await ListAsync(transfer, new Sent("Meadow", sent.Files));

        Assert.Equal(TransferRefusal.OtherFolder, reply.Refusal);
    }

    // Only a file is added, so nothing that has arrived would be lost.
    [Fact]
    public async Task AListThatLosesNothingIsTakenAtOnce()
    {
        var old = new Sent("Orchard", [Sent.File("game.exe", 10), Sent.File("b", 10), Sent.File("c", 10)]);
        var now = new Sent("Orchard", [old.Files[0], Sent.File("new", 5), old.Files[1], old.Files[2]]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, old);
        await PartAsync(transfer, old, most: 24);

        var status = (await ListAsync(transfer, now)).Status;

        // The new file is next, and the part ends where "b" begins, which is there already.
        Assert.Equal((TransferStep.Receiving, 10L, 15L), (status.Step, status.At, status.Until));
        Assert.Equal((24L, 35L), (status.Have, status.Total));
        await PartAsync(transfer, now);
        Assert.Equal((29L, 35L), (transfer.Status.At, transfer.Status.Until));
        await FinishAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListThatWouldLoseSomethingAsksAndTouchesNothing(bool sendAgain)
    {
        var old = new Sent("Orchard", [Sent.File("game.exe", 10), Sent.File("b", 10), Sent.File("c", 10)]);
        var now = new Sent("Orchard", [old.Files[0], Sent.File("b", 12, time: 2, version: 1)]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, old);
        await PartAsync(transfer, old, most: 25);
        var list = File.ReadAllBytes(Path.Combine(workspace.Receiving, "list.json"));

        var reply = await ListAsync(transfer, now);

        Assert.Null(reply.Refusal);
        Assert.Equal(
            (TransferStep.Asking, 2, 15L, 25L, 30L),
            (reply.Status.Step, reply.Status.List, reply.Status.Lost, reply.Status.Have, reply.Status.Total));
        Assert.Equal(list, File.ReadAllBytes(Path.Combine(workspace.Receiving, "list.json")));
        Assert.Equal(3, Directory.GetFiles(workspace.New, "*", SearchOption.AllDirectories).Length);
        var part = await transfer.TakePartAsync(1, 25, 5, new PartOf(old.Line, 25, 5), Token);
        Assert.Equal(TransferRefusal.NoList, part.Refusal);

        await transfer.AnswerAsync(sendAgain);

        var status = transfer.Status;
        if (!sendAgain)
        {
            Assert.Equal((TransferStep.None, 25L, 30L), (status.Step, status.Have, status.Total));
            await BrowseAsync(transfer, old);
            workspace.AssertArrived(old);
            return;
        }

        Assert.Equal((TransferStep.Receiving, 2, 10L, 22L), (status.Step, status.List, status.Have, status.Total));
        await FinishAsync(transfer, now);
        workspace.AssertArrived(now);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task AZipThatChangedAsksAboutEveryByteThatHasArrived()
    {
        var old = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 100)], isZip: true);
        var now = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 100, time: 2, version: 1)], isZip: true);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, old);
        await PartAsync(transfer, old, most: 60);

        var status = (await ListAsync(transfer, now)).Status;

        Assert.Equal((TransferStep.Asking, 60L), (status.Step, status.Lost));
        await transfer.AnswerAsync(sendAgain: true);
        await FinishAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    [Fact]
    public async Task TheAnswerWaitsWhileAProgramRunsAndWhileThereIsNoRoom()
    {
        var old = new Sent("Orchard", [Sent.File("game.exe", 10)]);
        var now = new Sent("Orchard", [Sent.File("game.exe", 20, time: 2)]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, old);
        await PartAsync(transfer, old, most: 4);
        await ListAsync(transfer, now);

        workspace.GameRuns = true;
        await transfer.AnswerAsync(sendAgain: true);
        Assert.Equal(TransferStep.Asking, transfer.Status.Step);

        workspace.GameRuns = false;
        workspace.FreeBytes = 0;
        await transfer.AnswerAsync(sendAgain: true);
        Assert.Equal(TransferStep.Asking, transfer.Status.Step);
        Assert.True(transfer.Status.Short > 0);

        workspace.FreeBytes = long.MaxValue / 2;
        Assert.Equal(0, transfer.Look().Short);
        await transfer.AnswerAsync(sendAgain: true);
        Assert.Equal((TransferStep.Receiving, 0L), (transfer.Status.Step, transfer.Status.Short));
        await FinishAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    [Fact]
    public async Task AnAnswerWithoutAQuestionDoesNothing()
    {
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();

        await transfer.AnswerAsync(sendAgain: true);
        await transfer.AnswerAsync(sendAgain: false);

        Assert.Equal(TransferStatus.Nothing, transfer.Status);
    }

    [Theory]
    [InlineData("Meadow", false)]
    [InlineData("orchard", false)]
    [InlineData("Orchard", true)]
    public async Task AnotherFolderWaitsUntilTheFirstIsDoneOrDeleted(string name, bool isZip)
    {
        var sent = Sent.Orchard();
        var other = new Sent(
            isZip ? name + ".zip" : name, [Sent.File(isZip ? name + ".zip" : "game.exe", 8)], isZip);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        await PartAsync(transfer, sent, most: 5);

        var reply = await ListAsync(transfer, other);

        Assert.Equal(TransferRefusal.OtherFolder, reply.Refusal);
        Assert.Equal(("Orchard", 5L), (reply.Status.Name, reply.Status.Have));
        await transfer.DeleteAsync();
        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        workspace.AssertNothingLeft();
        await BrowseAsync(transfer, other);
        workspace.AssertArrived(other);
    }

    [Fact]
    public async Task AListThatIsRefusedWritesNothing()
    {
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();

        var reply = await ListAsync(transfer, new Sent("Orchard", [Sent.File("readme.txt", 3)]));

        Assert.Equal((TransferRefusal.NoProgram, TransferStatus.Nothing), (reply.Refusal, reply.Status));
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task AListForWhichThereIsNoRoomIsRefusedAndItsNeedIsKept()
    {
        var sent = Sent.Orchard();
        var total = sent.Line.Length;

        // The bytes, a block for each of the five files that have some, and the room that an import leaves.
        var need = total + (5 * 4096) + (256L * 1024 * 1024);
        using var workspace = new TransferWorkspace { FreeBytes = need - 100 };
        using var transfer = workspace.Create();

        var reply = await ListAsync(transfer, sent);

        Assert.Equal(
            (TransferRefusal.NoSpace, TransferStep.None, 100L),
            (reply.Refusal, reply.Status.Step, reply.Status.Short));
        workspace.AssertNothingLeft();
        workspace.FreeBytes = need - 7;
        Assert.Equal(7, transfer.Look().Short);
        Assert.Equal(7, transfer.Status.Short);
        workspace.FreeBytes = need;
        Assert.Equal(0, transfer.Look().Short);
        await BrowseAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task APhoneThatFillsUpStopsThePartsAndRoomLetsThemGoOn()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace { FreeBytes = null };
        using var transfer = workspace.Create();

        // A free space that is not known counts as enough.
        Assert.Null((await ListAsync(transfer, sent)).Refusal);
        await PartAsync(transfer, sent, most: 15);

        workspace.FreeBytes = 1000;
        var reply = await PartAsync(transfer, sent);

        Assert.Equal(TransferRefusal.NoSpace, reply.Refusal);
        Assert.Equal((TransferStep.Receiving, 15L), (reply.Status.Step, reply.Status.At));
        Assert.True(reply.Status.Short > 0);
        workspace.FreeBytes = long.MaxValue / 2;
        Assert.Equal(0, transfer.Look().Short);
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AWriteThatFailsOnAFullPhoneSaysSo()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var bytes = new PartOf(sent.Line, 0, 30)
        {
            Before = (given, _) =>
            {
                // From here on the phone is full, and the next file cannot be made.
                if (given == 7)
                {
                    workspace.FreeBytes = 0;
                    Directory.CreateDirectory(workspace.InNew("Orchard/data/a.bin"));
                }

                return Task.CompletedTask;
            },
        };

        var reply = await transfer.TakePartAsync(1, 0, 30, bytes, Token);

        Assert.Equal((TransferRefusal.NoSpace, TransferStep.Receiving), (reply.Refusal, reply.Status.Step));
        Assert.Equal((12L, 12L), (reply.Status.At, reply.Status.Have));
        Assert.True(reply.Status.Short > 0);
        workspace.FreeBytes = long.MaxValue / 2;
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task NothingIsTakenWhileAProgramRuns()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace { GameRuns = true };
        using var transfer = workspace.Create();

        Assert.Equal(TransferRefusal.ProgramRuns, (await ListAsync(transfer, sent)).Refusal);
        workspace.AssertNothingLeft();

        workspace.GameRuns = false;
        await ListAsync(transfer, sent);
        workspace.GameRuns = true;
        var bytes = new PartOf(sent.Line, 0, 30);
        var reply = await transfer.TakePartAsync(1, 0, 30, bytes, Token);
        Assert.Equal((TransferRefusal.ProgramRuns, 0L), (reply.Refusal, reply.Status.Have));
        Assert.Equal(0, bytes.Given);
    }

    [Fact]
    public async Task ThePieceThatArrivesAsAProgramStartsIsNotWritten()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var bytes = new PartOf(sent.Line, 0, 30)
        {
            Before = (given, _) =>
            {
                workspace.GameRuns = given == 14;
                return Task.CompletedTask;
            },
        };

        var reply = await transfer.TakePartAsync(1, 0, 30, bytes, Token);

        Assert.Equal((TransferRefusal.ProgramRuns, 14L), (reply.Refusal, reply.Status.Have));
        workspace.GameRuns = false;
        await FinishAsync(transfer, sent);
        workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AProgramThatStartsBeforeTheMoveKeepsEverythingOutOfImport()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var held = await workspace.Gate.EnterAsync(Token);
        var last = PartAsync(transfer, sent);

        // The end waits for the file manager's renames, and looks for a session once it has the gate.
        var whole = Path.Combine(workspace.Receiving, "whole.json");
        while (!File.Exists(whole))
        {
            Assert.False(last.IsCompleted);
            await Task.Delay(5, Token);
        }

        workspace.GameRuns = true;
        held.Dispose();
        var reply = await last;

        Assert.Equal((TransferRefusal.ProgramRuns, TransferStep.Receiving), (reply.Refusal, reply.Status.Step));
        Assert.Equal((reply.Status.Total, reply.Status.Total), (reply.Status.At, reply.Status.Have));
        Assert.Empty(Directory.GetFileSystemEntries(workspace.Imported));
        Assert.False(File.Exists(whole));

        // The page then sends its list once more, and all is there.
        workspace.GameRuns = false;
        var again = await ListAsync(transfer, sent);
        Assert.Equal(TransferStep.Done, again.Status.Step);
        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task ADeletionEndsThePartThatRunsAndTakesNoMore()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bytes = new PartOf(sent.Line, 0, 30)
        {
            Before = async (given, token) =>
            {
                if (given == 14)
                {
                    reached.TrySetResult();
                    await Task.Delay(Timeout.Infinite, token);
                }
            },
        };
        var part = transfer.TakePartAsync(1, 0, 30, bytes, Token);
        await reached.Task.WaitAsync(Token);

        await transfer.DeleteAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => part);
        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        workspace.AssertNothingLeft();
        var next = await transfer.TakePartAsync(1, 14, 5, new PartOf(sent.Line, 14, 5), Token);
        Assert.Equal(TransferRefusal.NoList, next.Refusal);
    }

    [Fact]
    public async Task ADeletionDropsAQuestion()
    {
        var old = new Sent("Orchard", [Sent.File("game.exe", 10)]);
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, old);
        await PartAsync(transfer, old, most: 4);
        await ListAsync(transfer, new Sent("Orchard", [Sent.File("game.exe", 10, time: 2)]));

        await transfer.DeleteAsync();
        await transfer.AnswerAsync(sendAgain: true);

        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task WhatHasArrivedWholeStaysAndDoneIsForgottenOnRequest()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        transfer.ForgetArrival();
        Assert.Equal(TransferStep.Receiving, transfer.Status.Step);
        await FinishAsync(transfer, sent);

        await transfer.DeleteAsync();

        Assert.Equal(TransferStep.Done, transfer.Status.Step);
        workspace.AssertArrived(sent);
        transfer.ForgetArrival();
        Assert.Equal(TransferStatus.Nothing, transfer.Status);

        // A list after that begins anew, under the next number.
        var status = (await ListAsync(transfer, sent)).Status;
        Assert.Equal((TransferStep.Receiving, 2, 0L), (status.Step, status.List, status.Have));
    }

    [Fact]
    public async Task ADeletionThatFailsKeepsTheStatusTrue()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using (var first = workspace.Create())
        {
            await ListAsync(first, sent);
            await PartAsync(first, sent, most: 20);
        }

        // The list goes, and then the first file does not.
        using var transfer = workspace.Create(new EndingTransferOps(at: 2, once: true));

        await transfer.DeleteAsync();

        Assert.Equal(TransferStatus.Nothing, transfer.Status);
        workspace.AssertNothingLeft();
    }

    // The part that asks for the gate after a deletion was asked for must not write before the deletion does.
    [Fact]
    public async Task APartThatComesWhileADeletionWaitsIsRefused()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new PartOf(sent.Line, 0, 30)
        {
            Before = async (given, token) =>
            {
                if (given == 14)
                {
                    await using var registration = token.Register(() => ended.TrySetResult());
                    reached.TrySetResult();

                    // It holds the gate for a while after it was told to end, as a long write does.
                    await go.Task.WaitAsync(Token);
                }
            },
        };
        var first = transfer.TakePartAsync(1, 0, 30, slow, Token);
        await reached.Task.WaitAsync(Token);
        var deletion = transfer.DeleteAsync();
        await ended.Task.WaitAsync(Token);

        var bytes = new PartOf(sent.Line, 14, 5);
        var second = transfer.TakePartAsync(1, 14, 5, bytes, Token);
        go.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal(TransferRefusal.NoList, (await second).Refusal);
        Assert.Equal(0, bytes.Given);
        await deletion;
        workspace.AssertNothingLeft();
    }

    // The room that counts after a list could not be written is that of the new list, not of the old one.
    [Fact]
    public async Task AListThatCannotBeWrittenOnAFullPhoneSaysSo()
    {
        var old = new Sent("Orchard", [Sent.File("game.exe", 10)]);
        var now = new Sent("Orchard", [old.Files[0], Sent.File("more", 5)]);
        using var workspace = new TransferWorkspace();
        using (var first = workspace.Create())
        {
            // A program that starts before the move leaves everything there, so the old list needs no room.
            await ListAsync(first, old);
            var held = await workspace.Gate.EnterAsync(Token);
            var last = PartAsync(first, old);
            while (!File.Exists(Path.Combine(workspace.Receiving, "whole.json")))
            {
                Assert.False(last.IsCompleted);
                await Task.Delay(5, Token);
            }

            workspace.GameRuns = true;
            held.Dispose();
            await last;
            workspace.GameRuns = false;
        }

        // The one change is the making of the new list's draft.
        var files = new EndingTransferOps(at: 1, once: true) { AtTheChange = () => workspace.FreeBytes = 1 };
        using var transfer = workspace.Create(files);

        var reply = await ListAsync(transfer, now);

        Assert.Equal((TransferRefusal.NoSpace, TransferStep.None), (reply.Refusal, reply.Status.Step));
        Assert.True(reply.Status.Short > 0);
        Assert.Equal(["create draft"], files.Changes);
        workspace.FreeBytes = long.MaxValue / 2;
        await BrowseAsync(transfer, now);
        workspace.AssertArrived(now);
    }

    [Fact]
    public async Task AWholeListThatCouldNotBeDeletedDoesNotHoldTheEndUp()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create();
        await ListAsync(transfer, sent);
        File.WriteAllText(Path.Combine(workspace.Receiving, "whole.json"), "left over");

        await FinishAsync(transfer, sent);

        workspace.AssertArrived(sent);
        workspace.AssertNothingLeft();
    }

    [Fact]
    public async Task TheLogHoldsNoNameAndNoPath()
    {
        var sent = Sent.Orchard();
        using var workspace = new TransferWorkspace();
        using var transfer = workspace.Create(new EndingTransferOps(at: 4, once: true));
        await BrowseAsync(transfer, sent);
        await ListAsync(transfer, sent);
        await PartAsync(transfer, sent, most: 20);
        File.WriteAllText(Path.Combine(workspace.Receiving, "list.json"), "{");
        File.WriteAllText(workspace.InNew("secret-name.bin"), "x");
        using var next = workspace.Create();
        await next.RecoverAsync();

        var lines = workspace.Log.Lines.Select(line => line.Message).ToList();

        Assert.NotEmpty(lines);
        string[] never = ["Orchard", "game", "data", "果园", "secret", "paneport-receive", "list.json"];
        Assert.All(
            lines,
            line => Assert.DoesNotContain(never, word => line.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }
}
