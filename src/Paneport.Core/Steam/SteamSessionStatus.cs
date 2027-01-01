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

    // Whether the session has given up, or ended with a problem, as after a refused logon or when another client took
    // it, so that only a new try connects again. A sign-out leaves no problem, so a kept sign-in that could not be
    // deleted stays unused.
    internal bool HasGivenUp => this is { State: SteamSessionState.Offline }
        or { State: SteamSessionState.SignedOut, SignInSaved: true, Problem: not null };

    // Whether a sign-in is kept and nothing connects with it. That is also so after the player left a new sign-in, which
    // takes the problem away, and after a sign-out that could not delete the kept one. The library knows of a sign-out,
    // and refuses what it is asked then.
    internal bool IsAtRest => this is
    {
        State: SteamSessionState.Offline or SteamSessionState.SignedOut,
        SignInSaved: true,
    };

    // Whether only the player can connect again, with a new sign-in: none is kept, or a sign-out is under way or left
    // one that it could not delete and that nothing uses. As it starts, the app has yet to look for one.
    internal bool NeedsSignIn => this is { State: not SteamSessionState.LoggedOn, SignInSaved: false }
        or { State: SteamSessionState.SigningOut, SignInSaved: true }
        or { State: SteamSessionState.SignedOut, SignInSaved: true, Problem: null };

    /// <summary>Gets the status of a session that has not started.</summary>
    public static SteamSessionStatus Initial { get; } =
        new(SteamSessionState.SignedOut, SignInSaved: null, SteamTransport.None, Problem: null);
}
