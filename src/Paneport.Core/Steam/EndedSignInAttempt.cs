// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// A sign-in attempt that failed before it started, such as one in a build without a Steam service. Its
/// progress never changes.
/// </summary>
public sealed class EndedSignInAttempt : ISignInAttempt
{
    /// <summary>Creates the failed attempt.</summary>
    /// <param name="problem">Why it failed, in plain words.</param>
    public EndedSignInAttempt(string problem)
    {
        Progress = new SignInProgress(SignInStage.Failed, Problem: problem);
        Completion = Task.FromResult(new SignInResult(SignInOutcome.Failed, TimeSpan.Zero, TimeSpan.Zero, problem));
    }

    event EventHandler? ISignInAttempt.ProgressChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    /// <inheritdoc />
    public SignInProgress Progress { get; }

    /// <inheritdoc />
    public Task<SignInResult> Completion { get; }

    /// <inheritdoc />
    public void SubmitCode(string code)
    {
    }

    /// <inheritdoc />
    public void UseCodeInstead()
    {
    }

    /// <inheritdoc />
    public void Cancel()
    {
    }
}
