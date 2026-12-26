// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Shelf.SettingsPageTests;

namespace Paneport.Core.Tests.Shelf;

/// <summary>Turning the developer mode on and off, and its page.</summary>
public sealed class DeveloperModeTests
{
    private static readonly TimeSpan s_almost = TimeSpan.FromSeconds(2.9);
    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(3);

    private static void Tap(SettingsPageViewModel page, int times = 1)
    {
        for (var tap = 0; tap < times; tap++)
        {
            Plain(page, "Version").Command!.Execute(null);
        }
    }

    private static bool HasRow(SettingsPageViewModel page) => page.Groups.Any(group => group.Key == "developer");

    private static async Task<DeveloperPageViewModel> OpenDeveloperAsync(ShelfFixture fixture)
    {
        fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        var page = await OpenAsync(fixture);
        Plain(page, "Developer mode").Command!.Execute(null);
        return Assert.IsType<DeveloperPageViewModel>(fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task TheDetailCountsTheTapsFromTheThirdOn()
    {
        var page = await OpenAsync(new ShelfFixture());
        List<string> details = [];

        for (var tap = 0; tap < 6; tap++)
        {
            Tap(page);
            details.Add(Plain(page, "Version").Detail);
        }

        Assert.Equal(
            [
                "", "", "4 more taps turn on developer mode", "3 more taps turn on developer mode",
                "2 more taps turn on developer mode", "1 more tap turns on developer mode",
            ],
            details);
        Assert.Null(page.Question);
    }

    [Fact]
    public async Task TheSeventhTapAsksAndYesTurnsTheModeOn()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);

        Tap(page, 7);

        var question = page.Question!;
        Assert.Equal(
            ("Turn on developer mode?", "Turn on", "Cancel", false),
            (question.Title, question.YesText, question.NoText, question.IsDestructive));
        Assert.Equal(string.Empty, Plain(page, "Version").Detail);
        Assert.False(HasRow(page));
        question.Yes.Execute(null);
        Assert.Null(page.Question);
        Assert.Equal("On", Plain(page, "Developer mode").Value);
        Assert.True(fixture.Fakes.Settings.Saved!.DeveloperMode);
        Assert.Same(page, fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task NoChangesNothing()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        Tap(page, 7);

        page.Question!.No.Execute(null);

        Assert.Null(page.Question);
        Assert.False(HasRow(page));
        Assert.Null(fixture.Fakes.Settings.Saved);
    }

    [Fact]
    public async Task ThreeSecondsWithoutATapStartTheCountAgain()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        Tap(page, 3);
        fixture.Advance(s_almost);
        Tap(page);
        fixture.Advance(s_almost);
        Assert.Equal("3 more taps turn on developer mode", Plain(page, "Version").Detail);

        fixture.Advance(s_pause);

        Assert.Equal(string.Empty, Plain(page, "Version").Detail);
        Tap(page, 6);
        Assert.Null(page.Question);
    }

    [Fact]
    public async Task ALateCallbackOfAnOlderTimerLeavesTheNewerTapsDetail()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        Tap(page, 3);
        fixture.Fakes.Time.Advance(s_pause);

        Tap(page);
        fixture.Run();

        Assert.Equal("3 more taps turn on developer mode", Plain(page, "Version").Detail);
    }

    [Fact]
    public async Task HidingThePageTakesAwayTheCountTheDetailAndTheQuestion()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        Tap(page, 5);
        await fixture.SelectAsync(FrameTabKind.Library);
        await fixture.SelectAsync(FrameTabKind.Settings);
        Assert.Equal(string.Empty, Plain(page, "Version").Detail);
        Tap(page, 2);
        Assert.Null(page.Question);
        Tap(page, 5);
        Assert.NotNull(page.Question);

        await fixture.SelectAsync(FrameTabKind.Library);

        Assert.Null(page.Question);
        await fixture.SelectAsync(FrameTabKind.Settings);
        Assert.Null(page.Question);
    }

    [Fact]
    public async Task WhileTheModeIsOnATapOnlySaysSo()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        var page = await OpenAsync(fixture);

        Tap(page, 8);

        Assert.Equal("Developer mode is already on", Plain(page, "Version").Detail);
        Assert.Null(page.Question);
        fixture.Advance(s_pause);
        Assert.Equal(string.Empty, Plain(page, "Version").Detail);
    }

    [Fact]
    public async Task ASaveThatFailsLeavesTheModeOnForThisRun()
    {
        var fixture = new ShelfFixture();
        var page = await OpenAsync(fixture);
        fixture.Fakes.Settings.SaveFailure = new IOException("A path.");
        Tap(page, 7);

        page.Question!.Yes.Execute(null);

        Assert.True(HasRow(page));
        var line = Assert.Single(fixture.Fakes.Log.Lines, line => line.Level == LogLevel.Warning);
        Assert.Contains("IOException", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("A path", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePageLeadsToTheDiagnosticsAndThePreparation()
    {
        var fixture = new ShelfFixture();
        var page = await OpenDeveloperAsync(fixture);
        var pages = fixture.Frame.SelectedPages;

        Assert.Equal(["mode", "state"], page.Groups.Select(group => group.Key));
        Assert.True(Row<SwitchRowViewModel>(page, "Developer mode").IsOn);
        Assert.Equal("Not ready", Plain(page, "Details of the preparation").Value);
        fixture.Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        fixture.Fakes.Host.Raise(new HostEventInfo(JitPool.StateChangedEvent, (long)JitState.Ready, 0, 0));
        fixture.Run();
        Assert.Equal("Ready", Plain(page, "Details of the preparation").Value);
        Plain(page, "Diagnostics").Command!.Execute(null);
        Assert.IsType<DiagnosticsViewModel>(pages.Top);
        pages.GoBackFrom(pages.Top);
        Plain(page, "Details of the preparation").Command!.Execute(null);
        Assert.IsType<JitSetupViewModel>(pages.Top);
    }

    [Fact]
    public async Task TheTestProgramsAreThereOnlyWithTheHeadsPage()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        INavigator? given = null;
        var frame = new FrameViewModel(
            fixture.Fakes.ToAppServices(),
            fixture.Fakes.Dispatcher,
            fixture.Fakes.Time,
            navigator =>
            {
                given = navigator;
                return new ComingSoonViewModel(() => "Tests", fixture.Fakes.Log);
            });
        await frame.ShowAsync();
        await frame.SelectAsync(FrameTabKind.Settings);
        Plain((RowsPageViewModel)frame.SelectedPages.Top, "Developer mode").Command!.Execute(null);
        var page = Assert.IsType<DeveloperPageViewModel>(frame.SelectedPages.Top);

        Plain(page, "Test programs").Command!.Execute(null);

        Assert.IsType<ComingSoonViewModel>(frame.SelectedPages.Top);
        Assert.Same(frame.SelectedPages, frame.Tabs[(int)FrameTabKind.Settings].Pages);
        Assert.NotNull(given);
    }

    // The page of a title reads the mode itself, because Settings may not have been shown yet.
    [Fact]
    public async Task ATitlesPageKnowsOfTheModeBeforeSettingsWasShown()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        await fixture.ShowAsync();
        fixture.Publish([SteamSamples.Owned(SteamSamples.FirstId, "Lantern Test App")]);

        await fixture.Row("Lantern Test App").OpenCommand.ExecuteAsync(null);

        var page = Assert.IsType<TitlePageViewModel>(fixture.Frame.SelectedPages.Top);
        Assert.Equal("App ID", page.Facts[0].Name);
        await fixture.SelectAsync(FrameTabKind.Settings);
        Plain((RowsPageViewModel)fixture.Frame.SelectedPages.Top, "Developer mode").Command!.Execute(null);
        Row<SwitchRowViewModel>((RowsPageViewModel)fixture.Frame.SelectedPages.Top, "Developer mode").Change(false);
        ((RowsPageViewModel)fixture.Frame.SelectedPages.Top).Question!.Yes.Execute(null);
        await fixture.SelectAsync(FrameTabKind.Library);
        Assert.Empty(page.Facts);
    }

    [Fact]
    public async Task TurningItOffAsksAndClosesThePage()
    {
        var fixture = new ShelfFixture();
        var page = await OpenDeveloperAsync(fixture);
        var mode = Row<SwitchRowViewModel>(page, "Developer mode");
        var events = 0;
        mode.PropertyChanged += (_, _) => events++;

        mode.Change(false);

        Assert.True(mode.IsOn);
        Assert.Equal(1, events);
        Assert.Equal(("Turn off developer mode?", "Turn off"), (page.Question!.Title, page.Question.YesText));
        page.Question.No.Execute(null);
        Assert.Null(page.Question);
        Assert.True(fixture.Fakes.Settings.Saved!.DeveloperMode);

        mode.Change(false);
        page.Question!.Yes.Execute(null);

        var settings = Assert.IsType<SettingsPageViewModel>(fixture.Frame.SelectedPages.Top);
        Assert.False(HasRow(settings));
        Assert.False(fixture.Fakes.Settings.Saved!.DeveloperMode);
    }
}
