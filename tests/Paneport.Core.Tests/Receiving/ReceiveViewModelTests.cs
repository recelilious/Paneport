// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

/// <summary>
/// The app's page that receives from a computer, over the real server and transfer.
/// </summary>
public sealed class ReceiveViewModelTests : IAsyncLifetime
{
    private readonly ReceiverRig _rig = new();
    private readonly List<PageSender> _senders = [];
    private readonly List<ReceiveViewModel> _pages = [];
    private FileReceiver _phone = null!;

    // How often the page was closed by its way back.
    private int _closed;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TransferWorkspace Workspace => _rig.Workspace;

    private ReceiveServerStatus Server => _phone.Server.Status;

    public ValueTask InitializeAsync()
    {
        _phone = _rig.Create();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var page in _pages)
        {
            Hide(page);
        }

        _senders.ForEach(sender => sender.Dispose());
        await _rig.DisposeAsync();
    }

    [Fact]
    public void ItShowsTheAddressAndTheCodeOnceThePhoneListens()
    {
        var page = new ReceiveViewModel(_phone, Workspace.Log);
        Assert.Equal((ReceiveStep.Opening, ReceiveTexts.Opening), (page.Step, page.Text));

        page = Show();

        Assert.Equal((ReceiveStep.Waiting, ReceiveTexts.Waiting), (page.Step, page.Text));
        Assert.Equal((Server.Address, Server.Code), (page.Address, page.Code));
        Assert.StartsWith($"http://{ReceiverRig.Own.Address}:", page.Address, StringComparison.Ordinal);
        Assert.Equal((ReceiveTexts.SameNetwork, ReceiveTexts.Help), (page.Note, page.Help));
        Assert.Equal((null, null, false), (page.MainButton, page.SecondButton, page.AsksToLeave));
        Assert.Equal((string.Empty, null), (page.UnfinishedText, page.Question));
    }

    [Fact]
    public async Task AComputerConnectsAndSendsAndTheSheetGoesOnOnceItHeardThatAllArrived()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        Tick();
        Assert.Equal(
            (ReceiveStep.Connected, ReceiveTexts.Connected, ReceiveTexts.ChooseThere), (page.Step, page.Text, page.Note));
        Assert.Equal((ReceiveTexts.NewCode, null), (page.MainButton!.Text, page.SecondButton));
        Assert.Equal((string.Empty, string.Empty, string.Empty), (page.Address, page.Code, page.Help));

        var answer = await computer.ListAsync(sent);
        answer = await computer.NextAsync(sent, answer, 100_000);
        Tick();

        Assert.Equal((ReceiveStep.Receiving, "Orchard"), (page.Step, page.Name));
        Assert.Equal(ReceiveTexts.Receiving, page.Text);
        Assert.Equal((0.1, "100.0 KB of 1.0 MB"), (page.Progress, page.ProgressText));
        Assert.True(page.AsksToLeave);
        Assert.Null(page.Arrived);

        _ = await computer.FinishAsync(sent, answer);
        await ReceiverRig.UntilAsync(() => Server.HasToldDone);
        Tick();

        Assert.Equal(
            new ArrivedFiles("Orchard", Path.Combine(Workspace.Imported, "Orchard"), IsZip: false), page.Arrived);
        Assert.Equal((ReceiveStep.Receiving, 1.0, false), (page.Step, page.Progress, page.AsksToLeave));
        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task ABrowserThatIsNotToldThatAllArrivedIsWaitedForFiveSeconds()
    {
        var sent = new Sent("Orchard", [Sent.File("game.exe", 100), Sent.File("data/a.bin", 1_000)]);
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 600);

        // A list without the second file is all there, once what does not belong to it is thrown
        // away.
        var shorter = new Sent("Orchard", [sent.Files[0]]);
        var asking = await computer.ListAsync(shorter);
        Assert.Equal("asking", asking.Step);
        await _phone.Transfer.AnswerAsync(sendAgain: true);
        Tick();
        Assert.Equal((ReceiveStep.Receiving, ReceiveTexts.Arrived, null), (page.Step, page.Text, page.Arrived));

        Tick(TimeSpan.FromSeconds(3));
        Assert.Null(page.Arrived);
        Tick(TimeSpan.FromSeconds(2));

        Assert.Equal("Orchard", page.Arrived!.Name);
    }

    [Fact]
    public async Task AComputerThatIsNotHeardForTenSecondsIsCutOffUntilItIsHeardAgain()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);

        Tick(TimeSpan.FromSeconds(10));
        Assert.Equal(ReceiveStep.Receiving, page.Step);
        Tick(TimeSpan.FromSeconds(1));

        Assert.Equal(
            (ReceiveStep.CutOff, ReceiveTexts.CutOff, ReceiveTexts.ComesBack, "Orchard"),
            (page.Step, page.Text, page.Note, page.Name));
        Assert.Equal(("100.0 KB of 1.0 MB", ReceiveTexts.NewCode), (page.ProgressText, page.MainButton!.Text));
        Assert.True(page.AsksToLeave);

        _ = await computer.StateAsync();
        Tick();
        Assert.Equal(ReceiveStep.Receiving, page.Step);
    }

    // Its page was loaded again, or let the folder go.
    [Fact]
    public async Task ABrowserThatAsksAndSendsNothingForTwentySecondsIsOnlyConnected()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        var answer = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        for (var time = 0; time < 10; time++)
        {
            Tick(TimeSpan.FromSeconds(2));
            _ = await computer.StateAsync();
        }

        Assert.Equal((ReceiveStep.Receiving, null), (page.Step, page.SecondButton));
        Tick();

        // The line about the unfinished folder says what to choose on the computer.
        Assert.Equal((ReceiveStep.Connected, string.Empty), (page.Step, page.Note));
        Assert.Equal(ReceiveTexts.Unfinished(false, "Orchard"), page.UnfinishedText);
        Assert.Equal(ReceiveTexts.DeleteArrived, page.SecondButton!.Text);
        Assert.False(page.AsksToLeave);
        Press(page.SecondButton);
        Assert.NotNull(page.Question);

        // It goes on after all, and what was asked about is no longer there to delete.
        _ = await computer.NextAsync(sent, answer, 100_000);
        Tick();
        Assert.Equal((ReceiveStep.Receiving, null, null), (page.Step, page.SecondButton, page.Question));
    }

    [Fact]
    public async Task TheTimeForTheRestFollowsTheSpeed()
    {
        var sent = new Sent("Orchard", [Sent.File("game.exe", 10_000_000)]);
        var page = Show();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        Tick();
        Assert.Equal("0 B of 10.0 MB", page.ProgressText);

        answer = await computer.NextAsync(sent, answer, 10_000);
        Tick();
        Assert.Equal("10.0 KB of 10.0 MB, 17 minutes left", page.ProgressText);

        _ = await computer.NextAsync(sent, answer, 1_000_000);
        Tick();
        Assert.EndsWith(", Less than a minute left", page.ProgressText, StringComparison.Ordinal);
    }

    // A transfer still awaits its parts after the session that began it has ended.
    [Fact]
    public async Task AfterANewCodeTheListOfBeforeIsUnfinishedAndNotUnderWay()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        Tick();
        var code = Server.Code;

        Tick(TimeSpan.FromSeconds(11));
        Press(page.MainButton!);

        Assert.NotEqual(code, Server.Code);
        var unfinished = ReceiveTexts.Unfinished(false, "Orchard");
        Assert.Equal((ReceiveStep.Waiting, unfinished), (page.Step, page.UnfinishedText));
        Assert.True(page.SecondButton!.IsDestructive);
        Assert.False(page.AsksToLeave);

        _ = await ConnectAsync();
        Tick();
        Assert.Equal((ReceiveStep.Connected, unfinished), (page.Step, page.UnfinishedText));
    }

    [Fact]
    public async Task AnotherFolderIsRefusedAndTheUnfinishedOneCanBeDeleted()
    {
        var sent = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 1_000)], isZip: true);
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 400);
        var other = await computer.ListAsync(new Sent("Meadow", [Sent.File("game.exe", 5)]));
        Assert.Equal("otherFolder", other.Error);
        Tick();

        var unfinished = ReceiveTexts.Unfinished(true, "Orchard.zip");
        Assert.Equal((ReceiveStep.Connected, unfinished), (page.Step, page.UnfinishedText));
        Assert.Equal(ReceiveTexts.DeleteArrived, page.SecondButton!.Text);

        // The button only asks.
        Press(page.SecondButton);
        var question = page.Question!;
        Assert.Equal(
            (ReceiveTexts.DeleteQuestion, ReceiveTexts.SentFromTheStart("Orchard.zip", "400 B"), true),
            (question.Title, question.Text, question.IsDestructive));
        Press(question.No);
        Tick();
        Assert.Equal((null, 400L, unfinished), (page.Question, _phone.Transfer.Status.Have, page.UnfinishedText));

        Press(page.SecondButton);
        Press(page.Question!.Yes);
        _rig.Ui.RunUntil(() => page.UnfinishedText.Length == 0, Token);

        Assert.Equal((ReceiveStep.Connected, null, null), (page.Step, page.SecondButton, page.Question));
        Workspace.AssertNothingLeft();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangedFolderIsAskedAbout(bool sendAgain)
    {
        var sent = Orchard();
        var changed = new Sent("Orchard", [Sent.File("game.exe", 800_000, 2_000, 1), sent.Files[1]]);
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        _ = await computer.ListAsync(changed);
        Tick();

        Assert.Equal((ReceiveStep.FolderChanged, "Orchard"), (page.Step, page.Name));

        // The player takes their time, and the browser's time to send begins with the answer.
        Tick(TimeSpan.FromSeconds(30));
        _ = await computer.StateAsync();
        Assert.Equal(
            (ReceiveTexts.Differs(false), ReceiveTexts.WhatGoes("Orchard", "100.0 KB", "100.0 KB")),
            (page.Text, page.Note));
        Assert.Equal(
            (ReceiveTexts.SendAgain, ReceiveTexts.NotNow), (page.MainButton!.Text, page.SecondButton!.Text));

        Press(sendAgain ? page.MainButton : page.SecondButton);
        _rig.Ui.RunUntil(() => page.Step != ReceiveStep.FolderChanged, Token);

        Assert.Equal(sendAgain ? ReceiveStep.Receiving : ReceiveStep.Connected, page.Step);
        Assert.Equal(sendAgain ? "0 B of 801.0 KB" : string.Empty, page.ProgressText);
    }

    [Theory]
    [InlineData(false, "This folder is not the same as before")]
    [InlineData(true, "This zip is not the same as before")]
    public async Task TheQuestionSaysThatWhatNoLongerFitsIsDeleted(bool zip, string before)
    {
        var name = zip ? "Orchard.zip" : "Orchard";
        var file = zip ? name : "game.exe";
        var page = Show();
        var computer = await ConnectAsync();
        var sent = new Sent(name, [Sent.File(file, 1_000)], zip);
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 400);
        _ = await computer.ListAsync(new Sent(name, [Sent.File(file, 900, 2_000, 1)], zip));
        Tick();

        var what =
            $"Of the 400 B of {name} that arrived, 400 B no longer fit and will be deleted. What is missing is then sent.";
        Assert.Equal((before, what), (page.Text, page.Note));
        Assert.Equal("Go on", page.MainButton!.Text);
    }

    // The browser was loaded again and chose another version just before the tap.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAnswerCountsOnlyForTheQuestionThatThePageShows(bool goOn)
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 999_500);
        _ = await computer.ListAsync(
            new Sent("Orchard", [sent.Files[0], Sent.File("data/a.bin", 1_000, 2_000, 1)]));
        Tick();
        Assert.Equal(ReceiveTexts.WhatGoes("Orchard", "500 B", "999.5 KB"), page.Note);

        // Another question takes the place of that one, and the page has not looked yet.
        var other = await computer.ListAsync(
            new Sent("Orchard", [Sent.File("game.exe", 999_000, 2_000, 1), sent.Files[1]]));
        Assert.Equal("asking", other.Step);
        Answer(goOn ? page.MainButton! : page.SecondButton!);

        var status = _phone.Transfer.Status;
        Assert.Equal((TransferStep.Asking, 999_500L), (status.Step, status.Have));
        Assert.Equal(ReceiveStep.FolderChanged, page.Step);
        Assert.Equal(ReceiveTexts.WhatGoes("Orchard", "999.0 KB", "999.5 KB"), page.Note);

        // Now the player has read it, and the answer counts.
        Answer(goOn ? page.MainButton! : page.SecondButton!);
        Assert.Equal(goOn ? ReceiveStep.Receiving : ReceiveStep.Connected, page.Step);
    }

    [Fact]
    public async Task TheQuestionStaysOnAFullPhoneAndSaysWhatIsMissing()
    {
        var sent = Orchard();
        var changed = new Sent("Orchard", [Sent.File("game.exe", 800_000, 2_000, 1), sent.Files[1]]);
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        _ = await computer.ListAsync(changed);
        Workspace.FreeBytes = 0;
        Tick();

        var asked = page.Note;
        Press(page.MainButton!);
        _rig.Ui.RunUntil(() => page.Note != asked, Token);

        Assert.Equal((ReceiveStep.FolderChanged, ReceiveTexts.SendAgain), (page.Step, page.MainButton!.Text));
        Assert.Equal(
            asked + " " + ReceiveTexts.AlsoShort(LibraryText.Size(_phone.Transfer.Status.Short)), page.Note);
    }

    [Fact]
    public async Task APhoneWithTooLittleRoomSaysHowMuchToFree()
    {
        var page = Show();
        var computer = await ConnectAsync();
        Workspace.FreeBytes = 0;

        var refused = await computer.ListAsync(Orchard());
        Assert.Equal("noSpace", refused.Error);
        Tick();

        var missing = LibraryText.Size(_phone.Transfer.Status.Short);
        Assert.Equal(
            (ReceiveStep.NoRoom, ReceiveTexts.NoRoom, ReceiveTexts.FreeToGoOn(missing)), (page.Step, page.Text, page.Note));
        Assert.Equal((string.Empty, false), (page.Name, page.AsksToLeave));
        Assert.Equal(ReceiveTexts.NewCode, page.MainButton!.Text);

        Workspace.FreeBytes = long.MaxValue / 2;
        _ = await computer.StateAsync();
        Tick();
        Assert.Equal(ReceiveStep.Connected, page.Step);
    }

    // The player let the folder go in the browser, so there is nothing to free space for.
    [Fact]
    public async Task ARefusedFolderNeedsNoRoomOnceItsBrowserIsSilent()
    {
        var page = Show();
        var computer = await ConnectAsync();
        Workspace.FreeBytes = 0;
        Assert.Equal("noSpace", (await computer.ListAsync(Orchard())).Error);
        Tick(TimeSpan.FromSeconds(9));
        _ = await computer.StateAsync();
        Tick(TimeSpan.FromSeconds(9));
        Assert.Equal(ReceiveStep.NoRoom, page.Step);

        Tick(TimeSpan.FromSeconds(2));
        Assert.Equal((ReceiveStep.Connected, ReceiveTexts.ChooseThere), (page.Step, page.Note));

        Assert.Equal("noSpace", (await computer.ListAsync(Orchard())).Error);
        Tick();
        Assert.Equal(ReceiveStep.NoRoom, page.Step);
    }

    // Its tab is closed or it sleeps, so nothing but the phone itself can find out about the room.
    [Fact]
    public async Task WithTheComputerGoneThePhoneSeesByItselfThatThereIsRoomAgain()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        Workspace.FreeBytes = 0;
        Assert.Equal("noSpace", (await computer.NextAsync(sent, answer, 100_000)).Error);
        computer.Dispose();

        Tick(TimeSpan.FromMinutes(10));
        Assert.Equal((ReceiveStep.NoRoom, ReceiveTexts.NewCode), (page.Step, page.MainButton!.Text));
        _rig.Ui.RunUntil(() => page.AskingForRoom.IsCompleted, Token);

        Workspace.FreeBytes = long.MaxValue / 2;
        Tick();
        _rig.Ui.RunUntil(() => page.Step != ReceiveStep.NoRoom, Token);

        // The computer's silence counts from there.
        Assert.Equal(ReceiveStep.Receiving, page.Step);
        Tick(TimeSpan.FromSeconds(11));
        Assert.Equal(ReceiveStep.CutOff, page.Step);
    }

    [Fact]
    public async Task TheFreeSpaceIsAskedForOffTheUiThreadOnceAtATimeAndNotForAPageThatWasLeft()
    {
        var page = Show();
        var computer = await ConnectAsync();
        Workspace.FreeBytes = 0;
        _ = await computer.ListAsync(Orchard());

        // A volume that is slow to answer.
        using var answered = new ManualResetEventSlim();
        var asked = new ConcurrentQueue<int>();
        var ui = Environment.CurrentManagedThreadId;
        _rig.AsksForRoom = () =>
        {
            asked.Enqueue(Environment.CurrentManagedThreadId);
            if (Environment.CurrentManagedThreadId != ui)
            {
                _ = answered.Wait(TimeSpan.FromSeconds(20), Token);
            }
        };
        Tick(TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => !asked.IsEmpty, TimeSpan.FromSeconds(20)));
        Assert.NotEqual(ui, Assert.Single(asked));
        Assert.False(page.AskingForRoom.IsCompleted);

        Hide(page);
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Workspace.FreeBytes = long.MaxValue / 2;
        answered.Set();
        _rig.Ui.RunUntil(() => page.AskingForRoom.IsCompleted && page.Closing.IsCompleted, Token);

        Assert.Empty(changed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFullPhoneOffersToDeleteWhatIsUnfinishedOnceNothingIsSent(bool another)
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        Workspace.FreeBytes = 0;
        _ = await computer.StateAsync();
        Tick();

        // The browser holds its folder and waits for room.
        Assert.Equal((ReceiveStep.NoRoom, null), (page.Step, page.SecondButton));

        if (another)
        {
            var other = await computer.ListAsync(new Sent("Meadow", [Sent.File("game.exe", 5)]));
            Assert.Equal("otherFolder", other.Error);
            Tick();
        }
        else
        {
            Tick(TimeSpan.FromSeconds(20));
            _ = await computer.StateAsync();
            Tick();
        }

        Assert.Equal((ReceiveStep.NoRoom, ReceiveTexts.DeleteArrived), (page.Step, page.SecondButton!.Text));
        Press(page.SecondButton);
        Assert.Equal(ReceiveTexts.SentFromTheStart("Orchard", "100.0 KB"), page.Question!.Text);
        Press(page.Question.Yes);
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.Connected, Token);

        Workspace.AssertNothingLeft();
    }

    // The browser waits quietly for the answer to its last part, and the move waits for its turn
    // here.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhileThePhoneOnlyFinishesItSaysSoHoweverLongTheComputerIsSilent(bool fails)
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        using var held = Enter();
        var last = computer.NextAsync(sent, answer);
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.IsEnding);

        Tick(TimeSpan.FromMinutes(1));

        Assert.Equal((ReceiveStep.Receiving, ReceiveTexts.Finishing), (page.Step, page.Text));
        Assert.False(page.AsksToLeave);
        Assert.Equal(("1.0 MB of 1.0 MB", null, 1.0), (page.ProgressText, page.MainButton, page.Progress));
        if (fails)
        {
            // A file where the Import folder should be.
            Directory.Delete(Workspace.Imported);
            File.WriteAllBytes(Workspace.Imported, []);
        }

        held.Dispose();
        Assert.Equal(fails ? "failed" : null, (await last).Error);
        Assert.False(_phone.Transfer.Status.IsEnding);
        Tick();

        Assert.Equal(
            (ReceiveStep.Receiving, fails ? ReceiveTexts.Receiving : ReceiveTexts.Arrived), (page.Step, page.Text));
        if (fails)
        {
            // The browser's time begins anew, and one that says nothing more is cut off after all.
            Tick(TimeSpan.FromSeconds(11));
            Assert.Equal(ReceiveStep.CutOff, page.Step);
        }
    }

    [Fact]
    public async Task AZipThatHasArrivedGoesOnAsAFolderDoes()
    {
        var sent = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 1_000)], isZip: true);
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        await ReceiverRig.UntilAsync(() => Server.HasToldDone);

        Tick();

        Assert.Equal((ReceiveStep.Receiving, ReceiveTexts.Arrived), (page.Step, page.Text));
        Assert.Equal(
            new ArrivedFiles("Orchard.zip", Path.Combine(Workspace.Imported, "Orchard.zip"), IsZip: true), page.Arrived);
    }

    [Fact]
    public async Task LeavingWhileFilesArriveAsksFirstAndOnlyTheYesCloses()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        Tick();

        Press(page.LeaveCommand);
        var question = page.Question!;
        Assert.Equal(
            (ReceiveTexts.LeaveQuestion, ReceiveTexts.ArrivedIsKept, false),
            (question.Title, question.Text, question.IsDestructive));
        Press(question.No);
        Assert.Equal((null, 0), (page.Question, _closed));

        // It stays while the files go on to arrive, and the yes closes the page.
        Press(page.LeaveCommand);
        Tick();
        Assert.NotNull(page.Question);
        Press(page.Question.Yes);
        Assert.Equal((null, 1), (page.Question, _closed));
    }

    [Fact]
    public async Task LeavingAsksNothingWhereItStopsNothing()
    {
        var sent = Orchard();
        var page = Show();
        Press(page.LeaveCommand);
        Assert.Equal((null, 1), (page.Question, _closed));

        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        Tick();
        Press(page.LeaveCommand);
        Assert.NotNull(page.Question);

        // The last part came while the question was open. The phone brings that to its end by itself.
        using (Enter())
        {
            var last = computer.NextAsync(sent, answer);
            await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.IsEnding);
            Tick();
            Assert.Null(page.Question);
            Press(page.LeaveCommand);
            Assert.Equal((null, 2), (page.Question, _closed));
            Assert.False(last.IsCompleted);
        }
    }

    [Fact]
    public async Task AQuestionGoesWithThePage()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.ListAsync(sent);
        Tick();
        Press(page.LeaveCommand);

        Hide(page);

        Assert.Null(page.Question);
    }

    [Fact]
    public async Task AFolderThatArrivedWhileNoPageWasOpenIsNotAnArrival()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        Hide(page);

        var again = Show();

        Assert.Equal((ReceiveStep.Waiting, null), (again.Step, again.Arrived));
        Assert.Equal(TransferStep.None, _phone.Transfer.Status.Step);
    }

    [Fact]
    public void WithoutAnAddressNothingListens()
    {
        _rig.Address.Current = null;
        var page = Show();

        Assert.Equal(
            (ReceiveStep.NoNetwork, ReceiveTexts.NoNetwork, ReceiveTexts.ConnectIt), (page.Step, page.Text, page.Note));
        Assert.Equal(ReceiveServerState.Closed, Server.State);

        _rig.Address.Current = ReceiverRig.Own;
        Tick();
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.Waiting, Token);

        _rig.Address.Current = null;
        Tick();
        Assert.Equal((ReceiveStep.NoNetwork, string.Empty, string.Empty), (page.Step, page.Address, page.Code));
        Assert.Equal(ReceiveServerState.Closed, Server.State);
    }

    // The Wi-Fi went right after the last part, and nobody has to send anything any more.
    [Fact]
    public async Task WhatHasArrivedGoesOnWithoutANetwork()
    {
        _rig.Workspace.LeaveWhole();
        _rig.Address.Current = null;
        var page = Show();
        Assert.Equal(ReceiveStep.NoNetwork, page.Step);

        await _phone.RecoverAsync();
        Tick();
        Assert.Equal((ReceiveStep.Receiving, ReceiveTexts.Arrived, null), (page.Step, page.Text, page.Arrived));
        Tick(TimeSpan.FromSeconds(5));

        Assert.Equal("Orchard", page.Arrived!.Name);
    }

    [Fact]
    public async Task AnotherAddressIsShownWithANewCodeUntilAComputerConnects()
    {
        var page = Show();
        var (address, code) = (page.Address, page.Code);

        _rig.Address.Current = ReceiverRig.Other;
        Tick();
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.AddressChanged, Token);

        Assert.Equal(ReceiveTexts.AddressChanged, page.Text);
        Assert.StartsWith($"http://{ReceiverRig.Other.Address}:", page.Address, StringComparison.Ordinal);
        Assert.NotEqual(code, page.Code);
        var other = page.Address;

        // Back to the first one, which is another one than the one before.
        _rig.Address.Current = ReceiverRig.Own;
        Tick();
        _rig.Ui.RunUntil(() => page.Address != other, Token);
        Assert.Equal(ReceiveStep.AddressChanged, page.Step);
        Assert.StartsWith(address[..address.LastIndexOf(':')], page.Address, StringComparison.Ordinal);

        _ = await ConnectAsync();
        Tick();
        Assert.Equal(ReceiveStep.Connected, page.Step);
        Press(page.MainButton!);
        Assert.Equal(ReceiveStep.Waiting, page.Step);
    }

    [Fact]
    public void APortThatIsTakenIsSaidAndAskedForAgain()
    {
        using var taken = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        taken.Listen();
        _rig.Ports = [((IPEndPoint)taken.LocalEndPoint!).Port];
        _phone = _rig.Create();
        var page = Show();
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.NotOpened, Token);

        Assert.Equal(
            (ReceiveTexts.NotOpened, ReceiveTexts.TryOrReopen, ReceiveTexts.ReceiveAgain),
            (page.Text, page.Note, page.MainButton!.Text));
        Tick();
        Assert.Equal(ReceiveStep.NotOpened, page.Step);

        taken.Dispose();
        Press(page.MainButton);

        Assert.Equal(ReceiveStep.Waiting, page.Step);
    }

    [Fact]
    public void AnAddressWithoutAPortIsTriedAgainOnceThePhoneWasAway()
    {
        using var taken = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        taken.Listen();
        _rig.Ports = [((IPEndPoint)taken.LocalEndPoint!).Port];
        _phone = _rig.Create();
        var page = Show();
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.NotOpened, Token);
        _rig.Address.Current = null;
        Tick();
        Assert.Equal(ReceiveStep.NoNetwork, page.Step);

        // No button: the address is asked for a port again by itself.
        taken.Dispose();
        _rig.Address.Current = ReceiverRig.Own;
        Tick();

        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.Waiting, Token);
    }

    [Fact]
    public async Task TooManyWrongCodesStopTheReceivingUntilThePlayerAsksAgain()
    {
        var page = Show();
        var code = page.Code;
        var computer = Computer();
        for (var i = 0; i < ReceiveSession.Tries; i++)
        {
            _ = await computer.TypeAsync(code == "000000" ? "000001" : "000000");
        }

        await ReceiverRig.UntilAsync(() => Server.State == ReceiveServerState.TooManyCodes);
        Tick();

        Assert.Equal(
            (ReceiveStep.TooManyCodes, ReceiveTexts.TooManyCodes, ReceiveTexts.HasStopped),
            (page.Step, page.Text, page.Note));
        Assert.Equal((ReceiveTexts.ReceiveAgain, string.Empty), (page.MainButton!.Text, page.Address));

        Press(page.MainButton);
        _rig.Ui.RunUntil(() => page.Step == ReceiveStep.Waiting, Token);

        Assert.NotEqual(code, page.Code);
        _ = await ConnectAsync();
    }

    [Fact]
    public async Task ASessionThatStartsInTheMiddleOfAPartClosesTheServer()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        var held = new HeldContent(PageSender.Part(sent, answer), 100);
        var part = computer.PartAsync((int)answer.Number("list"), 0, held);
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == 100);

        Workspace.GameRuns = true;
        Tick();

        Assert.Equal(
            (ReceiveStep.ProgramRuns, ReceiveTexts.ProgramRuns, ReceiveTexts.OnceItHasEnded),
            (page.Step, page.Text, page.Note));
        Assert.Equal((ReceiveServerState.Closed, false), (Server.State, page.AsksToLeave));
        held.SendTheRest();
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => part);
        Assert.Equal(100, _phone.Transfer.Status.Have);

        Workspace.GameRuns = false;
        Tick();
        _rig.Ui.RunUntil(() => Server.State != ReceiveServerState.Closed, Token);
    }

    [Fact]
    public async Task TheBackgroundClosesAtOnceAndTheReturnChangesNothingThatIsSeen()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        Tick();
        var code = Server.Code;
        var shown = (page.Step, page.Name, page.Progress);

        // Control Center is not the background.
        _rig.Presence.Become(AppPresence.Inactive);
        Assert.NotEqual(ReceiveServerState.Closed, Server.State);
        _rig.Presence.Become(AppPresence.Background);

        Assert.Equal(ReceiveServerState.Closed, Server.State);
        Tick(TimeSpan.FromMinutes(1));
        Assert.Equal(ReceiveServerState.Closed, Server.State);
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _rig.Presence.Become(AppPresence.Active);
        _rig.Ui.RunUntil(() => Server.State != ReceiveServerState.Closed, Token);
        Tick();

        Assert.Equal((code, computer.Address), (Server.Code, Server.Address));
        Assert.Equal(shown, (page.Step, page.Name, page.Progress));
        Assert.Empty(changed);
        var answer = await computer.StateAsync();
        Assert.Equal("receiving", answer.Step);

        // The ten seconds of silence count from the return.
        Tick(TimeSpan.FromSeconds(11));
        Assert.Equal(ReceiveStep.CutOff, page.Step);
    }

    [Fact]
    public void LeavingWhileThePhoneIsAboutToListenListensToNothing()
    {
        // Recovery moves what an ended run left, and waits for the gate to do so.
        Workspace.LeaveWhole();
        var held = Enter();
        var page = Begin();
        Assert.Equal(ReceiveStep.Opening, page.Step);

        // Out, in and out again before anything listened.
        Hide(page);
        var again = Begin();
        _rig.Presence.Become(AppPresence.Background);
        held.Dispose();
        _rig.Ui.RunUntil(() => _phone.RecoverAsync().IsCompleted && _rig.Dispatcher.Pending == 0, Token);
        Tick();

        Assert.Equal(ReceiveServerState.Closed, Server.State);
        _rig.Presence.Become(AppPresence.Active);
        _rig.Ui.RunUntil(() => Server.State == ReceiveServerState.Waiting, Token);

        // What that recovery moved arrived while this page was open.
        Assert.Equal((ReceiveStep.Receiving, ReceiveTexts.Arrived), (again.Step, again.Text));
        Tick(TimeSpan.FromSeconds(5));
        Assert.Equal("Orchard", again.Arrived!.Name);
        Hide(again);
        Tick();
        Assert.Equal(ReceiveServerState.Closed, Server.State);
    }

    [Fact]
    public void OpeningAndClosingQuicklyEndsListening()
    {
        var first = Show();
        Hide(first);

        var second = Show();
        _rig.Ui.RunUntil(() => first.Closing.IsCompleted, Token);
        Tick();

        Assert.Equal((ReceiveStep.Waiting, Server.Code), (second.Step, second.Code));
        Assert.Equal(ReceiveServerState.Waiting, Server.State);
        Hide(second);
        Assert.Equal(ReceiveServerState.Closed, Server.State);
    }

    [Fact]
    public async Task LeavingDropsTheQuestionEndsTheSessionAndLetsTheScreenSleep()
    {
        var sent = Orchard();
        var page = Show();
        var computer = await ConnectAsync();
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 100_000);
        _ = await computer.ListAsync(new Sent("Orchard", [Sent.File("game.exe", 3)]));
        Tick();
        Assert.Equal((ReceiveStep.FolderChanged, true), (page.Step, _rig.ScreenStaysOn));
        var code = Server.Code;

        Hide(page);
        _rig.Ui.RunUntil(() => page.Closing.IsCompleted, Token);
        Tick();

        Assert.Equal((ReceiveServerState.Closed, false), (Server.State, _rig.ScreenStaysOn));
        Assert.Equal(TransferStep.None, _phone.Transfer.Status.Step);
        Assert.Equal(100_000, _phone.Transfer.Status.Have);
        Assert.NotEqual(code, Server.Code);
        var again = Show();
        computer.At(again.Address);
        var answer = await computer.StateAsync();
        Assert.Equal("code", answer.Step);
    }

    [Fact]
    public async Task TheScreenStaysOnUntilNothingMovesForTenMinutes()
    {
        var sent = Orchard();
        var page = Show();
        Assert.True(_rig.ScreenStaysOn);
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        Tick();

        Tick(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.True(_rig.ScreenStaysOn);
        Tick(TimeSpan.FromSeconds(1));
        Assert.Equal((ReceiveStep.CutOff, true), (page.Step, _rig.ScreenStaysOn));

        // The step changed to "cut off" in the first of these minutes, and the ten count from
        // there.
        Tick(TimeSpan.FromMinutes(1));
        Assert.False(_rig.ScreenStaysOn);

        _ = await computer.NextAsync(sent, answer, 100_000);
        Tick();
        Assert.True(_rig.ScreenStaysOn);
    }

    [Fact]
    public async Task ABrowserThatOnlyAsksDoesNotKeepTheScreenOn()
    {
        var page = Show();
        var computer = await ConnectAsync();
        Tick();
        for (var minute = 0; minute < 11; minute++)
        {
            _ = await computer.StateAsync();
            Tick(TimeSpan.FromMinutes(1));
        }

        Assert.Equal((ReceiveStep.Connected, false), (page.Step, _rig.ScreenStaysOn));
    }

    // A folder of a megabyte, so that a part of it leaves the transfer unfinished.
    private static Sent Orchard() => new(
        "Orchard", [Sent.File("game.exe", 999_000), Sent.File("data/a.bin", 1_000)]);

    private ReceiveViewModel Begin()
    {
        var page = new ReceiveViewModel(_phone, Workspace.Log, new RelayCommand(() => _closed++));
        _pages.Add(page);
        _ = _rig.Ui.Begin(() =>
        {
            page.NotifyShown();
            return Task.CompletedTask;
        });
        return page;
    }

    // The page as the sheet shows it, once it has got over its first moment.
    private ReceiveViewModel Show()
    {
        var page = Begin();
        _rig.Ui.RunUntil(() => page.Step != ReceiveStep.Opening && _rig.Dispatcher.Pending == 0, Token);
        return page;
    }

    private void Hide(ReceiveViewModel page) => _ = _rig.Ui.Begin(() =>
    {
        page.NotifyHidden();
        return Task.CompletedTask;
    });

    private void Press(Paneport.Core.ViewModels.Shelf.ShelfMenuItem button) => Press(button.Command);

    private void Press(ICommand command) => _ = _rig.Ui.Begin(() =>
    {
        command.Execute(null);
        return Task.CompletedTask;
    });

    // Presses a button that answers, and waits until the answer has been dealt with.
    private void Answer(Paneport.Core.ViewModels.Shelf.ShelfMenuItem button)
    {
        var command = (IAsyncRelayCommand)button.Command;
        Press(button);
        _rig.Ui.RunUntil(() => command.ExecutionTask!.IsCompleted, Token);
    }

    // Time passes second by second, and after each the UI thread does what that brought, as it does
    // in the app.
    private void Tick(TimeSpan? time = null)
    {
        var second = TimeSpan.FromSeconds(1);
        for (var left = time ?? second; left > TimeSpan.Zero; left -= second)
        {
            _rig.Time.Advance(left < second ? left : second);
            _rig.Ui.RunUntil(() => _rig.Dispatcher.Pending == 0, Token);
        }
    }

    // A computer's browser at the address that the phone listens on.
    private PageSender Computer()
    {
        var computer = new PageSender(Server.Address!);
        _senders.Add(computer);
        return computer;
    }

    private async Task<PageSender> ConnectAsync()
    {
        var computer = Computer();
        var answer = await computer.TypeAsync(Server.Code);
        Assert.Equal((HttpStatusCode.OK, computer.Secret.Length), (answer.Status, 64));
        return computer;
    }

    // The gate that the recovery of the disk waits for, taken as the file manager takes it.
    private IDisposable Enter()
    {
        var entered = Workspace.Gate.EnterAsync(Token);
        Assert.True(entered.IsCompletedSuccessfully);
        return entered.Result;
    }
}
