// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The session with Steam as a page shows it. It holds no secret and no personal data.
/// </summary>
/// <param name="State">Where the session stands.</param>
/// <param name="SignInSaved">
/// Whether a sign-in is saved in the token store; null until the service has looked. A store that it could not read then
/// counts as one without a sign-in.
/// </param>
/// <param name="Transport">How the connection to Steam's servers runs.</param>
/// <param name="Problem">
/// What went wrong last, in words that name no secret, such as a logon result; null when nothing did.
/// </param>
public sealed record SteamSessionStatus(
    SteamSessionState State,
    bool? SignInSaved,
    SteamTransport Transport,
    string? Problem)
{
    private readonly string? _englishProblem;

    /// <summary>
    /// Gets <see cref="Problem"/> in English, for the developer pages and the log, which stay English. It is
    /// <see cref="Problem"/> itself when no English form was given.
    /// </summary>
    public string? EnglishProblem
    {
        get => _englishProblem ?? Problem;
        init => _englishProblem = value == Problem ? null : value;
    }

    /// <summary>
    /// Gets whether the player signed out and the saved sign-in could not be deleted. It then stays unused, so that
    /// nothing signs the player in again, until the next sign-in takes its place or the next sign-out deletes it.
    /// </summary>
    public bool SignOutFailed { get; init; }

    // Whether a sign-in is kept and nothing connects with it any more, so that only a new try does: the session has given
    // up, Steam refused the logon, another client took the session, or the player opened a new sign-in and left it.
    internal bool IsAtRest => this is
    {
        State: SteamSessionState.Offline or SteamSessionState.SignedOut,
        SignInSaved: true,
        SignOutFailed: false,
    };

    // Whether only the player can connect again, with a new sign-in: none is kept, or a sign-out is under way or left
    // one that it could not delete. As it starts, the app has yet to look for one.
    internal bool NeedsSignIn => this is { State: not SteamSessionState.LoggedOn, SignInSaved: false }
        or { State: SteamSessionState.SigningOut, SignInSaved: true }
        or { State: SteamSessionState.SignedOut, SignInSaved: true, SignOutFailed: true };

    /// <summary>Gets the status of a session that has not started.</summary>
    public static SteamSessionStatus Initial { get; } =
        new(SteamSessionState.SignedOut, SignInSaved: null, SteamTransport.None, Problem: null);
}
