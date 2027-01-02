// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Receiving;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

/// <summary>
/// The whole of a transfer on the phone's side: the real server over the real transfer on the
/// loopback address, and the requests as the browser's page sends them.
/// </summary>
public sealed class ReceivingTests : IAsyncLifetime
{
    private readonly ReceiverRig _rig = new();
    private readonly List<PageSender> _senders = [];
    private FileReceiver _phone = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TransferWorkspace Workspace => _rig.Workspace;

    public async ValueTask InitializeAsync()
    {
        _phone = _rig.Create();
        Assert.Equal(OpenResult.New, await _phone.Server.OpenAsync(ReceiverRig.Own));
    }

    public async ValueTask DisposeAsync()
    {
        _senders.ForEach(sender => sender.Dispose());
        await _rig.DisposeAsync();
    }

    [Fact]
    public async Task AFolderArrivesWhole()
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();

        var answer = await computer.ListAsync(sent);
        Assert.Equal(("receiving", sent.Line.LongLength), (answer.Step, answer.Number("total")));
        answer = await computer.NextAsync(sent, answer, 20);
        Assert.Empty(Directory.GetFileSystemEntries(Workspace.Imported));
        var done = await computer.FinishAsync(sent, answer, 20);

        Assert.Equal("Orchard", done.Text("name"));
        Workspace.AssertArrived(sent);
        Workspace.AssertNothingLeft();
        await ReceiverRig.UntilAsync(() => _phone.Server.Status.HasToldDone);
    }

    // The end takes long, the browser loses the answer to its last part, and its list is there before the end.
    [Fact]
    public async Task AListThatWaitsForTheEndIsAnsweredWithDone()
    {
        var sent = Sent.Orchard().As("0123456789abcdef");
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        Task<PageAnswer> part;
        Task<PageAnswer> list;
        using (await Workspace.Gate.EnterAsync(Token))
        {
            part = computer.NextAsync(sent, answer);
            await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == sent.Line.Length);
            _rig.Time.Advance(TimeSpan.FromSeconds(1));
            list = computer.ListAsync(sent);
            await ReceiverRig.UntilAsync(() => _phone.Server.Status.LastTaken == _rig.Time.GetTimestamp());
        }

        var done = await list;

        Assert.Equal(("done", "Orchard"), (done.Step, done.Text("name")));
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => part);
        Assert.Equal(TransferStep.Done, _phone.Transfer.Status.Step);
        Workspace.AssertArrived(sent);
        Workspace.AssertNothingLeft();
    }

    // The app's page went on, the player opened it again and typed the new code, and the browser still has the folder.
    [Fact]
    public async Task AListThatIsSentAgainUnderANewCodeIsAnsweredWithDone()
    {
        var sent = Sent.Orchard().As("0123456789abcdef", "saves");
        var computer = await ConnectAsync();
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        _phone.Transfer.ForgetArrival();
        _phone.Server.NewCode();

        Assert.Equal("choose", (await computer.TypeAsync(_phone.Server.Status.Code)).Step);
        var done = await computer.ListAsync(sent);

        Assert.Equal(("done", "Orchard"), (done.Step, done.Text("name")));
        await ReceiverRig.UntilAsync(() => _phone.Server.Status.HasToldDone);
        Assert.Equal(TransferStatus.Nothing, _phone.Transfer.Status);
        Workspace.AssertArrived(sent);
        Workspace.AssertNothingLeft();

        // The same folder chosen again is wanted again.
        var again = sent.As("fedcba9876543210", "saves");
        _ = await computer.FinishAsync(again, await computer.ListAsync(again));
        TransferWorkspace.AssertHolds(Path.Combine(Workspace.Imported, "Orchard 2"), again);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(40)]
    public async Task ABrokenConnectionLeavesWhatCameAndTheNextPartGoesOnThere(int cut)
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);

        await CutAsync(computer, sent, answer, cut);

        answer = await computer.StateAsync();
        Assert.Equal(("receiving", (long)cut), (answer.Step, answer.Number("at")));
        _ = await computer.FinishAsync(sent, answer);
        Workspace.AssertArrived(sent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(40)]
    public async Task AServerThatWasClosedAndOpenedAgainKeepsCodeAndSession(int cut)
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        var held = new HeldContent(PageSender.Part(sent, answer), cut);
        var part = computer.PartAsync((int)answer.Number("list"), 0, held);
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == cut);

        await _phone.Server.CloseAsync();
        held.Break();
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => part);
        Assert.Equal(OpenResult.Same, await _phone.Server.OpenAsync(ReceiverRig.Own));
        Assert.Equal(computer.Address, _phone.Server.Status.Address);

        answer = await computer.StateAsync();
        Assert.Equal(("receiving", (long)cut), (answer.Step, answer.Number("at")));
        _ = await computer.FinishAsync(sent, answer);
        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task TheEndOfTheAppInTheMiddleOfAPartLeavesNoFileOpen()
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        var held = new HeldContent(PageSender.Part(sent, answer), 5);
        var part = computer.PartAsync((int)answer.Number("list"), 0, held);
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == 5);

        await _phone.DisposeAsync();
        held.Break();

        _ = await Assert.ThrowsAsync<HttpRequestException>(() => part);
        var files = Directory.GetFiles(Workspace.Receiving, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        Assert.All(files, path => File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(40)]
    public async Task AfterANewStartOfTheAppTheNewCodeGoesOnWhereItStopped(int cut)
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        await CutAsync(computer, sent, answer, cut);
        await _phone.DisposeAsync();

        _phone = _rig.Create();
        await _phone.RecoverAsync();
        Assert.Equal(("Orchard", (long)cut), (_phone.Transfer.Status.Name, _phone.Transfer.Status.Have));
        _ = await _phone.Server.OpenAsync(ReceiverRig.Own);
        computer.At(_phone.Server.Status.Address!);

        // The page still has the secret of the run that ended.
        var refused = await computer.StateAsync();
        Assert.Equal("code", refused.Step);
        _ = await computer.TypeAsync(_phone.Server.Status.Code);
        answer = await computer.ListAsync(sent);

        Assert.Equal((long)cut, answer.Number("at"));
        _ = await computer.FinishAsync(sent, answer);
        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task ASecondComputerIsToldThatTheFirstIsConnectedUntilANewCode()
    {
        var sent = Sent.Orchard();
        var first = await ConnectAsync();
        _ = await first.ListAsync(sent);
        var second = Computer();

        var answer = await second.TypeAsync(_phone.Server.Status.Code);
        Assert.Equal(("busy", "busy"), (answer.Step, answer.Error));
        Assert.Null(answer.Text("name"));

        _phone.Server.NewCode();
        answer = await second.TypeAsync(_phone.Server.Status.Code);
        Assert.Equal("receiving", answer.Step);
        answer = await first.StateAsync();
        Assert.Equal("busy", answer.Step);
        Assert.Null(answer.Text("name"));
    }

    [Fact]
    public async Task APartThatIsSentAgainBecauseItsAnswerWasLostIsToldWhereToGoOn()
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var first = await computer.ListAsync(sent);
        _ = await computer.NextAsync(sent, first, 15);

        var again = await computer.NextAsync(sent, first, 15);

        Assert.Equal((HttpStatusCode.Conflict, "position", 15L), (again.Status, again.Error, again.Number("at")));
        _ = await computer.FinishAsync(sent, await computer.StateAsync(), 15);
        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task OfTwoPartsAtOnceTheNewerOneEndsTheOlder()
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        var held = new HeldContent(PageSender.Part(sent, answer), 7);
        var older = computer.PartAsync((int)answer.Number("list"), 0, held);
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == 7);

        var newer = await computer.NextAsync(sent, answer);

        Assert.Equal(("position", 7L), (newer.Error, newer.Number("at")));
        held.SendTheRest();
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => older);
        _ = await computer.FinishAsync(sent, newer);
        Workspace.AssertArrived(sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangedFolderAsksAndTheAnswerDecides(bool sendAgain)
    {
        var before = Sent.Orchard();
        var changed = new Sent(
            "Orchard",
            [.. before.Files.Select(file => file.Path == "game.exe" ? Sent.File("game.exe", 30, 2_000, 1) : file)]);
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(before);
        answer = await computer.NextAsync(before, answer, 15);

        var asking = await computer.ListAsync(changed);

        Assert.Equal(("asking", 12L, 15L), (asking.Step, asking.Number("lost"), asking.Number("have")));
        await _phone.Transfer.AnswerAsync(sendAgain);
        answer = await computer.StateAsync();
        if (sendAgain)
        {
            Assert.Equal((asking.Number("list"), "receiving"), (answer.Number("list"), answer.Step));
            _ = await computer.FinishAsync(changed, answer);
            Workspace.AssertArrived(changed);
        }
        else
        {
            Assert.Equal(("choose", 15L), (answer.Step, answer.Number("have")));
            answer = await computer.ListAsync(before);
            Assert.Equal(15L, answer.Number("have"));
        }
    }

    [Fact]
    public async Task SmallFilesGoInPartsOfManyFiles()
    {
        var sent = new Sent(
            "Orchard",
            [
                Sent.File("game.exe", 3),
                .. Enumerable.Range(0, 300).Select(i => Sent.File($"data/{i:D3}.bin", 2)),
            ]);
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);

        Assert.Equal(3 + (255 * 2), PageSender.Part(sent, answer).Length);
        answer = await computer.NextAsync(sent, answer);
        Assert.Equal((null, 513L), (answer.Error, answer.Number("at")));
        _ = await computer.FinishAsync(sent, answer);

        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task AZipIsCalledAZipInTheAnswers()
    {
        var sent = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 40)], isZip: true);
        var computer = await ConnectAsync();
        var answer = await computer.ListAsync(sent);
        answer = await computer.NextAsync(sent, answer, 10);

        Assert.True(answer.Json.GetProperty("zip").GetBoolean());
        _ = await computer.FinishAsync(sent, answer);
        Workspace.AssertArrived(sent);
    }

    [Fact]
    public async Task TheLogHoldsNoNameNoAddressNoCodeAndNoSecret()
    {
        var sent = Sent.Orchard();
        var computer = await ConnectAsync();
        var code = _phone.Server.Status.Code;
        var answer = await computer.ListAsync(sent);
        await CutAsync(computer, sent, answer, 9);
        _ = await computer.ListAsync(new Sent("Meadow", sent.Files));
        _ = await computer.ListAsync(new Sent("Orchard", [Sent.File("game?.exe", 1)]));
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        await _phone.Server.CloseAsync();

        var lines = Workspace.Log.Lines.Select(line => line.Message).ToList();
        Assert.Contains(lines, line => line.StartsWith("Receiving closed.", StringComparison.Ordinal));
        var secrets = sent.Files.Select(file => file.Path.Split('/')[^1])
            .Concat(["Orchard", "Meadow", "game?", code, computer.Secret, Workspace.Container])
            .Append(IPAddress.Loopback.ToString());
        Assert.All(
            secrets.Where(secret => secret != "empty"),
            secret => Assert.DoesNotContain(lines, line => line.Contains(secret, StringComparison.Ordinal)));
    }

    // A computer's browser at the address that the phone shows.
    private PageSender Computer()
    {
        var computer = new PageSender(_phone.Server.Status.Address!);
        _senders.Add(computer);
        return computer;
    }

    private async Task<PageSender> ConnectAsync()
    {
        var computer = Computer();
        var answer = await computer.TypeAsync(_phone.Server.Status.Code);
        Assert.Equal((HttpStatusCode.OK, "choose"), (answer.Status, answer.Step));
        return computer;
    }

    // Sends the first bytes of the next part and then breaks the connection.
    private async Task CutAsync(PageSender computer, Sent sent, PageAnswer after, int bytes)
    {
        var held = new HeldContent(PageSender.Part(sent, after), bytes);
        var part = computer.PartAsync((int)after.Number("list"), after.Number("at"), held);
        var expected = after.Number("have") + bytes;
        await ReceiverRig.UntilAsync(() => _phone.Transfer.Status.Have == expected);
        held.Break();
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => part);
        Assert.False(Token.IsCancellationRequested);
    }
}
