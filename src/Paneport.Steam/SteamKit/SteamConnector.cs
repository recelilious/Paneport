// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Paneport.Core.Logging;
using Paneport.Steam.Logging;
using SteamKit2;

namespace Paneport.Steam.SteamKit;

// Opens the connections of the HTTP clients that SteamKit2 asks for (steam-service.md section 11).
// It does what SocketsHttpHandler does by itself, in two steps that can be told apart: it looks the
// name up, then connects one dual-mode TCP socket to the addresses that it found. A step that fails
// is logged without the name or an address, and the exception goes on as it came.
internal sealed class SteamConnector
{
    private const string LogSource = "SteamConnection";

    private readonly RedactingLog _log;
    private readonly TimeProvider _time;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _lookUp;

    public SteamConnector(
        RedactingLog log, TimeProvider time, Func<string, CancellationToken, Task<IPAddress[]>>? lookUp = null)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(time);
        _log = log;
        _time = time;
        _lookUp = lookUp ?? Dns.GetHostAddressesAsync;
    }

    // The token is the handler's: it ends a connection that takes longer than the handler's limit.
    public async ValueTask<Stream> ConnectAsync(
        HttpClientPurpose purpose, DnsEndPoint endPoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endPoint);
        var started = _time.GetTimestamp();
        IPAddress[] addresses;
        try
        {
            addresses = await _lookUp(endPoint.Host, cancellationToken).ConfigureAwait(false);

            // A lookup that already runs may not heed the token, as on iOS. A limit that passed
            // meanwhile is then the lookup's failure and not the connection's.
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception exception)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                $"The lookup for a {purpose} connection ended after {Seconds(started)} s: {Kind(exception)}.");
            throw;
        }

        var lookup = Seconds(started);
        started = _time.GetTimestamp();
        Socket? socket = null;
        try
        {
            // A socket that is made without an address family takes IPv6 and IPv4. .NET gives it a
            // new handle after an address that failed, and keeps these options.
            socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(addresses, endPoint.Port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch (Exception exception)
        {
            socket?.Dispose();
            _log.Write(
                LogLevel.Warning,
                LogSource,
                $"The connection for {purpose}, with addresses: {addresses.Length}, ended after {Seconds(started)} s "
                + $"(the lookup before it took {lookup} s): {Kind(exception)}.");
            throw;
        }
    }

    private static string Kind(Exception exception) => exception is SocketException socket
        ? $"{exception.GetType().Name} ({socket.SocketErrorCode})"
        : exception.GetType().Name;

    private string Seconds(long started) =>
        _time.GetElapsedTime(started).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
}
