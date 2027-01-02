// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Paneport.Core.Receiving;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

public sealed class ReceiveServerTests
{
    private const int MiB = 1024 * 1024;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly TransferStatus s_receiving = new()
    {
        Step = TransferStep.Receiving,
        List = 3,
        Name = "Orchard",
        At = 5,
        Until = 90,
        Have = 5,
        Total = 100,
        Lost = 7,
    };

    [Theory]
    [InlineData("/", "text/html; charset=utf-8", "<p></p>")]
    [InlineData("/page.css", "text/css; charset=utf-8", "p{}")]
    [InlineData("/page.js", "text/javascript; charset=utf-8", "\"use strict\";")]
    [InlineData("/texts", "application/json; charset=utf-8", "{}")]
    public async Task TheFilesOfThePageNeedNoSession(string path, string type, string content)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("GET", path, session: null));
        var answer = await client.ReadAnswerAsync();

        Assert.Equal(200, answer?.Status);
        Assert.Equal(type, answer!.Headers["Content-Type"]);
        Assert.Equal(content, Encoding.UTF8.GetString(answer.Body));
        AssertHeaders(answer, closes: true);
        Assert.Empty(await client.ReadToEndAsync());
    }

    [Theory]
    [InlineData("GET", "/favicon.ico", null, 404, "noSuchPage", null)]
    [InlineData("GET", "/nothing", "", 404, "noSuchPage", null)]
    [InlineData("GET", "/?x=1", null, 404, "noSuchPage", null)]
    [InlineData("GET", "/state?x=1", "", 404, "noSuchPage", null)]
    [InlineData("POST", "/nothing", "", 404, "noSuchPage", null)]
    [InlineData("POST", "/code?x=1", "", 404, "noSuchPage", null)]
    [InlineData("POST", "/", "", 405, "badMethod", "GET")]
    [InlineData("GET", "/code", "", 405, "badMethod", "POST")]
    [InlineData("GET", "/data?list=1&at=0", "", 405, "badMethod", "POST")]
    [InlineData("PUT", "/state", "", 405, "badMethod", "GET")]
    [InlineData("HEAD", "/", "", 405, "badMethod", "GET")]
    [InlineData("POST", "/code", "", 411, "badRequest", null)]
    [InlineData("POST", "/list", "", 411, "badRequest", null)]
    [InlineData("POST", "/data?list=1&at=0", "", 411, "badRequest", null)]
    [InlineData("POST", "/data", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=1", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=1&at=-1", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=1&at=+1", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=1&at=0&x=1", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=1&list=1&at=0", "", 400, "badRequest", null)]
    [InlineData("POST", "/data?list=3000000000&at=0", "", 400, "badRequest", null)]
    public async Task ARequestThatNamesNothingIsRefused(
        string method, string target, string? session, int status, string error, string? allow)
    {
        await using var rig = await ReceiveRig.OpenAsync();

        var answer = await rig.SendAsync(method, target, session: session);

        Assert.Equal((status, error, "code"), (answer.Status, answer.Error, answer.Step));
        Assert.Equal(allow, answer.Headers.GetValueOrDefault("Allow"));
        AssertHeaders(answer, closes: true);
        Assert.Empty(rig.Transfer.Parts);
    }

    [Fact]
    public async Task APartWithoutAByteIsRefused()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();

        var answer = await rig.SendAsync("POST", "/data?list=1&at=0", string.Empty, secret);

        Assert.Equal((400, "badRequest"), (answer.Status, answer.Error));
        AssertHeaders(answer, closes: false);
        Assert.Empty(rig.Transfer.Parts);
    }

    [Theory]
    [InlineData("/code", 1025)]
    [InlineData("/list", (32 * MiB) + 1)]
    [InlineData("/data?list=1&at=0", (8 * MiB) + 1)]
    public async Task ABodyOverItsLimitIsRefused(string target, int length)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = target == "/code" ? string.Empty : await rig.SignInAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", target, length, secret));
        if (length <= 32 * MiB)
        {
            await client.SendAsync(new byte[length]);
        }

        var answer = await client.ReadAnswerAsync();

        Assert.Equal((413, "tooLarge"), (answer?.Status, answer?.Error));
        Assert.Empty(rig.Transfer.Lists);
        Assert.Empty(rig.Transfer.Parts);
    }

    [Theory]
    [InlineData("/list", 32 * MiB)]
    [InlineData("/data?list=1&at=0", 8 * MiB)]
    public async Task ABodyOfItsLimitIsTaken(string target, int length)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", target, length, secret));
        await client.SendAsync(new byte[length]);
        var answer = await client.ReadAnswerAsync();

        Assert.Equal(200, answer?.Status);
        Assert.Equal(length, rig.Transfer.Lists.Sum(list => list.Length) + rig.Transfer.Received.Length);
    }

    [Fact]
    public async Task ACodeOfMoreThanItsLimitIsNeverRead()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var code = $"{{\"code\":\"{rig.Server.Status.Code}\",\"x\":\"{new string('x', 1024)}\"}}";

        var answer = await rig.SendAsync("POST", "/code", code);

        Assert.Equal(413, answer.Status);
        Assert.Equal(ReceiveServerState.Waiting, rig.Server.Status.State);
    }

    [Theory]
    [InlineData("Host: phone:8080", null)]
    [InlineData("Host: <address>", null)]
    [InlineData(null, null)]
    [InlineData("", "Origin: http://elsewhere")]
    [InlineData("", "Origin: null")]
    [InlineData("", "Origin: https://<host>")]
    [InlineData("", "Origin: http://<host>/")]
    public async Task AForeignRequestIsRefusedAndCostsNoTry(string? host, string? origin)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var body = $"{{\"code\":\"{rig.WrongCode()}\"}}";

        // An empty host stands for the right one, so that only the origin is foreign. "<address>" is the phone's
        // address without its port, and "<host>" with it.
        var lines = new[]
        {
            host == string.Empty
                ? "Host: " + rig.Host
                : host?.Replace("<address>", IPAddress.Loopback.ToString(), StringComparison.Ordinal),
            origin?.Replace("<host>", rig.Host, StringComparison.Ordinal),
        };
        var head = $"POST /code HTTP/1.1\r\nPaneport-Session:\r\nContent-Length: {body.Length}\r\n" +
            string.Concat(lines.Where(line => line is not null).Select(line => line + "\r\n")) + "\r\n";
        for (var time = 0; time < 12; time++)
        {
            using var client = await rig.ConnectAsync();
            await client.SendAsync(head + body);
            var answer = await client.ReadAnswerAsync();

            Assert.Equal((403, "foreign", "code"), (answer?.Status, answer?.Error, answer?.Step));
            AssertHeaders(answer!, closes: true);
        }

        Assert.Equal(9, (await rig.TypeAsync(rig.WrongCode())).Number("left"));
    }

    [Theory]
    [InlineData("GET", "/state")]
    [InlineData("POST", "/code")]
    [InlineData("POST", "/list")]
    [InlineData("POST", "/data?list=1&at=0")]
    public async Task ARequestWithoutTheSessionsHeaderIsForeign(string method, string target)
    {
        await using var rig = await ReceiveRig.OpenAsync();

        var answer = await rig.SendAsync(method, target, method == "GET" ? null : "x", session: null);

        Assert.Equal((403, "foreign"), (answer.Status, answer.Error));
    }

    [Fact]
    public async Task TheAddressAsAnOriginIsTaken()
    {
        await using var rig = await ReceiveRig.OpenAsync();

        var answer = await rig.SendAsync("GET", "/state", lines: "Origin: http://" + rig.Host);

        Assert.Equal((200, "code"), (answer.Status, answer.Step));
    }

    [Fact]
    public async Task ForeignRequestsWithTheRightSecretLearnNothing()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = s_receiving;

        var answer = await rig.SendAsync("GET", "/state", session: secret, lines: "Origin: http://elsewhere");

        Assert.Equal((403, "busy"), (answer.Status, answer.Step));
        Assert.Equal(["step", "error"], answer.Names);
        Assert.Equal(0, rig.Transfer.Looks);
    }

    [Fact]
    public async Task TheCodeGivesTheSecretOnceAndASecondBrowserIsToldBusy()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        Assert.Equal("code", (await rig.SendAsync("GET", "/state")).Step);
        var code = rig.Server.Status.Code;
        Assert.Matches("^[0-9]{6}$", code);

        var first = await rig.TypeAsync(code);
        var second = await rig.TypeAsync(code);
        var wrong = await rig.TypeAsync(rig.WrongCode());

        Assert.Equal((200, "choose"), (first.Status, first.Step));
        Assert.Matches("^[0-9a-f]{64}$", first.Text("secret"));
        AssertHeaders(first, closes: true);
        Assert.Equal((409, "busy", "busy"), (second.Status, second.Error, second.Step));
        Assert.Equal(["step", "error"], second.Names);
        Assert.Equal((409, "busy"), (wrong.Status, wrong.Error));
        Assert.Equal(ReceiveServerState.Connected, rig.Server.Status.State);
        Assert.Equal("busy", (await rig.SendAsync("GET", "/state")).Step);
        Assert.Equal("choose", (await rig.SendAsync("GET", "/state", session: first.Text("secret"))).Step);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"code\":1}")]
    [InlineData("{\"code\":\"1")]
    public async Task ABodyThatIsNoCodeCostsNoTry(string body)
    {
        await using var rig = await ReceiveRig.OpenAsync();

        var answer = await rig.SendAsync("POST", "/code", body);

        Assert.Equal((400, "badRequest"), (answer.Status, answer.Error));
        Assert.Equal(9, (await rig.TypeAsync(rig.WrongCode())).Number("left"));
    }

    [Fact]
    public async Task TheRightCodeAfterNineWrongOnesIsTaken()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        for (var left = 9; left > 0; left--)
        {
            var wrong = await rig.TypeAsync(rig.WrongCode());

            Assert.Equal((403, "wrongCode", "code"), (wrong.Status, wrong.Error, wrong.Step));
            Assert.Equal(left, wrong.Number("left"));
            Assert.Equal(["step", "error", "left"], wrong.Names);
        }

        _ = await rig.SignInAsync();
    }

    [Fact]
    public async Task TheTenthWrongCodeEndsTheListeningAfterItsAnswer()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var code = rig.Server.Status.Code;
        using var waiting = await rig.ConnectAsync();
        RawAnswer? last = null;
        for (var time = 0; time < 10; time++)
        {
            last = await rig.TypeAsync(rig.WrongCode());
        }

        Assert.Equal((403, "wrongCode", 0L), (last!.Status, last.Error, last.Number("left")));
        Assert.Empty(await waiting.ReadToEndAsync());
        await Wait.UntilAsync(
            () => rig.Server.Status.State == ReceiveServerState.TooManyCodes, "the end of the listening");
        Assert.Null(rig.Server.Status.Address);
        _ = await Assert.ThrowsAsync<SocketException>(() => rig.ConnectAsync());

        Assert.Equal(OpenResult.Same, await rig.Server.OpenAsync(ReceiveRig.Own));
        await rig.Server.CloseAsync();
        Assert.Equal(ReceiveServerState.TooManyCodes, rig.Server.Status.State);

        rig.Server.NewCode();
        Assert.Equal(ReceiveServerState.Closed, rig.Server.Status.State);
        _ = await rig.Server.OpenAsync(ReceiveRig.Own);
        rig.Look();
        Assert.NotEqual(code, rig.Server.Status.Code);
        Assert.Equal(ReceiveServerState.Waiting, rig.Server.Status.State);
        Assert.Equal(9, (await rig.TypeAsync(rig.WrongCode())).Number("left"));
        _ = await rig.SignInAsync();
        _ = Assert.Single(rig.Log.Lines, line => line.Message.StartsWith("Too many", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANewCodeEndsTheSessionWithItsConnections()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var code = rig.Server.Status.Code;
        var secret = await rig.SignInAsync();
        using var kept = await rig.ConnectAsync();
        await kept.SendAsync(rig.Head("GET", "/state", session: secret));
        Assert.Equal(200, (await kept.ReadAnswerAsync())?.Status);

        rig.Server.NewCode();

        Assert.Empty(await kept.ReadToEndAsync());
        Assert.NotEqual(code, rig.Server.Status.Code);
        Assert.Equal((ReceiveServerState.Waiting, 0L), (rig.Server.Status.State, rig.Server.Status.LastHeard));
        var old = await rig.SendAsync("GET", "/state", session: secret);
        Assert.Equal((200, "code"), (old.Status, old.Step));
        Assert.Equal(["step"], old.Names);
        Assert.NotEqual(secret, await rig.SignInAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task WithoutTheSecretNothingOfTheTransferIsTold(string session)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        rig.Transfer.Status = s_receiving with { Short = 3 };
        _ = await rig.SignInAsync();

        var answers = new[]
        {
            (await rig.SendAsync("GET", "/state", session: session), 200, null),
            (await rig.SendAsync("POST", "/list", "{}", session), 401, "noSession"),
            (await rig.SendAsync("POST", "/data?list=3&at=5", "abc", session), 401, "noSession"),
            (await rig.SendAsync("POST", "/code", "{\"code\":\"123456\"}", session), 409, "busy"),
            (await rig.SendAsync("GET", "/nothing", session: session), 404, "noSuchPage"),
        };

        foreach (var (answer, status, error) in answers)
        {
            Assert.Equal((status, error, "busy"), (answer.Status, answer.Error, answer.Step));
            Assert.Equal(error is null ? ["step"] : ["step", "error"], answer.Names);
            AssertHeaders(answer, closes: true);
        }

        Assert.Equal(0, rig.Transfer.Looks);
        Assert.Empty(rig.Transfer.Lists);
        Assert.Empty(rig.Transfer.Parts);
    }

    [Fact]
    public async Task TheStateMakesTheTransferLookAndKeepsTheConnection()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = s_receiving;
        using var client = await rig.ConnectAsync();

        for (var time = 1; time <= 3; time++)
        {
            await client.SendAsync(rig.Head("GET", "/state", session: secret));
            var answer = await client.ReadAnswerAsync();

            Assert.Equal("receiving", answer?.Step);
            AssertHeaders(answer!, closes: false);
            Assert.Equal(time, rig.Transfer.Looks);
        }

        await client.SendAsync(rig.Head("GET", "/state", session: secret, lines: "Connection: close"));
        AssertHeaders((await client.ReadAnswerAsync())!, closes: true);
        Assert.Empty(await client.ReadToEndAsync());
    }

    public static TheoryData<int> Steps => [.. Enum.GetValues<TransferStep>().Select(step => (int)step)];

    [Theory]
    [MemberData(nameof(Steps))]
    public async Task EveryStepComesOutWithItsProperties(int number)
    {
        var step = (TransferStep)number;
        var (word, names) = step switch
        {
            TransferStep.None => ("choose", "step name have total"),
            TransferStep.Asking => ("asking", "step list name have total lost"),
            TransferStep.Receiving => ("receiving", "step list name at until have total"),
            TransferStep.Done => ("done", "step name have total"),
            _ => throw new InvalidOperationException("A step without a test: " + step),
        };
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = s_receiving with { Step = step, ArrivedAt = "somewhere" };

        var answer = await rig.SendAsync("GET", "/state", session: secret);

        Assert.Equal(word, answer.Step);
        Assert.Equal(names.Split(' '), answer.Names);
        Assert.Equal((100L, "Orchard"), (answer.Number("total"), answer.Text("name")));
    }

    [Fact]
    public async Task ATransferOfWhichThereIsNothingSaysOnlyWhatIsShort()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        Assert.Equal(["step"], (await rig.SendAsync("GET", "/state", session: secret)).Names);
        rig.Transfer.Status = new TransferStatus { Short = 2_100_000_000 };

        var answer = await rig.SendAsync("GET", "/state", session: secret);

        Assert.Equal(["step", "short"], answer.Names);
        Assert.Equal(2_100_000_000, answer.Number("short"));
    }

    public static TheoryData<int> Refusals =>
        [.. Enum.GetValues<TransferRefusal>().Select(refusal => (int)refusal)];

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task EveryRefusalOfTheTransferComesOutAsItsWord(int number)
    {
        var refusal = (TransferRefusal)number;
        var (status, word) = refusal switch
        {
            TransferRefusal.BadList => (400, "badList"),
            TransferRefusal.BadName => (422, "badName"),
            TransferRefusal.SameNames => (422, "sameNames"),
            TransferRefusal.PathTooLong => (422, "pathTooLong"),
            TransferRefusal.NoProgram => (422, "noProgram"),
            TransferRefusal.TooManyFiles => (422, "tooManyFiles"),
            TransferRefusal.OtherFolder => (409, "otherFolder"),
            TransferRefusal.NoSpace => (507, "noSpace"),
            TransferRefusal.ProgramRuns => (503, "programRuns"),
            TransferRefusal.NoList => (409, "noList"),
            TransferRefusal.Position => (409, "position"),
            TransferRefusal.Failed => (500, "failed"),
            _ => throw new InvalidOperationException("A refusal without a test: " + refusal),
        };
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var reply = new TransferReply(s_receiving, refusal, "data/a?.txt");
        rig.Transfer.OnList = (_, _) => Task.FromResult(reply);

        var answer = await rig.SendAsync("POST", "/list", "{}", secret);

        Assert.Equal((status, word, "receiving"), (answer.Status, answer.Error, answer.Step));
        Assert.Equal("data/a?.txt", answer.Text("file"));
        Assert.Equal((5L, 90L), (answer.Number("at"), answer.Number("until")));
        AssertHeaders(answer, closes: false);
    }

    [Fact]
    public async Task ATransferThatFailsIsAnsweredAsFailed()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.OnList = (_, _) => throw new InvalidOperationException("with a name in it: Orchard");
        rig.Transfer.OnPart = (_, _, _) => Task.FromException<TransferReply>(new IOException("Orchard"));

        var list = await rig.SendAsync("POST", "/list", "{}", secret);
        var part = await rig.SendAsync("POST", "/data?list=1&at=0", "abc", secret);
        await rig.Server.CloseAsync();

        Assert.Equal((500, "failed"), (list.Status, list.Error));
        Assert.Equal((500, "failed"), (part.Status, part.Error));
        Assert.Equal(
            "Receiving closed. Refused: failed 2, failure IOException 1, failure InvalidOperationException 1.",
            rig.Log.Lines[^1].Message);
    }

    [Fact]
    public async Task TheListAndThePartReachTheTransferByteForByte()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var list = Pattern(700_000, 1);
        var part = Pattern(3 * MiB, 2);
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", "/list", list.Length, secret));
        await SendInPiecesAsync(client, list, 99_991);
        Assert.Equal(200, (await client.ReadAnswerAsync())?.Status);
        await client.SendAsync(rig.Head("POST", "/data?at=12345678901&list=7", part.Length, secret));
        await SendInPiecesAsync(client, part, 300_007);
        Assert.Equal(200, (await client.ReadAnswerAsync())?.Status);

        Assert.Equal(list, Assert.Single(rig.Transfer.Lists));
        Assert.Equal(new PartCall(7, 12345678901, part.Length), Assert.Single(rig.Transfer.Parts));
        Assert.Equal(part, rig.Transfer.Received);
    }

    [Fact]
    public async Task ARefusedPartOf8MiBStillGetsItsAnswer()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var part = new byte[8 * MiB];

        // A transfer that refuses without reading a byte.
        rig.Transfer.OnPart = (_, _, _) =>
            Task.FromResult(new TransferReply(s_receiving, TransferRefusal.Position));
        for (var time = 0; time < 20; time++)
        {
            var known = time % 2 == 0;
            using var client = await rig.ConnectAsync();

            await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", part.Length, known ? secret : "old"));
            await client.SendAsync(part);
            var answer = await client.ReadAnswerAsync();

            Assert.Equal(known ? (409, "position") : (401, "noSession"), (answer?.Status, answer?.Error));
            AssertHeaders(answer!, closes: !known);
        }
    }

    [Theory]
    [InlineData(true, 409)]
    [InlineData(false, 401)]
    public async Task ARefusalGoesOutOnlyOnceTheBodyIsRead(bool known, int status)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.OnPart = (_, _, _) =>
            Task.FromResult(new TransferReply(s_receiving, TransferRefusal.Position));
        using var client = await rig.ConnectAsync();

        // A browser that is still sending would lose an answer that came now.
        await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", MiB, known ? secret : "old"));
        await client.SendAsync(new byte[MiB - 1]);
        Assert.True(await client.IsQuietAsync());
        await client.SendAsync(new byte[1]);

        Assert.Equal(status, (await client.ReadAnswerAsync())?.Status);
    }

    [Fact]
    public async Task AKeptConnectionGoesOnAfterARefusedPart()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.OnPart = (_, _, _) =>
            Task.FromResult(new TransferReply(s_receiving, TransferRefusal.Position));
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", MiB, secret));
        await client.SendAsync(new byte[MiB]);
        Assert.Equal(409, (await client.ReadAnswerAsync())?.Status);
        await client.SendAsync(rig.Head("GET", "/state", session: secret));

        Assert.Equal(200, (await client.ReadAnswerAsync())?.Status);
    }

    [Fact]
    public async Task ABodyTooLargeToReadGetsItsAnswerAndAnEnd()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", "/list", 40 * MiB, "old"));
        await client.SendAsync(new byte[64 * 1024]);
        var answer = await client.ReadAnswerAsync();

        Assert.Equal((413, "tooLarge"), (answer?.Status, answer?.Error));
        AssertHeaders(answer!, closes: true);
        Assert.Empty(await client.ReadToEndAsync());
    }

    [Theory]
    [InlineData("/data?list=3&at=0")]
    [InlineData("/list")]
    public async Task ASecondRequestEndsTheOneThatWaits(string second)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var read = 0;
        rig.Transfer.OnPart = async (call, bytes, token) =>
        {
            if (call.Length == 10)
            {
                _ = await bytes.ReadAsync(token);
                Volatile.Write(ref read, 1);
                _ = await bytes.ReadAsync(token);
            }

            return await rig.Transfer.ReadAllAsync(call, bytes, token);
        };
        using var waiting = await rig.ConnectAsync();
        await waiting.SendAsync(rig.Head("POST", "/data?list=3&at=0", 10, secret) + "12345");
        await Wait.UntilAsync(() => Volatile.Read(ref read) == 1, "the first part");

        var answer = await rig.SendAsync("POST", second, "abc", secret);

        Assert.Equal(200, answer.Status);
        Assert.Empty(await waiting.ReadToEndAsync());
        Assert.Equal(1, rig.Transfer.Cancelled);
    }

    [Fact]
    public async Task APartThatIsShorterThanWhatFollowsLeavesTheRestAsANewHead()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", 5, secret) + "helloMORE\r\n\r\n");
        var first = await client.ReadAnswerAsync();
        var second = await client.ReadAnswerAsync();

        Assert.Equal(200, first?.Status);
        Assert.Equal("hello"u8.ToArray(), rig.Transfer.Received);
        Assert.Equal((400, "badRequest"), (second?.Status, second?.Error));
        Assert.Equal(["step", "error"], second!.Names);
        Assert.Empty(await client.ReadToEndAsync());
    }

    [Theory]
    [InlineData("/data?list=3&at=0")]
    [InlineData("/list")]
    public async Task ABodyThatEndsTooSoonIsGivenUp(string target)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("POST", target, 100, secret) + "0123456789");
        client.EndSending();

        Assert.Null(await client.ReadAnswerAsync());
        Assert.Equal(target == "/list" ? 0 : 1, rig.Transfer.Cancelled);
        Assert.Empty(rig.Transfer.Lists);
    }

    [Fact]
    public async Task ClosingEndsAWaitingPartAndEveryConnection()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var idle = await rig.ConnectAsync();
        using var part = await rig.ConnectAsync();
        await part.SendAsync(rig.Head("POST", "/data?list=3&at=0", 10, secret) + "12345");
        await Wait.UntilAsync(() => rig.Transfer.Received.Length == 5, "the part");

        await rig.Server.CloseAsync();

        Assert.Equal(1, rig.Transfer.Cancelled);
        Assert.Empty(await part.ReadToEndAsync());
        Assert.Empty(await idle.ReadToEndAsync());
        Assert.Equal(ReceiveServerState.Closed, rig.Server.Status.State);
        Assert.Null(rig.Server.Status.Address);
        _ = await Assert.ThrowsAsync<SocketException>(() => rig.ConnectAsync());
        await rig.Server.CloseAsync();
        await rig.Server.DisposeAsync();
    }

    [Fact]
    public async Task OpeningAgainOnTheSamePortKeepsCodeAndSession()
    {
        // Another program may take the port in between.
        for (var time = 1; ; time++)
        {
            await using var rig = await ReceiveRig.OpenAsync();
            var code = rig.Server.Status.Code;
            var secret = await rig.SignInAsync();
            var host = rig.Host;
            await rig.Server.CloseAsync();

            var result = await rig.Server.OpenAsync(ReceiveRig.Own);

            if (result != OpenResult.Same && time < 5)
            {
                continue;
            }

            Assert.Equal(OpenResult.Same, result);
            rig.Look();
            Assert.Equal(host, rig.Host);
            Assert.Equal(code, rig.Server.Status.Code);
            Assert.Equal(ReceiveServerState.Connected, rig.Server.Status.State);
            Assert.Equal("choose", (await rig.SendAsync("GET", "/state", session: secret)).Step);

            // Opening an open server closes it first.
            Assert.Equal(OpenResult.Same, await rig.Server.OpenAsync(ReceiveRig.Own));
            Assert.Equal("choose", (await rig.SendAsync("GET", "/state", session: secret)).Step);
            return;
        }
    }

    [Fact]
    public async Task AnotherPortIsANewAddressWithANewCode()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var code = rig.Server.Status.Code;
        var secret = await rig.SignInAsync();
        var host = rig.Host;
        var port = rig.Port;
        await rig.Server.CloseAsync();

        // Where this fails because another program has the port, the server cannot have it either.
        using var taken = Take(port);
        Assert.Equal(OpenResult.New, await rig.Server.OpenAsync(ReceiveRig.Own));

        rig.Look();
        Assert.NotEqual(host, rig.Host);
        Assert.NotEqual(code, rig.Server.Status.Code);
        Assert.Equal(ReceiveServerState.Waiting, rig.Server.Status.State);
        Assert.Equal("code", (await rig.SendAsync("GET", "/state", session: secret)).Step);
    }

    [Fact]
    public async Task NoPortIsToldWhenEveryPortIsTaken()
    {
        using var taken = Take(0);
        var port = ((IPEndPoint)taken!.LocalEndPoint!).Port;
        var log = new Paneport.Tests.Fakes.RecordingLog();
        await using var server = new ReceiveServer(
            new FakeTransfer(), ReceiveRig.Page, TimeProvider.System, log, [port]);

        Assert.Equal(OpenResult.NoPort, await server.OpenAsync(ReceiveRig.Own));

        Assert.Equal(ReceiveServerState.Closed, server.Status.State);
        Assert.Null(server.Status.Address);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task ACloseThatComesWhileAnOpeningWaitsLeavesTheServerClosed()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // A transfer that takes its time to stop, such as one in a slow write.
        rig.Transfer.OnList = async (_, _) =>
        {
            entered.SetResult();
            await held.Task;
            return new TransferReply(TransferStatus.Nothing);
        };
        using var client = await rig.ConnectAsync();
        await client.SendAsync(rig.Head("POST", "/list", 2, secret) + "{}");
        await entered.Task.WaitAsync(Token);

        var opening = rig.Server.OpenAsync(ReceiveRig.Own);
        var closing = rig.Server.CloseAsync();
        Assert.False(opening.IsCompleted);
        Assert.False(closing.IsCompleted);
        held.SetResult();

        Assert.Equal(OpenResult.Same, await opening);
        await closing;
        Assert.Equal(ReceiveServerState.Closed, rig.Server.Status.State);
        Assert.Null(await client.ReadAnswerAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewCodeAndAClosingDuringARunningRequest(bool codeFirst)
    {
        for (var time = 0; time < 20; time++)
        {
            await using var rig = await ReceiveRig.OpenAsync();
            var code = rig.Server.Status.Code;
            var secret = await rig.SignInAsync();
            using var client = await rig.ConnectAsync();
            await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", 10, secret) + "12345");
            await Wait.UntilAsync(() => rig.Transfer.Received.Length == 5, "the part");

            if (codeFirst)
            {
                rig.Server.NewCode();
            }

            var closing = rig.Server.CloseAsync();
            if (!codeFirst)
            {
                rig.Server.NewCode();
            }

            await closing;

            Assert.Equal(1, rig.Transfer.Cancelled);
            Assert.Equal(ReceiveServerState.Closed, rig.Server.Status.State);
            Assert.NotEqual(code, rig.Server.Status.Code);
            Assert.Null(await client.ReadAnswerAsync());
        }
    }

    [Fact]
    public async Task AComputerFromFarAwayIsClosedWithoutAWord()
    {
        // The phone's own network holds one address, and the computer comes from another.
        await using var rig = await ReceiveRig.OpenAsync(own: new LocalAddress(IPAddress.Loopback, 32));

        using var far = await RawClient.ConnectAsync(rig.Port, new IPAddress([127, 0, 0, 2]));

        Assert.Empty(await far.ReadToEndAsync());
        Assert.Equal(200, (await rig.SendAsync("GET", "/state")).Status);
        await rig.Server.CloseAsync();
        Assert.Equal("Receiving closed. Refused: far 1.", rig.Log.Lines[^1].Message);
    }

    [Fact]
    public async Task TheStatusSaysWhenTheBrowserWasHeardAndWhetherItHeardDone()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        Assert.Equal((false, 0L), (rig.Server.Status.HasToldDone, rig.Server.Status.LastHeard));
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = new TransferStatus { Step = TransferStep.Done, Name = "Orchard" };
        _ = await rig.SendAsync("GET", "/state", session: "old");
        Assert.Equal((false, 0L), (rig.Server.Status.HasToldDone, rig.Server.Status.LastHeard));

        rig.Time.Advance(1);
        _ = await rig.SendAsync("GET", "/state", session: secret);
        await Wait.UntilAsync(() => rig.Server.Status.HasToldDone, "the answer with done");
        Assert.Equal(rig.Time.GetTimestamp(), rig.Server.Status.LastHeard);
        Assert.Equal(0L, rig.Server.Status.LastTaken);

        rig.Transfer.Status = s_receiving;
        _ = await rig.SendAsync("POST", "/list", "{}", secret);
        Assert.False(rig.Server.Status.HasToldDone);
        var listed = rig.Time.GetTimestamp();
        Assert.Equal(listed, rig.Server.Status.LastTaken);

        // A browser that asks takes nothing there.
        rig.Time.Advance(1);
        _ = await rig.SendAsync("GET", "/state", session: secret);
        Assert.Equal(listed, rig.Server.Status.LastTaken);

        // The bytes of a part count as they come, and not only its head.
        using var client = await rig.ConnectAsync();
        await client.SendAsync(rig.Head("POST", "/data?list=3&at=0", 10, secret));
        await Wait.UntilAsync(() => rig.Transfer.Parts.Count == 1, "the part");
        rig.Time.Advance(2);
        await client.SendAsync("12345");
        await Wait.UntilAsync(
            () => rig.Server.Status.LastTaken == rig.Time.GetTimestamp(), "the bytes of the part");
        Assert.Equal(rig.Time.GetTimestamp(), rig.Server.Status.LastHeard);
    }

    // The page of the app goes by these to tell whether a transfer is under way.
    [Fact]
    public async Task TheStatusSaysWhetherTheLastListOfThisSessionWasTaken()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = s_receiving;
        Assert.False(rig.Server.Status.HasList);

        _ = await rig.SendAsync("POST", "/list", "{}", secret);
        await Wait.UntilAsync(() => rig.Server.Status.HasList, "the list");

        // A list that is refused makes the page let go of the one before.
        rig.Transfer.OnList = (_, _) =>
            Task.FromResult(new TransferReply(s_receiving, TransferRefusal.OtherFolder));
        _ = await rig.SendAsync("POST", "/list", "{}", secret);
        await Wait.UntilAsync(() => !rig.Server.Status.HasList, "the refusal");

        rig.Transfer.OnList = null;
        _ = await rig.SendAsync("POST", "/list", "{}", secret);
        await Wait.UntilAsync(() => rig.Server.Status.HasList, "the second list");
        rig.Server.NewCode();
        Assert.False(rig.Server.Status.HasList);
    }

    // A connection that the server closes at once can lose the answer that is on its way.
    [Fact]
    public async Task TheBrowserIsToldDoneOnlyOnceTheConnectionOfThatAnswerHasEnded()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = new TransferStatus { Step = TransferStep.Done, Name = "Orchard" };
        using var client = await rig.ConnectAsync();

        await client.SendAsync(rig.Head("GET", "/state", session: secret));
        var answer = await client.ReadAnswerAsync();

        Assert.Equal("close", answer!.Headers["Connection"]);
        Assert.Empty(await client.ReadToEndAsync());
        Assert.False(rig.Server.Status.HasToldDone);
        client.Dispose();
        await Wait.UntilAsync(() => rig.Server.Status.HasToldDone, "the answer with done");
    }

    [Fact]
    public async Task ANewCodeForgetsThatTheSessionBeforeWasToldDone()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = new TransferStatus { Step = TransferStep.Done, Name = "Orchard" };
        _ = await rig.SendAsync("GET", "/state", session: secret);
        await Wait.UntilAsync(() => rig.Server.Status.HasToldDone, "the answer with done");

        rig.Server.NewCode();

        Assert.False(rig.Server.Status.HasToldDone);
    }

    [Fact]
    public async Task TheAnswerSaysThatWhatItNamesIsAZip()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        rig.Transfer.Status = new TransferStatus { Name = "Orchard.zip", IsZip = true };

        var zip = await rig.SendAsync("GET", "/state", session: secret);
        rig.Transfer.Status = new TransferStatus { Name = "Orchard" };
        var folder = await rig.SendAsync("GET", "/state", session: secret);

        Assert.Contains("\"zip\":true", Encoding.UTF8.GetString(zip.Body), StringComparison.Ordinal);
        Assert.DoesNotContain("zip", Encoding.UTF8.GetString(folder.Body), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLogHoldsCountsAndNothingOfWhoOrWhat()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var code = rig.Server.Status.Code;
        _ = await rig.SendAsync("GET", "/state", session: null);
        _ = await rig.TypeAsync(rig.WrongCode());
        _ = await rig.SendAsync("GET", "/Orchard");
        var secret = await rig.SignInAsync();
        _ = await rig.SendAsync("POST", "/list", "{\"name\":\"Orchard\"}", secret);
        _ = await rig.SendAsync("GET", "/Orchard", session: secret);
        await rig.Server.CloseAsync();

        Assert.Equal(
            [
                "Receiving is open.",
                "A computer connected.",
                "Receiving closed. Refused: foreign 1, noSuchPage 2, wrongCode 1.",
            ],
            rig.Log.Lines.Select(line => line.Message));
        foreach (var line in rig.Log.Lines)
        {
            Assert.DoesNotContain(code, line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(
                rig.Port.ToString(CultureInfo.InvariantCulture), line.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(10, 0, 0, 1, true)]
    [InlineData(10, 255, 255, 255, true)]
    [InlineData(172, 16, 0, 1, true)]
    [InlineData(172, 31, 255, 1, true)]
    [InlineData(172, 15, 0, 1, false)]
    [InlineData(172, 32, 0, 1, false)]
    [InlineData(192, 168, 1, 2, true)]
    [InlineData(192, 169, 1, 2, false)]
    [InlineData(169, 254, 7, 7, true)]
    [InlineData(169, 253, 7, 7, false)]
    [InlineData(8, 8, 8, 8, false)]
    [InlineData(100, 64, 0, 9, true)]
    [InlineData(100, 127, 3, 9, true)]
    [InlineData(100, 128, 0, 9, false)]
    public void OnlyAComputerOfALocalNetworkIsNear(byte first, byte second, byte third, byte fourth, bool near)
    {
        // A network of the phone's that is neither private nor link-local.
        var own = new LocalAddress(new IPAddress([100, 64, 0, 1]), 10);
        var computer = new IPAddress([first, second, third, fourth]);

        Assert.Equal(near, LocalNetwork.IsNear(computer, own));
        Assert.Equal(near, LocalNetwork.IsNear(computer.MapToIPv6(), own));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(33)]
    [InlineData(-1)]
    public void APrefixThatIsNoneMakesNothingNear(int prefix)
    {
        var address = new IPAddress([100, 64, 0, 1]);

        Assert.False(LocalNetwork.IsNear(address, new LocalAddress(address, prefix)));
        Assert.True(LocalNetwork.IsNear(address, new LocalAddress(address, 32)));
        Assert.False(LocalNetwork.IsNear(IPAddress.IPv6Loopback, new LocalAddress(address, 10)));
    }

    [Fact]
    public void ASessionsCodeIsForOneUse()
    {
        var session = new ReceiveSession();
        var code = session.Code;

        var secret = session.Use(code);

        Assert.NotNull(secret);
        Assert.True(session.IsConnected);
        Assert.Null(session.Use(code));
        Assert.Equal(ReceiveSession.Tries, session.TriesLeft);
        Assert.True(session.Is(secret));
        Assert.False(session.Is(secret[1..]));
        Assert.False(session.Is(string.Empty));
        Assert.False(session.Is(null));
    }

    [Fact]
    public void ANewCodeHasAllItsTriesAndNoSession()
    {
        var session = new ReceiveSession();
        var code = session.Code;
        var secret = session.Use(code);
        session.Renew();

        Assert.NotEqual(code, session.Code);
        Assert.False(session.Is(secret));
        Assert.False(session.IsConnected);
        var wrong = session.Code == "000000" ? "000001" : "000000";
        for (var time = 0; time < ReceiveSession.Tries; time++)
        {
            Assert.Null(session.Use(wrong));
        }

        // No try is left, also for the right one.
        Assert.Null(session.Use(session.Code));
        Assert.Equal(0, session.TriesLeft);
        session.Renew();
        Assert.Equal(ReceiveSession.Tries, session.TriesLeft);
        Assert.NotEqual(secret, session.Use(session.Code));
    }

    private static void AssertHeaders(RawAnswer answer, bool closes)
    {
        var headers = answer.Headers;
        Assert.Equal(closes ? "close" : "keep-alive", headers["Connection"]);
        Assert.Equal("no-store", headers["Cache-Control"]);
        Assert.Equal("nosniff", headers["X-Content-Type-Options"]);
        Assert.Equal("same-origin", headers["Referrer-Policy"]);
        Assert.Equal("same-origin", headers["Cross-Origin-Resource-Policy"]);
        Assert.Equal(
            "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src data:; " +
            "base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
            headers["Content-Security-Policy"]);
        Assert.True(headers.ContainsKey("Content-Type"));
        Assert.DoesNotContain(
            headers.Keys, name => name.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Date", headers.Keys);
        Assert.DoesNotContain("Server", headers.Keys);
    }

    private static byte[] Pattern(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static async Task SendInPiecesAsync(RawClient client, byte[] bytes, int size)
    {
        for (var at = 0; at < bytes.Length; at += size)
        {
            await client.SendAsync(bytes.AsMemory(at, Math.Min(size, bytes.Length - at)));
            await Task.Yield();
        }
    }

    // Another program that listens on a port; null when one does already.
    private static Socket? Take(int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            socket.Listen(1);
            return socket;
        }
        catch (SocketException)
        {
            socket.Dispose();
            return null;
        }
    }
}
