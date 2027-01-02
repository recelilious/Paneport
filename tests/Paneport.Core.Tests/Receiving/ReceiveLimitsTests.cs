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
    public async Task ANinthConnectionIsClosedAtOnce()
    {
        await using var rig = await ReceiveRig.OpenAsync();
        var clients = new List<RawClient>();
        try
        {
            for (var number = 0; number < 8; number++)
            {
                clients.Add(await rig.ConnectAsync());
            }

            using (var ninth = await rig.ConnectAsync())
            {
                Assert.Empty(await ninth.ReadToEndAsync());
            }

            // The first eight are served.
            foreach (var client in clients)
            {
                Assert.True(await client.IsQuietAsync());
            }

            await clients[7].SendAsync(rig.Head("GET", "/state"));
            Assert.Equal(200, (await clients[7].ReadAnswerAsync())?.Status);
            clients[7].Dispose();

            // Its place is free once the server has seen its end.
            await Wait.UntilAsync(() => rig.Time.Settings(2) >= 1, "the end of the answered one");
            RawAnswer? answer = null;
            for (var time = 0; time < 200 && answer is null; time++)
            {
                using var next = await rig.ConnectAsync();
                try
                {
                    await next.SendAsync(rig.Head("GET", "/state"));
                    answer = await next.ReadAnswerAsync();
                }
                catch (SocketException)
                {
                    // Closed before the request was sent: no place yet.
                }

                await Task.Delay(10, Token);
            }

            Assert.Equal(200, answer?.Status);
        }
        finally
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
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
