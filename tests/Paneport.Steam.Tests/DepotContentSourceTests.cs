// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Paneport.Core.Steam;
using Paneport.Steam.Content;
using Paneport.Steam.Ports;
using Paneport.Steam.SteamKit;
using Paneport.Steam.Tests.Fakes;
using Xunit;
using static Paneport.Steam.Tests.Fakes.SyntheticContent;

namespace Paneport.Steam.Tests;

// S7.1.3: the content source over fake content: depot keys asked for once and wiped, request codes
// and server tokens renewed once, the rotation of servers, each failure kind, cancellation, and the
// secrets that never reach the log (library-and-downloads.md section 10).
public sealed class DepotContentSourceTests : IDisposable
{
    private static readonly DepotVersion s_depot = new(AppId, WindowsDepot, WindowsManifest);

    private readonly SteamTestKit _kit = new();

    public DepotContentSourceTests()
    {
        _kit.Apps.DepotKey = new DepotKeyResult(SteamResult.OK, _kit.Samples.DepotKey);
        _kit.Content.ManifestCode = _kit.Samples.ManifestCode;
        _kit.Content.Manifest = Manifest().Manifest;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _kit.Dispose();

    [Fact]
    public async Task AManifestComesWithTheKeyAndTheCode()
    {
        await _kit.LogOnAsync();

        var manifest = await _kit.DepotContent.GetManifestAsync(s_depot, Token);

        Assert.Equal(WindowsDepot, manifest.DepotId);
        Assert.Equal([_kit.Samples.ManifestCode], _kit.Content.CodesUsed);
        Assert.Equal(1, _kit.Content.CodeRequests);
    }

    [Fact]
    public async Task AChunkComesAsExactlyItsContentInABufferOfTheCallersOwn()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();

        var first = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        var second = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(content, first.ToArray());
        Assert.Equal(64, first.Length);
        Assert.False(first.Equals(second));
        Assert.True(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(second, out var segment));
        Array.Clear(segment.Array!);
        Assert.Equal(content, first.ToArray());
    }

    [Fact]
    public async Task AChunkThatArrivesShorterIsCutToWhatArrived()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content[..40];
        await _kit.LogOnAsync();

        var chunk = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(content[..40], chunk.ToArray());
    }

    [Fact]
    public async Task ADepotKeyIsAskedForOnceHoweverManyChunksAskAtOnce()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _kit.Apps.BeforeDepotKey = () => release.Task;
        await _kit.LogOnAsync();

        var downloads = Enumerable.Range(0, 8).Select(_ => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token)).ToList();
        await SteamTestKit.Until(() => _kit.Apps.DepotKeyCalls == 1, "the key request");
        release.SetResult();
        await Task.WhenAll(downloads).WaitAsync(SteamTestKit.Patience, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(1, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task EachDownloadWorksOnItsOwnCopyOfTheKeyAndWipesIt()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        var copies = new List<byte[]>();
        _kit.Content.BeforeChunk = key =>
        {
            copies.Add(key);
            return Task.CompletedTask;
        };
        await _kit.LogOnAsync();

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(2, copies.Count);
        Assert.NotSame(copies[0], copies[1]);
        Assert.All(copies, copy => Assert.All(copy, b => Assert.Equal(0, b)));
        Assert.All(_kit.Content.KeysAtReturn, key => Assert.Equal(_kit.Samples.DepotKey, key));
    }

    [Fact]
    public async Task TheKeysAreWipedAtSignOutAndForgottenByTheLogFilter()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.True(_kit.Log.Holds(Convert.ToHexString(_kit.Samples.DepotKey)));

        var signOff = _kit.Session.SignOffAsync(Token);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOff.WaitAsync(SteamTestKit.Patience, Token);

        Assert.False(_kit.Log.Holds(Convert.ToHexString(_kit.Samples.DepotKey)));
        var exception = await Assert.ThrowsAsync<DepotContentException>(async () => await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
        Assert.Equal(DepotContentFailure.Offline, exception.Failure);
    }

    [Fact]
    public async Task TheKeysAreWipedAtDispose()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        _kit.DepotContent.Dispose();

        Assert.False(_kit.Log.Holds(Convert.ToHexString(_kit.Samples.DepotKey)));
        await AssertFailureAsync(DepotContentFailure.Offline, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
    }

    [Fact]
    public async Task ChunksGoOnWithoutASessionWhileTheKeyAndTheServersAreKnown()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        _kit.Connection.Listener.OnDisconnected(userInitiated: false);
        Assert.False(_kit.Session.IsLoggedOn);
        var chunk = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(content, chunk.ToArray());
        Assert.Equal(1, _kit.Apps.DepotKeyCalls);
        Assert.Equal(1, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task WithoutASessionAKeyOrAManifestCodeOrAServerListIsOffline()
    {
        var (entry, _) = Chunk(64, 9);

        await AssertFailureAsync(DepotContentFailure.Offline, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
        await AssertFailureAsync(DepotContentFailure.Offline, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
        Assert.Equal(0, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task ARequestThatFailsForLackOfAConnectionIsOffline()
    {
        await _kit.LogOnAsync();
        _kit.Apps.Failure = new SteamStepException(SteamKitJobs.ConnectionEnded);
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;

        await AssertFailureAsync(DepotContentFailure.Offline, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        _kit.Apps.Failure = null;
        _kit.Content.Failure = new SteamStepException(SteamKitJobs.ConnectionEnded);
        await AssertFailureAsync(DepotContentFailure.Offline, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
        Assert.Equal(2, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task AFailedKeyRequestIsAskedAgainByTheNextRequest()
    {
        await _kit.LogOnAsync();
        _kit.Apps.Failure = new SteamStepException(SteamKitJobs.NoAnswer);
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
        _kit.Apps.Failure = null;
        var chunk = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(content, chunk.ToArray());
        Assert.Equal(2, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task NoKeyIsNotGranted()
    {
        await _kit.LogOnAsync();
        _kit.Apps.DepotKey = new DepotKeyResult(SteamResult.AccessDenied, null);
        var (entry, _) = Chunk(64, 9);

        await AssertFailureAsync(DepotContentFailure.NotGranted, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
        _kit.Apps.DepotKey = new DepotKeyResult(SteamResult.OK, []);
        await AssertFailureAsync(DepotContentFailure.NotGranted, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
    }

    [Fact]
    public async Task ARequestCodeOfZeroIsNotGranted()
    {
        await _kit.LogOnAsync();
        _kit.Content.ManifestCode = 0;

        await AssertFailureAsync(DepotContentFailure.NotGranted, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ARefusedRequestCodeIsAskedForOnceMore(HttpStatusCode refusal)
    {
        await _kit.LogOnAsync();
        var fresh = _kit.Samples.ManifestCode + 1;
        _kit.Content.CodeSequence.AddRange([_kit.Samples.ManifestCode, fresh]);
        _kit.Content.AcceptedCode = fresh;
        _kit.Content.AcceptedCodeRefusal = refusal;

        var manifest = await _kit.DepotContent.GetManifestAsync(s_depot, Token);

        Assert.Equal(WindowsDepot, manifest.DepotId);
        Assert.Equal([_kit.Samples.ManifestCode, fresh], _kit.Content.CodesUsed);
        Assert.Equal(2, _kit.Content.CodeRequests);
        Assert.False(_kit.Log.Holds(_kit.Samples.ManifestCodeText));
        Assert.False(_kit.Log.Holds(fresh.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // A 401 goes straight to the new code; only a 403 first asks for a token.
        Assert.Equal(refusal == HttpStatusCode.Unauthorized ? 0 : 1, _kit.Content.TokenRequests);
    }

    [Fact]
    public async Task ACodeThatStaysRefusedIsAskedForOnlyOnceMoreAndEndsAsRefused()
    {
        await _kit.LogOnAsync();
        _kit.Content.AcceptedCode = 12345;
        _kit.Content.Servers.Add(new ContentServer("cache2.example.invalid", "second"));

        await AssertFailureAsync(DepotContentFailure.Refused, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));

        Assert.Equal(2, _kit.Content.CodeRequests);
    }

    [Fact]
    public async Task AManifestThatOneServerRefusesAndAnotherFailsEndsAsServersFailed()
    {
        await _kit.LogOnAsync();
        _kit.Content.AcceptedCode = 12345;
        AddServers("b");
        _kit.Content.FailingHosts["b.example.invalid"] = HttpStatusCode.BadGateway;

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
    }

    [Fact]
    public async Task AChunkThatEveryServerAnswersWith404IsRefused()
    {
        AddServers("b");
        foreach (var host in _kit.Content.Servers.Select(server => server.Host))
        {
            _kit.Content.FailingHosts[host] = HttpStatusCode.NotFound;
        }

        var (entry, _) = Chunk(64, 9);
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.Refused, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(2, _kit.Content.Attempts.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(null)]
    public async Task AChunkThatOneServerAnswersWith404AndAnotherOtherwiseIsServersFailed(HttpStatusCode? other)
    {
        AddServers("b");
        _kit.Content.FailingHosts["cache1.example.invalid"] = HttpStatusCode.NotFound;
        _kit.Content.FailingHosts["b.example.invalid"] = other;
        var (entry, _) = Chunk(64, 9);
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
    }

    [Fact]
    public async Task AChunkThatEveryServerRefusesWith401IsRefusedWithoutATokenRequest()
    {
        _kit.Content.FailingHosts["cache1.example.invalid"] = HttpStatusCode.Unauthorized;
        var (entry, _) = Chunk(64, 9);
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.Refused, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(0, _kit.Content.TokenRequests);
    }

    [Fact]
    public async Task AServerThatRefusesWithoutATokenGetsOneTokenRequestKeptPerServerAndDepot()
    {
        await _kit.LogOnAsync();
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await _kit.DepotContent.GetManifestAsync(s_depot, Token);

        Assert.Equal(1, _kit.Content.TokenRequests);
        Assert.Equal([null, _kit.Samples.ServerToken, _kit.Samples.ServerToken, _kit.Samples.ServerToken], _kit.Content.TokensUsed);
        Assert.True(_kit.Log.Holds(_kit.Samples.ServerToken));

        // Another depot has its own token.
        await _kit.DepotContent.GetChunkAsync(s_depot with { DepotId = MacDepot }, entry, Token);
        Assert.Equal(2, _kit.Content.TokenRequests);
    }

    [Fact]
    public async Task ARefusedTokenIsAskedForOnceMore()
    {
        await _kit.LogOnAsync();
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        var rotated = _kit.Samples.ServerToken + "-next";
        _kit.Content.RequiredServerToken = rotated;

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(2, _kit.Content.TokenRequests);
        Assert.Equal(rotated, _kit.Content.TokensUsed[^1]);
        Assert.False(_kit.Log.Holds(_kit.Samples.ServerToken));
        Assert.True(_kit.Log.Holds(rotated));
        _kit.DepotContent.Dispose();
        Assert.False(_kit.Log.Holds(rotated));
    }

    [Fact]
    public async Task ATokenThatStaysRefusedIsNotAskedForAgainInTheSameRequestAndTheChunkIsRefused()
    {
        await _kit.LogOnAsync();
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        _kit.Content.FailingHosts["cache1.example.invalid"] = HttpStatusCode.Forbidden;

        await AssertFailureAsync(DepotContentFailure.Refused, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(2, _kit.Content.TokenRequests);
    }

    [Fact]
    public async Task AFailingServerMovesToTheEndForEveryone()
    {
        AddServers("b", "c", "d", "e");
        _kit.Content.FailingHosts["cache1.example.invalid"] = HttpStatusCode.InternalServerError;
        _kit.Content.FailingHosts["b.example.invalid"] = null;
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(["cache1.example.invalid", "b.example.invalid", "c.example.invalid", "c.example.invalid"], _kit.Content.Attempts);
    }

    [Fact]
    public async Task ARequestTriesAtMostFourDifferentServers()
    {
        AddServers("b", "c", "d", "e", "f");
        foreach (var host in _kit.Content.Servers.Select(server => server.Host))
        {
            _kit.Content.FailingHosts[host] = HttpStatusCode.ServiceUnavailable;
        }

        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(["cache1.example.invalid", "b.example.invalid", "c.example.invalid", "d.example.invalid"], _kit.Content.Attempts);
        Assert.Equal(1, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task TheServerListIsFetchedAgainAfterTenMinutes()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        _kit.Time.Advance(TimeSpan.FromMinutes(9));
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(1, _kit.Content.ServerFetches);
        _kit.Time.Advance(TimeSpan.FromMinutes(2));
        AddServers("b");
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(2, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task AStaleListStillServesChunksWithoutASession()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        _kit.Time.Advance(TimeSpan.FromMinutes(30));
        _kit.Connection.Listener.OnDisconnected(userInitiated: false);

        var chunk = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(content, chunk.ToArray());
        Assert.Equal(1, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task ARequestThatHasUsedUpTheListFetchesItAgain()
    {
        AddServers("b");
        foreach (var host in _kit.Content.Servers.Select(server => server.Host))
        {
            _kit.Content.FailingHosts[host] = HttpStatusCode.BadGateway;
        }

        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(2, _kit.Content.ServerFetches);
        Assert.Equal(2, _kit.Content.Attempts.Count);

        // A server that the fresh list has in addition is tried.
        AddServers("c");
        var chunk = await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(content, chunk.ToArray());
        Assert.Equal("c.example.invalid", _kit.Content.Attempts[^1]);
        Assert.Equal(3, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task NoServerListMeansServersFailed()
    {
        await _kit.LogOnAsync();
        _kit.Content.Servers.Clear();
        var (entry, _) = Chunk(64, 9);

        await AssertFailureAsync(DepotContentFailure.ServersFailed, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
    }

    [Fact]
    public async Task AChunkThatSteamKit2RejectsIsRejectedAndTheNextTryMeetsAnotherServer()
    {
        AddServers("b");
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        _kit.Content.Unprocessable.Add(entry.IdText);
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.Rejected, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));
        Assert.Single(_kit.Content.Attempts);
        await AssertFailureAsync(DepotContentFailure.Rejected, () => _kit.DepotContent.GetChunkAsync(s_depot, entry, Token));

        Assert.Equal(["cache1.example.invalid", "b.example.invalid"], _kit.Content.Attempts);
    }

    [Fact]
    public async Task AManifestThatIsDamagedSendsItsServerToTheEndToo()
    {
        AddServers("b");
        _kit.Content.ManifestDamaged = true;
        await _kit.LogOnAsync();

        await AssertFailureAsync(DepotContentFailure.Rejected, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
        await AssertFailureAsync(DepotContentFailure.Rejected, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));

        Assert.Equal(["cache1.example.invalid", "b.example.invalid"], _kit.Content.Attempts);
    }

    [Fact]
    public async Task AFailedRefreshOfTheServerListIsNotAskedAgainForAMinuteAndTheOldListServes()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        _kit.Time.Advance(TimeSpan.FromMinutes(11));
        _kit.Content.Failure = new SteamStepException(SteamKitJobs.NoAnswer);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(content, (await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token)).ToArray());
        }

        Assert.Equal(2, _kit.Content.ServerFetches);
        _kit.Time.Advance(DepotContentSource.ServerListRetryDelay + TimeSpan.FromSeconds(1));
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(3, _kit.Content.ServerFetches);
        _kit.Content.Failure = null;
        _kit.Time.Advance(DepotContentSource.ServerListRetryDelay + TimeSpan.FromSeconds(1));
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(4, _kit.Content.ServerFetches);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(4, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task ATokenThatArrivesAfterASignOutIsDroppedAndNotKept()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _kit.Content.BeforeToken = () =>
        {
            asked.TrySetResult();
            return release.Task;
        };
        await _kit.LogOnAsync();

        var request = _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await asked.Task.WaitAsync(SteamTestKit.Patience, Token);
        var signOff = _kit.Session.SignOffAsync(Token);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOff.WaitAsync(SteamTestKit.Patience, Token);
        release.SetResult();

        await AssertFailureAsync(DepotContentFailure.Offline, () => request);
        Assert.False(_kit.Log.Holds(_kit.Samples.ServerToken));
    }

    [Fact]
    public async Task AServerListThatArrivesAfterASignOutIsDropped()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _kit.Content.BeforeServers = () =>
        {
            asked.TrySetResult();
            return release.Task;
        };
        await _kit.LogOnAsync();

        var request = _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await asked.Task.WaitAsync(SteamTestKit.Patience, Token);
        var signOff = _kit.Session.SignOffAsync(Token);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOff.WaitAsync(SteamTestKit.Patience, Token);
        release.SetResult();
        await Assert.ThrowsAnyAsync<DepotContentException>(() => request);
        _kit.Content.BeforeServers = null;

        // The list that came late was not kept: a session that logs on again asks for one.
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(2, _kit.Content.ServerFetches);
    }

    [Fact]
    public async Task AnotherAccountEndsWhatTheLastOneHadBeforeItsLogonIsUsed()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(1, _kit.Apps.DepotKeyCalls);
        Assert.True(_kit.Log.Holds(_kit.Samples.ServerToken));
        var told = 0;
        _kit.Service.AccountChanged += (_, _) => throw new InvalidOperationException("A listener that fails.");
        _kit.Service.AccountChanged += (_, _) => told++;

        // A logon of another account, while the first is still logged on: the state never reaches
        // SignedOut, so only the account change can end the kept keys. A listener that throws keeps
        // neither the next one nor the content source from hearing of it.
        var other = new Paneport.Core.Security.SavedSignIn("lantern_other", _kit.Samples.RefreshTokenSecret);
        var logOn = _kit.Session.LogOnAsync(other, CancellationToken.None);
        await SteamTestKit.Until(
            () => !_kit.Log.Holds(_kit.Samples.ServerToken) && !_kit.Log.Holds(Convert.ToHexString(_kit.Samples.DepotKey)),
            "the end of the last account's keys and tokens");
        Assert.Equal(1, told);

        // The new session asks for a key of its own.
        await SteamTestKit.Until(() => _kit.Connection.Count(FakeConnection.Disconnect) >= 1, "the restart");
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        _kit.Connection.Listener.OnConnected();
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        Assert.Equal(SteamResult.OK, await logOn.WaitAsync(SteamTestKit.Patience, Token));
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        Assert.Equal(2, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task ANewLogonOfTheSameAccountChangesNothing()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        await _kit.LogOnAsync();
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        var told = 0;
        _kit.Service.AccountChanged += (_, _) => told++;

        var same = new Paneport.Core.Security.SavedSignIn(_kit.Samples.AccountName.ToUpperInvariant(), _kit.Samples.RefreshTokenSecret);
        _ = _kit.Session.LogOnAsync(same, CancellationToken.None);
        await SteamTestKit.Until(() => _kit.Connection.Count(FakeConnection.Disconnect) >= 1, "the restart");
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);

        Assert.Equal(0, told);
        Assert.Equal(1, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task AManifestThatIsReadButDamagedIsRejected()
    {
        await _kit.LogOnAsync();
        _kit.Content.ManifestDamaged = true;

        await AssertFailureAsync(DepotContentFailure.Rejected, () => _kit.DepotContent.GetManifestAsync(s_depot, Token));
    }

    [Fact]
    public async Task AnUnexpectedFailureOfAPortIsAContentFailureThatNamesNothing()
    {
        await _kit.LogOnAsync();
        _kit.Content.Failure = new InvalidOperationException(_kit.Samples.AccountName);

        var exception = await Assert.ThrowsAsync<DepotContentException>(async () => await _kit.DepotContent.GetManifestAsync(s_depot, Token));

        Assert.Equal(DepotContentFailure.ServersFailed, exception.Failure);
        Assert.DoesNotContain(_kit.Samples.AccountName, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_kit.AppLog.Lines, line => line.Message.Contains(_kit.Samples.AccountName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheCallersCancelStaysACancelAndLeavesTheKeyRequestToTheOthers()
    {
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _kit.Apps.BeforeDepotKey = () => release.Task;
        await _kit.LogOnAsync();
        using var cancel = new CancellationTokenSource();

        var cancelled = _kit.DepotContent.GetChunkAsync(s_depot, entry, cancel.Token);
        var patient = _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await SteamTestKit.Until(() => _kit.Apps.DepotKeyCalls == 1, "the key request");
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        release.SetResult();

        Assert.Equal(content, (await patient.WaitAsync(SteamTestKit.Patience, Token)).ToArray());
        Assert.Equal(1, _kit.Apps.DepotKeyCalls);
    }

    [Fact]
    public async Task ACancelledManifestRequestStaysACancel()
    {
        await _kit.LogOnAsync();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _kit.DepotContent.GetManifestAsync(s_depot, cancel.Token));
    }

    [Fact]
    public async Task NoKeyCodeTokenOrAccountNameReachesTheLog()
    {
        await _kit.LogOnAsync();
        _kit.Content.RequiredServerToken = _kit.Samples.ServerToken;
        _kit.Content.CodeSequence.AddRange([_kit.Samples.ManifestCode, _kit.Samples.ManifestCode + 1]);
        _kit.Content.AcceptedCode = _kit.Samples.ManifestCode + 1;
        AddServers("b");
        _kit.Content.FailingHosts["b.example.invalid"] = HttpStatusCode.InternalServerError;
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;

        await _kit.DepotContent.GetManifestAsync(s_depot, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        _kit.Apps.DepotKey = new DepotKeyResult(SteamResult.AccessDenied, null);
        await Assert.ThrowsAsync<DepotContentException>(async () => await _kit.DepotContent.GetChunkAsync(s_depot with { DepotId = MacDepot }, entry, Token));

        var text = string.Join('\n', _kit.AppLog.Lines.Select(line => line.Message));
        Assert.NotEmpty(text);
        foreach (var secret in _kit.Samples.Forbidden.Append((_kit.Samples.ManifestCode + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)))
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("example.invalid", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(_kit.Samples.DepotKey), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheKeysOfSeveralDepotsAreKeptApart()
    {
        await _kit.LogOnAsync();
        var other = RandomNumberGenerator.GetBytes(32);
        _kit.Apps.DepotKeys[WindowsDepot] = _kit.Samples.DepotKey;
        _kit.Apps.DepotKeys[MacDepot] = other;
        var (entry, content) = Chunk(64, 9);
        _kit.Content.Chunks[entry.IdText] = content;

        await _kit.DepotContent.GetChunkAsync(s_depot, entry, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot with { DepotId = MacDepot }, entry, Token);
        await _kit.DepotContent.GetChunkAsync(s_depot with { DepotId = MacDepot }, entry, Token);

        Assert.Equal(2, _kit.Apps.DepotKeyCalls);
        Assert.Equal([_kit.Samples.DepotKey, other, other], _kit.Content.KeysAtReturn);
    }

    private void AddServers(params string[] names)
    {
        foreach (var name in names)
        {
            _kit.Content.Servers.Add(new ContentServer(name + ".example.invalid", name));
        }
    }

    private static async Task AssertFailureAsync(DepotContentFailure expected, Func<Task> request)
    {
        var exception = await Assert.ThrowsAsync<DepotContentException>(request);
        Assert.Equal(expected, exception.Failure);
    }
}
