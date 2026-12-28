// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Net.Http;

namespace Paneport.Core.Covers;

/// <summary>
/// Loads covers over https from Valve's public picture servers (C-0007 section 4). A request holds the address and
/// nothing else: no account, token or cookie. A redirect counts as a failure. When a server cannot be reached, the
/// other one is asked, which has the same files, and is the first one from then on.
/// </summary>
/// <param name="client">The client of <see cref="CreateClient"/>; the source never disposes it.</param>
public sealed class HttpCoverSource(HttpClient client) : ICoverSource
{
    private static readonly string[] s_servers = ["shared.fastly.steamstatic.com", "shared.akamai.steamstatic.com"];

    private int _first;

    /// <summary>
    /// Makes the client, over the handler that also works on iOS, where the default one cannot be used. It sets no
    /// time-out of its own for a whole load: the caller's cancellation bounds it.
    /// </summary>
    /// <returns>The client, which lives as long as the app.</returns>
    public static HttpClient CreateClient() => new(CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };

    /// <inheritdoc />
    public async Task<byte[]?> LoadAsync(uint appId, string file, int limit, CancellationToken cancellationToken)
    {
        if (!CoverFile.IsName(file))
        {
            throw new ArgumentException("This is not the name of a cover's file.", nameof(file));
        }

        var first = Volatile.Read(ref _first);
        try
        {
            return await LoadFromAsync(s_servers[first], appId, file, limit, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            // No answer at all. Only the first of several loads that find this out changes the order.
            var other = 1 - first;
            Interlocked.CompareExchange(ref _first, other, first);
            try
            {
                return await LoadFromAsync(s_servers[other], appId, file, limit, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception last) when (last is HttpRequestException or OperationCanceledException
                && !cancellationToken.IsCancellationRequested)
            {
                throw new IOException("No server could be reached.", last);
            }
        }
    }

    internal static SocketsHttpHandler CreateHandler() => new()
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(6),
    };

    private async Task<byte[]?> LoadFromAsync(
        string server, uint appId, string file, int limit, CancellationToken cancellationToken)
    {
        var address = new Uri(string.Create(
            CultureInfo.InvariantCulture, $"https://{server}/store_item_assets/steam/apps/{appId}/{file}"));
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        using var response = await client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode || response.RequestMessage?.RequestUri != address)
        {
            throw new IOException(string.Create(
                CultureInfo.InvariantCulture, $"The server answered {(int)response.StatusCode}."));
        }

        if (response.Content.Headers.ContentLength > limit)
        {
            throw new IOException("The file is larger than a cover may be.");
        }

        var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            using var bytes = new MemoryStream();
            var part = new byte[16 * 1024];
            while (await body.ReadAsync(part, cancellationToken).ConfigureAwait(false) is > 0 and var read)
            {
                if (bytes.Length + read > limit)
                {
                    throw new IOException("The file is larger than a cover may be.");
                }

                bytes.Write(part, 0, read);
            }

            return bytes.ToArray();
        }
    }
}
