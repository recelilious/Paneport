// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Steam;
using Paneport.Steam.Logging;
using Paneport.Steam.Ports;
using Paneport.Steam.SteamKit;
using Paneport.Steam.Tests.Fakes;
using Paneport.Tests.Fakes;
using SteamKit2;
using SteamKit2.Internal;
using Xunit;

namespace Paneport.Steam.Tests;

// M7.2: app information that Steam gives as an address. The answers go through SteamKit2's own reading
// of a product information message, and the content through a handler in memory; nothing connects to
// anything. The host is made up.
public sealed class AppInfoDownloadTests : IDisposable
{
    private const uint App = 4_100_000_100;
    private const string Host = "apps.example.test";

    private readonly RecordingLog _log = new();
    private readonly ManualClock _clock = new();
    private readonly SteamClient _client = new();
    private readonly FakeHttpHandler _http;
    private readonly AppInfoDownload _download;
    private readonly SteamKitApps _apps;

    public AppInfoDownloadTests()
    {
        _http = new FakeHttpHandler { Answer = (appId, _) => Task.FromResult(Ok(Gzip(TextOf(appId)))) };
        _download = new AppInfoDownload(_http, _clock, new RedactingLog(_log));
        _apps = new SteamKitApps(_client, _download);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _download.Dispose();
        _http.Dispose();
    }

    [Fact]
    public async Task InformationBehindAnAddressIsFetchedCheckedAndRead()
    {
        var batch = await _apps.ReadAppsAsync(Answer(Address(App)), Token);

        Assert.Empty(batch.NotFetched);
        Assert.Equal("Lantern 4100000100", batch.Infos[App]["common"]?["name"]?.Value);
        var request = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(Host, request.RequestUri!.Host);
        Assert.Empty(request.Headers);
    }

    [Fact]
    public async Task TheMarkOfAMissingTokenIsPassedOn()
    {
        var incomplete = Sent(App);
        incomplete.missing_token = true;

        var batch = await _apps.ReadAppsAsync(Answer(incomplete, Sent(App + 1)), Token);

        Assert.Equal([App], batch.MissingToken);
        Assert.Equal([App, App + 1], batch.Infos.Keys.Order());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PlainTextAndAnEndingNulAreReadWhetherTheHashCoversTheNulOrNot(bool nul, bool hashed)
    {
        var text = TextOf(App);
        byte[] content = nul ? [.. text, 0] : text;
        _http.Answer = (_, _) => Task.FromResult(Ok(content));

        var batch = await _apps.ReadAppsAsync(Answer(Address(App, hashed ? content : text)), Token);

        Assert.Equal("Lantern 4100000100", batch.Infos[App]["common"]?["name"]?.Value);
    }

    [Fact]
    public async Task AMixedAnswerGivesWhatWasSentWhatWasFetchedAndWhatIsMissing()
    {
        _http.Answer = (appId, _) => Task.FromResult(appId == App + 2 ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok(Gzip(TextOf(appId))));

        // The last app comes in an answer of its own, as Steam may split them.
        var batch = await _apps.ReadAppsAsync([.. Answer(Sent(App), Address(App + 1), Address(App + 2)), .. Answer(Address(App + 3))], Token);

        Assert.Equal([App, App + 1, App + 3], batch.Infos.Keys.Order());
        Assert.All(batch.Infos, pair => Assert.Equal($"Lantern {pair.Key}", pair.Value["common"]?["name"]?.Value));
        Assert.Equal([App + 2], batch.NotFetched);
        Assert.Equal(3, _http.Requests.Count);
        Assert.Contains(_log.Lines, line => line.Message == "Fetched the information of 2 of 3 apps over HTTP: Refused 1.");
    }

    [Theory]
    [InlineData("wrong hash", "WrongHash")]
    [InlineData("not text", "NotReadable")]
    [InlineData("broken gzip", "NotReadable")]
    [InlineData("too long by its header", "TooLarge")]
    [InlineData("too long without a header", "TooLarge")]
    [InlineData("too long unpacked", "TooLarge")]
    [InlineData("redirect", "Refused")]
    [InlineData("server error", "Unanswered")]
    [InlineData("no connection", "Unanswered")]
    [InlineData("broken off", "Unanswered")]
    public async Task ABadAnswerLeavesTheAppOutAndNamesNoAddress(string answer, string outcome)
    {
        var expected = TextOf(App);
        var broken = Gzip(expected);
        broken[^6] ^= 0xFF;
        if (answer == "not text")
        {
            expected = Encoding.UTF8.GetBytes("no tree");
        }

        _http.Answer = (_, _) => Task.FromResult(answer switch
        {
            "wrong hash" => Ok(Gzip(TextOf(App + 1))),
            "not text" => Ok(expected),
            "broken gzip" => Ok(broken),
            "too long by its header" => Ok(new byte[AppInfoDownload.MaxPacked + 1]),
            "too long without a header" => Ok(new EndlessStream(failAfter: null)),
            "too long unpacked" => Ok(Gzip(new byte[AppInfoDownload.MaxLength + 1])),
            "redirect" => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("http://other.example.test/") } },
            "server error" => new HttpResponseMessage(HttpStatusCode.BadGateway),
            "no connection" => throw new HttpRequestException($"No such host: {Host}"),
            "broken off" => Ok(new EndlessStream(failAfter: 5000)),
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "No such answer."),
        });

        var batch = await _apps.ReadAppsAsync(Answer(Address(App, expected)), Token);

        Assert.Empty(batch.Infos);
        Assert.Equal([App], batch.NotFetched);
        var line = Assert.Single(_log.Lines);
        Assert.Equal($"Fetched the information of 0 of 1 apps over HTTP: {outcome} 1.", line.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASlowServerIsGivenUpAfterTheLimit(bool inTheBody)
    {
        _http.Answer = async (_, token) =>
        {
            if (!inTheBody)
            {
                await Task.Delay(Timeout.Infinite, token);
            }

            return Ok(new SilentStream());
        };

        var reading = _apps.ReadAppsAsync(Answer(Address(App)), Token);
        await _clock.WhenDueInAsync(AppInfoDownload.s_limit, Token);
        _clock.Advance(AppInfoDownload.s_limit - TimeSpan.FromSeconds(1));
        Assert.False(reading.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(1));

        var batch = await reading;
        Assert.Equal([App], batch.NotFetched);
        Assert.Contains("Unanswered 1", Assert.Single(_log.Lines).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AServerThatIsDownIsLeftAloneUntilThePauseEnds()
    {
        _http.Answer = (_, _) => throw new HttpRequestException("down");
        var many = Enumerable.Range(0, 100).Select(index => Address(App + (uint)index)).ToArray();

        var batch = await _apps.ReadAppsAsync(Answer(many), Token);

        Assert.Equal(100, batch.NotFetched.Count);
        var asked = _http.Requests.Count;
        Assert.InRange(asked, AppInfoDownload.MaxUnanswered, AppInfoDownload.MaxUnanswered + AppInfoDownload.MaxAtOnce - 1);

        _http.Answer = (appId, _) => Task.FromResult(Ok(Gzip(TextOf(appId))));
        Assert.Equal([App], (await _apps.ReadAppsAsync(Answer(Address(App)), Token)).NotFetched);
        Assert.Equal(asked, _http.Requests.Count);

        _clock.Advance(AppInfoDownload.s_pause);
        Assert.Empty((await _apps.ReadAppsAsync(Answer(many), Token)).NotFetched);
    }

    [Fact]
    public async Task TheCallersCancelEndsTheFetch()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _http.Answer = async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return Ok([]);
        };

        var reading = _apps.ReadAppsAsync(Answer(Address(App)), cancel.Token);
        await entered.Task.WaitAsync(Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    // SteamKit2 builds the address; these are answers that it could give one day.
    [Fact]
    public async Task NoRequestGoesOutWithoutAWebAddressAndAHash()
    {
        var hash = Hash(TextOf(App));

        var fetched = await _download.FetchAsync(
            [
                new AppInfoDownload.Request(App, null, hash),
                new AppInfoDownload.Request(App + 1, new Uri("file:///app/4100000101/info"), hash),
                new AppInfoDownload.Request(App + 2, new Uri($"http://{Host}/app/4100000102"), null),
                new AppInfoDownload.Request(App + 3, new Uri($"http://{Host}/app/4100000103"), hash[..4]),
            ],
            Token);

        Assert.Empty(fetched);
        Assert.Empty(_http.Requests);
        Assert.Equal("Fetched the information of 0 of 4 apps over HTTP: NoHash 2, NotAsked 2.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public void TheDownloadDisposesItsHandler()
    {
        _download.Dispose();

        Assert.True(_http.IsDisposed);
    }

    private static byte[] TextOf(uint appId) =>
        Encoding.UTF8.GetBytes($"\"appinfo\"\n{{\n\t\"appid\"\t\t\"{appId}\"\n\t\"common\"\n\t{{\n\t\t\"name\"\t\t\"Lantern {appId}\"\n\t}}\n}}\n");

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "Steam names an app's information by its SHA-1 hash.")]
    private static byte[] Hash(byte[] content) => SHA1.HashData(content);

    private static byte[] Gzip(byte[] content)
    {
        using var packed = new MemoryStream();
        using (var stream = new GZipStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            stream.Write(content);
        }

        return packed.ToArray();
    }

    private static HttpResponseMessage Ok(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    private static HttpResponseMessage Ok(Stream content) => new(HttpStatusCode.OK) { Content = new StreamContent(content) };

    // An app that Steam sends itself, and one that it gives an address for.
    private static CMsgClientPICSProductInfoResponse.AppInfo Sent(uint appId)
    {
        byte[] content = [.. TextOf(appId), 0];
        return new() { appid = appId, change_number = 1, sha = Hash(content), size = (uint)content.Length, buffer = content };
    }

    private static CMsgClientPICSProductInfoResponse.AppInfo Address(uint appId, byte[]? content = null) =>
        new() { appid = appId, change_number = 1, sha = Hash(content ?? TextOf(appId)), size = 500_000 };

    // What SteamKit2 makes of one message of Steam with these apps.
    private static List<SteamApps.PICSProductInfoCallback> Answer(params CMsgClientPICSProductInfoResponse.AppInfo[] apps)
    {
        var message = new ClientMsgProtobuf<CMsgClientPICSProductInfoResponse>(EMsg.ClientPICSProductInfoResponse);
        message.Body.apps.AddRange(apps);
        message.Body.http_host = Host;
        message.Body.http_min_size = 100_000;
        var client = new SteamClient();
        client.GetRequiredHandler<SteamApps>().HandleMsg(new PacketClientMsgProtobuf(EMsg.ClientPICSProductInfoResponse, message.Serialize()));
        var callbacks = new List<SteamApps.PICSProductInfoCallback>();
        while (client.GetCallback() is { } callback)
        {
            if (callback is SteamApps.PICSProductInfoCallback info)
            {
                callbacks.Add(info);
            }
        }

        Assert.Single(callbacks);
        return callbacks;
    }

    // A body without a length that never ends, or breaks off after some bytes.
    private sealed class EndlessStream(int? failAfter) : ReadOnlyStream
    {
        private int _read;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_read > failAfter)
            {
                throw new IOException($"The connection to {Host} was closed.");
            }

            buffer.Span.Fill((byte)'x');
            _read += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }
    }

    // A body that never comes.
    private sealed class SilentStream : ReadOnlyStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private abstract class ReadOnlyStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
