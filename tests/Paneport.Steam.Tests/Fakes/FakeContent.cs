// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Downloads;
using Paneport.Core.Steam;
using Paneport.Steam.Content;
using Paneport.Steam.Ports;

namespace Paneport.Steam.Tests.Fakes;

// Manifest request codes and content servers that a test sets up. A chunk's content comes from
// Chunks by its ID text; a chunk without an entry fails at every server. Servers can be made to
// fail with a status, a refused request code or a missing token, and every call is recorded.
internal sealed class FakeContent : ISteamContent
{
    private readonly Lock _lock = new();
    private readonly List<string?> _tokensUsed = [];
    private readonly List<string> _attempts = [];
    private readonly List<ulong> _codesUsed = [];
    private int _codeRequests;
    private int _tokenRequests;
    private int _serverFetches;

    public ulong ManifestCode { get; set; }

    // The codes that successive requests get; the last one repeats. Empty means ManifestCode.
    public List<ulong> CodeSequence { get; } = [];

    // When set, a manifest download with another request code is refused with AcceptedCodeRefusal.
    public ulong? AcceptedCode { get; set; }

    // The status of that refusal.
    public HttpStatusCode AcceptedCodeRefusal { get; set; } = HttpStatusCode.Forbidden;

    // Runs when a token or the server list is asked for, before it is answered; a test can hold the
    // answer there.
    public Func<Task>? BeforeToken { get; set; }

    public Func<Task>? BeforeServers { get; set; }

    public List<ContentServer> Servers { get; } = [new ContentServer("cache1.example.invalid", "first")];

    // Servers that fail every download, with the status that they answer, or null for a network error.
    public Dictionary<string, HttpStatusCode?> FailingHosts { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DepotManifestData? Manifest { get; set; }

    // A manifest that arrives but that the adapter cannot read.
    public bool ManifestDamaged { get; set; }

    // The content that each chunk download writes, by chunk ID text.
    public Dictionary<string, byte[]> Chunks { get; } = new(StringComparer.Ordinal);

    // Chunks that SteamKit2's processing rejects, by chunk ID text.
    public HashSet<string> Unprocessable { get; } = new(StringComparer.Ordinal);

    // When set, every server refuses a download without this token with HTTP 403.
    public string? RequiredServerToken { get; set; }

    // When set, every request to Steam that this fake answers fails with it.
    public Exception? Failure { get; set; }

    // The server token of each download, in order; null for none.
    public IReadOnlyList<string?> TokensUsed
    {
        get
        {
            lock (_lock)
            {
                return [.. _tokensUsed];
            }
        }
    }

    // The host of each download attempt, in order.
    public IReadOnlyList<string> Attempts
    {
        get
        {
            lock (_lock)
            {
                return [.. _attempts];
            }
        }
    }

    // The request code of each manifest download, in order.
    public IReadOnlyList<ulong> CodesUsed
    {
        get
        {
            lock (_lock)
            {
                return [.. _codesUsed];
            }
        }
    }

    public int ManifestDownloads { get; private set; }

    public int CodeRequests => Volatile.Read(ref _codeRequests);

    public int TokenRequests => Volatile.Read(ref _tokenRequests);

    public int ServerFetches => Volatile.Read(ref _serverFetches);

    // Runs before each chunk is returned, with the depot key that the download was given; a test can
    // hold a download there.
    public Func<byte[], Task>? BeforeChunk { get; set; }

    // A copy of the depot key that each chunk download held when it returned.
    public List<byte[]> KeysAtReturn { get; } = [];

    public Task<ulong> GetManifestRequestCodeAsync(uint depotId, uint appId, ulong manifestId, CancellationToken cancellationToken)
    {
        var number = Interlocked.Increment(ref _codeRequests);
        if (Failure is { } failure)
        {
            throw failure;
        }

        return Task.FromResult(CodeSequence.Count == 0 ? ManifestCode : CodeSequence[Math.Min(number, CodeSequence.Count) - 1]);
    }

    public async Task<IReadOnlyList<ContentServer>> GetServersAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _serverFetches);
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (BeforeServers is { } before)
        {
            await before();
        }

        return [.. Servers];
    }

    public async Task<string?> GetServerTokenAsync(uint appId, uint depotId, ContentServer server, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _tokenRequests);
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (BeforeToken is { } before)
        {
            await before();
        }

        return RequiredServerToken;
    }

    public Task<DepotManifestData> DownloadManifestAsync(
        uint depotId,
        ulong manifestId,
        ulong requestCode,
        ContentServer server,
        byte[] depotKey,
        string? serverToken,
        CancellationToken cancellationToken)
    {
        ManifestDownloads++;
        lock (_lock)
        {
            _codesUsed.Add(requestCode);
        }

        Use(server, serverToken);
        if (AcceptedCode is { } accepted && accepted != requestCode)
        {
            throw new ContentDownloadException(AcceptedCodeRefusal, null);
        }

        if (ManifestDamaged)
        {
            throw new SteamStepException("The manifest names a chunk without a valid ID.");
        }

        return Task.FromResult(Manifest ?? throw new ContentDownloadException(HttpStatusCode.NotFound, null));
    }

    public async Task<int> DownloadChunkAsync(
        uint depotId,
        ManifestChunk chunk,
        ContentServer server,
        byte[] depotKey,
        byte[] destination,
        string? serverToken,
        CancellationToken cancellationToken)
    {
        Use(server, serverToken);
        if (Unprocessable.Contains(chunk.IdText))
        {
            throw new ChunkRejectedException();
        }

        if (!Chunks.TryGetValue(chunk.IdText, out var content))
        {
            throw new ContentDownloadException(HttpStatusCode.NotFound, null);
        }

        if (BeforeChunk is { } before)
        {
            await before(depotKey);
        }

        lock (_lock)
        {
            KeysAtReturn.Add([.. depotKey]);
        }

        var length = Math.Min(content.Length, destination.Length);
        content.AsSpan(0, length).CopyTo(destination);
        return length;
    }

    private void Use(ContentServer server, string? serverToken)
    {
        lock (_lock)
        {
            _tokensUsed.Add(serverToken);
            _attempts.Add(server.Host);
        }

        if (FailingHosts.TryGetValue(server.Host, out var status))
        {
            throw new ContentDownloadException(status, null);
        }

        if (RequiredServerToken is not null && serverToken != RequiredServerToken)
        {
            throw new ContentDownloadException(HttpStatusCode.Forbidden, null);
        }
    }
}
