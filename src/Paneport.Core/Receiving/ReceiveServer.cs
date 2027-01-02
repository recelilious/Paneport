// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Paneport.Core.Logging;

namespace Paneport.Core.Receiving;

/// <summary>What <see cref="ReceiveServer.OpenAsync"/> found.</summary>
internal enum OpenResult
{
    /// <summary>Address and port are those of before, so code and session still hold.</summary>
    Same,

    /// <summary>The address to type is another one than before, or the first.</summary>
    New,

    /// <summary>No port could be listened on.</summary>
    NoPort,
}

/// <summary>
/// The server that a computer's browser sends a game to. It listens on the one address that it is given, takes what
/// the browser with the code sends, and gives it to the transfer. Any thread may call it. What strangers in the same
/// network can do to it is bounded: a few connections, each with one buffer, and a limit for every wait.
/// </summary>
internal sealed partial class ReceiveServer : IAsyncDisposable
{
    private const string LogSource = nameof(ReceiveServer);
    private const int MaxConnections = 8;
    private const int Backlog = 16;

    private static readonly TimeSpan s_acceptPause = TimeSpan.FromMilliseconds(100);

    private readonly ITransfer _transfer;
    private readonly Func<string, PageFile?> _page;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly IReadOnlyList<int> _ports;

    // One opening or closing at a time. It is never disposed, which it needs not be without a wait handle, so that a
    // second end of the server is as harmless as the first.
    private readonly SemaphoreSlim _turn = new(1, 1);

    // Guards everything below and what a Listening says is under it, and is never held across an await.
    private readonly Lock _lock = new();
    private readonly ReceiveSession _session = new();
    private Listening? _listening;

    // The list or the part that is being taken.
    private Work? _work;
    private IPAddress? _lastAddress;
    private int _lastPort;

    // How often CloseAsync was called, so that an opening which waits does not outlast one.
    private int _closings;

    // Rises with each new code, so that what an old one led to does not strike the new one.
    private int _codes;
    private bool _exhausted;
    private long _lastHeard;
    private long _lastTaken;
    private bool _hasToldDone;
    private bool _hasList;
    private volatile ReceiveServerStatus _status;

    /// <summary>Creates a server that listens nowhere yet.</summary>
    /// <param name="transfer">What takes the list and the parts.</param>
    /// <param name="page">Gives a file of the browser's page by its path, or null.</param>
    /// <param name="time">The clock of the limits.</param>
    /// <param name="log">The log, which gets counts only.</param>
    /// <param name="ports">The ports to try in their order; null for 8080 to 8089. A test gives [0].</param>
    internal ReceiveServer(
        ITransfer transfer,
        Func<string, PageFile?> page,
        TimeProvider time,
        ILog log,
        IReadOnlyList<int>? ports = null)
    {
        _transfer = transfer;
        _page = page;
        _time = time;
        _log = log;
        _ports = ports ?? [.. Enumerable.Range(8080, 10)];
        _status = new ReceiveServerStatus(ReceiveServerState.Closed, null, _session.Code, 0, 0, false, false);
    }

    internal ReceiveServerStatus Status => _status;

    // The connections that are served, and those that were dropped and have not ended yet.
    internal int Served
    {
        get
        {
            lock (_lock)
            {
                return _listening?.Connections.Count ?? 0;
            }
        }
    }

    // The buffers that wait for a connection.
    internal int KeptBuffers
    {
        get
        {
            lock (_lock)
            {
                return _listening?.Buffers.Count ?? 0;
            }
        }
    }

    /// <summary>Listens. Same: address and port are those of before, so code and session still hold.</summary>
    /// <remarks>
    /// An open server is closed first. After too many wrong codes nothing is opened until <see cref="NewCode"/>, and
    /// nothing is opened either when <see cref="CloseAsync"/> is called while this waits; both give
    /// <see cref="OpenResult.Same"/>.
    /// </remarks>
    internal async Task<OpenResult> OpenAsync(LocalAddress address)
    {
        int closings;
        lock (_lock)
        {
            closings = _closings;
        }

        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseCoreAsync().ConfigureAwait(false);
            lock (_lock)
            {
                return closings == _closings && !_exhausted ? Open(address) : OpenResult.Same;
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Closes the listener and every connection before it returns; the task ends with the last one.</summary>
    internal async Task CloseAsync()
    {
        lock (_lock)
        {
            _closings++;
            if (_listening is { } listening)
            {
                End(listening, except: null);
            }
        }

        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Another code, and the session ends with its connections. Also after too many codes.</summary>
    internal void NewCode()
    {
        lock (_lock)
        {
            Renew();
            if (_listening is { } listening)
            {
                Drop(listening, except: null);
            }

            Publish();
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => new(CloseAsync());

    private static Socket? Listen(IPAddress address, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(new IPEndPoint(address, port));
            socket.Listen(Backlog);
            return socket;
        }
        catch (SocketException)
        {
            socket.Dispose();
            return null;
        }
    }

    // Under _lock.
    private static void Drop(Listening listening, HttpConnection? except)
    {
        foreach (var connection in listening.Connections.Keys)
        {
            if (connection != except)
            {
                connection.Drop();
            }
        }
    }

    // Under _lock.
    private OpenResult Open(LocalAddress address)
    {
        // The last port first, so that the address in the computer's browser stays right.
        var isLast = address.Address.Equals(_lastAddress);
        var ports = isLast ? _ports.Where(other => other != _lastPort).Prepend(_lastPort) : _ports;
        var socket = ports.Select(next => Listen(address.Address, next)).FirstOrDefault(found => found is not null);
        if (socket is null)
        {
            return OpenResult.NoPort;
        }

        var port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        var result = isLast && port == _lastPort ? OpenResult.Same : OpenResult.New;
        if (result == OpenResult.New && _lastAddress is not null)
        {
            Renew();
        }

        _lastAddress = address.Address;
        _lastPort = port;
        var listening = new Listening(
            socket, address, string.Create(CultureInfo.InvariantCulture, $"{address.Address}:{port}"));
        _listening = listening;
        listening.Accepting = Task.Run(() => AcceptAsync(listening));
        Publish();
        _log.Write(LogLevel.Information, LogSource, "Receiving is open.");
        return result;
    }

    // Under _lock.
    private void Renew()
    {
        _session.Renew();
        _codes++;
        _exhausted = false;
        _lastHeard = 0;
        _lastTaken = 0;

        // What the session before was told or has sent says nothing of the next one.
        _hasToldDone = false;
        _hasList = false;
        _work?.Cancel();
        _work = null;
    }

    // Under _lock. Ends the listening; the handlers of the connections end by themselves afterwards.
    private void End(Listening listening, HttpConnection? except)
    {
        if (!listening.IsEnded)
        {
            listening.Close();
        }

        Drop(listening, except);

        // Also where a closing overtook the answer to the last try: no try is left either way.
        if (_session.TriesLeft == 0 && !_exhausted)
        {
            _exhausted = true;
            _log.Write(LogLevel.Warning, LogSource, "Too many wrong codes; receiving stopped.");
        }

        Publish();
    }

    // Under _turn.
    private async Task CloseCoreAsync()
    {
        Listening? listening;
        lock (_lock)
        {
            listening = _listening;
            if (listening is null)
            {
                return;
            }

            End(listening, except: null);
        }

        await listening.Accepting.ConfigureAwait(false);
        Task[] handlers;
        lock (_lock)
        {
            handlers = [.. listening.Connections.Values];
        }

        await Task.WhenAll(handlers).ConfigureAwait(false);
        await listening.DisposeAsync().ConfigureAwait(false);
        string refused;
        lock (_lock)
        {
            _listening = null;
            refused = string.Join(
                ", ",
                listening.Refusals.OrderBy(count => count.Key, StringComparer.Ordinal)
                    .Select(count => string.Create(CultureInfo.InvariantCulture, $"{count.Key} {count.Value}")));
        }

        _log.Write(
            LogLevel.Information,
            LogSource,
            refused.Length == 0 ? "Receiving closed." : $"Receiving closed. Refused: {refused}.");
    }

    // Under _lock.
    private void Publish()
    {
        var open = _listening is { IsEnded: false } listening && !_exhausted ? listening : null;
        var state = _exhausted ? ReceiveServerState.TooManyCodes
            : open is null ? ReceiveServerState.Closed
            : _session.IsConnected ? ReceiveServerState.Connected
            : ReceiveServerState.Waiting;
        var address = open is null ? null : "http://" + open.Host;
        _status = new ReceiveServerStatus(
            state, address, _session.Code, _lastHeard, _lastTaken, _hasToldDone, _hasList);
    }

    // Counted, not written one by one: a stranger could fill the log.
    private void Count(Listening listening, string what)
    {
        lock (_lock)
        {
            listening.Refusals[what] = listening.Refusals.GetValueOrDefault(what) + 1;
        }
    }

    // Runs until the listening ends; nothing else may end it.
    private async Task AcceptAsync(Listening listening)
    {
        while (!listening.IsEnded)
        {
            Socket socket;
            try
            {
                socket = await listening.Listener.AcceptAsync(listening.Token).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                if (!listening.IsEnded)
                {
                    Count(listening, "accept " + exception.GetType().Name);

                    // A pause, so that a failure which stays does not keep a core busy. A caller who gave up is no
                    // such failure, and must not slow down the next one.
                    if (exception is not SocketException
                        {
                            SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted,
                        })
                    {
                        await Task.Delay(s_acceptPause, CancellationToken.None).ConfigureAwait(false);
                    }
                }

                continue;
            }

            try
            {
                Welcome(listening, socket);
            }
            catch (Exception exception)
            {
                // Some systems fail to set an option on a connection that its caller has already reset.
                Count(listening, "accept " + exception.GetType().Name);
            }
        }
    }

    private void Welcome(Listening listening, Socket socket)
    {
        var taken = false;
        try
        {
            if (socket.RemoteEndPoint is not IPEndPoint remote
                || !LocalNetwork.IsNear(remote.Address, listening.Own))
            {
                Count(listening, "far");
                return;
            }

            socket.NoDelay = true;
            lock (_lock)
            {
                if (listening.IsEnded)
                {
                    return;
                }

                // One that was dropped to make room stays in the table until its handler has ended.
                if (listening.Connections.Keys.Count(other => !other.IsDropped) >= MaxConnections)
                {
                    Count(listening, "full");

                    // Handlers that end too slowly bound this too.
                    var other = MakesRoom(listening, remote.Address);
                    if (other is null || listening.Connections.Count >= 2 * MaxConnections)
                    {
                        return;
                    }

                    other.Drop();
                }

                _ = listening.Buffers.TryPop(out var buffer);
                var connection = new HttpConnection(socket, _time, buffer) { From = remote.Address };
                listening.Connections.Add(connection, Task.Run(() => ServeAsync(listening, connection)));
                taken = true;
            }
        }
        finally
        {
            if (!taken)
            {
                socket.Dispose();
            }
        }
    }

    // The connection whose place a new one takes, under _lock. One that has shown the session never makes room, so
    // that strangers who only connect cannot keep the player's browser out. Among the others it is the oldest of the
    // address that holds the most, the new one counted in: a neighbour with one address pushes out their own.
    private static HttpConnection? MakesRoom(Listening listening, IPAddress newcomer) =>
        listening.Connections.Keys
            .Where(other => !other.IsDropped && !other.HasSession)
            .GroupBy(other => other.From)
            .MaxBy(same => same.Count() + (same.Key.Equals(newcomer) ? 1 : 0))
            ?.First();

    // One opening of the server, from listening to the last connection.
    private sealed class Listening : IAsyncDisposable
    {
        private readonly CancellationTokenSource _closing = new();
        private Task _cancelled = Task.CompletedTask;

        public Listening(Socket listener, LocalAddress own, string host)
        {
            Listener = listener;
            Own = own;
            Host = host;
            Token = _closing.Token;
        }

        public Socket Listener { get; }

        public LocalAddress Own { get; }

        // The address with its port, as a browser names it.
        public string Host { get; }

        public CancellationToken Token { get; }

        public bool IsEnded => Token.IsCancellationRequested;

        // Under the server's lock, these three. The connections are in the order in which they came.
        public OrderedDictionary<HttpConnection, Task> Connections { get; } = [];

        // Of connections that have ended, for the next ones: a new array of this size for each connection would
        // keep the collector busy.
        public Stack<byte[]> Buffers { get; } = new();

        public Dictionary<string, int> Refusals { get; } = new(StringComparer.Ordinal);

        public Task Accepting { get; set; } = Task.CompletedTask;

        public void Close()
        {
            _cancelled = _closing.CancelAsync();
            Listener.Dispose();
        }

        // Once nothing uses the token any more.
        public async ValueTask DisposeAsync()
        {
            await _cancelled.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _closing.Dispose();
        }
    }

    // What a list or a part is ended by. It is ended only while it is in the server's field, under the lock, and
    // disposed only once it is out of it.
    private sealed class Work : IAsyncDisposable
    {
        private readonly CancellationTokenSource _source;
        private Task _cancelled = Task.CompletedTask;

        public Work(CancellationToken closing)
        {
            _source = CancellationTokenSource.CreateLinkedTokenSource(closing);
            Token = _source.Token;
        }

        public CancellationToken Token { get; }

        public void Cancel() => _cancelled = _source.CancelAsync();

        public async ValueTask DisposeAsync()
        {
            await _cancelled.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _source.Dispose();
        }
    }
}
