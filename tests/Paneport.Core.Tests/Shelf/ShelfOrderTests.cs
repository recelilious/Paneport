// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The order of the two groups and the changes in place (<c>docs/design/native-pages.md</c> section 4).</summary>
public sealed class ShelfOrderTests
{
    private const uint Id = SteamSamples.FirstId;

    [Fact]
    public async Task WhatWasUsedLastComesFirstAndTheUnusedFollowByName()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([
            SteamSamples.Installed(Id, "delta"),
            SteamSamples.Installed(Id + 1, "Charlie"),
            SteamSamples.Installed(Id + 2, "Bravo"),
            SteamSamples.Installed(Id + 3, "Alpha"),
            SteamSamples.Installed(Id + 4, "Echo"),
            SteamSamples.Installed(Id + 5, "Foxtrot"),
        ]);
        Assert.Equal(["Alpha", "Bravo", "Charlie", "delta", "Echo", "Foxtrot"], fixture.OnDevice);

        // Two at the same moment follow by name; an arrival counts as a use.
        await fixture.Store.PlayedAsync(TitleId.Steam(Id + 5));
        await fixture.Store.PlayedAsync(TitleId.Steam(Id));
        fixture.Advance(TimeSpan.FromSeconds(1));
        await fixture.Store.ArrivedAsync(TitleId.Steam(Id + 4));
        fixture.Run();

        Assert.Equal(["Echo", "delta", "Foxtrot", "Alpha", "Bravo", "Charlie"], fixture.OnDevice);
    }

    [Fact]
    public async Task DownloadsComeFirstInTheOrderOfTheQueueAndTheOthersByName()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var queued = InstallState.Queued(0);

        fixture.Publish(
            [
                SteamSamples.Owned(Id, "Zulu") with { Install = queued },
                SteamSamples.Owned(Id + 1, "Alpha"),
                SteamSamples.Owned(Id + 2, "Yankee") with { Install = InstallState.Paused(0.1) },
                SteamSamples.Owned(Id + 3, "Bravo"),
                SteamSamples.Owned(Id + 4, "Xray") with { Install = InstallState.Downloading(0.1) },
            ],
            SteamSamples.Download(Id + 4, "Xray", InstallStatus.Downloading),
            SteamSamples.Download(Id, "Zulu", InstallStatus.Queued),
            SteamSamples.Download(Id + 2, "Yankee", InstallStatus.Paused));

        Assert.Equal(["Xray", "Zulu", "Yankee", "Alpha", "Bravo"], fixture.NotDownloaded);
    }

    [Fact]
    public async Task ATitleThatFinishesItsDownloadMovesToTheTopOfTheFirstGroup()
    {
        var fixture = new ShelfFixture();
        fixture.Record();
        await fixture.ShowAsync();
        var old = SteamSamples.Installed(Id, "Alpha");
        var fresh = SteamSamples.Owned(Id + 1, "Bravo") with { Install = InstallState.Downloading(0.9) };
        fixture.Publish([old, fresh], SteamSamples.Download(Id + 1, "Bravo", InstallStatus.Downloading, 0.9));
        var row = fixture.Row("Bravo");

        fixture.Publish([old, SteamSamples.Installed(Id + 1, "Bravo")]);

        Assert.Equal(["Bravo", "Alpha"], fixture.OnDevice);
        Assert.Empty(fixture.NotDownloaded);
        Assert.Same(row, fixture.Row("Bravo"));
    }

    [Fact]
    public async Task ATitleThatIsPlayedMovesToTheTop()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Added.Add(ShelfFixture.Program("meadow", "Meadow"));
        await fixture.ShowAsync();
        Assert.Equal(["Meadow", "Orchard"], fixture.OnDevice);

        await fixture.Store.PlayedAsync(TitleId.Local("orchard"));
        fixture.Run();

        Assert.Equal(["Orchard", "Meadow"], fixture.OnDevice);
        Assert.Equal("From a file · Played today", fixture.Row("Orchard").Line);
    }

    [Fact]
    public async Task ProgressChangesOneRowAndReplacesNoGroups()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var idle = SteamSamples.Installed(Id, "Alpha");
        var waiting = SteamSamples.Owned(Id + 2, "Charlie");
        SteamTitle running(double progress) => SteamSamples.Owned(Id + 1, "Bravo") with { Install = InstallState.Downloading(progress) };
        fixture.Publish([idle, running(0.2), waiting], SteamSamples.Download(Id + 1, "Bravo", InstallStatus.Downloading, 0.2));
        var groups = fixture.Shelf.Groups;
        var changed = new List<string>();
        foreach (var row in groups.SelectMany(group => group.Rows))
        {
            row.PropertyChanged += (sender, e) => changed.Add($"{((ViewModels.Shelf.ShelfRowViewModel)sender!).Name} {e.PropertyName}");
        }

        var page = new List<string?>();
        fixture.Shelf.PropertyChanged += (_, e) => page.Add(e.PropertyName);

        fixture.Publish([idle, running(0.3), waiting], SteamSamples.Download(Id + 1, "Bravo", InstallStatus.Downloading, 0.3));

        Assert.Same(groups, fixture.Shelf.Groups);
        Assert.Empty(page);
        Assert.All(changed, text => Assert.StartsWith("Bravo ", text, StringComparison.Ordinal));
        Assert.Contains("Bravo ActionText", changed);
        Assert.Contains("Bravo Progress", changed);
    }

    [Theory]
    [InlineData("2026-11-15T00:00:00Z", "Played today")]
    [InlineData("2026-11-14T23:59:00Z", "Played yesterday")]
    [InlineData("2026-11-14T00:00:00Z", "Played yesterday")]
    [InlineData("2026-11-13T23:59:00Z", "Played on Friday")]
    [InlineData("2026-11-09T00:00:00Z", "Played on Monday")]
    [InlineData("2026-11-08T23:59:00Z", "Played on 8 November")]
    [InlineData("2026-01-01T00:00:00Z", "Played on 1 January")]
    [InlineData("2025-12-31T23:59:00Z", "Played on 31 December 2025")]
    public async Task TheLastPlayIsSaidByTheCalendar(string played, string line)
    {
        var fixture = new ShelfFixture();
        Seed(fixture, played);
        await fixture.ShowAsync();

        Assert.Equal($"From a file · {line}", fixture.Row("Orchard").Line);
    }

    // Ten hours ahead the play was early on Sunday, today; thirteen hours behind it is still Saturday, the day of the play.
    [Theory]
    [InlineData(10, "Played today")]
    [InlineData(-13, "Played today")]
    public async Task TheDaysAreThoseOfThePhonesTimeZone(int hours, string line)
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Time.Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(hours), "test", "test");
        Seed(fixture, "2026-11-14T20:00:00Z");
        await fixture.ShowAsync();

        Assert.Equal($"From a file · {line}", fixture.Row("Orchard").Line);
    }

    [Fact]
    public async Task TodayBecomesYesterdayAtMidnightWhileThePageIsShown()
    {
        var fixture = new ShelfFixture();
        Seed(fixture, "2026-11-15T11:00:00Z");
        await fixture.ShowAsync();
        var row = fixture.Row("Orchard");

        fixture.Advance(TimeSpan.FromHours(12) - TimeSpan.FromMinutes(1));
        Assert.Equal("From a file · Played today", row.Line);

        fixture.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("From a file · Played yesterday", row.Line);

        fixture.Frame.Hide();
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);
    }

    private static void Seed(ShelfFixture fixture, string played)
    {
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Files.SetContent(
            ShelfFixture.Folder + "/last-used.json",
            System.Text.Encoding.UTF8.GetBytes(
                $"{{\"version\": 1, \"titles\": {{\"local-orchard\": {{\"played\": \"{played}\"}}}}}}"));
    }
}
