// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Sockets;
using Paneport.Core.Logging;
using Paneport.Steam.Logging;
using Paneport.Steam.SteamKit;
using Paneport.Tests.Fakes;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// The connections of SteamKit2's HTTP clients and what the log says of one that fails
// (steam-service.md section 11). Nothing here leaves the computer: the lookups are the tests' own,
// and the connections go to the loopback interface.
public sealed class SteamConnectorTests
{
    private const string Host = "cm.example.invalid";
    private const int Port = 443;

    private readonly RecordingLog _log = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ALookupThatFailsIsSaidAndItsExceptionGoesOn()
    {
        var failure = new SocketException((int)SocketError.HostNotFound);
        var connector = Connector((host, _) =>
        {
            Assert.Equal(Host, host);
            _time.Advance(TimeSpan.FromSeconds(3));
            throw failure;
        });

        var thrown = await Assert.ThrowsAsync<SocketException>(
            () => connector.ConnectAsync(HttpClientPurpose.CMWebSocket, new DnsEndPoint(Host, Port), Token).AsTask());

        Assert.Same(failure, thrown);
        AssertOneWarning("The lookup for a CMWebSocket connection ended after 3.0 s: SocketException (HostNotFound).");
    }

    [Fact]
    public async Task ALookupThatIsCancelledIsSaid()
    {
        using var limit = new CancellationTokenSource();
        var connector = Connector((_, cancellationToken) =>
        {
            Assert.Equal(limit.Token, cancellationToken);
            _time.Advance(TimeSpan.FromSeconds(10));
            limit.Cancel();
            return Task.FromCanceled<IPAddress[]>(cancellationToken);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => connector.ConnectAsync(HttpClientPurpose.WebAPI, new DnsEndPoint(Host, Port), limit.Token).AsTask());

        AssertOneWarning("The lookup for a WebAPI connection ended after 10.0 s: TaskCanceledException.");
    }

    // A lookup that runs may not heed the token. The limit that passed meanwhile is still the
    // lookup's.
    [Fact]
    public async Task ALookupThatOutlastsTheLimitIsTheStepThatFailed()
    {
        using var limit = new CancellationTokenSource();
        var connector = Connector((_, _) =>
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            limit.Cancel();
            return Task.FromResult<IPAddress[]>([IPAddress.Loopback]);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => connector.ConnectAsync(HttpClientPurpose.CDN, new DnsEndPoint(Host, Port), limit.Token).AsTask());

        AssertOneWarning("The lookup for a CDN connection ended after 30.0 s: OperationCanceledException.");
    }

    [Fact]
    public async Task AConnectionThatIsRefusedIsSaidWithTheNumberOfAddresses()
    {
        using var closed = ClosedPort();
        var port = ((IPEndPoint)closed.LocalEndPoint!).Port;
        var connector = Connector((_, _) =>
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            return Task.FromResult<IPAddress[]>([IPAddress.Loopback, IPAddress.Loopback]);
        });

        var thrown = await Assert.ThrowsAsync<SocketException>(
            () => connector.ConnectAsync(HttpClientPurpose.CDN, new DnsEndPoint(Host, port), Token).AsTask());

        Assert.Equal(SocketError.ConnectionRefused, thrown.SocketErrorCode);
        AssertOneWarning(
            "The connection for CDN, with addresses: 2, ended after 0.0 s (the lookup before it took 1.0 s): "
            + "SocketException (ConnectionRefused).");
    }

    // One socket goes on to the next address after one that failed, also where the system gives a
    // handle one attempt only.
    [Fact]
    public async Task TheNextAddressIsTriedAndNothingIsSaidOfAConnectionThatWorks()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connector = Connector((_, _) => Task.FromResult<IPAddress[]>([IPAddress.IPv6Loopback, IPAddress.Loopback]));

        var accept = listener.AcceptTcpClientAsync(Token);
        await using var stream = await connector.ConnectAsync(HttpClientPurpose.CMWebSocket, new DnsEndPoint(Host, port), Token);
        using var server = await accept;
        await stream.WriteAsync(new byte[] { 7 }, Token);
        var received = new byte[1];
        await server.GetStream().ReadExactlyAsync(received, Token);

        Assert.Equal(7, received[0]);
        var socket = Assert.IsType<NetworkStream>(stream).Socket;
        Assert.True(socket.NoDelay);
        Assert.True(socket.DualMode);
        Assert.Empty(_log.Lines);
    }

    // The handler that SteamServices gives SteamKit2, with the system's own lookup.
    [Fact]
    public async Task AClientOfSteamKitsGetsItsAnswerThroughTheConnector()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serve = ServeOneAsync(listener);
        using var client = Client(Connector(lookUp: null), TimeSpan.FromSeconds(10));

        var answer = await client.GetStringAsync(new Uri($"http://{IPAddress.Loopback}:{port}/"), Token);
        await serve;

        Assert.Equal("ok", answer);
        Assert.Empty(_log.Lines);
    }

    // As the log of 2026-12-26 had it: a request that passed the handler's limit is a
    // TaskCanceledException, and the line about the server names what is inside it too.
    [Fact]
    public async Task TheHandlersLimitEndsTheLookupAndTheTypesOfTheFailureAreNamed()
    {
        var connector = Connector(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return [IPAddress.Loopback];
        });
        using var client = Client(connector, TimeSpan.FromMilliseconds(100));

        var thrown = await Assert.ThrowsAsync<TaskCanceledException>(
            () => client.GetStringAsync(new Uri($"http://{Host}/"), Token));

        Assert.Equal("TaskCanceledException (TimeoutException)", SteamKitConnection.FailureKind(thrown));
        Assert.Equal("InvalidOperationException", SteamKitConnection.FailureKind(new InvalidOperationException()));
        var line = Assert.Single(_log.Lines);
        Assert.StartsWith("The lookup for a WebAPI connection ended after ", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Host, line.Message, StringComparison.Ordinal);
    }

    private static HttpClient Client(SteamConnector connector, TimeSpan limit)
    {
        var handler = SteamServices.CreateHttpHandler(HttpClientPurpose.WebAPI, connector);
        handler.UseProxy = false;
        handler.ConnectTimeout = limit;
        return new HttpClient(handler);
    }

    private static async Task ServeOneAsync(TcpListener listener)
    {
        using var server = await listener.AcceptTcpClientAsync(Token);
        var stream = server.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        while (await reader.ReadLineAsync(Token) is { Length: > 0 })
        {
        }

        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray(), Token);
    }

    // A socket that holds a port of the loopback interface and never listens. The port refuses every connection, and no
    // other test can get it and listen there meanwhile.
    private static Socket ClosedPort()
    {
        var holder = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        holder.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return holder;
    }

    private SteamConnector Connector(Func<string, CancellationToken, Task<IPAddress[]>>? lookUp) =>
        new(new RedactingLog(_log), _time, lookUp);

    // One warning of the connection's source, which holds no name and no address.
    private void AssertOneWarning(string message)
    {
        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("SteamConnection", line.Source);
        Assert.Equal(message, line.Message);
        Assert.DoesNotContain(Host, line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(IPAddress.Loopback.ToString(), line.Message, StringComparison.Ordinal);
    }
}
