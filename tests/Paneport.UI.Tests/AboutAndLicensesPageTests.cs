// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.About;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S9.0.2 and S9.0.1 on a phone-sized window: the About section of Settings with a fake version
// source, and the open-source licenses screen with a fake notices source built from a sample index.
public sealed class AboutAndLicensesPageTests
{
    [AvaloniaFact]
    public void TheAboutSectionShowsTheVersionTheSourceAndTheEntryToTheLicenses()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        using var harness = SteamPageKit.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Version 0.1.0 (123)", texts);
        Assert.Contains("https://github.com/recelilious/Paneport/releases/tag/v0.1.0", texts);
        Assert.Contains(texts, static text => text.Contains("GNU Lesser General Public License", StringComparison.Ordinal) && text.Contains("Wine, DXMT and SteamKit2", StringComparison.Ordinal));
        Assert.Contains("LGPL components", texts);
        Assert.Contains("Their source, with the source of this version of Paneport, is on this release's page:", texts);
        Assert.Contains(texts, static text => text.Contains("MIT license", StringComparison.Ordinal));
        var licenses = SteamPageKit.Button(page, "OpenLicenses");
        Assert.True(licenses.Bounds.Height >= 44);

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "OpenSource"));
        Assert.Equal(["https://github.com/recelilious/Paneport/releases/tag/v0.1.0"], fakes.UrlOpener.Opened);
        Assert.False(SteamPageKit.IsShown(page, "OpenProblem"));

        SteamPageKit.Tap(harness, licenses);
        Assert.IsType<LicensesViewModel>(harness.Shell.CurrentPage);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ALinkThatCannotBeOpenedSaysSoAndWithoutAnOpenerThereIsNoButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        fakes.UrlOpener.Result = false;
        using (var harness = SteamPageKit.Show(fakes))
        {
            harness.OpenSection(ShellSection.Settings);
            var page = harness.Page<SettingsPage>();
            SteamPageKit.Tap(harness, SteamPageKit.Button(page, "OpenSource"));
            Assert.True(SteamPageKit.IsShown(page, "OpenProblem"));
        }

        var desktop = new FakeServices { About = new AboutSources(new AppVersion("Desktop build", string.Empty), null, null) };
        using (var harness = SteamPageKit.Show(desktop))
        {
            harness.OpenSection(ShellSection.Settings);
            var page = harness.Page<SettingsPage>();
            Assert.Contains("Version Desktop build", ShellHarness.TextsIn(page));
            Assert.Contains("The source of the components named above is not offered with this build. Paneport's own source is here:", ShellHarness.TextsIn(page));
            Assert.Contains("https://github.com/recelilious/Paneport", ShellHarness.TextsIn(page));
            Assert.False(SteamPageKit.IsShown(page, "OpenSource"));
        }

        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheScreenListsEveryComponentInOrderAndOpensEachFullText()
    {
        using var warnings = AvaloniaWarnings.Record();
        var notices = FakeNoticeSource.Sample();
        using var harness = SteamPageKit.Show(new FakeServices());
        await SteamPageKit.PushAsync(harness, new LicensesViewModel(notices, harness.Shell, harness.Fakes.Log));
        var page = harness.Page<LicensesPage>();

        Assert.Equal(["Alder Sample", "Birch Sample", "Cedar Sample"], Rows(page).Select(static row => AutomationName(row)));
        Assert.False(SteamPageKit.IsShown(page, "Message"));
        Assert.False(SteamPageKit.IsShown(page, "Placeholder"));

        string[][] expected =
        [
            ["Alder Sample\nMIT", "Permission is hereby granted to test.\nSecond line."],
            ["Birch Sample\nLGPL-2.1-only", "The Birch text."],
            ["Cedar Sample\nBSD-3-Clause", "The Cedar text."],
        ];
        for (var i = 0; i < expected.Length; i++)
        {
            SteamPageKit.Tap(harness, Rows(harness.Page<LicensesPage>()).ElementAt(i));
            harness.Settle();
            var text = Assert.IsType<LicenseTextViewModel>(harness.Shell.CurrentPage);
            var view = harness.Page<LicenseTextPage>();
            Assert.Equal(expected[i], view.GetVisualDescendantsOf<SelectableTextBlock>().Select(static block => block.Text));
            Assert.Equal(i == 2, SteamPageKit.IsShown(view, "Credit"));
            Assert.Contains(text.Component.License, ShellHarness.TextsIn(view));
            harness.Shell.GoBackCommand.Execute(null);
            harness.Settle();
        }

        Assert.Equal(
            ["index.json", "texts/01-alder-sample.txt", "texts/02-birch-sample.txt", "texts/03-cedar-sample.txt"],
            notices.Reads);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ADevelopmentBuildPointsToItsRun()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        fakes.About = fakes.About with { Version = new AppVersion("0.1.0", "439", "0123456789abcdef0123456789abcdef01234567", RunUrl: "https://github.com/recelilious/Paneport/actions/runs/42") };
        using var harness = SteamPageKit.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var texts = ShellHarness.TextsIn(harness.Page<SettingsPage>());

        Assert.Contains(
            "This is a development build. The source archives of SteamKit2 and LLVM are among the artifacts of the CI run that built it, at the link below. "
            + "The source of Wine, DXMT and Paneport is in the repository at commit 0123456789ab, with the forks as its submodules.",
            texts);
        Assert.Contains("https://github.com/recelilious/Paneport/actions/runs/42", texts);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void PaneportsLicenseOpensItsText()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(new FakeServices());
        harness.OpenSection(ShellSection.Settings);

        SteamPageKit.Tap(harness, SteamPageKit.Button(harness.Page<SettingsPage>(), "OpenOwnLicense"));
        harness.Settle();

        var page = Assert.IsType<LicenseTextViewModel>(harness.Shell.CurrentPage);
        Assert.Equal("Paneport", page.Header);
        var blocks = harness.Page<LicenseTextPage>().GetVisualDescendantsOf<SelectableTextBlock>().Select(static block => block.Text).ToList();
        Assert.Equal("MIT License", blocks[0]);
        Assert.Contains("Copyright (c) 2026 recelilious and the Paneport contributors", blocks);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATapOnTheRightOfACardOpensItsText()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(new FakeServices());
        await SteamPageKit.PushAsync(harness, new LicensesViewModel(FakeNoticeSource.Sample(), harness.Shell, harness.Fakes.Log));
        // The row's container spans the list's width, whatever the button inside it does.
        var list = SteamPageKit.Named<ItemsControl>(harness.Page<LicensesPage>(), "ComponentList");
        var row = (Control)list.ContainerFromIndex(1)!;
        Assert.True(row.Bounds.Width >= list.Bounds.Width - 1);

        harness.ClickTimes(row, 1, height: 0.9, width: 0.95);
        harness.Settle();

        Assert.Equal("Birch Sample", Assert.IsType<LicenseTextViewModel>(harness.Shell.CurrentPage).Header);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaTheory]
    [InlineData("""{"format":1,"components":[]}""", nameof(LicensesViewModel.MalformedText))]
    [InlineData(null, nameof(LicensesViewModel.MissingText))]
    [InlineData("{ not json", nameof(LicensesViewModel.MalformedText))]
    [InlineData("""{"format":2,"components":[]}""", nameof(LicensesViewModel.MalformedText))]
    public async Task AMissingOrMalformedIndexShowsAMessageInsteadOfTheList(string? index, string message)
    {
        message = EnglishTexts.Text(typeof(LicensesViewModel), message);
        using var warnings = AvaloniaWarnings.Record();
        var notices = FakeNoticeSource.Sample();
        if (index is null)
        {
            notices.Remove(NoticeIndex.Path);
        }
        else
        {
            notices[NoticeIndex.Path] = index;
        }

        using var harness = SteamPageKit.Show(new FakeServices());
        await SteamPageKit.PushAsync(harness, new LicensesViewModel(notices, harness.Shell, harness.Fakes.Log));
        var page = harness.Page<LicensesPage>();

        Assert.Empty(Rows(page));
        Assert.True(SteamPageKit.IsShown(page, "Message"));
        Assert.Contains(message, ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "Introduction"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task WithoutNoticesTheScreenShowsThePlaceholder()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(new FakeServices());
        await SteamPageKit.PushAsync(harness, new LicensesViewModel(null, harness.Shell, harness.Fakes.Log));
        var page = harness.Page<LicensesPage>();

        Assert.Empty(Rows(page));
        Assert.True(SteamPageKit.IsShown(page, "Placeholder"));
        Assert.False(SteamPageKit.IsShown(page, "Message"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AMissingTextShowsAMessageOnItsPage()
    {
        using var warnings = AvaloniaWarnings.Record();
        var notices = FakeNoticeSource.Sample();
        notices.Remove("texts/02-birch-sample.txt");
        using var harness = SteamPageKit.Show(new FakeServices());
        await SteamPageKit.PushAsync(harness, new LicensesViewModel(notices, harness.Shell, harness.Fakes.Log));

        SteamPageKit.Tap(harness, Rows(harness.Page<LicensesPage>()).ElementAt(1));
        harness.Settle();
        var view = harness.Page<LicenseTextPage>();

        Assert.True(SteamPageKit.IsShown(view, "Message"));
        Assert.Contains(LicenseTextViewModel.MissingText, ShellHarness.TextsIn(view));
        Assert.Empty(view.GetVisualDescendantsOf<SelectableTextBlock>());
        Assert.Empty(warnings.Entries);
    }

    private static IEnumerable<Button> Rows(LicensesPage page) =>
        SteamPageKit.Named<ItemsControl>(page, "ComponentList").GetVisualDescendantsOf<Button>();

    private static string? AutomationName(Button button) => Avalonia.Automation.AutomationProperties.GetName(button);
}
