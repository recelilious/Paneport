// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// A socket that sends exactly the bytes a test gives it, and reads what comes back. No wait is longer than 30 s,
// so that a server which neither answers nor closes fails the test instead of stopping it.
internal sealed class RawClient : IDisposable
{
    private readonly Socket _socket;
    private readonly MemoryStream _held = new();
    private readonly byte[] _buffer = new byte[64 * 1024];

    private RawClient(Socket socket) => _socket = socket;

    // From says which address of this computer the connection comes from; receive makes the socket's own buffer
    // small, so that a sender has to wait for the reads.
    public static async Task<RawClient> ConnectAsync(int port, IPAddress? from = null, int receive = 0)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (receive > 0)
            {
                socket.ReceiveBufferSize = receive;
            }

            if (from is not null)
            {
                socket.Bind(new IPEndPoint(from, 0));
            }

            using var limit = Limit();
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), limit.Token);
            return new RawClient(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public Task SendAsync(string text) => SendAsync(Encoding.Latin1.GetBytes(text));

    public async Task SendAsync(ReadOnlyMemory<byte> bytes)
    {
        using var limit = Limit();
        while (!bytes.IsEmpty)
        {
            bytes = bytes[await _socket.SendAsync(bytes, SocketFlags.None, limit.Token)..];
        }
    }

    public void EndSending() => _socket.Shutdown(SocketShutdown.Send);

    // The next answer, or null when the connection ends first.
    public async Task<RawAnswer?> ReadAnswerAsync()
    {
        int end;
        while ((end = Held().IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (!await ReadMoreAsync())
            {
                return null;
            }
        }

        var lines = Encoding.ASCII.GetString(Held()[..end]).Split("\r\n");
        var headers = lines.Skip(1).Select(line => line.Split(": ", 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);
        var status = int.Parse(lines[0].Split(' ')[1], CultureInfo.InvariantCulture);
        var length = int.Parse(headers["Content-Length"], CultureInfo.InvariantCulture);
        while (_held.Length < end + 4 + length)
        {
            if (!await ReadMoreAsync())
            {
                return null;
            }
        }

        var body = Held().Slice(end + 4, length).ToArray();
        var rest = Held()[(end + 4 + length)..].ToArray();
        _held.SetLength(0);
        _held.Write(rest);
        return new RawAnswer(status, headers, body);
    }

    // Everything that still comes, until the connection ends.
    public async Task<byte[]> ReadToEndAsync()
    {
        while (await ReadMoreAsync())
        {
        }

        return _held.ToArray();
    }

    // Whether nothing comes and the connection does not end for a short while. It can only be wrong in favor of the
    // test, never against it.
    public async Task<bool> IsQuietAsync()
    {
        using var shortly = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        try
        {
            _ = await _socket.ReceiveAsync(_buffer.AsMemory(), SocketFlags.Peek, shortly.Token);
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _socket.Dispose();
        _held.Dispose();
    }

    private static CancellationTokenSource Limit()
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        return limit;
    }

    private Span<byte> Held() => _held.GetBuffer().AsSpan(0, (int)_held.Length);

    private async Task<bool> ReadMoreAsync()
    {
        using var limit = Limit();
        try
        {
            var count = await _socket.ReceiveAsync(_buffer.AsMemory(), SocketFlags.None, limit.Token);
            _held.Write(_buffer, 0, count);
            return count > 0;
        }
        catch (SocketException)
        {
            // A reset is an end too.
            return false;
        }
    }
}

internal sealed record RawAnswer(int Status, IReadOnlyDictionary<string, string> Headers, byte[] Body)
{
    public JsonElement Json => JsonDocument.Parse(Body).RootElement;

    public string Step => Text("step")!;

    public string? Error => Text("error");

    public IEnumerable<string> Names => Json.EnumerateObject().Select(property => property.Name);

    public string? Text(string name) => Json.TryGetProperty(name, out var value) ? value.GetString() : null;

    public long? Number(string name) => Json.TryGetProperty(name, out var value) ? value.GetInt64() : null;
}
