// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Covers;
using Xunit;

namespace Paneport.Core.Tests.Covers;

/// <summary>The requests for covers, over a handler that answers in place of the servers.</summary>
public sealed class HttpCoverSourceTests : IDisposable
{
    private const uint App = 4_100_000_100;
    private const string File = "library_600x900_2x.jpg";
    private const string Fastly = "shared.fastly.steamstatic.com";
    private const string Akamai = "shared.akamai.steamstatic.com";

    private readonly Servers _servers = new();
    private readonly HttpClient _client;
    private readonly HttpCoverSource _source;

    public HttpCoverSourceTests()
    {
        _client = new HttpClient(_servers);
        _source = new HttpCoverSource(_client);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IEnumerable<string> Hosts => _servers.Requests.Select(request => request.Address.Host);

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task AsksForTheFileWithNothingButTheAddress()
    {
        _servers.Answer = _ => Body([1, 2, 3]);

        var bytes = await _source.LoadAsync(App, File, 100, Token);

        Assert.Equal([1, 2, 3], bytes!);
        var request = Assert.Single(_servers.Requests);
        Assert.Equal(
            new Uri($"https://{Fastly}/store_item_assets/steam/apps/4100000100/library_600x900_2x.jpg"), request.Address);
        Assert.Equal((HttpMethod.Get, 0, false), (request.Method, request.Headers, request.HasContent));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task AFileThatTheServerDoesNotHaveIsNull(HttpStatusCode status)
    {
        _servers.Answer = _ => new HttpResponseMessage(status);

        Assert.Null(await _source.LoadAsync(App, File, 100, Token));
        Assert.Single(_servers.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task AnyOtherAnswerFailsAndTheOtherServerIsNotAsked(HttpStatusCode status)
    {
        _servers.Answer = _ => new HttpResponseMessage(status);

        await Assert.ThrowsAsync<IOException>(() => _source.LoadAsync(App, File, 100, Token));
        Assert.Single(_servers.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AServerThatCannotBeReachedMakesTheOtherTheFirst(bool timesOut)
    {
        _servers.Answer = request => request.RequestUri!.Host == Fastly ? throw Unreachable(timesOut) : Body([7]);

        Assert.Equal([7], (await _source.LoadAsync(App, File, 100, Token))!);
        Assert.Equal([7], (await _source.LoadAsync(App, File, 100, Token))!);

        Assert.Equal([Fastly, Akamai, Akamai], Hosts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenNeitherServerCanBeReachedTheLoadFails(bool timesOut)
    {
        _servers.Answer = _ => throw Unreachable(timesOut);

        await Assert.ThrowsAsync<IOException>(() => _source.LoadAsync(App, File, 100, Token));

        Assert.Equal([Fastly, Akamai], Hosts);
    }

    [Fact]
    public async Task TheCallersCancellationEndsTheLoadWithoutASecondRequest()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _servers.Answer = _ =>
        {
            cancel.Cancel();
            throw new OperationCanceledException(cancel.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _source.LoadAsync(App, File, 100, cancel.Token));
        Assert.Single(_servers.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABodyOverTheLimitFails(bool saysItsLength)
    {
        _servers.Answer = _ => saysItsLength
            ? Body(new byte[101])
            : new HttpResponseMessage { Content = new StreamContent(new Unmeasured(new byte[101])) };

        await Assert.ThrowsAsync<IOException>(() => _source.LoadAsync(App, File, 100, Token));
    }

    [Fact]
    public async Task ABodyOfTheLimitIsTaken()
    {
        _servers.Answer = _ => new HttpResponseMessage { Content = new StreamContent(new Unmeasured(new byte[100])) };

        Assert.Equal(100, (await _source.LoadAsync(App, File, 100, Token))!.Length);
    }

    [Fact]
    public async Task ATextThatIsNoNameIsNeverAskedFor()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _source.LoadAsync(App, "../cover.jpg", 100, Token));
        Assert.Empty(_servers.Requests);
    }

    [Fact]
    public void TheHandlerKeepsNoCookiesAndFollowsNoRedirect()
    {
        using var handler = HttpCoverSource.CreateHandler();

        Assert.False(handler.UseCookies);
        Assert.False(handler.AllowAutoRedirect);
    }

    private static HttpResponseMessage Body(byte[] bytes) => new() { Content = new ByteArrayContent(bytes) };

    // A handler ends a connection that takes too long with a cancellation of its own.
    private static Exception Unreachable(bool timesOut) =>
        timesOut ? new OperationCanceledException() : new HttpRequestException("No connection.");

    private sealed class Servers : HttpMessageHandler
    {
        public List<(Uri Address, HttpMethod Method, int Headers, bool HasContent)> Requests { get; } = [];

        public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ => new HttpResponseMessage();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!, request.Method, request.Headers.Count(), request.Content is not null));
            var response = Answer(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    // A body whose length is not known beforehand.
    private sealed class Unmeasured(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
