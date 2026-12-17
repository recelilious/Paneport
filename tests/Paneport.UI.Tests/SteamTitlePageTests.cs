// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.8: the page of a Steam title in every install state on a phone-sized window: the texts, the
// buttons that fit the state at a touch size, the answers to a refused install, and the questions
// before a removal and a cancel.
public sealed class SteamTitlePageTests
{
    private const uint Id = SteamSamples.FirstId;

    private static SteamTitle Title => SteamSamples.Owned(Id, "Lantern Test App", size: 12_400_000_000);

    private static Task<(FakeServices Fakes, ShellHarness Harness, SteamTitleDetailsPage Page)> OpenAsync(
        SteamTitle title,
        params SteamDownload[] downloads) =>
        OpenAsync(SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight, title, downloads);

    private static async Task<(FakeServices Fakes, ShellHarness Harness, SteamTitleDetailsPage Page)> OpenAsync(
        double width,
        double height,
        SteamTitle title,
        params SteamDownload[] downloads)
    {
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State([title], downloads));
        var harness = SteamPageKit.Show(fakes, width, height);
        await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log));
        return (fakes, harness, harness.Page<SteamTitleDetailsPage>());
    }

    private static string[] ShownButtons(SteamTitleDetailsPage page) =>
        [.. page.GetVisualDescendantsOf<Button>().Where(button => button.IsEffectivelyVisible).Select(button => (string)button.Content!)];

    [AvaloniaFact]
    public async Task NotInstalledShowsTheFactsInstallAndTheLineThatTheGameCannotStartYet()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (_, harness, page) = await OpenAsync(Title);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Lantern Test App", texts);
        Assert.Contains("Steam app 4100000100", texts);
        Assert.Contains("Not installed", texts);
        Assert.Contains("12.4 GB", texts);
        Assert.Contains("Not classified yet", texts);
        Assert.Contains("This version installs Steam games. It cannot start them yet.", texts);
        Assert.Equal(["Install"], ShownButtons(page));
        Assert.True(SteamPageKit.Button(page, "Install").Bounds.Height >= 44);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATitleThatCannotBeInstalledShowsWhyAndNoButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (_, harness, page) = await OpenAsync(Title with { InstallProblem = "This game has no files for Windows that Paneport can install." });
        using var _ = harness;

        Assert.Contains("This game has no files for Windows that Paneport can install.", ShellHarness.TextsIn(page));
        Assert.Empty(ShownButtons(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task InstallAsksTheLibraryAndAMissingSpaceShowsBothNumbers()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(Title);
        using var _ = harness;
        fakes.SteamLibrary.InstallAnswer = InstallAnswer.Refused("There is not enough space.") with { SpaceNeeded = 14_547_483_648, SpaceFree = 9_100_000_000 };

        harness.Click(SteamPageKit.Button(page, "Install"));

        Assert.Equal(["install 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Contains("Needs 14.5 GB free, with room to spare for the game. Free now: 9.1 GB.", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ADownloadShowsItsProgressAndTheButtonsToPauseAndCancel()
    {
        using var warnings = AvaloniaWarnings.Record();
        var download = SteamSamples.Download(Id, Title.Name, InstallStatus.Downloading, 0.5) with { WrittenBytes = 3_200_000_000, TotalBytes = 8_100_000_000 };
        var (fakes, harness, page) = await OpenAsync(SteamSamples.WithState(Title, InstallState.Downloading(0.39)), download);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Downloading, 39%", texts);
        Assert.Contains("3.2 GB of 8.1 GB, 12.4 MB/s", texts);
        Assert.Equal(["Pause", "Cancel download"], ShownButtons(page));
        Assert.True(SteamPageKit.IsShown(page, "Progress"));

        harness.Click(SteamPageKit.Button(page, "Pause"));

        Assert.Equal(["pause 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task APausedDownloadResumesAndCancellingAsksFirst()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(
            SteamSamples.WithState(Title, InstallState.Paused(0.4)),
            SteamSamples.Download(Id, Title.Name, InstallStatus.Paused, 0.4));
        using var _ = harness;

        Assert.Contains("Paused, 40%", ShellHarness.TextsIn(page));
        Assert.Equal(["Resume", "Cancel download"], ShownButtons(page));

        harness.Click(SteamPageKit.Button(page, "CancelDownload"));

        Assert.True(SteamPageKit.IsShown(page, "CancelConfirmation"));
        Assert.Empty(fakes.SteamLibrary.Calls);

        harness.Click(SteamPageKit.Button(page, "KeepDownload"));
        Assert.False(SteamPageKit.IsShown(page, "CancelConfirmation"));

        harness.Click(SteamPageKit.Button(page, "CancelDownload"));
        harness.Click(SteamPageKit.Button(page, "ConfirmCancel"));

        Assert.Equal(["cancel 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    // C1 and P2: the finger that tapped a button taps the same place again before the question is
    // read. An update of an installed title shows Cancel download and Remove side by side.
    [AvaloniaTheory]
    [InlineData("CancelDownload", "CancelConfirmation", 0.1, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData("CancelDownload", "CancelConfirmation", 0.5, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData("CancelDownload", "CancelConfirmation", 0.9, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData("CancelDownload", "CancelConfirmation", 0.5, 1280, 800)]
    [InlineData("CancelDownload", "CancelConfirmation", 0.9, 1280, 800)]
    [InlineData("Remove", "RemovalConfirmation", 0.5, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData("Remove", "RemovalConfirmation", 0.9, 1280, 800)]
    public async Task ADoubleTapOnAnActionOnlyAsksItsOwnQuestion(string button, string question, double height, double width, double windowHeight)
    {
        foreach (var across in new[] { 0.1, 0.5, 0.9 })
        {
            await DoubleTapAsync(button, question, height, across, width, windowHeight);
        }
    }

    // A question below the buttons is scrolled into view when it opens, here on a phone in landscape,
    // where the page is longer than the screen.
    [AvaloniaTheory]
    [InlineData("CancelDownload", "CancelConfirmation")]
    [InlineData("Remove", "RemovalConfirmation")]
    public async Task AQuestionThatOpensBelowTheScreenIsScrolledIntoView(string button, string question)
    {
        var (_, harness, page) = await OpenAsync(
            SteamPageKit.PhoneHeight,
            SteamPageKit.PhoneWidth,
            SteamSamples.WithState(Title with { IsInstalled = true }, InstallState.Paused(0.4)) with { IsUpdatePending = true },
            SteamSamples.Download(Id, Title.Name, InstallStatus.Paused, 0.4) with { IsUpdate = true });
        using var _ = harness;

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, button));
        harness.Settle();

        // Inside the viewport of the page's own scroll viewer, top and bottom.
        var shown = SteamPageKit.Named<StackPanel>(page, question);
        var scroll = page.GetVisualDescendantsOf<ScrollViewer>().First();
        var top = shown.TranslatePoint(default, scroll);
        var bottom = shown.TranslatePoint(new Point(0, shown.Bounds.Height), scroll);
        Assert.True(top is not null && bottom is not null);
        Assert.InRange(top.Value.Y, 0, scroll.Viewport.Height);
        Assert.InRange(bottom.Value.Y, 0, scroll.Viewport.Height);
    }

    private static async Task DoubleTapAsync(string button, string question, double height, double across, double width, double windowHeight)
    {
        var (fakes, harness, page) = await OpenAsync(
            width,
            windowHeight,
            SteamSamples.WithState(Title with { IsInstalled = true }, InstallState.Paused(0.4)) with { IsUpdatePending = true },
            SteamSamples.Download(Id, Title.Name, InstallStatus.Paused, 0.4) with { IsUpdate = true });
        using var _ = harness;
        Assert.True(SteamPageKit.IsShown(page, "CancelDownload") && SteamPageKit.IsShown(page, "Remove"));

        harness.ClickTimes(SteamPageKit.Button(page, button), 2, height, across);

        Assert.True(SteamPageKit.IsShown(page, question));
        Assert.False(SteamPageKit.IsShown(page, question == "CancelConfirmation" ? "RemovalConfirmation" : "CancelConfirmation"));
        Assert.Empty(fakes.SteamLibrary.Calls);
    }

    [AvaloniaFact]
    public async Task AFailedDownloadShowsItsTextAndCanResume()
    {
        using var warnings = AvaloniaWarnings.Record();
        var download = SteamSamples.Download(Id, Title.Name, InstallStatus.Failed, 0.4) with { Note = "Steam's servers sent damaged data." };
        var (_, harness, page) = await OpenAsync(SteamSamples.WithState(Title, InstallState.Failed(0.4)), download);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Download failed", texts);
        Assert.Contains("Steam's servers sent damaged data.", texts);
        Assert.Equal(["Resume", "Cancel download"], ShownButtons(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task InstalledOffersRemoveAfterAQuestionThatSaysWhatStays()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(SteamSamples.Installed(Id, "Lantern Test App"));
        using var _ = harness;

        Assert.Contains("Installed", ShellHarness.TextsIn(page));
        Assert.Equal(["Remove"], ShownButtons(page));

        harness.Click(SteamPageKit.Button(page, "Remove"));

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains(texts, text => text.Contains("Saves inside the game's folder go with it.", StringComparison.Ordinal));
        Assert.Contains(texts, text => text.Contains("Saves in the Windows files stay.", StringComparison.Ordinal));
        Assert.Empty(fakes.SteamLibrary.Calls);

        harness.Click(SteamPageKit.Button(page, "ConfirmRemoval"));

        Assert.Equal(["remove 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task APendingUpdateSaysTheGameCannotStartAndOffersUpdate()
    {
        using var warnings = AvaloniaWarnings.Record();
        var title = SteamSamples.WithState(SteamSamples.Installed(Id, "Lantern Test App"), InstallState.UpdatePending) with { IsUpdatePending = true };
        var (fakes, harness, page) = await OpenAsync(title);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Update pending", texts);
        Assert.Contains("An update is needed before this game can start.", texts);
        Assert.Equal(["Update", "Remove"], ShownButtons(page));

        harness.Click(SteamPageKit.Button(page, "Update"));

        Assert.Equal(["install 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ThePageFollowsTheLibraryWhileShown()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(Title);
        using var _ = harness;

        fakes.SteamLibrary.Publish(SteamSamples.State(
            [SteamSamples.WithState(Title, InstallState.Downloading(0.1))],
            SteamSamples.Download(Id, Title.Name, InstallStatus.Downloading, 0.1)));
        harness.Flush();

        Assert.Contains("Downloading, 10%", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }
}
