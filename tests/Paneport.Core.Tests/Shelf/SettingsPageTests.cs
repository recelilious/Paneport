// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The native Settings page (<c>docs/design/native-pages.md</c> section 14).</summary>
public sealed class SettingsPageTests
{
    internal static async Task<SettingsPageViewModel> OpenAsync(ShelfFixture fixture)
    {
        await fixture.ShowAsync();
        await fixture.SelectAsync(FrameTabKind.Settings);
        return Assert.IsType<SettingsPageViewModel>(fixture.Frame.SelectedPages.Top);
    }

    internal static RowGroup Group(RowsPageViewModel page, string key) => page.Groups.Single(group => group.Key == key);

    internal static T Row<T>(RowsPageViewModel page, string name)
        where T : RowViewModel =>
        Assert.IsType<T>(page.Groups.SelectMany(group => group.Rows).Single(row => row.Name == name));

    internal static PlainRowViewModel Plain(RowsPageViewModel page, string name) => Row<PlainRowViewModel>(page, name);

    private static IEnumerable<string> Names(RowsPageViewModel page, string key) => Group(page, key).Rows.Select(row => row.Name);

    // The progress and the end of an export arrive on the test's own context, which must not be blocked.
    private static async Task UntilAsync(Func<bool> reached)
    {
        for (var waited = 0; !reached(); waited++)
        {
            Assert.True(waited < 1000, "The export did not get there.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static void Choose(SettingRowViewModel row, string text) =>
        Assert.Single(row.Menu).Single(item => item.Text == text).Command.Execute(null);

    [Fact]
    public async Task TheGroupsStandInTheirOrderWithTheirRows()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.InputCheck = new FakeInputCheckSource();
        fixture.Fakes.SaveExporter = new FakeSaveExporter();

        var page = await OpenAsync(fixture);

        Assert.Equal("Settings", page.Header);
        Assert.Equal(["account", "programs", "input", "saves", "help", "about"], page.Groups.Select(group => group.Key));
        Assert.Equal(["Steam", "Sign in to Steam"], Names(page, "account"));
        Assert.Equal(["Frame rate when hot", "Program language", "Touches on the game"], Names(page, "programs"));
        Assert.Equal(["Check controller and touch"], Names(page, "input"));
        Assert.Equal(["Export saves"], Names(page, "saves"));
        Assert.Equal(["Version", "Open-source licenses", "Paneport license", "Open the source"], Names(page, "about"));
        Assert.Equal("0.1.0 (123)", Plain(page, "Version").Value);
    }

    [Fact]
    public async Task WithoutWhatAGroupNeedsItIsNotThere()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.UseSteamLibrary = false;
        fixture.Fakes.About = AboutSources.None;

        var page = await OpenAsync(fixture);

        Assert.Equal(["programs", "saves", "help", "about"], page.Groups.Select(group => group.Key));
        Assert.Empty(Group(page, "saves").Rows);
        Assert.Contains("are not backed up", Group(page, "saves").Footer, StringComparison.Ordinal);
        Assert.DoesNotContain("Open the source", Names(page, "about"));
    }

    [Fact]
    public async Task ASignedInAccountOffersTheSignOutOnly()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();

        var page = await OpenAsync(fixture);

        Assert.Equal(["Steam", "Sign out of Steam"], Names(page, "account"));
        Assert.Equal("Signed in", Plain(page, "Steam").Value);
        Assert.Equal(RowKind.Destructive, Plain(page, "Sign out of Steam").Kind);
    }

    [Theory]
    [InlineData(SteamSessionState.Connecting, "Connecting to Steam", "")]
    [InlineData(SteamSessionState.Reconnecting, "Connecting to Steam", "")]
    [InlineData(SteamSessionState.Offline, "", "Paneport cannot reach Steam. The list may be out of date.")]
    public async Task AKeptSignInOnItsWayAsksForNoNewOne(SteamSessionState state, string value, string detail)
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = state, SignInSaved = true };
        fixture.Run();

        Assert.Equal(["Steam", "Sign out of Steam"], Names(page, "account"));
        Assert.Equal((value, detail), (Plain(page, "Steam").Value, Plain(page, "Steam").Detail));
    }

    // Steam refused the logon, or another client took the session: signing in again is a way back.
    [Fact]
    public async Task AKeptSignInWhoseSessionEndedCanSignInAgain()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { SignInSaved = true, Problem = "Made up." };
        fixture.Run();

        Assert.Equal(["Steam", "Sign in to Steam", "Sign out of Steam"], Names(page, "account"));
        Assert.Equal("Signed out", Plain(page, "Steam").Value);
    }

    [Fact]
    public async Task SigningOutAsksFirst()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        var page = await OpenAsync(fixture);
        Assert.Null(page.Question);

        Plain(page, "Sign out of Steam").Command!.Execute(null);

        var question = page.Question!;
        Assert.Equal(("Sign out of Steam?", "Sign out", "Stay signed in"), (question.Title, question.YesText, question.NoText));
        Assert.True(question.IsDestructive);
        question.No.Execute(null);
        Assert.Null(page.Question);
        Assert.DoesNotContain("sign out", fixture.Library.Calls);

        Plain(page, "Sign out of Steam").Command!.Execute(null);
        page.Question!.Yes.Execute(null);

        Assert.Null(page.Question);
        Assert.Contains("sign out", fixture.Library.Calls);
    }

    [Fact]
    public async Task WhatWentWrongWithASignOutStandsUnderTheAccount()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        var page = await OpenAsync(fixture);
        var problem = "Paneport could not delete the saved sign-in. Sign out again.";
        fixture.Library.Failure = new IOException(problem);

        Plain(page, "Sign out of Steam").Command!.Execute(null);
        page.Question!.Yes.Execute(null);

        Assert.Equal(problem, Group(page, "account").Footer);
        Assert.Contains("Sign out of Steam", Names(page, "account"));
    }

    [Fact]
    public async Task AChoiceOfAMenuIsSavedAndTicked()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        var touch = Row<SettingRowViewModel>(page, "Touches on the game");
        Assert.Equal(("Direct", true), (touch.Value, touch.CanChange));
        Assert.Equal(["Direct", "Trackpad", "Off"], Assert.Single(touch.Menu).Select(item => item.Text));
        Assert.Equal("The finger moves the pointer", touch.Menu[0][1].Detail);

        Choose(touch, "Trackpad");

        Assert.Equal(TouchMouseMode.Trackpad, fixture.Fakes.Settings.Saved!.TouchMouseMode);
        Assert.Equal("Trackpad", touch.Value);
        Assert.Equal("Trackpad", Assert.Single(touch.Menu).Single(item => item.IsChecked).Text);

        Choose(Row<SettingRowViewModel>(page, "Program language"), "Japanese (Japan)");
        Assert.Equal("ja-JP", fixture.Fakes.Settings.Saved.Locale);
    }

    [Fact]
    public async Task NothingCanBeChangedUntilTheSettingsAreRead()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var gate = fixture.Fakes.Settings.LoadGate = new TaskCompletionSource();
        var shown = fixture.Frame.SelectAsync(FrameTabKind.Settings);
        var page = Assert.IsType<SettingsPageViewModel>(fixture.Frame.SelectedPages.Top);
        var heat = Row<SettingRowViewModel>(page, "Frame rate when hot");
        Assert.Equal((string.Empty, false, 0), (heat.Value, heat.CanChange, heat.Menu.Count));

        gate.SetResult();
        await shown;

        Assert.Equal(("Balanced", true, 1), (heat.Value, heat.CanChange, heat.Menu.Count));
    }

    [Fact]
    public async Task CustomHasTwoSteppersThatGiveWayToEachOther()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        var heat = Row<SettingRowViewModel>(page, "Frame rate when hot");

        Choose(heat, "Custom");
        var cool = Row<StepperRowViewModel>(page, "When cool");
        var hot = Row<StepperRowViewModel>(page, "When hot");
        Assert.Equal((24, 120, "80 fps", "40 fps"), (cool.Minimum, cool.Maximum, cool.Value, hot.Value));
        cool.Change(30);

        Assert.Equal(("30 fps", "30 fps"), (cool.Value, hot.Value));
        Assert.Equal(new HeatPoints(30, 30), fixture.Fakes.Settings.Saved!.CustomHeatPoints);
        Choose(heat, "Balanced");
        Assert.Equal(3, Group(page, "programs").Rows.Count);
        Choose(heat, "Custom");
        Assert.Same(cool, Row<StepperRowViewModel>(page, "When cool"));
    }

    [Fact]
    public async Task AFailedSaveIsSaidUnderTheSettings()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        Assert.StartsWith("How high the frame rate", Group(page, "programs").Footer, StringComparison.Ordinal);
        fixture.Fakes.Settings.SaveFailure = new IOException();

        Choose(Row<SettingRowViewModel>(page, "Program language"), "Japanese (Japan)");

        Assert.Equal("The settings could not be saved.", Group(page, "programs").Footer);
    }

    [Fact]
    public async Task AFailedLoadIsThePagesOwn()
    {
        var fixture = new ShelfFixture();
        var gate = fixture.Fakes.Settings.LoadGate = new TaskCompletionSource();
        gate.SetException(new IOException());

        var page = await OpenAsync(fixture);

        Assert.NotNull(page.LoadError);
        Assert.False(Row<SettingRowViewModel>(page, "Program language").CanChange);
    }

    [Fact]
    public async Task ARunningExportShowsHowFarItIsAndCanBeCancelled()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.SaveExporter = new FakeSaveExporter { Holds = true, Steps = [new(2, 5)] };
        var page = await OpenAsync(fixture);
        var export = Plain(page, "Export saves");

        export.Command!.Execute(null);

        await UntilAsync(() => export.Value == "40%");
        Assert.Equal((true, "Copying the saves."), (export.IsBusy, export.Detail));
        Assert.Equal(["Export saves", "Cancel"], Names(page, "saves"));
        Plain(page, "Cancel").Command!.Execute(null);
        await UntilAsync(() => Group(page, "saves").Rows.Count == 1);
        Assert.Equal(string.Empty, export.Value);
        Assert.StartsWith("The export was cancelled.", export.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheNoticeOfTheLgplComponentsStandsUnderAbout()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        var paragraphs = Group(page, "about").Footer.Split("\n\n");
        Assert.Equal(3, paragraphs.Length);
        Assert.Equal((AboutTexts.License, AboutTexts.Lgpl), (paragraphs[0], paragraphs[1]));
        Assert.StartsWith(AboutTexts.ReleaseSource + " https://", paragraphs[2], StringComparison.Ordinal);
        fixture.Fakes.UrlOpener.Result = false;

        Plain(page, "Open the source").Command!.Execute(null);

        Assert.Equal([.. paragraphs, AboutTexts.LinkNotOpened], Group(page, "about").Footer.Split("\n\n"));
    }

    [Fact]
    public async Task AnUnchangedStateRaisesNoEventAndReplacesNoList()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        var page = await OpenAsync(fixture);
        var groups = page.Groups;
        var menu = Row<SettingRowViewModel>(page, "Program language").Menu;
        var events = 0;
        page.PropertyChanged += (_, _) => events++;
        foreach (var row in groups.SelectMany(group => group.Rows))
        {
            row.PropertyChanged += (_, _) => events++;
        }

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { };
        fixture.Run();

        Assert.Same(groups, page.Groups);
        Assert.Same(menu, Row<SettingRowViewModel>(page, "Program language").Menu);
        Assert.Equal(0, events);
    }

    [Fact]
    public async Task AHiddenPageFollowsNothingAndCatchesUpWhenShown()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        await fixture.SelectAsync(FrameTabKind.Library);

        fixture.SignedIn();
        fixture.Run();
        Assert.Equal("Signed out", Plain(page, "Steam").Value);
        await fixture.SelectAsync(FrameTabKind.Settings);

        Assert.Equal("Signed in", Plain(page, "Steam").Value);
    }

    [Fact]
    public async Task ThePagesBehindTheRowsAreOpened()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.InputCheck = new FakeInputCheckSource();
        var page = await OpenAsync(fixture);
        var pages = fixture.Frame.SelectedPages;

        Plain(page, "Open-source licenses").Command!.Execute(null);
        Assert.IsType<LicensesPageViewModel>(pages.Top);
        pages.GoToRoot();
        Plain(page, "Paneport license").Command!.Execute(null);
        Assert.IsType<LicenseTextViewModel>(pages.Top);
        pages.GoToRoot();
        Plain(page, "Check controller and touch").Command!.Execute(null);
        Assert.IsType<InputCheckViewModel>(pages.Top);
        pages.GoToRoot();
        Plain(page, "Sign in to Steam").Command!.Execute(null);
        Assert.IsType<SignInViewModel>(pages.Top);
    }

    [Fact]
    public async Task TheRowsAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();
        var fixture = new ShelfFixture();

        var page = await OpenAsync(fixture);

        Assert.Equal("账号", Group(page, "account").Header);
        Assert.Equal("版本", Group(page, "about").Rows[0].Name);
    }
}
