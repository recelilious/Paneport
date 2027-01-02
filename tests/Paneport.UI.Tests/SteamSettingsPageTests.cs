// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.7 and S7.1.9: the Steam account section of Settings on a phone-sized window: signed out it
// offers the sign-in, signed in it offers the sign-out after a question that says what stays; and
// without the Steam library it offers neither.
public sealed class SteamSettingsPageTests
{
    [AvaloniaFact]
    public void SignedOutTheSectionOffersTheSignIn()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(SteamPageKit.Fakes());
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        Assert.Contains("Signed out", ShellHarness.TextsIn(page));
        var signIn = SteamPageKit.Button(page, "SignInToSteam");
        Assert.True(signIn.IsEffectivelyVisible);
        Assert.True(signIn.Bounds.Height >= 44);
        Assert.False(SteamPageKit.IsShown(page, "SignOutOfSteam"));

        harness.Click(signIn);

        Assert.IsType<SignInViewModel>(harness.Shell.CurrentPage);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void SignedInTheSectionSignsOutAfterAQuestion()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        using var harness = SteamPageKit.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        Assert.Contains("Signed in", ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "SignInToSteam"));
        Assert.False(SteamPageKit.IsShown(page, "SignOutConfirmation"));

        harness.Click(SteamPageKit.Button(page, "SignOutOfSteam"));

        Assert.True(SteamPageKit.IsShown(page, "SignOutConfirmation"));
        Assert.Contains(
            "Downloads stop. Installed games stay, but a game that needs Steam starts only while you are signed in. "
            + "You need to sign in again to install or update games.",
            ShellHarness.TextsIn(page));
        Assert.Empty(fakes.SteamLibrary.Calls);

        harness.Click(SteamPageKit.Button(page, "ConfirmSignOut"));

        Assert.Equal(["sign out"], fakes.SteamLibrary.Calls);
        Assert.False(SteamPageKit.IsShown(page, "SignOutConfirmation"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void StayingSignedInDropsTheQuestion()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        using var harness = SteamPageKit.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();
        harness.Click(SteamPageKit.Button(page, "SignOutOfSteam"));

        harness.Click(SteamPageKit.Button(page, "StaySignedIn"));

        Assert.False(SteamPageKit.IsShown(page, "SignOutConfirmation"));
        Assert.Empty(fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheSectionFollowsTheSessionWhileShown()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes();
        using var harness = SteamPageKit.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        SteamPageKit.SignIn(fakes);
        harness.Flush();

        Assert.True(SteamPageKit.IsShown(page, "SignOutOfSteam"));
        Assert.False(SteamPageKit.IsShown(page, "SignInToSteam"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void WithoutTheSteamLibraryTheSectionOffersNeitherButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show(width: SteamPageKit.PhoneWidth, height: SteamPageKit.PhoneHeight);
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        Assert.False(SteamPageKit.IsShown(page, "SignInToSteam"));
        Assert.False(SteamPageKit.IsShown(page, "SignOutOfSteam"));
        Assert.Empty(warnings.Entries);
    }
}
