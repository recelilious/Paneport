// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.8: the Downloads page on a phone-sized window: each download with the text and the buttons of
// its state, the hold reason and the background warning at the top, the empty text, and the buttons
// that reach the library.
public sealed class DownloadsPageTests
{
    private const uint Id = SteamSamples.FirstId;

    private static async Task<(FakeServices Fakes, ShellHarness Harness, DownloadsPage Page)> OpenAsync(
        SteamLibraryState state,
        double width = SteamPageKit.PhoneWidth,
        double height = SteamPageKit.PhoneHeight)
    {
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(state);
        var harness = SteamPageKit.Show(fakes, width, height);
        await SteamPageKit.PushAsync(harness, new DownloadsViewModel(fakes.ToSteamLibraryServices()!, harness.Shell, fakes.Log));
        return (fakes, harness, harness.Page<DownloadsPage>());
    }

    private static Button RowButton(DownloadsPage page, int row, string content) =>
        SteamPageKit.Named<ItemsControl>(page, "DownloadList").GetVisualDescendantsOf<Button>()
            .Where(button => Equals(button.Content, content) && button.IsEffectivelyVisible)
            .ElementAt(row);

    [AvaloniaFact]
    public async Task NoDownloadsShowTheEmptyText()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (_, harness, page) = await OpenAsync(SteamSamples.State([]));
        using var _ = harness;

        Assert.Equal("Downloads", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Contains("No downloads. Open a game of your library and choose Install.", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task EveryStateShowsItsTextAndItsButtonsAtATouchSize()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (_, harness, page) = await OpenAsync(SteamSamples.State(
            [],
            SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.4) with { IsUpdate = true, WrittenBytes = 3_200_000_000 },
            SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Queued, 0),
            SteamSamples.Download(Id + 2, "Quill Test App", InstallStatus.Queued, 0),
            SteamSamples.Download(Id + 3, "Orchard Test App", InstallStatus.Paused, 0.25),
            SteamSamples.Download(Id + 4, "Beacon Test App", InstallStatus.Failed, 0.1) with { Note = "Steam's servers sent damaged data." },
            SteamSamples.Download(Id + 5, "Mango Test App", InstallStatus.Downloading, 1) with { IsFinishing = true }));
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Update", texts);
        Assert.Contains("3.2 GB of 8.1 GB, 12.4 MB/s", texts);
        Assert.Contains("Waiting in the queue", texts);
        Assert.Contains("Paused", texts);
        Assert.Contains("Failed", texts);
        Assert.Contains("Steam's servers sent damaged data.", texts);
        Assert.Contains("Checking the files", texts);
        Assert.Single(page.GetVisualDescendantsOf<Button>(), button => Equals(button.Content, "Download next") && button.IsEffectivelyVisible);
        Assert.All(
            page.GetVisualDescendantsOf<Button>().Where(button => button.Classes.Contains("touch") && button.IsEffectivelyVisible),
            button => Assert.True(button.Bounds.Height >= 44, $"{button.Content} is {button.Bounds.Height} high."));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheButtonsReachTheLibrary()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(SteamSamples.State(
            [],
            SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.4),
            SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Queued, 0),
            SteamSamples.Download(Id + 2, "Quill Test App", InstallStatus.Queued, 0),
            SteamSamples.Download(Id + 3, "Orchard Test App", InstallStatus.Paused, 0.25)));
        using var _ = harness;

        harness.Click(RowButton(page, 0, "Pause"));
        harness.Click(RowButton(page, 0, "Download next"));
        SteamPageKit.Tap(harness, RowButton(page, 0, "Resume"));

        Assert.Equal(["pause 4100000100", "front 4100000102", "resume 4100000103"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    // C1 and P1: on a phone the question wraps, and in a wide window it fits on one line.
    [AvaloniaTheory]
    [InlineData(0.1, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData(0.5, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData(0.9, SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData(0.1, 1280, 800)]
    [InlineData(0.5, 1280, 800)]
    [InlineData(0.9, 1280, 800)]
    [InlineData(0.9, SteamPageKit.PhoneHeight, SteamPageKit.PhoneWidth)]
    public async Task ADoubleTapOnCancelOnlyAsks(double height, double windowWidth, double windowHeight)
    {
        foreach (var status in new[] { InstallStatus.Paused, InstallStatus.Downloading, InstallStatus.Queued })
        {
            var (fakes, harness, page) = await OpenAsync(
                SteamSamples.State([], SteamSamples.Download(Id, "Lantern Test App", status, 0.4)), windowWidth, windowHeight);
            using var _ = harness;

            harness.ClickTimes(RowButton(page, 0, "Cancel"), 2, height);

            Assert.Contains(ShellHarness.TextsIn(page), text => text.StartsWith("Cancel this download?", StringComparison.Ordinal));
            Assert.Empty(fakes.SteamLibrary.Calls);
        }
    }

    [AvaloniaFact]
    public async Task CancelAsksFirstAndThenDeletes()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(SteamSamples.State([], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)));
        using var _ = harness;

        harness.Click(RowButton(page, 0, "Cancel"));

        Assert.Contains(ShellHarness.TextsIn(page), text => text.StartsWith("Cancel this download?", StringComparison.Ordinal));
        Assert.Empty(fakes.SteamLibrary.Calls);

        harness.Click(RowButton(page, 0, "Keep it"));
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text.StartsWith("Cancel this download?", StringComparison.Ordinal));

        harness.Click(RowButton(page, 0, "Cancel"));
        harness.Click(RowButton(page, 0, "Cancel download"));

        Assert.Equal(["cancel 4100000100"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheHoldReasonAndTheBackgroundWarningShowAtTheTop()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (fakes, harness, page) = await OpenAsync(SteamSamples.State([], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)) with
        {
            HoldReason = "A game is running.",
            RunsInBackground = false,
        });
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Equal("A game is running.", texts[0]);
        Assert.Equal("Downloads stop when you leave Paneport. iOS did not allow them in the background.", texts[1]);

        fakes.SteamLibrary.Publish(SteamSamples.State([], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)) with { RunsInBackground = true });
        harness.Flush();

        Assert.DoesNotContain("A game is running.", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TappingTheNameOpensTheTitle()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        var title = SteamSamples.WithState(SteamSamples.Owned(Id, "Lantern Test App"), InstallState.Downloading(0.4));
        fakes.SteamLibrary.Publish(SteamSamples.State([title], SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.4)));
        using var harness = SteamPageKit.Show(fakes);
        await SteamPageKit.PushAsync(harness, new DownloadsViewModel(fakes.ToSteamLibraryServices()!, harness.Shell, fakes.Log));
        var page = harness.Page<DownloadsPage>();

        harness.Click(page.GetVisualDescendantsOf<Button>().Single(button => button.Classes.Contains("plain")));

        Assert.IsType<SteamTitleDetailsViewModel>(harness.Shell.CurrentPage);
        Assert.NotNull(harness.Page<SteamTitleDetailsPage>());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheDownloadsPageFitsALandscapeWindowToo()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State([], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.4)));
        using var harness = SteamPageKit.Show(fakes, SteamPageKit.PhoneHeight, SteamPageKit.PhoneWidth);
        await SteamPageKit.PushAsync(harness, new DownloadsViewModel(fakes.ToSteamLibraryServices()!, harness.Shell, fakes.Log));

        Assert.Contains("Lantern Test App", ShellHarness.TextsIn(harness.Page<DownloadsPage>()));
        Assert.Empty(warnings.Entries);
    }
}
