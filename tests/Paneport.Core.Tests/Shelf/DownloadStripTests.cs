// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The download strip (<c>docs/design/native-pages.md</c> section 3).</summary>
public sealed class DownloadStripTests
{
    private const uint Id = SteamSamples.FirstId;

    private static SteamDownload Running(long secondsLeft, long speed = 1_000_000) =>
        new(Id, "Harbor", InstallStatus.Downloading)
        {
            TotalBytes = 1_000_000_000_000,
            WrittenBytes = 1_000_000_000_000 - (secondsLeft * 1_000_000),
            BytesPerSecond = speed,
        };

    [Theory]
    [InlineData(59, "Less than a minute left")]
    [InlineData(60, "1 minute left")]
    [InlineData(61, "2 minutes left")]
    [InlineData(59 * 60, "59 minutes left")]
    [InlineData((59 * 60) + 1, "1 hour left")]
    [InlineData(60 * 60, "1 hour left")]
    [InlineData(80 * 60, "1 hour 20 minutes left")]
    [InlineData(121 * 60, "2 hours 1 minute left")]
    public async Task TheTimeLeftIsInWholeMinutesRoundedUp(long seconds, string line)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();

        fixture.Publish([], Running(seconds));

        Assert.Equal(line, fixture.Frame.Strip.Line);
    }

    [Fact]
    public async Task WithoutASpeedOrATotalThereIsNoTime()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();

        fixture.Publish([], Running(80, speed: 0));
        Assert.Equal("Downloading", fixture.Frame.Strip.Line);

        fixture.Publish([], Running(80) with { TotalBytes = null });
        Assert.Equal("Downloading", fixture.Frame.Strip.Line);

        fixture.Publish([], Running(80, speed: 0) with { IsUpdate = true });
        Assert.Equal("Updating", fixture.Frame.Strip.Line);

        fixture.Publish([], Running(80) with { IsFinishing = true });
        Assert.Equal("Checking the files", fixture.Frame.Strip.Line);
    }

    [Fact]
    public async Task AStripThatComesUpAlreadySaysWhatItShows()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var strip = fixture.Frame.Strip;
        var shown = new List<string>();
        strip.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(strip.HasDownload))
            {
                shown.Add($"{strip.HasDownload} {strip.Name} {strip.PercentText}");
            }
        };

        fixture.Publish([], SteamSamples.Download(Id, "Harbor", InstallStatus.Downloading, 0.4));

        Assert.Equal(["True Harbor 40%"], shown);
    }

    [Fact]
    public async Task TheStripShowsTheRunningDownloadThenAWaitingAPausedOrAFailedOne()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var failed = SteamSamples.Download(Id, "Failed", InstallStatus.Failed, 0.1);
        var paused = SteamSamples.Download(Id + 1, "Paused one", InstallStatus.Paused, 0.2);
        var queued = SteamSamples.Download(Id + 2, "Waiting", InstallStatus.Queued, 0.3);
        var second = SteamSamples.Download(Id + 4, "Second", InstallStatus.Queued, 0.3);
        var running = SteamSamples.Download(Id + 3, "Running", InstallStatus.Downloading, 0.4);
        var strip = fixture.Frame.Strip;

        fixture.Publish([], failed, paused, queued, second, running);
        Assert.Equal(("Running", "40%", 0.4, Id + 3), (strip.Name, strip.PercentText, strip.Progress, strip.AppId));
        Assert.Equal("Running, 40%. Opens Downloads.", strip.Label);
        Assert.Equal(("R", CoverColors.For(TitleId.Steam(Id + 3))), (strip.CoverInitial, strip.Colors));

        fixture.Publish([], failed, paused, queued, second);
        Assert.Equal(("Waiting", "Queued"), (strip.Name, strip.Line));
        fixture.Publish([], failed, paused);
        Assert.Equal(("Paused one", "Paused"), (strip.Name, strip.Line));
        fixture.Publish([], failed);
        Assert.Equal(("Failed", "Download failed"), (strip.Name, strip.Line));
        fixture.Publish([], failed with { IsUpdate = true });
        Assert.Equal("Update failed", strip.Line);
        fixture.Publish([]);
        Assert.False(strip.HasDownload);
        Assert.Equal("", strip.Name);
    }

    [Fact]
    public async Task ATapOpensDownloadsAndTheStripFollowsOnlyOnTheLibraryTab()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([], Running(80));
        var strip = fixture.Frame.Strip;
        Assert.True(strip.HasDownload);

        strip.OpenCommand.Execute(null);
        fixture.Run();
        Assert.Equal(FrameTabKind.Downloads, fixture.Frame.SelectedTab);
        fixture.Publish([], Running(120));
        Assert.Equal("2 minutes left", strip.Line);

        await fixture.SelectAsync(FrameTabKind.Library);
        Assert.Equal("2 minutes left", strip.Line);
        await fixture.SelectAsync(FrameTabKind.Settings);
        fixture.Publish([], Running(180));
        Assert.Equal("2 minutes left", strip.Line);
    }
}
