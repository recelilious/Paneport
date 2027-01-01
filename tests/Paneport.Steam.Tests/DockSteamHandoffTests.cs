// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.Steam.Tests.Fakes;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Steam.Tests;

// S8.2.6: before the Dock host signs in, the downloads stop and the session signs off with its saved
// sign-in kept; the end of the lease logs on again (steam-service.md section 4, C-0007 section 4).
public sealed class DockSteamHandoffTests : IDisposable
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly SteamTestKit _kit = new();
    private readonly FakeSteamLibrary _library = new();
    private readonly List<string> _events = [];
    private readonly FakeDockTokenChannel _channel = new();
    private readonly DockSteamHandoff _handoff;
    private int _holds;
    private int _releases;

    public DockSteamHandoffTests()
    {
        _handoff = new DockSteamHandoff(_library, _kit.Service, _channel, _kit.AppLog);
        _library.OnHold = (reason, token) =>
        {
            _events.Add($"hold: {reason}; log offs so far {_kit.Connection.Count(FakeConnection.LogOff)}");
            _holds++;
            return Task.FromResult<IAsyncDisposable>(new Hold(this));
        };
    }

    public void Dispose() => _kit.Dispose();

    [Fact]
    public async Task TheHoldIsTakenBeforeTheSignOffAndTheLeaseComesAfterIt()
    {
        await LogOnWithASavedSignInAsync();
        var gate = new TaskCompletionSource<IAsyncDisposable>(TaskCreationOptions.RunContinuationsAsynchronously);
        _library.OnHold = (reason, token) =>
        {
            _events.Add("hold requested: " + reason);
            return gate.Task.WaitAsync(token);
        };

        var lease = _handoff.SignOffForDockAsync(Token);

        Assert.Equal(["hold requested: " + DockSteamHandoff.HoldReason], _events);
        Assert.Equal(0, _kit.Connection.Count(FakeConnection.LogOff));
        gate.SetResult(new Hold(this));
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        Assert.False(lease.IsCompleted);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        Assert.False(lease.IsCompleted);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await using var held = await lease.WaitAsync(SteamTestKit.Patience, Token);

        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
        Assert.Equal("A game is using Steam.", DockSteamHandoff.HoldReason);
        Assert.Equal(0, _releases);
        Assert.DoesNotContain("delete", _kit.Store.Calls);
        Assert.NotNull(_kit.Store.SignIn);
        Assert.True(_kit.Service.IsSignedOffForDock);
    }

    [Fact]
    public async Task DisposingResumesWithTheSavedSignInAndReleasesTheHold()
    {
        var lease = await SignOffAsync();
        var reads = _kit.Store.Calls.Count(call => call == "read");

        await lease.DisposeAsync();

        // The resume was started before the hold went: it read the saved sign-in at once, and the
        // release does not wait for the logon.
        Assert.Equal(1, _releases);
        Assert.Equal(reads + 1, _kit.Store.Calls.Count(call => call == "read"));
        Assert.Equal(["hold: A game is using Steam.; log offs so far 0", "release; reads " + (reads + 1)], _events[^2..]);
        await _kit.UntilRequested(FakeConnection.Connect, 2);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 2);
        Assert.Equal((_kit.Samples.AccountName, _kit.Samples.RefreshToken), _kit.Connection.LastLogOn);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        await SteamTestKit.Until(() => _kit.Service.Status.State == SteamSessionState.LoggedOn, "the logon");
        Assert.False(_kit.Service.IsSignedOffForDock);
        Assert.DoesNotContain("delete", _kit.Store.Calls);

        await lease.DisposeAsync();

        Assert.Equal(1, _releases);
        Assert.Equal(reads + 1, _kit.Store.Calls.Count(call => call == "read"));
    }

    [Fact]
    public async Task ASignOffThatFailsReleasesTheHoldRethrowsAndResumes()
    {
        await LogOnWithASavedSignInAsync();
        using var cancel = new CancellationTokenSource();
        var lease = _handoff.SignOffForDockAsync(cancel.Token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);

        await cancel.CancelAsync();

        // The cancel came before the log-off was confirmed: the failure path waits for the session to
        // settle, and only then resumes.
        Assert.False(lease.IsCompleted);
        Assert.Equal(1, _kit.Connection.Count(FakeConnection.Connect));
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lease);
        Assert.Equal(1, _releases);
        Assert.False(_kit.Service.IsSignedOffForDock);
        await PlayTheResumeAsync(connections: 2);
        Assert.Equal((_kit.Samples.AccountName, _kit.Samples.RefreshToken), _kit.Connection.LastLogOn);
        Assert.DoesNotContain("delete", _kit.Store.Calls);

        // The hand-off is free again.
        await using var next = await SignOffAgainAsync();
    }

    [Fact]
    public async Task AResumeThatFailsAtDisposeIsLoggedByTypeAndDoesNotThrow()
    {
        var lease = await SignOffAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetException(new InvalidOperationException("synthetic"));
        _kit.Store.ReadGate = gate;

        await lease.DisposeAsync();

        await _kit.UntilLogged("Resuming after the Dock session failed with InvalidOperationException.");
        Assert.Equal(1, _releases);
        Assert.DoesNotContain(_kit.AppLog.Lines, line => line.Message.Contains("synthetic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACancelWhileWaitingForTheHoldLeavesNothingHeldAndNothingSignedOff()
    {
        await LogOnWithASavedSignInAsync();
        _library.OnHold = (reason, token) => new TaskCompletionSource<IAsyncDisposable>().Task.WaitAsync(token);
        using var cancel = new CancellationTokenSource();
        var lease = _handoff.SignOffForDockAsync(cancel.Token);

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lease);
        Assert.Equal(0, _releases);
        Assert.Equal(0, _kit.Connection.Count(FakeConnection.LogOff));
        Assert.Equal(SteamSessionState.LoggedOn, _kit.Service.Status.State);
        Assert.False(_kit.Service.IsSignedOffForDock);
        Assert.DoesNotContain("read", _kit.Store.Calls);
    }

    [Fact]
    public async Task ASignOutByTheUserDuringTheLeaseWinsOverTheResume()
    {
        var lease = await SignOffAsync();
        await _kit.Service.SignOutAsync(Token);
        Assert.Null(_kit.Store.SignIn);

        await lease.DisposeAsync();

        await _kit.UntilLogged("Resuming after the Dock session ended with NothingSaved.");
        Assert.Equal(1, _releases);
        Assert.Equal(1, _kit.Connection.Count(FakeConnection.Connect));
        Assert.Equal(1, _kit.Connection.Count(FakeConnection.LogOn));
        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
    }

    [Fact]
    public async Task ResumingDuringTheLeaseLogsOnToNothing()
    {
        await using var lease = await SignOffAsync();
        var requests = _kit.Connection.Requests.Count;
        var reads = _kit.Store.Calls.Count(call => call == "read");

        var result = await _kit.Service.ResumeAsync(Token);

        Assert.Equal(SignInOutcome.NothingSaved, result.Outcome);
        Assert.Equal(requests, _kit.Connection.Requests.Count);
        Assert.Equal(reads, _kit.Store.Calls.Count(call => call == "read"));
        Assert.NotNull(_kit.Store.SignIn);
    }

    [Fact]
    public async Task AForegroundReturnOrTheNetworksReturnDuringTheLeaseDoesNothing()
    {
        await using var lease = await SignOffAsync();
        var requests = _kit.Connection.Requests.Count;

        _kit.Service.NotifyForegroundReturned();
        _kit.Service.NotifyNetworkReturned();
        await _kit.Session.SignOffAsync(Token);

        Assert.Equal(requests, _kit.Connection.Requests.Count);
        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
    }

    [Fact]
    public async Task ASecondLeaseIsRefusedWhileOneIsActiveAndAllowedAfterIt()
    {
        var first = await SignOffAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _handoff.SignOffForDockAsync(Token));
        Assert.Equal(1, _holds);

        await first.DisposeAsync();
        await PlayTheResumeAsync(connections: 2);
        var second = await SignOffAgainAsync();

        Assert.Equal(2, _holds);
        await second.DisposeAsync();
    }

    // S8.2.4: the saved token goes to the channel of the native host during the lease.
    [Fact]
    public async Task TheSavedTokenReachesTheChannelAndItsBufferIsZeroed()
    {
        await using var lease = await SignOffAsync();

        var result = await _handoff.HandTokenOverAsync(Token);

        Assert.Equal(DockTokenHandover.HandedOver, result);
        Assert.Equal(
            DockPayload.Of(_kit.Samples.AccountName, _kit.Samples.RefreshToken),
            Assert.Single(_channel.Tokens));
        AssertTheBufferIsZeroed();
        Assert.DoesNotContain("delete", _kit.Store.Calls);
        Assert.NotNull(_kit.Store.SignIn);
    }

    [Fact]
    public async Task WithoutASavedSignInTheChannelGetsNothing()
    {
        await using var lease = await SignOffAsync();
        _kit.Store.SignIn = null;

        Assert.Equal(DockTokenHandover.NothingSaved, await _handoff.HandTokenOverAsync(Token));
        Assert.Empty(_channel.Tokens);
    }

    [Fact]
    public async Task TheTokenIsRefusedWithoutALease()
    {
        await LogOnWithASavedSignInAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _handoff.HandTokenOverAsync(Token));

        // While the lease is still on its way there is none either.
        var pending = _handoff.SignOffForDockAsync(Token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _handoff.HandTokenOverAsync(Token));
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        var lease = await pending.WaitAsync(SteamTestKit.Patience, Token);

        await lease.DisposeAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _handoff.HandTokenOverAsync(Token));
        Assert.Empty(_channel.Tokens);
    }

    [Fact]
    public async Task ALeaseThatEndsWhileTheSignInIsReadHandsNothingOver()
    {
        var lease = await SignOffAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _kit.Store.ReadGate = gate;
        var handover = _handoff.HandTokenOverAsync(Token);

        await lease.DisposeAsync();
        gate.SetResult();

        await Assert.ThrowsAsync<InvalidOperationException>(() => handover);
        Assert.Empty(_channel.Tokens);
        Assert.Equal(1, _channel.Clears);
    }

    // The way out of a launch that never came to a session.
    [Fact]
    public async Task TheEndOfTheLeaseDropsTheToken()
    {
        var lease = await SignOffAsync();
        await _handoff.HandTokenOverAsync(Token);
        Assert.Equal(0, _channel.Clears);

        await lease.DisposeAsync();
        await lease.DisposeAsync();

        Assert.Equal(1, _channel.Clears);
    }

    [Fact]
    public async Task AChannelThatRefusesIsAFailureByTypeWithAZeroedBuffer()
    {
        await using var lease = await SignOffAsync();
        _channel.OnSet = text => throw new NotSupportedException("synthetic " + text);

        Assert.Equal(DockTokenHandover.Failed, await _handoff.HandTokenOverAsync(Token));

        AssertTheBufferIsZeroed();
        await _kit.UntilLogged("Handing the saved sign-in to the Dock host failed with NotSupportedException.");
        AssertNothingSecretWasLogged();
    }

    [Fact]
    public async Task AStoreThatFailsIsAFailureByType()
    {
        await using var lease = await SignOffAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetException(new InvalidOperationException("synthetic"));
        _kit.Store.ReadGate = gate;

        Assert.Equal(DockTokenHandover.Failed, await _handoff.HandTokenOverAsync(Token));

        Assert.Empty(_channel.Tokens);
        await _kit.UntilLogged("Handing the saved sign-in to the Dock host failed with InvalidOperationException.");
    }

    [Fact]
    public async Task ACancelledHandOverThrowsAndHandsNothingOver()
    {
        await using var lease = await SignOffAsync();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _handoff.HandTokenOverAsync(cancel.Token));

        Assert.Empty(_channel.Tokens);
    }

    [Fact]
    public async Task ABuildWithoutADockHostSaysSo()
    {
        var handoff = new DockSteamHandoff(_library, _kit.Service, new NoDockTokenChannel(), _kit.AppLog);
        await LogOnWithASavedSignInAsync();
        var pending = handoff.SignOffForDockAsync(Token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await using var lease = await pending.WaitAsync(SteamTestKit.Patience, Token);

        Assert.Equal(DockTokenHandover.NoChannel, await handoff.HandTokenOverAsync(Token));
    }

    [Fact]
    public async Task NothingSecretReachesTheLog()
    {
        var lease = await SignOffAsync();
        Assert.Equal(DockTokenHandover.HandedOver, await _handoff.HandTokenOverAsync(Token));
        await lease.DisposeAsync();
        await PlayTheResumeAsync(connections: 2);
        await _kit.UntilLogged("Resuming after the Dock session ended with LoggedOn.");

        AssertNothingSecretWasLogged();
    }

    // The bytes that the Dock host's own test takes apart (tests/win32/dockhost/dockhost_unit.c).
    [Theory]
    [MemberData(nameof(DockPayload.Vectors), MemberType = typeof(DockPayload))]
    public async Task ThePayloadIsTheOneThatTheDockHostReads(string name, string token, string payload)
    {
        await using var lease = await SignOffAsync();
        _kit.Store.SignIn = new SavedSignIn(name, new Secret(token));

        Assert.Equal(DockTokenHandover.HandedOver, await _handoff.HandTokenOverAsync(Token));

        Assert.Equal(payload, Convert.ToHexStringLower(Assert.Single(_channel.Tokens)));
        AssertTheBufferIsZeroed(payload.Length / 2);
    }

    [Fact]
    public void TheLimitsAreThoseOfTheDockHost() =>
        Assert.Equal(DockPayload.Limits(), (DockSteamHandoff.MaxNameBytes, DockSteamHandoff.MaxPayloadBytes));

    [Theory]
    [InlineData(DockSteamHandoff.MaxNameBytes, 1)]
    [InlineData(1, DockSteamHandoff.MaxPayloadBytes - 11)]
    public async Task TheLongestTextsAreHandedOver(int nameLength, int tokenLength)
    {
        await using var lease = await SignOffAsync();
        _kit.Store.SignIn = new SavedSignIn(new string('n', nameLength), new Secret(new string('t', tokenLength)));

        Assert.Equal(DockTokenHandover.HandedOver, await _handoff.HandTokenOverAsync(Token));

        Assert.Equal(10 + nameLength + tokenLength, Assert.Single(_channel.Tokens).Length);
    }

    public static TheoryData<string, string> BadSignIns => new()
    {
        { "player\0_7", "tok.en-7" },
        { "player_7", "tok.en\0-7" },
        { "player_7\uD800", "tok.en-7" },
        { "player_7", "tok.en-7\uD800" },
        { new string('n', DockSteamHandoff.MaxNameBytes + 1), "tok.en-7" },
        { "player_7", new string('t', DockSteamHandoff.MaxPayloadBytes - 10 - 8 + 1) },
    };

    [Theory]
    [MemberData(nameof(BadSignIns), DisableDiscoveryEnumeration = true)]
    public async Task ASignInThatMakesNoPayloadIsAFailure(string name, string token)
    {
        await using var lease = await SignOffAsync();
        _kit.Store.SignIn = new SavedSignIn(name, new Secret(token));

        Assert.Equal(DockTokenHandover.Failed, await _handoff.HandTokenOverAsync(Token));

        Assert.Empty(_channel.Tokens);
        Assert.DoesNotContain(
            _kit.AppLog.Lines,
            line => line.Message.Contains(name, StringComparison.Ordinal) || line.Message.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public void ASignInWithoutANameOrATokenCannotBeMade()
    {
        Assert.Throws<ArgumentException>(() => new SavedSignIn(string.Empty, new Secret("token")));
        Assert.Throws<ArgumentNullException>(() => new SavedSignIn(null!, new Secret("token")));
        Assert.Throws<ArgumentException>(() => new Secret(string.Empty));
    }

    // The hand-off writes to the app's log here, not through the redactor, so a secret would show.
    private void AssertNothingSecretWasLogged()
    {
        Assert.NotEmpty(_kit.AppLog.Lines);
        foreach (var line in _kit.AppLog.Lines)
        {
            foreach (var forbidden in _kit.Samples.Forbidden)
            {
                Assert.DoesNotContain(forbidden, line.Message, StringComparison.Ordinal);
            }
        }
    }

    private void AssertTheBufferIsZeroed(int? size = null)
    {
        var buffer = _channel.LastBuffer;
        Assert.Equal(size ?? DockPayload.Of(_kit.Samples.AccountName, _kit.Samples.RefreshToken).Length, buffer.Length);
        Assert.All(buffer.ToArray(), value => Assert.Equal(0, value));
    }

    // A session that is logged on, with its sign-in saved, as after a resume at launch.
    private async Task LogOnWithASavedSignInAsync()
    {
        _kit.Store.SignIn = _kit.SampleSignIn();
        await _kit.LogOnAsync();
    }

    // Takes a lease, playing Steam's part of the sign-off.
    private async Task<IAsyncDisposable> SignOffAsync()
    {
        await LogOnWithASavedSignInAsync();
        var lease = _handoff.SignOffForDockAsync(Token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        return await lease.WaitAsync(SteamTestKit.Patience, Token);
    }

    // Plays Steam's part of the resume that a disposed lease starts: the connection and the logon.
    private async Task PlayTheResumeAsync(int connections)
    {
        await _kit.UntilRequested(FakeConnection.Connect, connections);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, connections);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        await SteamTestKit.Until(() => _kit.Service.Status.State == SteamSessionState.LoggedOn, "the logon");
    }

    // A second lease over the session that the resume logged on again.
    private async Task<IAsyncDisposable> SignOffAgainAsync()
    {
        var lease = _handoff.SignOffForDockAsync(Token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        return await lease.WaitAsync(SteamTestKit.Patience, Token);
    }

    private sealed class Hold(DockSteamHandoffTests owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner._releases++;
            owner._events.Add($"release; reads {owner._kit.Store.Calls.Count(call => call == "read")}");
            return ValueTask.CompletedTask;
        }
    }
}
