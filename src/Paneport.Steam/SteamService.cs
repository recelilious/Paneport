// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.ExceptionServices;
using Paneport.Core.Logging;
using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.Steam.Logging;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using Paneport.Steam.SignIn;

namespace Paneport.Steam;

/// <summary>
/// The Steam service on SteamKit2 (C-0007 sections 2 and 3, <c>docs/design/steam-service.md</c>):
/// the session with Steam, sign-in by approval, by code and by QR code, and the saved sign-in in
/// the token store.
/// </summary>
/// <remarks>
/// One sign-in runs at a time; starting another cancels the one before. Every log line goes
/// through a filter that removes passwords, tokens, keys, codes, Steam IDs and the account name
/// (C-0004 section 4, C-0010 section 2).
/// </remarks>
public sealed class SteamService : ISteamService, IDisposable
{
    private readonly SteamSession _session;
    private readonly ISteamAuthenticator _authenticator;
    private readonly ITokenStore _store;
    private readonly TokenKeeper _tokens;
    private readonly TimeProvider _time;
    private readonly RedactingLog _log;
    private readonly Lock _lock = new();
    private SignInFlow? _current;
    private volatile bool _dockSignedOff;

    internal SteamService(
        ISteamConnection connection,
        ISteamAuthenticator authenticator,
        ITokenStore tokens,
        IDelays delays,
        ReconnectPolicy policy,
        TimeProvider time,
        RedactingLog log)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(authenticator);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(delays);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _authenticator = authenticator;
        _time = time;
        _log = log;
        _store = tokens;
        _tokens = new TokenKeeper(new ProtectingTokenStore(tokens, log), log);
        _session = new SteamSession(connection, _tokens, delays, policy, time, log);
        _session.StatusChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        _session.AccountChanged += (_, _) => TellAccountChanged();
    }

    /// <inheritdoc />
    public event EventHandler? StatusChanged;

    /// <inheritdoc />
    public event EventHandler? AccountChanged;

    /// <inheritdoc />
    public SteamSignInState SignInState =>
        Status.State == SteamSessionState.LoggedOn ? SteamSignInState.SignedIn : SteamSignInState.SignedOut;

    /// <inheritdoc />
    public SteamSessionStatus Status => _session.Status;

    internal SteamSession Session => _session;

    /// <summary>Gets whether the session is signed off for a Dock session (<see cref="SignOffKeepingSignInAsync"/>).</summary>
    internal bool IsSignedOffForDock => _dockSignedOff;

    /// <inheritdoc />
    /// <remarks>
    /// While the session is signed off for a Dock session it logs on to nothing, because a logon
    /// would take the account's session from Valve's client (LoggedInElsewhere), and answers
    /// <see cref="SignInOutcome.NothingSaved"/>: "nothing to resume now". That is the one outcome that
    /// every consumer already takes as no event (the Steam gate page records no result for it, and
    /// the library's start takes it as a start without a sign-in), where a new value or
    /// <see cref="SignInOutcome.Failed"/> would show a problem that is none. The saved sign-in is
    /// untouched and the lease's end resumes it. A sign-in that the user starts explicitly is not
    /// blocked.
    /// </remarks>
    public async Task<SignInResult> ResumeAsync(CancellationToken cancellationToken)
    {
        if (_session.IsLoggedOn)
        {
            return new SignInResult(SignInOutcome.LoggedOn, TimeSpan.Zero, TimeSpan.Zero, Problem: null);
        }

        if (_dockSignedOff)
        {
            return SignInResult.NothingSaved;
        }

        var started = _time.GetTimestamp();
        SavedSignIn? saved;
        try
        {
            saved = await _tokens.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch when (_session.Status.SignInSaved is null)
        {
            // Nothing connects with a sign-in that could not be read, so no page may go on waiting for it.
            _session.SetSignInSaved(false);
            throw;
        }

        // A sign-off for a Dock session that began while the sign-in was read stops this logon too.
        // The window between this check and the session's queue is as short as a queue post.
        if (saved is null || _dockSignedOff)
        {
            _session.SetSignInSaved(saved is not null);
            return SignInResult.NothingSaved;
        }

        // The logon is asked for first, so that the status never says that a saved sign-in lies unused.
        var logOn = _session.LogOnAsync(saved, cancellationToken);
        _session.SetSignInSaved(true);
        var result = await logOn.ConfigureAwait(false);
        var elapsed = _time.GetElapsedTime(started);
        return result == SteamResult.OK
            ? new SignInResult(SignInOutcome.LoggedOn, elapsed, TimeSpan.Zero, Problem: null)
            : new SignInResult(SignInOutcome.Failed, elapsed, TimeSpan.Zero, SteamResults.DescribeLogOnFailure(result))
            {
                EnglishProblem = UiLanguage.InEnglish(() => SteamResults.DescribeLogOnFailure(result)),
            };
    }

    /// <inheritdoc />
    public event EventHandler? AllowsSignInChanged
    {
        add => _store.AllowsSignInsChanged += value;
        remove => _store.AllowsSignInsChanged -= value;
    }

    /// <inheritdoc />
    public bool AllowsSignIn => _store.AllowsSignIns;

    /// <inheritdoc />
    public bool TryBeginPasswordInput() => _store.TryBeginSignIn();

    /// <inheritdoc />
    public ISignInAttempt StartPasswordSignIn(string accountName, string password, SignInConfirmation confirmation)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountName);
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (!_store.TryBeginSignIn())
        {
            return new EndedSignInAttempt(() => EndedSignInAttempt.HeldBack);
        }

        // The attempt registers both values with the log filter before it starts, and takes them
        // out when it drops them.
        var flow = SignInFlow.StartWithPassword(_session, _authenticator, _tokens, _time, _log, accountName, password, confirmation);
        Replace(flow);
        return flow;
    }

    /// <inheritdoc />
    public ISignInAttempt StartQrSignIn()
    {
        if (!_store.TryBeginSignIn())
        {
            return new EndedSignInAttempt(() => EndedSignInAttempt.HeldBack);
        }

        var flow = SignInFlow.StartWithQrCode(_session, _authenticator, _tokens, _time, _log);
        Replace(flow);
        return flow;
    }

    /// <inheritdoc />
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        // The replaced flow ends first: one whose logon has just succeeded saves its sign-in, or
        // gives up its save, before the delete below, which then finds whatever it wrote.
        if (Replace(null) is { } previous)
        {
            await previous.Completion.ConfigureAwait(false);
        }

        // The session is signed off whether or not the delete worked: a session that stays on
        // after the user signed out would go on with the account. The failure is reported after.
        ExceptionDispatchInfo? failure = null;
        try
        {
            await _tokens.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
            _session.SetSignInSaved(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, "SteamService", $"Deleting the saved sign-in failed with {exception.GetType().Name}.");
            _session.SetSignOutFailed();
            failure = ExceptionDispatchInfo.Capture(exception);
        }

        await _session.SignOffAsync(cancellationToken).ConfigureAwait(false);
        failure?.Throw();
    }

    /// <summary>
    /// Signs off for a Dock session (C-0007 section 4): ends a running sign-in, logs off and
    /// disconnects, and keeps the saved sign-in. Until <see cref="EndDockSignOff"/>,
    /// <see cref="ResumeAsync"/> logs on to nothing. Unlike <see cref="SignOutAsync"/> it never
    /// deletes the token.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting; the session may be signed off all the same.</param>
    /// <returns>A task that completes when the session is logged off and disconnected.</returns>
    internal async Task SignOffKeepingSignInAsync(CancellationToken cancellationToken)
    {
        _dockSignedOff = true;
        if (Replace(null) is { } previous)
        {
            await previous.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        await _session.SignOffAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the saved sign-in for the Dock host, through the one way to the token store. The caller
    /// keeps the token out of every message.
    /// </summary>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The sign-in, or null when none is saved.</returns>
    internal Task<SavedSignIn?> ReadSavedSignInAsync(CancellationToken cancellationToken) =>
        _tokens.ReadAsync(cancellationToken);

    /// <summary>Lets <see cref="ResumeAsync"/> log on again, after the Dock session ended.</summary>
    internal void EndDockSignOff() => _dockSignedOff = false;

    /// <summary>
    /// Tells the service that the app returned to the foreground. A session that should be logged
    /// on connects and logs on again, because iOS may have closed the socket of the suspended app.
    /// </summary>
    public void NotifyForegroundReturned() => _session.OnForegroundReturned();

    /// <summary>
    /// Tells the service that the phone's network came back or became another one. A session that works towards a
    /// connection and has none tries again at once, also after it had given up. It may be called from any thread.
    /// </summary>
    public void NotifyNetworkChanged() => _session.OnNetworkChanged();

    /// <summary>Cancels a running sign-in and releases the service's resources.</summary>
    public void Dispose()
    {
        Replace(null);
        _tokens.Dispose();
    }

    // Each listener is called on its own: one that throws must not keep the others, the content
    // source with its keys above all, from forgetting the last account.
    private void TellAccountChanged()
    {
        foreach (var listener in Delegate.EnumerateInvocationList(AccountChanged))
        {
            try
            {
                listener(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                _log.Write(LogLevel.Error, "SteamService", $"A listener of the account change failed with {exception.GetType().Name}.");
            }
        }
    }

    // Makes the flow the current one and cancels the one before, which it returns. The old flow ends
    // on its own and drops its password then; it is disposed once it has ended, and its Cancel is a
    // no-op from then on.
    private SignInFlow? Replace(SignInFlow? flow)
    {
        SignInFlow? previous;
        lock (_lock)
        {
            previous = _current;
            _current = flow;
        }

        if (previous is not null)
        {
            previous.Cancel();
            _ = previous.Completion.ContinueWith(
                static (_, state) => ((SignInFlow)state!).Dispose(),
                previous,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        return previous;
    }
}
