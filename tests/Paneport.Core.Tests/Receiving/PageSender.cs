// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// The browser's page, played over HttpClient: the same requests with the same headers, and the
// parts put together as the page does. It closes each connection after its answer, so that no test
// sends into one that the server has dropped meanwhile.
internal sealed class PageSender : IDisposable
{
    private const int PartBytes = 8 * 1024 * 1024;
    private const int PartFiles = 256;

    private readonly HttpClient _client = new(new SocketsHttpHandler { UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public PageSender(string address) => At(address);

    // "http://" and the address with its port, as the phone shows it.
    public string Address { get; private set; } = string.Empty;

    public string Secret { get; private set; } = string.Empty;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The player opened another address.
    public void At(string address) => Address = address;

    public Task<PageAnswer> StateAsync() => SendAsync(HttpMethod.Get, "/state", null);

    public async Task<PageAnswer> TypeAsync(string code)
    {
        var body = Json(Encoding.UTF8.GetBytes($"{{\"code\":\"{code}\"}}"));
        var answer = await SendAsync(HttpMethod.Post, "/code", body);
        Secret = answer.Text("secret") ?? Secret;
        return answer;
    }

    public Task<PageAnswer> ListAsync(Sent sent) => SendAsync(HttpMethod.Post, "/list", Json(sent.Json));

    public Task<PageAnswer> PartAsync(int list, long at, HttpContent bytes) =>
        SendAsync(HttpMethod.Post, $"/data?list={list}&at={at}", bytes);

    // The part that the page sends after an answer: at most so many bytes, not past what is
    // missing, and not over more files than the page takes.
    public static byte[] Part(Sent sent, PageAnswer after, long most = PartBytes)
    {
        var at = after.Number("at");
        var end = Math.Min(at + Math.Min(most, PartBytes), after.Number("until"));
        var start = 0L;
        var to = at;
        var files = 0;
        foreach (var file in sent.Files)
        {
            var next = start + file.Content.Length;
            if (file.Content.Length > 0 && next > at && to < end && files < PartFiles)
            {
                to = Math.Min(next, end);
                files++;
            }

            start = next;
        }

        return sent.Line[(int)at..(int)to];
    }

    public Task<PageAnswer> NextAsync(Sent sent, PageAnswer after, long most = PartBytes) =>
        PartAsync((int)after.Number("list"), after.Number("at"), new ByteArrayContent(Part(sent, after, most)));

    // Sends parts until all has arrived.
    public async Task<PageAnswer> FinishAsync(Sent sent, PageAnswer answer, long most = PartBytes)
    {
        for (var parts = 0; answer.Step == "receiving"; parts++)
        {
            Assert.True(parts < 10_000, "The transfer does not come to its end.");
            answer = await NextAsync(sent, answer, most);
            Assert.Null(answer.Error);
        }

        Assert.Equal("done", answer.Step);
        return answer;
    }

    public void Dispose() => _client.Dispose();

    private static ByteArrayContent Json(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new("application/json");
        return content;
    }

    private async Task<PageAnswer> SendAsync(HttpMethod method, string target, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, Address + target) { Content = content };
        request.Headers.ConnectionClose = true;
        Assert.True(request.Headers.TryAddWithoutValidation("Paneport-Session", Secret));
        if (method == HttpMethod.Post)
        {
            request.Headers.Add("Origin", Address);
        }

        using var response = await _client.SendAsync(request, Token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(Token));
        return new PageAnswer(response.StatusCode, document.RootElement.Clone());
    }
}

// One answer of the phone.
internal sealed record PageAnswer(HttpStatusCode Status, JsonElement Json)
{
    public string Step => Text("step")!;

    public string? Error => Text("error");

    public string? Text(string name) => Json.TryGetProperty(name, out var value) ? value.GetString() : null;

    public long Number(string name) => Json.GetProperty(name).GetInt64();
}

// A part of which the first bytes go out, and the rest only when a test says so; or never, and the
// connection breaks then.
internal sealed class HeldContent(byte[] bytes, int first) : HttpContent
{
    private readonly TaskCompletionSource<bool> _go = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void SendTheRest() => _go.TrySetResult(true);

    public void Break() => _go.TrySetResult(false);

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        await stream.WriteAsync(bytes.AsMemory(0, first));
        await stream.FlushAsync();
        if (!await _go.Task)
        {
            throw new IOException("The connection breaks here.");
        }

        await stream.WriteAsync(bytes.AsMemory(first));
    }

    protected override bool TryComputeLength(out long length)
    {
        length = bytes.Length;
        return true;
    }
}
