// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using Paneport.Core.Logging;

namespace Paneport.Core.Receiving;

// The requests of one connection: the checks in their order, and what answers each (docs/design/receiving.md
// section 4).
internal sealed partial class ReceiveServer
{
    private const string Json = "application/json; charset=utf-8";
    private const long MaxCode = 1024;
    private const long MaxList = 32 * 1024 * 1024;
    private const long MaxPart = 8 * 1024 * 1024;

    // A refused body up to this size is read to its end before the answer, which the sender would lose otherwise.
    private const long MaxDropped = MaxList;

    private static readonly TimeSpan s_firstByte = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_sessionIdle = TimeSpan.FromSeconds(60);

    // For the whole body of a request without the session, however it trickles in.
    private static readonly TimeSpan s_strangerBody = TimeSpan.FromSeconds(10);

    private static string? MethodOf(string path) => path switch
    {
        "/" or "/page.css" or "/page.js" or "/texts" or "/state" => "GET",
        "/code" or "/list" or "/data" => "POST",
        _ => null,
    };

    private static bool IsAboutTransfer(string path) => path is "/code" or "/state" or "/list" or "/data";

    // "list=<number>&at=<number>" in any order, with digits only.
    private static bool TryReadPart(string query, out int list, out long at)
    {
        int? number = null;
        long? place = null;
        list = 0;
        at = 0;
        foreach (var pair in query.Split('&'))
        {
            if (number is null && pair.StartsWith("list=", StringComparison.Ordinal)
                && int.TryParse(pair.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var first))
            {
                number = first;
            }
            else if (place is null && pair.StartsWith("at=", StringComparison.Ordinal)
                && long.TryParse(pair.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var second))
            {
                place = second;
            }
            else
            {
                return false;
            }
        }

        list = number ?? 0;
        at = place ?? 0;
        return number is not null && place is not null;
    }

    // Gives whether the connection stays open.
    private static async Task<bool> SendAsync(
        HttpConnection connection,
        HttpHead? head,
        int status,
        string contentType,
        ReadOnlyMemory<byte> body,
        bool keeps,
        string? allow,
        CancellationToken cancellationToken)
    {
        // A body whose end is known and near is read to it before the answer. Any other one cannot be waited for, so
        // the connection ends.
        var endless = head is null
            || (head.Method != "GET" && head.ContentLength is null)
            || connection.BodyLeft > MaxDropped;
        if (!endless)
        {
            await connection.DropBodyAsync(cancellationToken).ConfigureAwait(false);
        }

        var closes = endless || !keeps || head!.Closes;
        await connection.AnswerAsync(status, contentType, body, closes, allow, cancellationToken).ConfigureAwait(false);
        return !closes;
    }

    // Serves one connection, and never throws.
    private async Task ServeAsync(Listening listening, HttpConnection connection)
    {
        try
        {
            // A connection is kept only for the browser with the session, which may then wait longer.
            var idle = s_firstByte;
            while (await connection.ReadHeadAsync(idle, listening.Token).ConfigureAwait(false) is { } head)
            {
                if (!await AnswerAsync(listening, connection, head).ConfigureAwait(false))
                {
                    await connection.CloseGentlyAsync().ConfigureAwait(false);

                    // Only now: when the server closes at once, an answer that is still on its way is lost.
                    if (connection.SaidDone)
                    {
                        HasTold(connection);
                    }

                    return;
                }

                idle = s_sessionIdle;
            }

            if (connection.Refusal != 0)
            {
                var error = ReceiveError.OfHead(connection.Refusal);
                _ = await RefuseAsync(listening, connection, null, error).ConfigureAwait(false);
                await connection.CloseGentlyAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception)
            when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The connection ended, was ended, or was too slow: there is nobody to answer.
        }
        catch (Exception exception)
        {
            Count(listening, "failure " + exception.GetType().Name);
        }
        finally
        {
            connection.Dispose();
            lock (_lock)
            {
                _ = listening.Connections.Remove(connection);
                if (listening.Buffers.Count < MaxConnections)
                {
                    listening.Buffers.Push(connection.Buffer);
                }
            }
        }
    }

    private void HasTold(HttpConnection connection)
    {
        lock (_lock)
        {
            // One that a new code ended says nothing of the next session.
            if (!connection.IsDropped)
            {
                _hasToldDone = true;
                Publish();
            }
        }
    }

    // Answers one request, the checks in their order. False: the connection is to be closed, with or without an
    // answer.
    private Task<bool> AnswerAsync(Listening listening, HttpConnection connection, HttpHead head)
    {
        // A foreign page gets nothing, not even for the right secret, and costs no try of the code. The Host stops a
        // foreign name that points at the phone.
        if (head.Host != listening.Host || (head.Origin is not null && head.Origin != "http://" + listening.Host))
        {
            return RefuseAsync(listening, connection, head with { Session = null }, ReceiveError.Foreign);
        }

        if (head.Method == "GET" && !IsAboutTransfer(head.Path))
        {
            return GiveFileAsync(listening, connection, head);
        }

        // The header makes a browser ask first when another page sends such a request, and the app never agrees.
        if (head.Session is not { } secret)
        {
            return RefuseAsync(listening, connection, head, ReceiveError.Foreign);
        }

        // From its first request with the session on, no stranger takes a connection's place.
        lock (_lock)
        {
            connection.HasSession |= _session.Is(secret);
        }

        var method = MethodOf(head.Path);
        if (method is null || (head.Path != "/data" && head.Query.Length > 0))
        {
            return RefuseAsync(listening, connection, head, ReceiveError.NoSuchPage);
        }

        if (head.Method != method)
        {
            return RefuseAsync(listening, connection, head, ReceiveError.BadMethod, allow: method);
        }

        if (head.Path == "/state")
        {
            return TellAsync(listening, connection, head, secret);
        }

        var list = 0;
        var at = 0L;
        if (head.Path == "/data" && !TryReadPart(head.Query, out list, out at))
        {
            return RefuseAsync(listening, connection, head, ReceiveError.BadRequest);
        }

        if (head.ContentLength is not { } length)
        {
            return RefuseAsync(listening, connection, head, ReceiveError.LengthRequired);
        }

        if (length > (head.Path == "/code" ? MaxCode : head.Path == "/list" ? MaxList : MaxPart))
        {
            return RefuseAsync(listening, connection, head, ReceiveError.TooLarge);
        }

        if (head.Path == "/data" && length == 0)
        {
            return RefuseAsync(listening, connection, head, ReceiveError.BadRequest);
        }

        return head.Path == "/code"
            ? TakeCodeAsync(listening, connection, head, (int)length)
            : TakeAsync(listening, connection, head, secret, list, at);
    }

    // A file of the page, which needs no session: it names no game and no file of anyone.
    private Task<bool> GiveFileAsync(Listening listening, HttpConnection connection, HttpHead head)
    {
        var file = MethodOf(head.Path) is not null && head.Query.Length == 0 ? _page(head.Path) : null;
        return file is null
            ? RefuseAsync(listening, connection, head, ReceiveError.NoSuchPage)
            : SendAsync(connection, head, 200, file.ContentType, file.Bytes, false, null, listening.Token);
    }

    private Task<bool> TellAsync(Listening listening, HttpConnection connection, HttpHead head, string secret)
    {
        // Only the browser with the session makes the phone look.
        if (Hear(secret))
        {
            _ = _transfer.Look();
        }

        return SendAsync(connection, head, 200, Now(secret), secret, listening.Token);
    }

    // A stranger's body is read for so long in all and no longer.
    private async Task AsStrangerAsync(Func<CancellationToken, Task> read, CancellationToken closing)
    {
        using var time = new CancellationTokenSource(s_strangerBody, _time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(closing, time.Token);
        await read(either.Token).ConfigureAwait(false);
    }

    private async Task<bool> TakeCodeAsync(Listening listening, HttpConnection connection, HttpHead head, int length)
    {
        byte[] json = [];
        await AsStrangerAsync(
            async token => json = await connection.ReadBodyAsync(length, token).ConfigureAwait(false),
            listening.Token).ConfigureAwait(false);
        string? code;
        try
        {
            code = JsonSerializer.Deserialize(json, ReceiveJsonContext.Default.CodeRequest)?.Code;
        }
        catch (JsonException)
        {
            code = null;
        }

        if (code is null)
        {
            return await RefuseAsync(listening, connection, head, ReceiveError.BadRequest).ConfigureAwait(false);
        }

        string? secret = null;
        var busy = false;
        var left = 0;
        var last = false;
        int codes;
        lock (_lock)
        {
            // Dropped for a new code: what was typed for the old one costs the new one nothing.
            if (connection.IsDropped)
            {
                return false;
            }

            codes = _codes;
            busy = _session.IsConnected;
            if (!busy)
            {
                var had = _session.TriesLeft;
                secret = _session.Use(code);
                left = _session.TriesLeft;
                last = had > 0 && left == 0;
                if (secret is not null)
                {
                    // Dropped for room before this answer, no browser would get the session.
                    connection.HasSession = true;
                    Publish();
                    _log.Write(LogLevel.Information, LogSource, "A computer connected.");
                }
            }
        }

        if (busy)
        {
            return await RefuseAsync(listening, connection, head, ReceiveError.Busy).ConfigureAwait(false);
        }

        if (secret is not null)
        {
            // The request had no session, so the connection closes after the answer that gives one.
            var welcome = ReceiveAnswer.Of(_transfer.Status) with { Secret = secret };
            return await SendAsync(connection, head, 200, welcome, null, listening.Token).ConfigureAwait(false);
        }

        var error = ReceiveError.WrongCode;
        Count(listening, error.Word);
        var wrong = Now(null) with { Error = error.Word, Left = left };
        try
        {
            return await SendAsync(connection, head, error.Status, wrong, null, listening.Token).ConfigureAwait(false);
        }
        finally
        {
            // After the answer, so that the last try is told what it was.
            if (last)
            {
                lock (_lock)
                {
                    // Unless the player asked for a new code while the answer was on its way.
                    if (codes == _codes)
                    {
                        End(listening, except: connection);
                    }
                }
            }
        }
    }

    // A list or a part. One is taken at a time: a newer one ends the one before it, whose connection may be dead
    // without the phone knowing.
    private async Task<bool> TakeAsync(
        Listening listening, HttpConnection connection, HttpHead head, string secret, int list, long at)
    {
        var length = head.ContentLength!.Value;
        Work? work = null;
        lock (_lock)
        {
            if (connection.IsDropped)
            {
                return false;
            }

            if (_session.Is(secret))
            {
                work = new Work(listening.Token);
                _work?.Cancel();
                _work = work;
            }
        }

        if (work is null)
        {
            return await RefuseAsync(listening, connection, head, ReceiveError.NoSession).ConfigureAwait(false);
        }

        try
        {
            _ = Hear(secret, takes: true);
            connection.Heard = () => _ = Hear(secret, takes: true);
            TransferReply reply;
            try
            {
                if (head.Path == "/list")
                {
                    var json = await connection.ReadBodyAsync((int)length, work.Token).ConfigureAwait(false);
                    reply = await _transfer.TakeListAsync(json, work.Token).ConfigureAwait(false);
                }
                else
                {
                    reply = await _transfer.TakePartAsync(list, at, length, connection, work.Token)
                        .ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Count(listening, "failure " + exception.GetType().Name);
                reply = new TransferReply(_transfer.Status, TransferRefusal.Failed);
            }

            // A request that was ended gets no answer.
            work.Token.ThrowIfCancellationRequested();
            var answer = ReceiveAnswer.Of(reply.Status);
            var status = 200;
            if (reply.Refusal is { } refusal)
            {
                var error = ReceiveError.Of(refusal);
                Count(listening, error.Word);
                answer = answer with { Error = error.Word, File = reply.File };
                status = error.Status;
            }

            if (head.Path == "/list")
            {
                lock (_lock)
                {
                    // Unless a new code ended the session meanwhile.
                    if (_work == work)
                    {
                        _hasList = reply.Refusal is null;
                        _hasToldDone &= !_hasList;
                        Publish();
                    }
                }
            }

            return await SendAsync(connection, head, status, answer, secret, work.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                if (_work == work)
                {
                    _work = null;
                }
            }

            await work.DisposeAsync().ConfigureAwait(false);
        }
    }

    // Bytes from the browser with the session, which are those of a list or a part when it takes. False for anyone
    // else.
    private bool Hear(string secret, bool takes = false)
    {
        lock (_lock)
        {
            if (!_session.Is(secret))
            {
                return false;
            }

            _lastHeard = _time.GetTimestamp();
            _lastTaken = takes ? _lastHeard : _lastTaken;
            Publish();
            return true;
        }
    }

    // The step of the moment, with the transfer only for the browser with the session.
    private ReceiveAnswer Now(string? secret)
    {
        lock (_lock)
        {
            if (!_session.Is(secret))
            {
                return ReceiveAnswer.WithoutSession(_session.IsConnected);
            }
        }

        return ReceiveAnswer.Of(_transfer.Status);
    }

    private Task<bool> RefuseAsync(
        Listening listening, HttpConnection connection, HttpHead? head, ReceiveError error, string? allow = null)
    {
        Count(listening, error.Word);
        var answer = Now(head?.Session) with { Error = error.Word };
        return SendAsync(connection, head, error.Status, answer, head?.Session, listening.Token, allow);
    }

    // Every answer but the page's files. Gives whether the connection stays open, which it does for the session only.
    private async Task<bool> SendAsync(
        HttpConnection connection,
        HttpHead? head,
        int status,
        ReceiveAnswer answer,
        string? secret,
        CancellationToken cancellationToken,
        string? allow = null)
    {
        bool known;
        lock (_lock)
        {
            known = _session.Is(secret);
        }

        if (!known && connection.BodyLeft is > 0 and <= MaxDropped)
        {
            await AsStrangerAsync(connection.DropBodyAsync, cancellationToken).ConfigureAwait(false);
        }

        // The connection that says done ends with it, in the gentle way.
        var done = answer.Step == "done";
        connection.SaidDone |= done;
        return await SendAsync(
            connection, head, status, Json, answer.ToUtf8(), known && !done, allow, cancellationToken)
            .ConfigureAwait(false);
    }
}
