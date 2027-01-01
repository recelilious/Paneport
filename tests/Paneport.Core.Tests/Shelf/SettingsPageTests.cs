// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.Library;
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

    [Fact]
    public async Task TheGroupsStandInTheirOrderWithTheirRows()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.InputCheck = new FakeInputCheckSource();
        fixture.Fakes.SaveExporter = new FakeSaveExporter();

        var page = await OpenAsync(fixture);

        Assert.Equal("Settings", page.Header);
        Assert.Equal(
            ["account", "downloads", "programs", "input", "saves", "help", "about"],
            page.Groups.Select(group => group.Key));
        Assert.Equal(["Steam", "Sign in to Steam"], Names(page, "account"));
        Assert.Equal(["Download on Wi-Fi only"], Names(page, "downloads"));
        Assert.Equal(["Defaults"], Names(page, "programs"));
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
    [InlineData(SteamSessionState.Offline, "", "Paneport cannot reach Steam.")]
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
    public async Task TheSwitchOfTheWifiCountsAtOnceAndIsSaved()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.UsesCellularData = true;
        var page = await OpenAsync(fixture);
        var row = Row<SwitchRowViewModel>(page, "Download on Wi-Fi only");
        Assert.True(row.IsOn);
        Assert.Equal(
            (string.Empty, "On cellular data, downloads stop and keep what they have. They go on once there is Wi-Fi and "
                + "Paneport is open."),
            (Group(page, "downloads").Header, Group(page, "downloads").Footer));
        Assert.Equal([true], fixture.Library.WifiWaits);

        row.Change(false);

        Assert.False(row.IsOn);
        Assert.Equal([true, false], fixture.Library.WifiWaits);
        Assert.False(fixture.Fakes.Settings.Saved!.DownloadsOnWifiOnly);
    }

    [Fact]
    public async Task ASwitchThatCouldNotBeSavedSaysSoUntilItIs()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        var row = Row<SwitchRowViewModel>(page, "Download on Wi-Fi only");
        fixture.Fakes.Settings.SaveFailure = new IOException();

        row.Change(false);

        Assert.False(row.IsOn);
        Assert.Equal("The settings could not be saved.", Group(page, "downloads").Footer);

        fixture.Fakes.Settings.SaveFailure = null;
        row.Change(false);
        Assert.StartsWith("On cellular data", Group(page, "downloads").Footer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneRowOpensThePageOfTheDefaults()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        var group = Group(page, "programs");
        var row = Plain(page, "Defaults");
        Assert.Equal(
            (string.Empty, "All games and programs use these, from their next start. "
                + "One that is changed on its own page keeps its own."),
            (group.Header, group.Footer));
        Assert.Equal((RowKind.Page, "Picture, controls, language and compatibility"), (row.Kind, row.Detail));

        row.Command!.Execute(null);

        var opened = Assert.IsType<DefaultsPageViewModel>(fixture.Frame.SelectedPages.Top);
        fixture.Run();
        Assert.True(Row<SettingRowViewModel>(opened, "Resolution").CanChange);
    }

    [Fact]
    public async Task AFailedLoadIsThePagesOwn()
    {
        var fixture = new ShelfFixture();
        var gate = fixture.Fakes.Settings.LoadGate = new TaskCompletionSource();
        gate.SetException(new IOException());

        var page = await OpenAsync(fixture);

        Assert.NotNull(page.LoadError);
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
    public async Task TheSettingsShowATitlesExportWhileItRunsAndCanCancelIt()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.SaveExporter = new FakeSaveExporter { Holds = true };
        var page = await OpenAsync(fixture);
        var export = Plain(page, "Export saves");
        var saves = fixture.Services.Saves;

        saves.ExportCommand.Execute(TitleId.Steam(4_100_000_100));

        Assert.Equal((true, "Copying the saves."), (export.IsBusy, export.Detail));
        Assert.Equal(["Export saves", "Cancel"], Names(page, "saves"));
        Plain(page, "Cancel").Command!.Execute(null);
        await saves.ExportCommand.ExecutionTask!.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal((false, string.Empty, string.Empty), (export.IsBusy, export.Value, export.Detail));
        Assert.Equal(["Export saves"], Names(page, "saves"));
    }

    [Fact]
    public async Task TheResultOfATitlesExportIsNotTheSettings()
    {
        var fixture = new ShelfFixture();
        var exporter = new FakeSaveExporter();
        fixture.Fakes.SaveExporter = exporter;
        var page = await OpenAsync(fixture);
        var export = Plain(page, "Export saves");
        var title = TitleId.Steam(4_100_000_100);

        await fixture.Services.Saves.ExportCommand.ExecuteAsync(title);
        Assert.Equal(string.Empty, export.Detail);

        export.Command!.Execute(null);

        Assert.Equal([title, null], exporter.Asked);
        Assert.StartsWith("Exported 1 folder", export.Detail, StringComparison.Ordinal);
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
        var events = 0;
        page.PropertyChanged += (_, _) => events++;
        foreach (var row in groups.SelectMany(group => group.Rows))
        {
            row.PropertyChanged += (_, _) => events++;
        }

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { };
        fixture.Run();

        Assert.Same(groups, page.Groups);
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
        Assert.Equal("画面、操作、语言和兼容", Plain(page, "默认设定").Detail);
        Assert.Equal("版本", Group(page, "about").Rows[0].Name);
    }
}
