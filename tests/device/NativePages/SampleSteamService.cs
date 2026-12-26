// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.DeviceTest.NativePages;

// A Steam session that is logged on, or signed out until a sample sign-in ends well. hasLooked says whether it knows
// already that no sign-in is saved.
internal sealed class SampleSteamService(bool signedIn, bool hasLooked) : ISteamService
{
    private readonly SignedOutSteamService _none = new();
    private bool _signedIn = signedIn;
    private bool _hasLooked = hasLooked;

    public event EventHandler? StatusChanged;

    public event EventHandler? AccountChanged;

    public event EventHandler? AllowsSignInChanged
    {
        add
        {
        }
        remove
        {
        }
    }

    // The sign-in that runs, or ran last.
    public SampleSignIn? SignIn { get; private set; }

    public SteamSignInState SignInState => _signedIn ? SteamSignInState.SignedIn : SteamSignInState.SignedOut;

    public SteamSessionStatus Status => _signedIn
        ? new SteamSessionStatus(SteamSessionState.LoggedOn, true, SteamTransport.WebSocket, null)
        : new SteamSessionStatus(SteamSessionState.SignedOut, _hasLooked ? false : null, SteamTransport.None, null);

    public bool AllowsSignIn => true;

    public bool TryBeginPasswordInput() => true;

    public Task<SignInResult> ResumeAsync(CancellationToken cancellationToken) => _none.ResumeAsync(cancellationToken);

    public ISignInAttempt StartPasswordSignIn(string accountName, string password, SignInConfirmation confirmation) =>
        Begin(new SignInProgress(SignInStage.Connecting));

    // No address of Steam's, which a phone that scans the picture would open.
    public ISignInAttempt StartQrSignIn() =>
        Begin(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.com/paneport-sample"));

    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void FindNoSignIn()
    {
        _hasLooked = true;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private SampleSignIn Begin(SignInProgress start) => SignIn = new SampleSignIn(start, () =>
    {
        _signedIn = true;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        AccountChanged?.Invoke(this, EventArgs.Empty);
    });
}
