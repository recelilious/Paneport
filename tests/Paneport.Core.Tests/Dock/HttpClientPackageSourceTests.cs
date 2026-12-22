// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.2: the HttpClient adapter over a fake handler, with no network.
public sealed class HttpClientPackageSourceTests
{
    private static readonly Uri s_address = new("https://updates.example.com/pkg.vz");

    [Fact]
    public async Task ReturnsTheBodyOfASuccessfulResponse()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        using var client = new HttpClient(handler);

        var stream = await new HttpClientPackageSource(client).OpenAsync(s_address, TestContext.Current.CancellationToken);
        await using (stream)
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            Assert.Equal(bytes, copy.ToArray());
        }

        Assert.Equal([s_address], handler.Requests);
    }

    [Fact]
    public async Task RefusesAnErrorStatus()
    {
        using var client = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        await Assert.ThrowsAsync<IOException>(
            () => new HttpClientPackageSource(client).OpenAsync(s_address, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task SaysThatTheServerDoesNotHaveThePackage(HttpStatusCode status)
    {
        using var client = new HttpClient(new Handler(_ => new HttpResponseMessage(status)));

        await Assert.ThrowsAsync<ClientPackageNotServedException>(
            () => new HttpClientPackageSource(client).OpenAsync(s_address, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RefusesAnAddressThatIsNotHttpsWithoutARequest()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<IOException>(
            () => new HttpClientPackageSource(client).OpenAsync(new Uri("http://updates.example.com/pkg.vz"), TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RefusesAResponseThatCameFromAnAddressThatIsNotHttps()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([1]),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://updates.example.com/pkg.vz"),
        });
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<IOException>(
            () => new HttpClientPackageSource(client).OpenAsync(s_address, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailedConnectionIsAnIoException()
    {
        using var client = new HttpClient(new Handler(_ => throw new HttpRequestException("down")));

        await Assert.ThrowsAsync<IOException>(
            () => new HttpClientPackageSource(client).OpenAsync(s_address, TestContext.Current.CancellationToken));
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            var response = answer(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }
}
