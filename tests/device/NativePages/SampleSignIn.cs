// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.DeviceTest.NativePages;

// A sign-in that goes where a picture or the walk sends it. It asks nobody and keeps nothing.
internal sealed class SampleSignIn(SignInProgress start, Action signedIn) : ISignInAttempt
{
    private readonly TaskCompletionSource<SignInResult> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public event EventHandler? ProgressChanged;

    public SignInProgress Progress { get; private set; } = start;

    public Task<SignInResult> Completion => _end.Task;

    public string? Code { get; private set; }

    public void SubmitCode(string code) => Code = code;

    public void UseCodeInstead() => Go(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Authenticator));

    public void Cancel() => End(SignInOutcome.Cancelled);

    public void Go(SignInProgress progress)
    {
        Progress = progress;
        ProgressChanged?.Invoke(this, EventArgs.Empty);
    }

    public void End(SignInOutcome outcome, string? problem = null)
    {
        if (outcome == SignInOutcome.LoggedOn)
        {
            signedIn();
        }

        _end.TrySetResult(new SignInResult(outcome, TimeSpan.Zero, TimeSpan.Zero, problem));
    }
}
