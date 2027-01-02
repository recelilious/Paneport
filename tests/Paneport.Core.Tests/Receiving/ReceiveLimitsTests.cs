// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Sockets;
using Paneport.Core.Receiving;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// The limits of a connection, each at its last second and at its end.
public sealed class ReceiveLimitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AConnectionWithoutAByteEndsWithoutAnAnswer()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();
        await rig.Time.SetAsync(10, 1);

        rig.Time.Advance(9);
        Assert.True(await client.IsQuietAsync());
        rig.Time.Advance(1);

        Assert.Empty(await client.ReadToEndAsync());
    }

    [Fact]
    public async Task AHeadHasTenSecondsFromItsFirstByte()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();
        await rig.Time.SetAsync(10, 1);
        rig.Time.Advance(5);

        await client.SendAsync("GET /state HT");
        await rig.Time.SetAsync(10, 2);
        rig.Time.Advance(9);
        await client.SendAsync("TP/1.1\r\n");
        Assert.True(await client.IsQuietAsync());
        rig.Time.Advance(1);
        var answer = await client.ReadAnswerAsync();

        Assert.Equal((408, "tooSlow", "code"), (answer?.Status, answer?.Error, answer?.Step));
        Assert.Equal("close", answer!.Headers["Connection"]);
        Assert.Empty(await client.ReadToEndAsync());
    }

    [Fact]
    public async Task AConnectionWithTheSessionMayWaitAMinute()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var client = await rig.ConnectAsync();
        await client.SendAsync(rig.Head("GET", "/state", session: secret));
        Assert.Equal(200, (await client.ReadAnswerAsync())?.Status);
        await rig.Time.SetAsync(60, 1);

        rig.Time.Advance(59);
        Assert.True(await client.IsQuietAsync());
        rig.Time.Advance(1);

        Assert.Empty(await client.ReadToEndAsync());
    }

    [Fact]
    public async Task ABodyThatStandsStillIsGivenUp()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        using var client = await rig.ConnectAsync();
        var set = rig.Time.Settings(30);
        await client.SendAsync(rig.Head("POST", "/data?list=1&at=0", 100, secret));
        await rig.Time.SetAsync(30, set + 1);

        // Every byte gives it another 30 s.
        rig.Time.Advance(20);
        await client.SendAsync("x");
        await rig.Time.SetAsync(30, set + 2);
        rig.Time.Advance(29);
        Assert.True(await client.IsQuietAsync());
        Assert.Equal(0, rig.Transfer.Cancelled);
        rig.Time.Advance(1);

        Assert.Null(await client.ReadAnswerAsync());
        Assert.Equal(1, rig.Transfer.Cancelled);
    }

    [Fact]
    public async Task ATransferThatTakesLongWithTheBytesIsNotTooSlow()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Transfer.OnPart = async (call, bytes, token) =>
        {
            var first = await bytes.ReadAsync(token);
            writing.SetResult();
            await held.Task;
            return await rig.Transfer.ReadAllAsync(call with { Length = call.Length - first.Length }, bytes, token);
        };
        using var client = await rig.ConnectAsync();
        await client.SendAsync(rig.Head("POST", "/data?list=1&at=0", 6, secret) + "abc");
        await writing.Task.WaitAsync(Token);

        rig.Time.Advance(600);
        held.SetResult();
        await client.SendAsync("def");

        Assert.Equal(200, (await client.ReadAnswerAsync())?.Status);
    }

    [Fact]
    public async Task AnAnswerHasThirtySecondsToBeTaken()
    {
        var time = new ArmedTime(new FakeTimeProvider());
        var (client, socket) = await PairAsync(4096);
        using var reader = client;

        // Without a buffer of its own the sender waits for the reader, as on the phone once its buffer is full.
        socket.SendBufferSize = 0;
        using var connection = new HttpConnection(socket, time);
        var answering = connection.AnswerAsync(200, "text/plain", new byte[32 * 1024 * 1024], true, null, Token);
        await time.SetAsync(30, 1);

        time.Advance(29);
        await Task.Delay(50, Token);
        Assert.False(answering.IsCompleted);
        time.Advance(1);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => answering.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    [Fact]
    public async Task ARefusedSenderThatGoesOnIsClosedAfterTwoSeconds()
    {
        var time = new ArmedTime(new FakeTimeProvider());
        var (client, socket) = await PairAsync();
        using var reader = client;
        using var connection = new HttpConnection(socket, time);

        var closing = connection.CloseGentlyAsync();
        await time.SetAsync(2, 1);

        // Its sending side is closed at once, and what still comes does not add to the time.
        Assert.Empty(await client.ReadToEndAsync());
        time.Advance(1);
        await client.SendAsync("more");
        await Task.Delay(50, Token);
        Assert.False(closing.IsCompleted);
        time.Advance(1);
        await closing.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [Theory]
    [InlineData(16 * 1024, 200)]
    [InlineData((16 * 1024) + 1, 431)]
    public async Task AHeadHasSixteenKiB(int length, int status)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();
        var bare = rig.Head("GET", "/state", lines: "X: ");
        var head = rig.Head("GET", "/state", lines: "X: " + new string('x', length - bare.Length));
        Assert.Equal(length, head.Length);

        await client.SendAsync(head);
        var answer = await client.ReadAnswerAsync();

        Assert.Equal(status, answer?.Status);
        Assert.Equal(status == 200 ? null : "tooLarge", answer!.Error);
    }

    [Fact]
    public async Task AHeadWithoutAnEndIsRefusedAtSixteenKiB()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();

        await client.SendAsync(new string('x', 16 * 1024));
        var answer = await client.ReadAnswerAsync();

        Assert.Equal((431, "tooLarge"), (answer?.Status, answer?.Error));
        Assert.Empty(await client.ReadToEndAsync());
    }

    [Fact]
    public async Task ANinthConnectionTakesThePlaceOfTheOldestStranger()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var clients = new List<RawClient>();
        try
        {
            for (var number = 0; number < 9; number++)
            {
                clients.Add(await rig.ConnectAsync());
            }

            // The first made room, and the others are served.
            Assert.Empty(await clients[0].ReadToEndAsync());
            foreach (var client in clients.Skip(1))
            {
                Assert.True(await client.IsQuietAsync());
            }

            await clients[8].SendAsync(rig.Head("GET", "/state"));
            Assert.Equal(200, (await clients[8].ReadAnswerAsync())?.Status);
        }
        finally
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    // Strangers who only connect, while a part arrives and the player's browser connects anew.
    [Fact]
    public async Task AConnectionThatHasShownTheSessionKeepsItsPlace()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var secret = await rig.SignInAsync();
        var clients = new List<RawClient>();
        var strangers = new List<RawClient>();

        async Task<RawClient> openAsync(List<RawClient> among)
        {
            var client = await rig.ConnectAsync();
            clients.Add(client);
            among.Add(client);
            return client;
        }

        async Task<string?> askAsync(RawClient client)
        {
            await client.SendAsync(rig.Head("GET", "/state", session: secret));
            return (await client.ReadAnswerAsync())?.Step;
        }

        try
        {
            var sender = await openAsync([]);
            await sender.SendAsync(rig.Head("POST", "/data?list=1&at=0", 6, secret) + "abc");
            await Wait.UntilAsync(() => rig.Transfer.Parts.Count == 1, "the part");

            // Seven places are left, so from the eighth stranger on the oldest makes room.
            for (var number = 0; number < 30; number++)
            {
                _ = await openAsync(strangers);
                if (number >= 7)
                {
                    Assert.Empty(await rig.MadeRoomAsync(strangers[number - 7]));
                }
            }

            var anew = await openAsync([]);
            Assert.Empty(await rig.MadeRoomAsync(strangers[23]));
            Assert.Equal("choose", await askAsync(anew));
            for (var number = 30; number < 50; number++)
            {
                _ = await openAsync(strangers);
                Assert.Empty(await rig.MadeRoomAsync(strangers[number - 6]));
            }

            Assert.Equal("choose", await askAsync(anew));
            await sender.SendAsync("def");
            Assert.Equal(200, (await sender.ReadAnswerAsync())?.Status);
            Assert.Equal("abcdef"u8.ToArray(), rig.Transfer.Received);

            // With the session on all eight, a stranger finds no place.
            for (var number = 0; number < 6; number++)
            {
                Assert.Equal("choose", await askAsync(await openAsync([])));
            }

            Assert.Empty(await (await openAsync(strangers)).ReadToEndAsync());
        }
        finally
        {
            clients.ForEach(client => client.Dispose());
        }
    }

    // A neighbour with one address, however many connections they open, while the player's browser loads the page.
    [Fact]
    public async Task ANeighbourPushesOutOnlyTheirOwnConnections()
    {
        var neighbour = new IPAddress([127, 0, 0, 2]);
        await using var rig = await ReceiveRig.OpenAsync();
        var players = new List<RawClient>();
        var theirs = new List<RawClient>();
        try
        {
            for (var number = 0; number < 3; number++)
            {
                players.Add(await rig.ConnectAsync());
            }

            // Five places are left, so from the sixth on each one takes the place of the oldest of their own.
            for (var number = 0; number < 20; number++)
            {
                theirs.Add(await RawClient.ConnectAsync(rig.Port, neighbour));
                if (number >= 5)
                {
                    Assert.Empty(await rig.MadeRoomAsync(theirs[number - 5]));
                }
            }

            foreach (var player in players)
            {
                Assert.True(await player.IsQuietAsync());
            }

            // The browser comes back on a new connection, and it is the neighbour who makes room for it.
            players.Add(await rig.ConnectAsync());
            Assert.Empty(await rig.MadeRoomAsync(theirs[15]));
            await players[^1].SendAsync(rig.Head("GET", "/state"));
            Assert.Equal(200, (await players[^1].ReadAnswerAsync())?.Status);
        }
        finally
        {
            players.ForEach(client => client.Dispose());
            theirs.ForEach(client => client.Dispose());
        }
    }

    // A byte now and then would otherwise hold a place for as long as the stranger likes.
    [Theory]
    [InlineData("/list", 1000)]
    [InlineData("/code", 100)]
    public async Task ABodyWithoutTheSessionHasTenSecondsInAll(string target, int length)
    {
        await using var rig = await ReceiveRig.OpenAsync();
        using var client = await rig.ConnectAsync();
        var set = rig.Time.Settings(30);
        await client.SendAsync(rig.Head("POST", target, length));
        await rig.Time.SetAsync(30, set + 1);

        rig.Time.Advance(9);
        await client.SendAsync("x");
        await rig.Time.SetAsync(30, set + 2);
        Assert.True(await client.IsQuietAsync());
        rig.Time.Advance(1);

        Assert.Empty(await client.ReadToEndAsync());
    }

    // The collector would run all the time if each connection got a buffer of its own.
    [Fact]
    public async Task TheBufferOfAConnectionIsHandedOnToTheNext()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        for (var number = 0; number < 20; number++)
        {
            Assert.Equal(200, (await rig.SendAsync("GET", "/state")).Status);
            await Wait.UntilAsync(() => rig.Server.KeptBuffers > 0, "the buffer");
        }

        Assert.Equal(1, rig.Server.KeptBuffers);
    }

    private static async Task<(RawClient Client, Socket Server)> PairAsync(int receive = 0)
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        var client = await RawClient.ConnectAsync(((IPEndPoint)listener.LocalEndPoint!).Port, receive: receive);
        return (client, await listener.AcceptAsync(Token));
    }
}
