// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Paneport.Core.Receiving;

/// <summary>
/// One connection of a browser: its requests one after another, each answered before the next is read. It has one
/// buffer for its whole life, so that no sender makes it grow, and every wait for the sender has a limit. One call
/// works at a time; only <see cref="Drop"/> may come from another thread. Once it is disposed and no call runs, the
/// buffer may serve another connection.
/// </summary>
internal sealed class HttpConnection : IPartBytes, IDisposable
{
    internal const int BufferSize = 256 * 1024;
    internal const int MaxHead = 16 * 1024;

    // What every answer has. The browser keeps nothing, shows it in no other page and loads nothing from elsewhere.
    // The referrer stays "same-origin": with "no-referrer" a browser may send the Origin "null" with a POST, which
    // is refused.
    private const string FixedHeaders =
        "Cache-Control: no-store\r\n" +
        "X-Content-Type-Options: nosniff\r\n" +
        "Referrer-Policy: same-origin\r\n" +
        "Cross-Origin-Resource-Policy: same-origin\r\n" +
        "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; " +
        "img-src data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n";

    private static readonly TimeSpan s_headTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_bodyTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_answerTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_lingerTime = TimeSpan.FromSeconds(2);

    private readonly Socket _socket;
    private readonly TimeProvider _time;
    private readonly byte[] _buffer;

    // The limit of the wait, and that limit together with the token of whoever waits.
    private CancellationTokenSource? _limit;
    private CancellationTokenSource? _either;
    private CancellationToken _other;

    // What has come and is not yet taken lies from _start to _end.
    private int _start;
    private int _end;
    private volatile bool _dropped;

    internal HttpConnection(Socket socket, TimeProvider time, byte[]? buffer = null)
    {
        _socket = socket;
        _time = time;
        _buffer = buffer ?? new byte[BufferSize];
    }

    /// <summary>Gets the buffer, to hand it on.</summary>
    internal byte[] Buffer => _buffer;

    /// <summary>Gets the address of the computer that it came from.</summary>
    internal IPAddress From { get; init; } = IPAddress.None;

    /// <summary>
    /// Gets or sets whether an answer of it said that everything has arrived. Only the task that serves it uses
    /// this.
    /// </summary>
    internal bool SaidDone { get; set; }

    /// <summary>
    /// Gets why there was no head: 400, 408 or 431, which is to be answered, or 0 where the connection just ended.
    /// </summary>
    internal int Refusal { get; private set; }

    /// <summary>Gets how much of the request's body has not been read.</summary>
    internal long BodyLeft { get; private set; }

    /// <summary>Gets or sets what is called when bytes of a body come in. The next head clears it.</summary>
    internal Action? Heard { get; set; }

    /// <summary>
    /// Gets or sets whether a request of it had the session's secret, or is being given one. The server's lock
    /// guards it.
    /// </summary>
    internal bool HasSession { get; set; }

    /// <summary>Gets whether <see cref="Drop"/> was called, so that nothing of it counts any more.</summary>
    internal bool IsDropped => _dropped;

    /// <summary>Reads the next head. Null at the end of the connection; the refusal is 400, 408 or 431.</summary>
    /// <param name="firstByte">How long its first byte may take.</param>
    /// <param name="cancellationToken">Gives the wait up.</param>
    internal async Task<HttpHead?> ReadHeadAsync(TimeSpan firstByte, CancellationToken cancellationToken)
    {
        Refusal = 0;
        BodyLeft = 0;
        Heard = null;

        // What came behind the last request moves to the front, so that a head has the whole buffer.
        _buffer.AsSpan(_start, _end - _start).CopyTo(_buffer);
        _end -= _start;
        _start = 0;

        var begun = _end > 0;
        var searched = 0;
        var token = Limit(begun ? s_headTime : firstByte, cancellationToken);
        while (true)
        {
            // The empty line may have begun in what was searched before.
            var from = Math.Max(0, searched - 3);
            var found = _buffer.AsSpan(from, _end - from).IndexOf("\r\n\r\n"u8);
            var length = from + found + 4;
            if (found >= 0 && length <= MaxHead)
            {
                StopLimit();
                var head = HttpHead.Parse(_buffer.AsSpan(0, length - 2), out var refusal);
                Refusal = refusal;
                _start = length;
                BodyLeft = head?.ContentLength ?? 0;
                return head;
            }

            if (found >= 0 || _end >= MaxHead)
            {
                Refusal = 431;
                return null;
            }

            searched = _end;
            int count;
            try
            {
                count = await _socket.ReceiveAsync(_buffer.AsMemory(_end), SocketFlags.None, token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // A connection on which nothing was begun ends without a word.
                Refusal = begun ? 408 : 0;
                return null;
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                return null;
            }

            if (count == 0)
            {
                return null;
            }

            _end += count;
            if (!begun)
            {
                begun = true;
                token = Limit(s_headTime, cancellationToken);
            }
        }
    }

    /// <summary>Waits for the next bytes of the request's body.</summary>
    /// <param name="cancellationToken">Gives the wait up.</param>
    /// <returns>At least one byte. They may be read until the next call.</returns>
    /// <exception cref="OperationCanceledException">
    /// The wait was given up, the connection ended, nothing came for too long, or the body has no more bytes.
    /// </exception>
    public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (BodyLeft == 0)
        {
            throw new OperationCanceledException("The body has no more bytes.");
        }

        if (_start == _end)
        {
            _start = 0;
            _end = 0;

            // No more than the body's own bytes, so that the next head stays in the socket.
            var room = _buffer.AsMemory(0, (int)Math.Min(BodyLeft, BufferSize));
            var token = Limit(s_bodyTime, cancellationToken);
            int count;
            try
            {
                count = await _socket.ReceiveAsync(room, SocketFlags.None, token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                throw new OperationCanceledException("The connection ended.", exception);
            }

            // Only the wait has a limit: what the caller does with the bytes takes as long as it takes.
            StopLimit();
            if (count == 0)
            {
                throw new OperationCanceledException("The connection ended.");
            }

            _end = count;
            Heard?.Invoke();
        }

        var take = (int)Math.Min(BodyLeft, _end - _start);
        var bytes = _buffer.AsMemory(_start, take);
        _start += take;
        BodyLeft -= take;
        return bytes;
    }

    /// <summary>Reads the whole body, which has as many bytes as the caller says.</summary>
    /// <exception cref="OperationCanceledException">As for <see cref="ReadAsync"/>.</exception>
    internal async Task<byte[]> ReadBodyAsync(int length, CancellationToken cancellationToken)
    {
        var body = new byte[length];
        var done = 0;
        while (done < length)
        {
            var piece = await ReadAsync(cancellationToken).ConfigureAwait(false);
            piece.Span.CopyTo(body.AsSpan(done));
            done += piece.Length;
        }

        return body;
    }

    /// <summary>Reads what is left of the body and throws it away.</summary>
    /// <exception cref="OperationCanceledException">As for <see cref="ReadAsync"/>.</exception>
    internal async Task DropBodyAsync(CancellationToken cancellationToken)
    {
        while (BodyLeft > 0)
        {
            _ = await ReadAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Sends an answer, whole.</summary>
    /// <exception cref="OperationCanceledException">It was given up, or the sender took it too slowly.</exception>
    /// <exception cref="SocketException">The connection ended.</exception>
    /// <exception cref="ObjectDisposedException">The connection was dropped.</exception>
    internal async Task AnswerAsync(
        int status,
        string contentType,
        ReadOnlyMemory<byte> body,
        bool closes,
        string? allow,
        CancellationToken cancellationToken)
    {
        var head = Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"HTTP/1.1 {status} {Reason(status)}\r\nContent-Length: {body.Length}\r\nContent-Type: {contentType}\r\n" +
            $"{FixedHeaders}{(allow is null ? null : $"Allow: {allow}\r\n")}" +
            $"Connection: {(closes ? "close" : "keep-alive")}\r\n\r\n"));

        // One piece for both, so that a small answer is one packet.
        var answer = new byte[head.Length + body.Length];
        head.CopyTo(answer, 0);
        body.Span.CopyTo(answer.AsSpan(head.Length));

        var token = Limit(s_answerTime, cancellationToken);
        for (var sent = 0; sent < answer.Length;)
        {
            sent += await _socket.SendAsync(answer.AsMemory(sent), SocketFlags.None, token).ConfigureAwait(false);
        }

        StopLimit();
    }

    /// <summary>
    /// Closes so that the last answer still arrives: only the sending side first, and what the sender still sends is
    /// read and dropped for a short while. A socket that is closed with bytes unread resets the connection, and the
    /// sender then loses the answer. It never throws.
    /// </summary>
    internal async Task CloseGentlyAsync()
    {
        try
        {
            _socket.Shutdown(SocketShutdown.Send);
            var token = Limit(s_lingerTime, CancellationToken.None);
            while (await _socket.ReceiveAsync(_buffer.AsMemory(), SocketFlags.None, token).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (Exception exception)
            when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The sender has gone, or takes too long: there is nothing left to be gentle with.
        }
        finally
        {
            _socket.Dispose();
        }
    }

    /// <summary>Closes the socket at once, which ends whatever waits on it. Any thread may call it.</summary>
    internal void Drop()
    {
        _dropped = true;
        _socket.Dispose();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _socket.Dispose();
        _either?.Dispose();
        _limit?.Dispose();
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        408 => "Request Timeout",
        409 => "Conflict",
        411 => "Length Required",
        413 => "Content Too Large",
        422 => "Unprocessable Content",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        507 => "Insufficient Storage",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    // Sets how long the waits from now on may take, and gives their token. A limit that has passed cannot be set
    // again, so whatever comes after it, such as the answer that says so, gets a new one.
    private CancellationToken Limit(TimeSpan time, CancellationToken other)
    {
        if (_limit is null || _limit.IsCancellationRequested)
        {
            _either?.Dispose();
            _either = null;
            _limit?.Dispose();
            _limit = new CancellationTokenSource(time, _time);
        }
        else
        {
            _limit.CancelAfter(time);
        }

        if (_either is null || other != _other)
        {
            _either?.Dispose();
            _either = CancellationTokenSource.CreateLinkedTokenSource(other, _limit.Token);
            _other = other;
        }

        return _either.Token;
    }

    private void StopLimit() => _limit?.CancelAfter(Timeout.InfiniteTimeSpan);
}
