// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Sockets;
using System.Text;
using Paneport.Core.Receiving;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

public sealed class HttpHeadTests
{
    private const string Whole =
        "POST /data?list=3&at=0 HTTP/1.1\r\nHost: phone:8080\r\nPaneport-Session:\r\nContent-Length: 5\r\n\r\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AGetOfThePageIsRead()
    {
        var head = Parse("GET / HTTP/1.1\r\nHost: phone:8080\r\nUser-Agent: x\r\nExpect: 100-continue\r\n");

        Assert.Equal(new HttpHead("GET", "/", string.Empty, null, "phone:8080", null, null, false), head);
    }

    [Fact]
    public void NamesAreReadInAnyCaseAndValuesWithoutTheirSpaces()
    {
        var head = Parse(
            "POST /data?list=3&at=0 HTTP/1.1\r\nhOST:phone:8080 \t\r\norigin: \thttp://phone:8080\r\n" +
            "PANEPORT-SESSION:  abc\r\ncontent-length: 8388608\r\nConnection: Keep-Alive, CLOSE\r\n");

        Assert.Equal(
            new HttpHead(
                "POST", "/data", "list=3&at=0", 8388608, "phone:8080", "http://phone:8080", "abc", true),
            head);
    }

    [Fact]
    public void AnEmptyValueIsAValue()
    {
        var head = Parse("GET /state HTTP/1.1\r\nPaneport-Session:\r\nContent-Length: 0\r\n");

        Assert.Equal(string.Empty, head.Session);
        Assert.Equal(0, head.ContentLength);
        Assert.False(head.Closes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("GET / HTTP/1.0\r\n")]
    [InlineData("GET / HTTP/1.1 \r\n")]
    [InlineData("GET  / HTTP/1.1\r\n")]
    [InlineData("GET /  HTTP/1.1\r\n")]
    [InlineData(" GET / HTTP/1.1\r\n")]
    [InlineData("GET /\r\n")]
    [InlineData("GET HTTP/1.1\r\n")]
    [InlineData("GET page HTTP/1.1\r\n")]
    [InlineData("GET http://phone/ HTTP/1.1\r\n")]
    [InlineData("GET /a\tb HTTP/1.1\r\n")]
    [InlineData("GET /a b HTTP/1.1\r\n")]
    [InlineData("GET /\u00e9 HTTP/1.1\r\n")]
    [InlineData("G\u00c9T / HTTP/1.1\r\n")]
    [InlineData("GET / HTTP/1.1\nHost: a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\nOrigin: b\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\rb\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\0\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\u0001\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\n more\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\n\tmore\r\n")]
    [InlineData("GET / HTTP/1.1\r\n\r\nHost: a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost : a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost\t: a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nContent Length: 1\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost\r\n")]
    [InlineData("GET / HTTP/1.1\r\n: a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\nhost: a\r\n")]
    [InlineData("GET / HTTP/1.1\r\nOrigin: a\r\nOrigin: a\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: 1\r\nContent-Length: 1\r\n")]
    [InlineData("GET / HTTP/1.1\r\nPaneport-Session:\r\nPaneport-Session:\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nTransfer-Encoding: chunked\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nTransfer-Encoding: identity\r\nContent-Length: 1\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length:\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: -1\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: +1\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: 1.0\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: 1, 1\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: 0x10\r\n")]
    [InlineData("POST /code HTTP/1.1\r\nContent-Length: 1000000000000000000\r\n")]
    [InlineData("GET / HTTP/1.1\r\nContent-Length: 1\r\n")]
    public void WhatCanBeReadInTwoWaysIsRefused(string head)
    {
        Assert.Null(HttpHead.Parse(Encoding.Latin1.GetBytes(head), out var refusal));
        Assert.Equal(400, refusal);
    }

    [Fact]
    public async Task AHeadThatIsCutAtAnyByteIsNone()
    {
        for (var length = 0; length < Whole.Length; length++)
        {
            using var pair = await PairAsync();
            await pair.Client.SendAsync(Whole[..length]);
            pair.Client.EndSending();

            Assert.Null(await pair.Server.ReadHeadAsync(TimeSpan.FromSeconds(10), Token));
            Assert.Equal(0, pair.Server.Refusal);
        }
    }

    [Fact]
    public async Task AHeadThatComesByteByByteIsWhole()
    {
        using var pair = await PairAsync();
        var read = pair.Server.ReadHeadAsync(TimeSpan.FromSeconds(30), Token);
        foreach (var letter in Whole)
        {
            await pair.Client.SendAsync(letter.ToString());
        }

        var head = await read;

        Assert.Equal("/data", head?.Path);
        Assert.Equal(5, pair.Server.BodyLeft);
    }

    [Fact]
    public async Task TwoRequestsThatComeAtOnceAreReadOneAfterTheOther()
    {
        using var pair = await PairAsync();
        await pair.Client.SendAsync(Whole + "hello" + "GET /state HTTP/1.1\r\n\r\n");

        var first = await pair.Server.ReadHeadAsync(TimeSpan.FromSeconds(10), Token);
        var body = await pair.Server.ReadBodyAsync(5, Token);
        var second = await pair.Server.ReadHeadAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal("/data", first?.Path);
        Assert.Equal("hello"u8.ToArray(), body);
        Assert.Equal("/state", second?.Path);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await pair.Server.ReadAsync(Token));
    }

    private static HttpHead Parse(string text)
    {
        var head = HttpHead.Parse(Encoding.Latin1.GetBytes(text), out var refusal);
        Assert.Equal(0, refusal);
        Assert.NotNull(head);
        return head;
    }

    private static async Task<Pair> PairAsync()
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        var client = await RawClient.ConnectAsync(((IPEndPoint)listener.LocalEndPoint!).Port);
        var server = new HttpConnection(await listener.AcceptAsync(Token), TimeProvider.System);
        return new Pair(client, server);
    }

    private sealed record Pair(RawClient Client, HttpConnection Server) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Server.Dispose();
        }
    }
}
