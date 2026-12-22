// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The Steam service as the shell sees it: the session with Steam and the ways to sign in
/// (C-0007 sections 2 and 3).
/// </summary>
/// <remarks>
/// <para>
/// Paneport.Steam implements it on SteamKit2 (<c>docs/design/steam-service.md</c>);
/// <see cref="SignedOutSteamService"/> stands in where no Steam service runs. Nothing it reports
/// holds a password, token, key, code or Steam ID; the account name is passed in once, at sign-in,
/// and never reported back.
/// </para>
/// <para>
/// Members may be called from any thread. <see cref="StatusChanged"/> is raised on whichever
/// thread changed the status, so a view model posts its update to the UI thread.
/// </para>
/// </remarks>
public interface ISteamService
{
    /// <summary>Gets whether the user is signed in to Steam.</summary>
    SteamSignInState SignInState { get; }

    /// <summary>Gets the session's state, whether a sign-in is saved, and how the connection runs.</summary>
    SteamSessionStatus Status { get; }

    /// <summary>Raised after <see cref="Status"/> changed, on the thread that changed it.</summary>
    event EventHandler? StatusChanged;

    /// <summary>
    /// Raised when another account than the last one of this run is logged on, before
    /// <see cref="StatusChanged"/> reports the logon. What the old account had, such as its
    /// content keys, must not serve the new one.
    /// </summary>
    event EventHandler? AccountChanged;

    /// <summary>Gets whether a sign-in may start; not while a test needs a process without a secret.</summary>
    bool AllowsSignIn { get; }

    /// <summary>Raised after <see cref="AllowsSignIn"/> changed, on the thread that changed it.</summary>
    event EventHandler? AllowsSignInChanged;

    /// <summary>
    /// Tells the service that a password is being typed, at its first character: from then on this run of the
    /// app may hold it in memory, whether or not it is ever sent.
    /// </summary>
    /// <returns>False when no sign-in may start; the page then drops what was typed.</returns>
    bool TryBeginPasswordInput();

    /// <summary>
    /// Logs on with the saved sign-in, when there is one and the session is not logged on yet.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting for the result.</param>
    /// <returns>The result; <see cref="SignInOutcome.NothingSaved"/> when no sign-in is saved.</returns>
    Task<SignInResult> ResumeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts signing in with an account name and a password. The service drops its reference to
    /// the password when the attempt ends; the caller drops its own at once.
    /// </summary>
    /// <param name="accountName">The Steam account name.</param>
    /// <param name="password">The password, which goes only to Valve's servers (C-0007 section 1).</param>
    /// <param name="confirmation">How the user confirms the sign-in.</param>
    /// <returns>The attempt, already running.</returns>
    ISignInAttempt StartPasswordSignIn(string accountName, string password, SignInConfirmation confirmation);

    /// <summary>Starts signing in with a QR code that the Steam mobile app on another device scans.</summary>
    /// <returns>The attempt, already running.</returns>
    ISignInAttempt StartQrSignIn();

    /// <summary>
    /// Signs out: deletes the saved sign-in, logs off and disconnects (C-0007 section 3). The
    /// session is signed off in any case, also when the saved sign-in could not be deleted.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting for the disconnection; the sign-in is deleted first.</param>
    /// <returns>A task that completes when the session is signed out.</returns>
    /// <exception cref="Exception">
    /// The token store failed to delete the saved sign-in (its own exception, so the next start
    /// logs on with it). The session is signed off all the same; signing out again tries the
    /// deletion again.
    /// </exception>
    Task SignOutAsync(CancellationToken cancellationToken);
}
