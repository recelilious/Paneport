// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Http;

namespace Paneport.Core.Dock;

/// <summary>
/// Fetches packages with an <see cref="HttpClient"/> that the app head creates, as it does for
/// Steam's content (the iOS default handler cannot be used, so the head passes a client over
/// <c>SocketsHttpHandler</c>). Only https is accepted, also after a redirect: a response whose
/// final address is not https is refused before its body is read. That check runs after the
/// request was sent, so the head's client must not follow a redirect from https to http; the stock
/// <c>SocketsHttpHandler</c> already refuses one. The source sets no time-out for a body that
/// stalls: the caller's cancellation bounds the transfer.
/// </summary>
/// <param name="client">The client; the source never disposes it.</param>
public sealed class HttpClientPackageSource(HttpClient client) : IClientPackageSource
{
    /// <inheritdoc />
    public async Task<Stream> OpenAsync(Uri address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.Scheme != Uri.UriSchemeHttps)
        {
            throw new IOException("Only https addresses are fetched.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        HttpResponseMessage? response = null;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
            {
                throw new IOException("The server redirected to an address that is not https.");
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                throw new ClientPackageNotServedException();
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new IOException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The server answered {(int)response.StatusCode}."));
            }

            var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var owned = new ResponseStream(body, response);
            response = null;
            return owned;
        }
        catch (HttpRequestException exception)
        {
            throw new IOException("The request failed.", exception);
        }
        finally
        {
            response?.Dispose();
        }
    }

    // The body, which disposes the response with it.
    private sealed class ResponseStream(Stream inner, HttpResponseMessage response) : Stream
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

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
