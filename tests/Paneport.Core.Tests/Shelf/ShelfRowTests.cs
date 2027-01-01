// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The rows of the shelf: the table of <c>docs/design/native-pages.md</c> section 4.</summary>
public sealed class ShelfRowTests
{
    private const uint Id = SteamSamples.FirstId;
    private const string Name = "Harbor Lights";

    private static SteamTitle Absent => SteamSamples.Owned(Id, Name, size: 5_000_000_000);

    private static SteamTitle Present => SteamSamples.Installed(Id, Name);

    public static TheoryData<bool, InstallStatus, double, string, ShelfAction, string> Downloads => new()
    {
        { false, InstallStatus.Downloading, 0.4, "Downloading", ShelfAction.ShowDownload, "40%" },
        { false, InstallStatus.Queued, 0.4, "Queued", ShelfAction.ShowDownload, "40%" },
        { false, InstallStatus.Queued, 0, "Queued", ShelfAction.None, "" },
        { false, InstallStatus.Paused, 0.4, "Paused, 40%", ShelfAction.Resume, "Resume" },
        { false, InstallStatus.Failed, 0.4, "Download failed", ShelfAction.Retry, "Try again" },
        { true, InstallStatus.Downloading, 0.4, "Updating", ShelfAction.ShowDownload, "40%" },
        { true, InstallStatus.Queued, 0.4, "Queued", ShelfAction.ShowDownload, "40%" },
        { true, InstallStatus.Queued, 0, "Queued", ShelfAction.None, "" },
        { true, InstallStatus.Paused, 0.4, "Paused, 40%", ShelfAction.Resume, "Resume" },
        { true, InstallStatus.Failed, 0.4, "Update failed", ShelfAction.Retry, "Try again" },
    };

    [Theory]
    [MemberData(nameof(Downloads))]
    public async Task ADownloadSaysWhereItStandsAndStaysInTheGroupOfItsFiles(
        bool installed, InstallStatus status, double progress, string line, ShelfAction action, string button)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var state = status switch
        {
            InstallStatus.Downloading => InstallState.Downloading(progress),
            InstallStatus.Queued => InstallState.Queued(progress),
            InstallStatus.Paused => InstallState.Paused(progress),
            _ => InstallState.Failed(progress),
        };
        var title = installed ? Present with { IsUpdatePending = true, Install = state } : Absent with { Install = state };

        fixture.Publish([title], SteamSamples.Download(Id, Name, status, progress));

        var row = fixture.Row(Name);
        Assert.Equal((line, action, button), (row.Line, row.Action, row.ActionText));
        Assert.Equal(progress, row.Progress);
        Assert.Equal([Name], installed ? fixture.OnDevice : fixture.NotDownloaded);
    }

    // The same as among the downloads, but for the percentage, which leads there.
    [Theory]
    [InlineData(InstallStatus.Queued, 0, DownloadWait.Connection, "Connecting to Steam", ShelfAction.None, "")]
    [InlineData(InstallStatus.Queued, 0.4, DownloadWait.Connection, "Connecting to Steam", ShelfAction.ShowDownload, "40%")]
    [InlineData(InstallStatus.Downloading, 0.4, DownloadWait.Connection, "Connecting to Steam", ShelfAction.ShowDownload, "40%")]
    [InlineData(InstallStatus.Queued, 0, DownloadWait.NewTry, "Not connected to Steam", ShelfAction.Retry, "Try again")]
    [InlineData(InstallStatus.Downloading, 0.4, DownloadWait.NewTry, "Not connected to Steam", ShelfAction.Retry, "Try again")]
    [InlineData(InstallStatus.Queued, 0, DownloadWait.SignIn, "Sign in to Steam again", ShelfAction.SignIn, "Sign in")]
    [InlineData(InstallStatus.Downloading, 0.4, DownloadWait.SignIn, "Sign in to Steam again", ShelfAction.SignIn, "Sign in")]
    [InlineData(InstallStatus.Queued, 0, DownloadWait.Wifi, "Waiting for Wi-Fi", ShelfAction.None, "")]
    [InlineData(InstallStatus.Queued, 0.4, DownloadWait.Wifi, "Waiting for Wi-Fi", ShelfAction.ShowDownload, "40%")]
    public async Task ADownloadThatWaitsSaysWhatItLacks(
        InstallStatus status, double progress, DownloadWait wait, string line, ShelfAction action, string button)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var title = Absent with
        {
            Install = status == InstallStatus.Queued ? InstallState.Queued(progress) : InstallState.Downloading(progress),
        };
        var download = SteamSamples.Download(Id, Name, status, progress);
        fixture.Publish([title], download);
        var row = fixture.Row(Name);

        // The title is the same one, as after a change that is not its own.
        fixture.Publish([title], SteamSamples.Waiting(download, wait));
        Assert.Equal((line, action, button), (row.Line, row.Action, row.ActionText));
        Assert.Equal(line, fixture.Frame.Strip.Line);
        Assert.Equal(action != ShelfAction.None, row.ActionLabel.Contains(Name, StringComparison.Ordinal));

        fixture.Publish([title], download);
        Assert.Equal(
            status == InstallStatus.Queued ? ("Queued", "Queued") : ("Downloading", "7 minutes left"),
            (row.Line, fixture.Frame.Strip.Line));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FilesThatAreBeingCheckedHaveNoButton(bool update)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var title = (update ? Present : Absent) with { Install = InstallState.Downloading(1) };

        fixture.Publish([title], SteamSamples.Download(Id, Name, InstallStatus.Downloading, 1) with { IsFinishing = true });

        var row = fixture.Row(Name);
        Assert.Equal(("Checking the files", ShelfAction.None), (row.Line, row.Action));
    }

    [Fact]
    public async Task ATitleOnThePhoneStartsAndOneWithAKnownUpdateUpdates()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([Present]);
        var row = fixture.Row(Name);
        Assert.Equal(("Not played yet", ShelfAction.Start, "Start"), (row.Line, row.Action, row.ActionText));
        Assert.Equal("Start Harbor Lights", row.ActionLabel);

        fixture.Publish([Present with { IsUpdatePending = true }]);
        Assert.Equal(("Update available", ShelfAction.Update, "Update Harbor Lights"), (row.Line, row.Action, row.ActionLabel));

        fixture.Publish([Present with { Install = InstallState.UpdatePending }]);
        Assert.Equal(ShelfAction.Update, row.Action);
    }

    [Fact]
    public async Task ATitleThatIsNotDownloadedShowsItsSizeOrWhyItCannotBe()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();

        fixture.Publish([Absent]);
        var row = fixture.Row(Name);
        Assert.Equal(("5.0 GB", ShelfAction.Download, "Download Harbor Lights"), (row.Line, row.Action, row.ActionLabel));

        fixture.Publish([Absent with { Size = null }]);
        Assert.Equal(("", ShelfAction.Download), (row.Line, row.Action));

        fixture.Publish([Absent with { InstallProblem = "Made-up reason." }]);
        Assert.Equal(("Made-up reason.", ShelfAction.None, ""), (row.Line, row.Action, row.ActionLabel));
    }

    [Fact]
    public async Task AnAddedProgramSaysWhereItIsFromAndOneWithoutItsFolderStaysOnThePhone()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Added.Add(ShelfFixture.Program("meadow", "Meadow", gone: true));
        await fixture.ShowAsync();

        var present = fixture.Row("Orchard");
        Assert.Equal(("From a file · Not played yet", ShelfAction.Start), (present.Line, present.Action));
        Assert.Equal("Not played yet", present.ShortLine);
        var gone = fixture.Row("Meadow");
        Assert.Equal(("From a file · Its files are missing", ShelfAction.None), (gone.Line, gone.Action));
        Assert.Equal("Its files are missing", gone.ShortLine);
        Assert.Equal(["Meadow", "Orchard"], fixture.OnDevice);
    }

    [Fact]
    public async Task APercentageOfTheRowOpensDownloads()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish(
            [Absent with { Install = InstallState.Downloading(0.4) }],
            SteamSamples.Download(Id, Name, InstallStatus.Downloading, 0.4));
        var row = fixture.Row(Name);
        Assert.Equal("Harbor Lights, 40%. Opens Downloads.", row.ActionLabel);

        await row.RunCommand.ExecuteAsync(null);

        Assert.Equal(FrameTabKind.Downloads, fixture.Frame.SelectedTab);
        Assert.Empty(fixture.Library.Calls);
    }

    [Theory]
    [InlineData(ShelfAction.Download, "install 4100000100")]
    [InlineData(ShelfAction.Update, "install 4100000100")]
    [InlineData(ShelfAction.Resume, "resume 4100000100")]
    [InlineData(ShelfAction.Retry, "resume 4100000100")]
    public async Task AButtonAsksTheLibraryAtOnce(ShelfAction action, string call)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([action switch
        {
            ShelfAction.Download => Absent,
            ShelfAction.Update => Present with { IsUpdatePending = true },
            ShelfAction.Resume => Absent with { Install = InstallState.Paused(0.4) },
            _ => Absent with { Install = InstallState.Failed(0.4) },
        }]);

        await fixture.Row(Name).RunCommand.ExecuteAsync(null);

        Assert.Equal([call], fixture.Library.Calls);
        Assert.Equal("", fixture.Shelf.Refusal);
        Assert.Empty(fixture.Frame.SelectedPages.Pages.Skip(1));
    }

    [Fact]
    public async Task ARefusalIsShownInAnAlertAndTheRowStaysAsItIs()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([Absent]);
        fixture.Library.InstallAnswer = InstallAnswer.Refused("Made-up refusal.");

        await fixture.Row(Name).RunCommand.ExecuteAsync(null);

        Assert.Equal("Made-up refusal.", fixture.Shelf.Refusal);
        Assert.Equal(("Not downloaded", "OK"), (fixture.Shelf.RefusalTitle, fixture.Shelf.RefusalButton));
        Assert.Equal(ShelfAction.Download, fixture.Row(Name).Action);

        fixture.Shelf.DismissRefusalCommand.Execute(null);
        Assert.Equal("", fixture.Shelf.Refusal);
    }

    [Fact]
    public async Task ARefusedUpdateIsHeadedAsOne()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([Present with { IsUpdatePending = true }]);
        fixture.Library.InstallAnswer = InstallAnswer.Refused("Made-up refusal.");

        await fixture.Row(Name).RunCommand.ExecuteAsync(null);

        Assert.Equal(("Not updated", "Made-up refusal."), (fixture.Shelf.RefusalTitle, fixture.Shelf.Refusal));
        Assert.Equal("Not updated", fixture.Frame.Search.RefusalTitle);
    }

    [Fact]
    public async Task ARefusalForSpaceSaysBothNumbersAndAFailureIsLoggedByItsTypeOnly()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([Absent]);
        fixture.Library.InstallAnswer = InstallAnswer.Refused("Not enough.") with { SpaceNeeded = 7_000_000_000, SpaceFree = 1_000_000_000 };

        await fixture.Row(Name).RunCommand.ExecuteAsync(null);
        Assert.Contains("7.0 GB", fixture.Shelf.Refusal);
        Assert.Contains("1.0 GB", fixture.Shelf.Refusal);

        fixture.Library.Failure = new IOException("a detail that must stay out");
        await fixture.Row(Name).RunCommand.ExecuteAsync(null);

        Assert.Equal(TitleTexts.DidNotWork, fixture.Shelf.Refusal);
        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("detail", StringComparison.Ordinal));
        Assert.Contains(fixture.Fakes.Log.Lines, line => line.Message.Contains("IOException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATapOnARowAndStartOpenTheTitlesPage()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();
        fixture.Publish([Present]);
        var stack = fixture.Frame.SelectedPages;

        await fixture.Row(Name).OpenCommand.ExecuteAsync(null);
        Assert.Equal(Name, Assert.IsType<TitlePageViewModel>(stack.Top).Header);
        stack.GoToRoot();
        await fixture.Row("Orchard").RunCommand.ExecuteAsync(null);

        var page = Assert.IsType<TitlePageViewModel>(stack.Top);
        Assert.Equal("Orchard", page.Header);
    }

    [Theory]
    [InlineData("harbor", "H")]
    [InlineData("  7 bridges", "7")]
    [InlineData("é̂toile", "É̂")]
    [InlineData("\U0001F30A tides", "T")]
    [InlineData("[demo] 2", "D")]
    [InlineData("(\U0001F30A)", "\U0001F30A")]
    [InlineData("???", "#")]
    [InlineData("", "#")]
    public void TheCoverShowsTheNamesFirstLetterOrDigitAsAWholeCharacter(string name, string initial) =>
        Assert.Equal(initial, CoverColors.InitialOf(name));

    [Fact]
    public void ACoversColoursStayWithTheTitleAndAreReadable()
    {
        static double luminance(uint colour)
        {
            static double part(uint value)
            {
                var part = (value & 0xFF) / 255.0;
                return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * part(colour >> 16)) + (0.7152 * part(colour >> 8)) + (0.0722 * part(colour));
        }

        Assert.InRange(CoverColors.All.Count, 10, 14);
        Assert.Equal(CoverColors.All.Count, CoverColors.All.Distinct().Count());
        Assert.All(CoverColors.All, pair =>
            Assert.True((luminance(pair.Foreground) + 0.05) / (luminance(pair.Background) + 0.05) >= 7, pair.ToString()));

        // Fixed values, so that a hash that changes from one run to the next fails.
        Assert.Equal(CoverColors.All[fnv("local-orchard")], CoverColors.For(TitleId.Local("orchard")));
        Assert.Equal(CoverColors.All[fnv("steam-4100000100")], CoverColors.For(TitleId.Steam(Id)));
        Assert.True(Enumerable.Range(0, 100).Select(n => CoverColors.For(TitleId.Steam(Id + (uint)n))).Distinct().Count() > 6);

        static int fnv(string text) =>
            (int)(text.Aggregate(2166136261u, (hash, character) => unchecked((hash ^ character) * 16777619u)) % (uint)CoverColors.All.Count);
    }
}
