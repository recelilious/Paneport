// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.7: the sign-in page over a fake Steam service: the approval, the code as the fallback, the
// QR code, the end of an attempt, the password that is dropped at once, and what leaving does.
public sealed class SignInViewModelTests
{
    private static readonly string s_password = "pw-" + Guid.NewGuid().ToString("N");

    private static SignInViewModel NewPage(SteamPageFixture fixture) =>
        new(fixture.Steam, fixture.Dispatcher, fixture.Navigator, fixture.Fakes.Log);

    private static SignInViewModel Filled(SteamPageFixture fixture)
    {
        var page = NewPage(fixture);
        page.NotifyShown();
        page.AccountName = "sample-account";
        page.Password = s_password;
        return page;
    }

    [Fact]
    public void ThePageStartsOnTheFormAndSaysWhereThePasswordGoes()
    {
        var page = NewPage(new SteamPageFixture());

        Assert.Equal("Sign in to Steam", page.Header);
        Assert.True(page.IsForm);
        Assert.False(page.IsBusy);
        Assert.Equal("Your password goes only to Steam. Paneport does not keep it.", SignInViewModel.PasswordNote);
    }

    // A password that is typed and never sent is in the memory of this run all the same, so the service
    // hears of it before any sign-in starts.
    [Fact]
    public void TheFirstCharacterOfAPasswordIsNotedWithoutASignIn()
    {
        var fixture = new SteamPageFixture();
        var page = NewPage(fixture);
        page.NotifyShown();
        page.AccountName = "sample-account";
        Assert.Equal(0, fixture.Steam.PasswordInputs);

        page.Password = "p";

        Assert.Equal(1, fixture.Steam.PasswordInputs);
        Assert.Equal("p", page.Password);
        Assert.Empty(fixture.Steam.PasswordSignIns);
    }

    [Fact]
    public void WhileSignInsAreHeldBackThePasswordCannotBeTypedAndThePageSaysWhy()
    {
        var fixture = new SteamPageFixture();
        fixture.Steam.AllowsSignIn = false;
        var page = NewPage(fixture);
        page.NotifyShown();
        Assert.False(page.AllowsSignIn);
        Assert.Equal("Steam sign-in is off while a test runs. Try again when the test has ended.", page.SignInOffText);

        page.Password = "p";
        fixture.Dispatcher.RunPending();
        Assert.Empty(page.Password);

        // The page follows the end of the test while it is shown.
        fixture.Steam.AllowsSignIn = true;
        fixture.Dispatcher.RunPending();
        Assert.True(page.AllowsSignIn);
    }

    [Theory]
    [InlineData("", "secret")]
    [InlineData("   ", "secret")]
    [InlineData("sample-account", "")]
    public void AMissingNameOrPasswordAsksForBothAndStartsNothing(string name, string password)
    {
        var fixture = new SteamPageFixture();
        var page = NewPage(fixture);
        page.AccountName = name;
        page.Password = password;

        page.SignInCommand.Execute(null);

        Assert.Equal("Enter your account name and your password.", page.ErrorText);
        Assert.Empty(fixture.Steam.PasswordSignIns);
        Assert.True(page.IsForm);
    }

    [Fact]
    public void SigningInStartsTheApprovalAndDropsThePasswordAtOnce()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);

        page.SignInCommand.Execute(null);

        var started = Assert.Single(fixture.Steam.PasswordSignIns);
        Assert.Equal("sample-account", started.AccountName);
        Assert.Equal(s_password, started.Password);
        Assert.Equal(SignInConfirmation.ApproveInSteamApp, started.Confirmation);
        Assert.Equal(string.Empty, page.Password);
        Assert.False(page.IsForm);
        Assert.True(page.IsBusy);
        Assert.Equal("Connecting to Steam", page.WorkingText);
    }

    [Fact]
    public void TheStagesShowWhatTheUserCanDo()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);
        var attempt = fixture.Steam.LastAttempt!;

        attempt.Show(new SignInProgress(SignInStage.Starting));
        fixture.Dispatcher.RunPending();
        Assert.Equal("Asking Steam to sign you in", page.WorkingText);

        attempt.Show(new SignInProgress(SignInStage.WaitingForApproval));
        fixture.Dispatcher.RunPending();
        Assert.True(page.IsWaitingForApproval);
        Assert.False(page.IsWorking);

        page.UseCodeInsteadCommand.Execute(null);
        Assert.Equal(1, attempt.CodeInsteadRequests);

        attempt.Show(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Authenticator));
        fixture.Dispatcher.RunPending();
        Assert.True(page.IsWaitingForCode);
        Assert.False(page.IsWaitingForApproval);
        Assert.Contains("authenticator", page.CodeText, StringComparison.Ordinal);
        Assert.Contains("you can enter it again", page.CodeText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, page.CodeProblemText);

        attempt.Show(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Email, CodeWasWrong: true));
        fixture.Dispatcher.RunPending();
        Assert.Contains("e-mail", page.CodeText, StringComparison.Ordinal);
        Assert.Equal("Steam did not accept that code. Enter it again.", page.CodeProblemText);

        attempt.Show(new SignInProgress(SignInStage.LoggingOn));
        fixture.Dispatcher.RunPending();
        Assert.Equal("Signing you in", page.WorkingText);
        Assert.False(page.IsWaitingForCode);
    }

    [Fact]
    public void ACodeGoesToTheAttemptAndTheBoxIsEmptiedAndABlankCodeGoesNowhere()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);
        var attempt = fixture.Steam.LastAttempt!;
        attempt.Show(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Authenticator));
        fixture.Dispatcher.RunPending();

        page.Code = "  ";
        page.SubmitCodeCommand.Execute(null);
        Assert.Empty(attempt.Codes);

        page.Code = " AB12C ";
        page.SubmitCodeCommand.Execute(null);

        Assert.Equal(["AB12C"], attempt.Codes);
        Assert.Equal(string.Empty, page.Code);
    }

    [Fact]
    public void TheQrCodeShowsTheChallengeAndFollowsItsChanges()
    {
        var fixture = new SteamPageFixture();
        var page = NewPage(fixture);
        page.NotifyShown();

        page.UseQrCodeCommand.Execute(null);
        var attempt = fixture.Steam.LastAttempt!;
        Assert.Equal(1, fixture.Steam.QrSignIns);
        attempt.Show(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "challenge-one"));
        fixture.Dispatcher.RunPending();

        Assert.True(page.IsShowingQrCode);
        Assert.Equal("challenge-one", page.QrChallenge);

        attempt.Show(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "challenge-two", QrRevision: 1));
        fixture.Dispatcher.RunPending();

        Assert.Equal("challenge-two", page.QrChallenge);
        Assert.Contains("only when you have a second device", SignInViewModel.QrNoteText, StringComparison.Ordinal);
    }

    [Fact]
    public void ASignInThatWorksGoesBackByItself()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);

        fixture.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.LoggedOn, TimeSpan.FromSeconds(3), TimeSpan.Zero, Problem: null));
        WaitUntil(fixture, () => fixture.Navigator.Left.Count > 0);

        Assert.Same(page, Assert.Single(fixture.Navigator.Left));
    }

    [Fact]
    public void AFailureShowsPlainWordsAndTheFormAgainWithoutAPassword()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);

        fixture.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.Failed, TimeSpan.FromSeconds(3), TimeSpan.Zero, "The password was not accepted"));
        WaitUntil(fixture, () => page.ErrorText.Length > 0);

        Assert.Equal("Steam did not sign you in. The password was not accepted.", page.ErrorText);
        Assert.True(page.IsForm);
        Assert.Equal(string.Empty, page.Password);
        Assert.Empty(fixture.Navigator.Left);
    }

    [Fact]
    public void AFailureWithoutATextStillSaysWhatToDo()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);

        fixture.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.Failed, TimeSpan.Zero, TimeSpan.Zero, Problem: null));
        WaitUntil(fixture, () => page.ErrorText.Length > 0);

        Assert.Equal("Steam did not sign you in. Check the account name and the password, then try again.", page.ErrorText);
    }

    [Fact]
    public void CancelEndsTheAttemptAndShowsTheFormWithoutAnError()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);

        page.CancelCommand.Execute(null);
        WaitUntil(fixture, () => page.IsForm);

        Assert.True(fixture.Steam.LastAttempt!.WasCancelled);
        Assert.True(page.IsForm);
        Assert.Equal(string.Empty, page.ErrorText);
        Assert.Empty(fixture.Navigator.Left);
    }

    [Fact]
    public void LeavingThePageCancelsTheAttemptAndDropsTheTypedPassword()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);
        page.Password = s_password;
        page.Code = "ZZZ";

        page.NotifyHidden();

        Assert.True(fixture.Steam.LastAttempt!.WasCancelled);
        Assert.Equal(string.Empty, page.Password);
        Assert.Equal(string.Empty, page.Code);
        Assert.True(page.IsForm);
    }

    [Fact]
    public void LeavingTheFormWithATypedPasswordDropsIt()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);

        page.NotifyHidden();

        Assert.Equal(string.Empty, page.Password);
        Assert.Empty(fixture.Steam.PasswordSignIns);
    }

    [Fact]
    public void AnUpdateThatArrivesAfterLeavingChangesNothing()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);
        var attempt = fixture.Steam.LastAttempt!;
        page.NotifyHidden();

        attempt.Show(new SignInProgress(SignInStage.WaitingForApproval));
        fixture.Dispatcher.RunPending();

        Assert.True(page.IsForm);
        Assert.False(page.IsWaitingForApproval);
        Assert.Empty(fixture.Navigator.Left);
    }

    [Fact]
    public void NoLogLineHoldsTheAccountNameThePasswordOrTheChallenge()
    {
        var fixture = new SteamPageFixture();
        var page = Filled(fixture);
        page.SignInCommand.Execute(null);
        fixture.Steam.LastAttempt!.Show(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "challenge-text"));
        fixture.Dispatcher.RunPending();
        fixture.Steam.LastAttempt.End(new SignInResult(SignInOutcome.Failed, TimeSpan.Zero, TimeSpan.Zero, "Problem."));
        WaitUntil(fixture, () => page.ErrorText.Length > 0);

        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line =>
            line.Message.Contains("sample-account", StringComparison.Ordinal)
            || line.Message.Contains(s_password, StringComparison.Ordinal)
            || line.Message.Contains("challenge-text", StringComparison.Ordinal));
    }

    // The attempt ends on a pool thread, and the page's watcher posts the end to the dispatcher once the
    // completion ran, so the test runs the queue until the page shows the end.
    private static void WaitUntil(SteamPageFixture fixture, Func<bool> shown)
    {
        var reached = SpinWait.SpinUntil(
            () =>
            {
                fixture.Dispatcher.RunPending();
                return shown();
            },
            TimeSpan.FromSeconds(10));
        Assert.True(reached, "The page never showed the end of the attempt.");
    }
}
