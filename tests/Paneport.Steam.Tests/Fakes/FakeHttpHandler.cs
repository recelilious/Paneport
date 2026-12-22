// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Tests.Fakes;

// Answers HTTP requests from memory by the last app ID in the address's path, and records them.
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Lock _lock = new();
    private readonly List<HttpRequestMessage> _requests = [];

    // The answer to a request for an app; the token is the request's own.
    public required Func<uint, CancellationToken, Task<HttpResponseMessage>> Answer { get; set; }

    public bool IsDisposed { get; private set; }

    public IReadOnlyList<HttpRequestMessage> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests];
            }
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _requests.Add(request);
        }

        var appId = uint.Parse(request.RequestUri!.Segments[2].TrimEnd('/'), System.Globalization.CultureInfo.InvariantCulture);
        return Answer(appId, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}
