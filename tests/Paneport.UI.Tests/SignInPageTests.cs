// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Controls;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.7: the sign-in page on a phone-sized window, opened as the Library page opens it: the form,
// the wait for an approval in the Steam app, the code as the fallback, a wrong code, the QR code,
// an error, the end of the attempt, and that no password stays in the view model or the box.
public sealed class SignInPageTests
{
    private static readonly string s_password = "pw-" + Guid.NewGuid().ToString("N");

    private static (FakeServices Fakes, ShellHarness Harness, SignInPage Page, SignInViewModel Model) Open()
    {
        var fakes = SteamPageKit.Fakes();
        var harness = SteamPageKit.Show(fakes);
        harness.Click(SteamPageKit.Button(harness.Page<LibraryPage>(), "SignIn"));
        return (fakes, harness, harness.Page<SignInPage>(), Assert.IsType<SignInViewModel>(harness.Shell.CurrentPage));
    }

    private static void SignIn(ShellHarness harness, SignInPage page)
    {
        SteamPageKit.Named<TextBox>(page, "AccountName").Text = "sample-account";
        SteamPageKit.Named<TextBox>(page, "Password").Text = s_password;
        harness.Click(SteamPageKit.Button(page, "SignIn"));
    }

    private static void Show(ShellHarness harness, FakeServices fakes, SignInProgress progress)
    {
        fakes.Steam.LastAttempt!.Show(progress);
        harness.Flush();
    }

    [AvaloniaFact]
    public void TheFormAsksForTheAccountAndThePasswordAndSaysWhereThePasswordGoes()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (_, harness, page, _) = Open();
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Your password goes only to Steam. Paneport does not keep it.", texts);
        var password = SteamPageKit.Named<TextBox>(page, "Password");
        Assert.Equal('*', password.PasswordChar);
        Assert.Equal(Avalonia.Input.TextInput.TextInputContentType.Password, Avalonia.Input.TextInput.TextInputOptions.GetContentType(password));
        Assert.True(Avalonia.Input.TextInput.TextInputOptions.GetIsSensitive(password));
        Assert.Equal("Use a QR code instead", SteamPageKit.Button(page, "UseQrCode").Content);
        Assert.True(SteamPageKit.Button(page, "SignIn").Bounds.Height >= 44);
        Assert.Equal("Sign in to Steam", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void WhileSignInsAreHeldBackThePasswordBoxIsOffAndEmptyAndSaysWhy()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, model) = Open();
        using var _ = harness;
        var password = SteamPageKit.Named<TextBox>(page, "Password");
        Assert.True(password.IsEffectivelyEnabled);
        Assert.False(SteamPageKit.IsShown(page, "SignInOff"));

        // The page has not heard of the hold yet, so what is typed first is dropped, from the box too.
        fakes.Steam.AllowsSignIn = false;
        password.Text = "p";
        harness.Flush();

        Assert.Empty(model.Password);
        Assert.True(string.IsNullOrEmpty(password.Text));
        Assert.False(password.IsEffectivelyEnabled);
        Assert.True(SteamPageKit.IsShown(page, "SignInOff"));
        Assert.Contains("Steam sign-in is off while a test runs. Try again when the test has ended.", ShellHarness.TextsIn(page));

        fakes.Steam.AllowsSignIn = true;
        harness.Flush();
        Assert.True(password.IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ABlankFormAsksForBothAndStartsNothing()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;

        harness.Click(SteamPageKit.Button(page, "SignIn"));

        Assert.Contains("Enter your account name and your password.", ShellHarness.TextsIn(page));
        Assert.Empty(fakes.Steam.PasswordSignIns);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void SigningInWaitsForTheApprovalAndTheCodeIsTheFallback()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;

        SignIn(harness, page);
        Assert.Equal("sample-account", Assert.Single(fakes.Steam.PasswordSignIns).AccountName);
        Assert.Contains("Connecting to Steam", ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "Form"));
        Assert.True(SteamPageKit.IsShown(page, "Cancel"));

        Show(harness, fakes, new SignInProgress(SignInStage.WaitingForApproval));
        Assert.Contains(ShellHarness.TextsIn(page), text => text.StartsWith("Open the Steam app on this phone", StringComparison.Ordinal));
        var useCode = SteamPageKit.Button(page, "UseCodeInstead");
        Assert.Equal("Enter a code instead", useCode.Content);
        Assert.True(useCode.Bounds.Height >= 44);

        harness.Click(useCode);
        Assert.Equal(1, fakes.Steam.LastAttempt!.CodeInsteadRequests);

        Show(harness, fakes, new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Authenticator));
        Assert.Contains(ShellHarness.TextsIn(page), text => text.Contains("Steam Guard authenticator", StringComparison.Ordinal) && text.Contains("you can enter it again", StringComparison.Ordinal));
        SteamPageKit.Named<TextBox>(page, "Code").Text = "AB12C";
        harness.Click(SteamPageKit.Button(page, "SubmitCode"));
        Assert.Equal(["AB12C"], fakes.Steam.LastAttempt.Codes);
        Assert.Equal(string.Empty, SteamPageKit.Named<TextBox>(page, "Code").Text);

        Show(harness, fakes, new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Email, CodeWasWrong: true));
        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Steam did not accept that code. Enter it again.", texts);
        Assert.Contains(texts, text => text.Contains("e-mail address", StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheQrCodeIsDrawnAndSaysToUseItOnASecondDevice()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;

        harness.Click(SteamPageKit.Button(page, "UseQrCode"));
        Show(harness, fakes, new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.invalid/challenge-one"));

        Assert.Equal(1, fakes.Steam.QrSignIns);
        var code = SteamPageKit.Named<QrCodeView>(page, "QrCode");
        Assert.True(code.IsEffectivelyVisible);
        Assert.True(code.ModuleCount > 0);
        var modules = code.ModuleCount;
        Assert.Contains(ShellHarness.TextsIn(page), text => text.Contains("Use this only when you have a second device.", StringComparison.Ordinal));
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text.Contains("challenge-one", StringComparison.Ordinal));

        Show(harness, fakes, new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.invalid/a-longer-challenge-text-two", QrRevision: 1));
        Assert.True(code.ModuleCount >= modules);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AnErrorShowsInPlainWordsOnTheFormAgain()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;
        SignIn(harness, page);

        fakes.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.Failed, TimeSpan.FromSeconds(2), TimeSpan.Zero, "The password was not accepted"));
        WaitFor(harness, () => SteamPageKit.IsShown(page, "Form"));

        Assert.Contains("Steam did not sign you in. The password was not accepted.", ShellHarness.TextsIn(page));
        Assert.Equal(string.Empty, SteamPageKit.Named<TextBox>(page, "Password").Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void NoPasswordRemainsInTheViewModelOrTheBoxOnceTheAttemptHasIt()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, model) = Open();
        using var _ = harness;

        SignIn(harness, page);

        Assert.Equal(s_password, Assert.Single(fakes.Steam.PasswordSignIns).Password);
        Assert.Equal(string.Empty, model.Password);
        Assert.True(string.IsNullOrEmpty(SteamPageKit.Named<TextBox>(page, "Password").Text));
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text.Contains(s_password, StringComparison.Ordinal));
        Assert.DoesNotContain(fakes.Log.Lines, line => line.Message.Contains(s_password, StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ATypedPasswordIsDroppedWhenThePageIsLeftAndLeavingCancelsTheAttempt()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, model) = Open();
        using var _ = harness;
        SteamPageKit.Named<TextBox>(page, "Password").Text = s_password;

        harness.Click(harness.View.FindControl<Button>("BackButton")!);

        Assert.Equal(string.Empty, model.Password);
        Assert.Empty(fakes.Steam.PasswordSignIns);

        // A running attempt ends when the page is left.
        harness.Click(SteamPageKit.Button(harness.Page<LibraryPage>(), "SignIn"));
        var second = harness.Page<SignInPage>();
        SignIn(harness, second);
        var attempt = fakes.Steam.LastAttempt!;

        harness.OpenSection(ShellSection.Settings);

        Assert.True(attempt.WasCancelled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AnApprovedSignInTakesThePageAwayByItself()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;
        SignIn(harness, page);

        fakes.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.LoggedOn, TimeSpan.FromSeconds(4), TimeSpan.Zero, Problem: null));
        WaitFor(harness, () => harness.Shell.CurrentPage is LibraryViewModel);

        Assert.IsType<LibraryViewModel>(harness.Shell.CurrentPage);
        Assert.False(harness.Shell.CanGoBack);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void CancelEndsTheAttemptAndShowsTheFormAgain()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page, _) = Open();
        using var _ = harness;
        SignIn(harness, page);

        harness.Click(SteamPageKit.Button(page, "Cancel"));
        WaitFor(harness, () => SteamPageKit.IsShown(page, "Form"));

        Assert.True(fakes.Steam.LastAttempt!.WasCancelled);
        Assert.Empty(warnings.Entries);
    }

    // The attempt's end reaches the page from a pool thread, so the test runs the queue until the
    // page shows it.
    private static void WaitFor(ShellHarness harness, Func<bool> shown)
    {
        var reached = SpinWait.SpinUntil(
            () =>
            {
                harness.Flush();
                return shown();
            },
            TimeSpan.FromSeconds(10));
        Assert.True(reached, "The page never showed the end of the attempt.");
    }
}
