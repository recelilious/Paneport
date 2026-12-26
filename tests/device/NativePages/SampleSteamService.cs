// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.DeviceTest.NativePages;

// A Steam session that is logged on, or signed out, and stays so. No sign-in runs.
internal sealed class SampleSteamService(bool signedIn) : ISteamService
{
    private readonly SignedOutSteamService _none = new();

    public event EventHandler? StatusChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public event EventHandler? AccountChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public event EventHandler? AllowsSignInChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public SteamSignInState SignInState => signedIn ? SteamSignInState.SignedIn : SteamSignInState.SignedOut;

    public SteamSessionStatus Status { get; } = signedIn
        ? new SteamSessionStatus(SteamSessionState.LoggedOn, true, SteamTransport.WebSocket, null)
        : new SteamSessionStatus(SteamSessionState.SignedOut, false, SteamTransport.None, null);

    public bool AllowsSignIn => true;

    public bool TryBeginPasswordInput() => true;

    public Task<SignInResult> ResumeAsync(CancellationToken cancellationToken) => _none.ResumeAsync(cancellationToken);

    public ISignInAttempt StartPasswordSignIn(string accountName, string password, SignInConfirmation confirmation) =>
        _none.StartPasswordSignIn(accountName, password, confirmation);

    public ISignInAttempt StartQrSignIn() => _none.StartQrSignIn();

    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
