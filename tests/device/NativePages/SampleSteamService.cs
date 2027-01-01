// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Steam;

namespace Paneport.DeviceTest.NativePages;

// A Steam session that stands where a picture or the walk puts it. A sample sign-in that ends well logs it on.
internal sealed class SampleSteamService(SteamSessionStatus status) : ISteamService
{
    private readonly SignedOutSteamService _none = new();
    private TaskCompletionSource? _connecting;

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

    public static SteamSessionStatus LoggedOn { get; } =
        new(SteamSessionState.LoggedOn, SignInSaved: true, SteamTransport.WebSocket, Problem: null);

    // No sign-in is kept.
    public static SteamSessionStatus SignedOut { get; } =
        new(SteamSessionState.SignedOut, SignInSaved: false, SteamTransport.None, Problem: null);

    // A sign-in is kept, and no try to connect came through.
    public static SteamSessionStatus OutOfReach { get; } =
        new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");

    // The session that a download lacks this of. One that lacks nothing of it is logged on.
    public static SteamSessionStatus Lacking(DownloadWait wait) => wait switch
    {
        DownloadWait.Connection => OutOfReach with { State = SteamSessionState.Connecting, Problem = null },
        DownloadWait.NewTry => OutOfReach,
        DownloadWait.SignIn => SignedOut,
        _ => LoggedOn,
    };

    // The sign-in that runs, or ran last.
    public SampleSignIn? SignIn { get; private set; }

    public SteamSignInState SignInState =>
        Status.State == SteamSessionState.LoggedOn ? SteamSignInState.SignedIn : SteamSignInState.SignedOut;

    public SteamSessionStatus Status { get; private set; } = status;

    public bool AllowsSignIn => true;

    public bool TryBeginPasswordInput() => true;

    // With a sign-in that is kept it connects from then on, until the walk says how that ends.
    public async Task<SignInResult> ResumeAsync(CancellationToken cancellationToken)
    {
        if (Status is { SignInSaved: true, State: not SteamSessionState.LoggedOn })
        {
            Say(Status with { State = SteamSessionState.Connecting, Problem = null });
            _connecting ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await _connecting.Task;
        }

        return await _none.ResumeAsync(cancellationToken);
    }

    public ISignInAttempt StartPasswordSignIn(string accountName, string password, SignInConfirmation confirmation) =>
        Begin(new SignInProgress(SignInStage.Connecting));

    // No address of Steam's, which a phone that scans the picture would open.
    public ISignInAttempt StartQrSignIn() =>
        Begin(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.com/paneport-sample"));

    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Say(SteamSessionStatus next)
    {
        Status = next;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        if (next.State != SteamSessionState.Connecting)
        {
            _connecting?.SetResult();
            _connecting = null;
        }
    }

    private SampleSignIn Begin(SignInProgress start) => SignIn = new SampleSignIn(start, () =>
    {
        Say(LoggedOn);
        AccountChanged?.Invoke(this, EventArgs.Empty);
    });
}
