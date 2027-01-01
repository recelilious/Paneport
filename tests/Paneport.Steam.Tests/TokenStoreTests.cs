// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.Steam.Tests.Fakes;
using Xunit;

namespace Paneport.Steam.Tests;

// S2.3.3: the token is stored, reused, dropped on each invalid-token result and deleted at
// sign-out, and nothing else is kept (C-0007 section 3, steam-service.md section 5).
public sealed class TokenStoreTests : IDisposable
{
    private readonly SteamTestKit _kit = new();

    public void Dispose() => _kit.Dispose();

    [Fact]
    public async Task ASignInStoresTheAccountNameAndTheTokenAndNothingElse()
    {
        _kit.Authenticator.Guard = AccountGuard.None;
        var attempt = _kit.Service.StartPasswordSignIn(_kit.Samples.AccountName, _kit.Samples.Password, SignInConfirmation.ApproveInSteamApp);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        await attempt.Completion.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        var written = Assert.Single(_kit.Store.Writes);
        Assert.Equal(_kit.Samples.AccountName, written.AccountName);
        Assert.Equal(_kit.Samples.RefreshToken, written.RefreshToken.Reveal());
        Assert.Equal(["write"], _kit.Store.Calls);
        Assert.Equal(true, _kit.Service.Status.SignInSaved);
    }

    [Fact]
    public async Task ASignInThatSteamDoesNotLogOnStoresNothing()
    {
        _kit.Authenticator.Guard = AccountGuard.None;
        var attempt = _kit.Service.StartQrSignIn();
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await SteamTestKit.UntilStage(attempt, SignInStage.ShowingQrCode);
        _kit.Authenticator.Qr.Scan();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.AccessDenied);

        var result = await attempt.Completion.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.Failed, result.Outcome);
        Assert.Empty(_kit.Store.Writes);
    }

    [Fact]
    public async Task AResumeReusesTheSavedToken()
    {
        _kit.Store.SignIn = _kit.SampleSignIn();

        var resume = _kit.Service.ResumeAsync(TestContext.Current.CancellationToken);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        var result = await resume.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.LoggedOn, result.Outcome);
        Assert.Equal((_kit.Samples.AccountName, _kit.Samples.RefreshToken), _kit.Connection.LastLogOn);
        Assert.Equal(0, _kit.Authenticator.CredentialSessions);
        Assert.Equal(["read"], _kit.Store.Calls);
        Assert.Equal(true, _kit.Service.Status.SignInSaved);
    }

    // A page that saw it would ask the player to sign in again, although the app is about to connect.
    [Fact]
    public async Task AResumeNeverSaysThatTheSavedSignInLiesUnused()
    {
        _kit.Store.SignIn = _kit.SampleSignIn();
        var seen = new ConcurrentQueue<(SteamSessionState State, bool? SignInSaved)>();
        _kit.Service.StatusChanged += (_, _) => seen.Enqueue((_kit.Service.Status.State, _kit.Service.Status.SignInSaved));

        var resume = _kit.Service.ResumeAsync(TestContext.Current.CancellationToken);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        await resume.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Contains((SteamSessionState.LoggedOn, true), seen);
        Assert.DoesNotContain((SteamSessionState.SignedOut, true), seen);
    }

    // Until the service has looked, the pages wait for its answer.
    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    public async Task AStoreThatCannotBeReadCountsAsOneWithoutASignInWhereNothingWasKnown(bool? known, bool saved)
    {
        if (known is { } earlier)
        {
            _kit.Session.SetSignInSaved(earlier);
            await SteamTestKit.Until(() => _kit.Service.Status.SignInSaved == earlier, "the session to see the answer");
        }

        _kit.Store.ReadGate = new TaskCompletionSource();
        _kit.Store.ReadGate.SetException(new IOException("Made up."));

        await Assert.ThrowsAsync<IOException>(() => _kit.Service.ResumeAsync(TestContext.Current.CancellationToken));

        await SteamTestKit.Until(() => _kit.Service.Status.SignInSaved == saved, "the status to say what is known");
        Assert.Empty(_kit.Connection.Requests);
    }

    [Fact]
    public async Task AResumeWithNothingSavedDoesNotConnect()
    {
        var result = await _kit.Service.ResumeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.NothingSaved, result.Outcome);
        Assert.Empty(_kit.Connection.Requests);
        await SteamTestKit.Until(() => _kit.Service.Status.SignInSaved == false, "the status to say that nothing is saved");
    }

    [Theory]
    [InlineData((int)SteamResult.InvalidPassword)]
    [InlineData((int)SteamResult.InvalidSignature)]
    [InlineData((int)SteamResult.AccessDenied)]
    [InlineData((int)SteamResult.Expired)]
    [InlineData((int)SteamResult.Revoked)]
    public async Task ATokenThatSteamRefusesIsDropped(int result)
    {
        _kit.Store.SignIn = _kit.SampleSignIn();

        var resume = _kit.Service.ResumeAsync(TestContext.Current.CancellationToken);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn((SteamResult)result);
        var outcome = await resume.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.Failed, outcome.Outcome);
        await SteamTestKit.Until(() => _kit.Store.SignIn is null && _kit.Service.Status.SignInSaved == false, "the saved sign-in to be dropped");
        Assert.Equal(["read", "read", "delete"], _kit.Store.Calls);
        Assert.Equal(false, _kit.Service.Status.SignInSaved);
        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
    }

    [Theory]
    [InlineData((int)SteamResult.RateLimitExceeded)]
    [InlineData((int)SteamResult.Fail)]
    [InlineData((int)SteamResult.AccountDisabled)]
    public async Task ATokenIsKeptWhenTheLogonFailsForAnotherReason(int result)
    {
        _kit.Store.SignIn = _kit.SampleSignIn();

        var resume = _kit.Service.ResumeAsync(TestContext.Current.CancellationToken);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn((SteamResult)result);
        await resume.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(_kit.Store.SignIn);
        Assert.Equal(["read"], _kit.Store.Calls);
    }

    [Fact]
    public async Task ATokenRefusedOnAReconnectIsDroppedToo()
    {
        await _kit.LogOnAsync();
        _kit.Store.SignIn = _kit.SampleSignIn();

        _kit.Connection.Listener.OnDisconnected(userInitiated: false);
        _kit.Delays.Release(TimeSpan.FromSeconds(1));
        _kit.Connection.Listener.OnConnected();
        _kit.Connection.Listener.OnLoggedOn(SteamResult.Revoked);

        await SteamTestKit.Until(() => _kit.Store.SignIn is null, "the saved sign-in to be dropped");
        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
    }

    [Fact]
    public async Task SignOutDeletesTheToken()
    {
        _kit.Store.SignIn = _kit.SampleSignIn();
        await _kit.LogOnAsync();

        var signOut = _kit.Service.SignOutAsync(TestContext.Current.CancellationToken);
        await SteamTestKit.Until(() => _kit.Store.SignIn is null, "the sign-in to be deleted");
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOut.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(["delete"], _kit.Store.Calls);
        Assert.Equal(false, _kit.Service.Status.SignInSaved);
        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
        Assert.Equal(SteamSignInState.SignedOut, _kit.Service.SignInState);
    }
    // A store that cannot delete must not leave the session logged on: the user asked to sign out.
    // The failure is reported after the sign-off, and a second sign-out tries the delete again.
    [Fact]
    public async Task ASignOutWhoseDeleteFailsSignsOffAllTheSameAndThenReportsTheFailure()
    {
        var token = TestContext.Current.CancellationToken;
        _kit.Store.SignIn = _kit.SampleSignIn();
        await _kit.LogOnAsync();
        _kit.Store.DeleteFailure = new IOException("A keychain that refuses.");

        var signOut = _kit.Service.SignOutAsync(token);
        await _kit.UntilRequested(FakeConnection.LogOff, 1);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await Assert.ThrowsAsync<IOException>(() => signOut.WaitAsync(SteamTestKit.Patience, token));

        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
        Assert.NotNull(_kit.Store.SignIn);
        Assert.NotEqual(false, _kit.Service.Status.SignInSaved);
        Assert.True(_kit.Service.Status.SignOutFailed);
        _kit.Store.DeleteFailure = null;
        await _kit.Service.SignOutAsync(token).WaitAsync(SteamTestKit.Patience, token);
        Assert.Null(_kit.Store.SignIn);
        Assert.Equal((false, false), (_kit.Service.Status.SignInSaved, _kit.Service.Status.SignOutFailed));
    }

    // Another client took the session, and the player opened a new sign-in and left it. The kept one then lies unused,
    // until a pull resumes it.
    [Fact]
    public async Task ANewSignInThatIsLeftLeavesTheKeptOneForTheNextTry()
    {
        var token = TestContext.Current.CancellationToken;
        _kit.Store.SignIn = _kit.SampleSignIn();
        var resume = _kit.Service.ResumeAsync(token);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        await resume.WaitAsync(SteamTestKit.Patience, token);
        _kit.Connection.Listener.OnLoggedOff(SteamResult.LoggedInElsewhere);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        Assert.True(_kit.Service.Status.IsAtRest);

        var attempt = _kit.Service.StartQrSignIn();
        await _kit.UntilRequested(FakeConnection.Connect, 2);
        Assert.False(_kit.Service.Status.IsAtRest);
        attempt.Cancel();
        await attempt.Completion.WaitAsync(SteamTestKit.Patience, token);

        Assert.Equal((SteamSessionState.SignedOut, null), (_kit.Service.Status.State, _kit.Service.Status.Problem));
        Assert.Equal((true, false), (_kit.Service.Status.IsAtRest, _kit.Service.Status.NeedsSignIn));
        _ = _kit.Service.ResumeAsync(token);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 2);
    }

    // What went wrong belonged to the sign-in that the player gave up.
    [Fact]
    public async Task ASignOutLeavesNoProblemBehind()
    {
        var token = TestContext.Current.CancellationToken;
        _kit.Store.SignIn = _kit.SampleSignIn();
        var resume = _kit.Service.ResumeAsync(token);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.RateLimitExceeded);
        await resume.WaitAsync(SteamTestKit.Patience, token);
        Assert.NotNull(_kit.Service.Status.Problem);
        _kit.Store.DeleteFailure = new IOException("A keychain that refuses.");

        var signOut = _kit.Service.SignOutAsync(token);
        await _kit.UntilRequested(FakeConnection.Disconnect, 1);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await Assert.ThrowsAsync<IOException>(() => signOut.WaitAsync(SteamTestKit.Patience, token));

        Assert.Equal(SteamSessionState.SignedOut, _kit.Service.Status.State);
        Assert.Null(_kit.Service.Status.Problem);
    }

    // A fresh token that Steam refuses is not the saved one: the store keeps the saved sign-in,
    // which may be another account's.
    [Fact]
    public async Task AFreshTokenThatSteamRefusesLeavesTheSavedSignInAlone()
    {
        var saved = new SavedSignIn(_kit.Samples.AccountName + "-saved", new Secret(_kit.Samples.RefreshToken + "saved"));
        _kit.Store.SignIn = saved;
        _kit.Authenticator.Guard = AccountGuard.None;
        var attempt = _kit.Service.StartQrSignIn();
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await SteamTestKit.UntilStage(attempt, SignInStage.ShowingQrCode);
        _kit.Authenticator.Qr.Scan();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);
        _kit.Connection.Listener.OnLoggedOn(SteamResult.AccessDenied);

        var result = await attempt.Completion.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.Failed, result.Outcome);
        await SteamTestKit.Until(() => _kit.Store.Calls.Contains("read"), "the drop to compare the saved sign-in");
        Assert.Same(saved, _kit.Store.SignIn);
        Assert.DoesNotContain("delete", _kit.Store.Calls);
    }

    // A sign-out that lands between the logon's success and the save: the cancelled sign-in never
    // writes its token, so nothing is left for the next resume (C-0007 section 3).
    [Fact]
    public async Task ASignOutJustAfterTheLogonLeavesNoTokenBehind()
    {
        var token = TestContext.Current.CancellationToken;
        _kit.Authenticator.Guard = AccountGuard.None;
        var attempt = _kit.Service.StartPasswordSignIn(_kit.Samples.AccountName, _kit.Samples.Password, SignInConfirmation.ApproveInSteamApp);
        await _kit.UntilRequested(FakeConnection.Connect, 1);
        _kit.Connection.Listener.OnConnected();
        await _kit.UntilRequested(FakeConnection.LogOn, 1);

        // A resume holds the store, so that the sign-in's save has to wait for its turn.
        _kit.Store.ReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = _kit.Service.ResumeAsync(token);
        await SteamTestKit.Until(() => _kit.Store.Calls.Count == 1, "the resume to read the store");
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        var signOut = _kit.Service.SignOutAsync(token);
        _kit.Store.ReadGate.SetResult();
        await resume.WaitAsync(SteamTestKit.Patience, token);
        await SteamTestKit.Until(() => _kit.Service.Status.State == SteamSessionState.SigningOut, "the sign-off");
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOut.WaitAsync(SteamTestKit.Patience, token);

        Assert.Equal(SignInOutcome.Cancelled, (await attempt.Completion.WaitAsync(SteamTestKit.Patience, token)).Outcome);
        Assert.DoesNotContain("write", _kit.Store.Calls);
        Assert.Null(_kit.Store.SignIn);
        Assert.Equal(false, _kit.Service.Status.SignInSaved);
    }
}
