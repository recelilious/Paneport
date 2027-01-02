// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.7 and S7.1.9: the Steam account section of Settings: signing in, and signing out after a
// question that says what stays, through the library; and the shell's way back from a page.
public sealed class SteamSettingsTests
{
    private static SettingsViewModel NewPage(SteamPageFixture fixture) =>
        fixture.Fakes.ToSettingsViewModel(fixture.Navigator);

    private static SteamPageFixture WithSteam()
    {
        var fixture = new SteamPageFixture();
        fixture.Fakes.UseSteamLibrary = true;
        return fixture;
    }

    [Fact]
    public void WithoutTheSteamLibraryThePageOffersNeitherButton()
    {
        var fixture = new SteamPageFixture();
        var page = NewPage(fixture);

        Assert.False(page.HasSteamLibrary);
        Assert.Equal("Signed out", page.SteamAccountText);
    }

    [Fact]
    public async Task SignedOutThePageOffersTheSignIn()
    {
        var fixture = WithSteam();
        var page = NewPage(fixture);

        Assert.True(page.HasSteamLibrary);
        Assert.False(page.IsSignedIn);

        await page.SignInToSteamCommand.ExecuteAsync(null);

        Assert.IsType<SignInViewModel>(Assert.Single(fixture.Navigator.Pushed));
    }

    [Fact]
    public async Task SignOutAsksFirstAndThenSignsOutOfTheLibrary()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        var page = NewPage(fixture);
        Assert.True(page.IsSignedIn);

        page.AskSignOutCommand.Execute(null);

        Assert.True(page.ConfirmsSignOut);
        Assert.Equal(
            "Downloads stop. Installed games stay, but a game that needs Steam starts only while you are signed in. "
            + "You need to sign in again to install or update games.",
            page.SignOutQuestion);
        Assert.Empty(fixture.Fakes.SteamLibrary.Calls);

        await page.SignOutCommand.ExecuteAsync(null);

        Assert.False(page.ConfirmsSignOut);
        Assert.Equal(["sign out"], fixture.Fakes.SteamLibrary.Calls);
    }

    [Fact]
    public async Task StayingSignedInSignsNothingOut()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        var page = NewPage(fixture);
        page.AskSignOutCommand.Execute(null);

        page.StaySignedInCommand.Execute(null);
        await page.SignOutCommand.ExecuteAsync(null);

        Assert.Empty(fixture.Fakes.SteamLibrary.Calls);
    }

    [Fact]
    public async Task AFailedSignOutSaysSoWithoutThrowing()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        fixture.Fakes.SteamLibrary.Failure = new InvalidOperationException("detail that must not show");
        var page = NewPage(fixture);
        page.AskSignOutCommand.Execute(null);

        await page.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("Signing out did not work. Try again.", page.SignOutProblem);
        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("detail that must not show", StringComparison.Ordinal));
    }

    // C10: the file system's own text can hold a path.
    [Fact]
    public async Task ASignOutThatTheFileSystemStoppedShowsNoTextOfIt()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        fixture.Fakes.SteamLibrary.Failure = new IOException("The process cannot access the file 'a path'.");
        var page = NewPage(fixture);
        page.AskSignOutCommand.Execute(null);

        await page.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("Signing out did not work. Try again.", page.SignOutProblem);
    }

    [Fact]
    public async Task ASignOutThatLeftTheSavedSignInSaysSoAndCanBeRepeated()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        fixture.Fakes.SteamLibrary.Failure = new IOException("Paneport could not delete the saved sign-in. Sign out again.");
        var page = NewPage(fixture);
        page.AskSignOutCommand.Execute(null);
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedOut;

        await page.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("Paneport could not delete the saved sign-in. Sign out again.", page.SignOutProblem);
        Assert.False(page.IsSignedIn);
        Assert.True(page.OffersSignOut);

        fixture.Fakes.SteamLibrary.Failure = null;
        page.AskSignOutCommand.Execute(null);
        await page.SignOutCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, page.SignOutProblem);
        Assert.False(page.OffersSignOut);
        Assert.Equal(["sign out", "sign out"], fixture.Fakes.SteamLibrary.Calls);
    }

    [Fact]
    public void ASavedSignInCanBeSignedOutWithoutAConnection()
    {
        var fixture = WithSteam();
        fixture.Fakes.Steam.Status = SteamSessionStatus.Initial with { State = SteamSessionState.Offline, SignInSaved = true };
        var page = NewPage(fixture);

        Assert.False(page.IsSignedIn);
        Assert.True(page.OffersSignOut);
    }

    [Fact]
    public void TheAccountTextFollowsTheServiceOnlyWhileShown()
    {
        var fixture = WithSteam();
        var page = NewPage(fixture);

        // The text is read from the service each time, so only the event tells that the page follows.
        var told = 0;
        page.PropertyChanged += (_, change) => told += change.PropertyName == nameof(page.SteamAccountText) ? 1 : 0;
        page.NotifyShown();
        Assert.Equal("Signed out", page.SteamAccountText);
        told = 0;

        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        fixture.Fakes.Steam.Status = SteamSessionStatus.Initial with { State = SteamSessionState.LoggedOn };
        fixture.Fakes.Dispatcher.RunPending();
        Assert.Equal("Signed in", page.SteamAccountText);
        Assert.True(page.IsSignedIn);
        Assert.True(told > 0);

        page.NotifyHidden();
        told = 0;
        fixture.Fakes.Steam.SignInState = SteamSignInState.SignedOut;
        fixture.Fakes.Steam.Status = SteamSessionStatus.Initial;
        fixture.Fakes.Dispatcher.RunPending();
        Assert.Equal(0, told);
    }

    [Fact]
    public async Task ThePageThatAskedToBeLeftIsLeftOnlyWhenItIsTheOneShown()
    {
        var fixture = new SteamPageFixture();
        var shell = new ShellViewModel(fixture.Fakes.ToAppServices());
        var library = shell.CurrentPage;
        var pushed = new SignInViewModel(fixture.Steam, fixture.Dispatcher, shell, fixture.Fakes.Log);
        await shell.PushAsync(pushed, CancellationToken.None);

        shell.GoBackFrom(library);
        Assert.Same(pushed, shell.CurrentPage);

        shell.GoBackFrom(pushed);
        Assert.Same(library, shell.CurrentPage);
        Assert.False(shell.CanGoBack);

        shell.GoBackFrom(pushed);
        Assert.Same(library, shell.CurrentPage);
    }

    [Fact]
    public void TheShellGivesTheSteamLibraryToTheLibraryPage()
    {
        var fixture = WithSteam();
        var shell = new ShellViewModel(fixture.Fakes.ToAppServices());

        Assert.True(Assert.IsType<LibraryViewModel>(shell.CurrentPage).HasSteam);
    }
}
