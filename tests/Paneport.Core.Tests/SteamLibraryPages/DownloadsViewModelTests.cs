// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Specialized;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.8: the Downloads page: each download with the text and the buttons of its state, the hold
// reason, the warning when iOS gave no background time, and rows that change in place.
public sealed class DownloadsViewModelTests
{
    private const uint Id = SteamSamples.FirstId;

    private static async Task<(SteamPageFixture Fixture, DownloadsViewModel Page)> OpenAsync(
        SteamLibraryState state)
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(state);
        var page = await fixture.ShowAsync(new DownloadsViewModel(fixture.Services, fixture.Navigator, fixture.Fakes.Log));
        return (fixture, page);
    }

    private static SteamLibraryState With(params SteamDownload[] downloads) => SteamSamples.State([], downloads);

    [Fact]
    public async Task NoDownloadsGiveAnEmptyText()
    {
        var (_, page) = await OpenAsync(With());

        Assert.Equal("Downloads", page.Header);
        Assert.Empty(page.Downloads);
        Assert.NotEqual(string.Empty, page.EmptyText);
    }

    [Fact]
    public async Task ADownloadWithNothingWrittenSaysHowMuchIsToCome()
    {
        var (_, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Queued, 0)));

        Assert.Equal("8.1 GB to download", Assert.Single(page.Downloads).ProgressText);
    }

    [Fact]
    public async Task AnActiveDownloadShowsItsProgressAndSpeed()
    {
        var download = SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading) with { WrittenBytes = 3_200_000_000 };
        var (_, page) = await OpenAsync(With(download));

        var row = Assert.Single(page.Downloads);
        Assert.Equal("Lantern Test App", row.Name);
        Assert.Equal("3.2 GB of 8.1 GB, 12.4 MB/s", row.ProgressText);
        Assert.Equal("Downloading", row.StateText);
        Assert.Equal(string.Empty, row.KindText);
        Assert.True(row.CanPause && row.CanCancel);
        Assert.False(row.CanResume || row.CanMoveToFront);
        Assert.Equal(string.Empty, page.EmptyText);
    }

    [Fact]
    public async Task AnUpdateIsLabelled()
    {
        var download = SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading) with { IsUpdate = true };
        var (_, page) = await OpenAsync(With(download));

        Assert.Equal("Update", Assert.Single(page.Downloads).KindText);
    }

    [Fact]
    public async Task OnlyAQueuedDownloadBehindAnotherCanBeMovedToTheFront()
    {
        var (fixture, page) = await OpenAsync(With(
            SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading),
            SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Queued, 0),
            SteamSamples.Download(Id + 2, "Quill Test App", InstallStatus.Queued, 0)));

        Assert.Equal([false, false, true], page.Downloads.Select(row => row.CanMoveToFront));
        Assert.All(page.Downloads, row => Assert.True(row.CanPause));

        await page.Downloads[2].MoveToFrontCommand.ExecuteAsync(null);

        Assert.Equal(["front 4100000102"], fixture.Library.Calls);
    }

    [Fact]
    public async Task APausedDownloadResumesAndAFailedOneShowsItsText()
    {
        var failed = SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Failed, 0.2) with { Note = "Steam's servers sent damaged data." };
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4), failed));

        Assert.All(page.Downloads, row => Assert.True(row.CanResume));
        Assert.Equal("Steam's servers sent damaged data.", page.Downloads[1].FailureText);
        Assert.Equal(string.Empty, page.Downloads[1].NoteText);
        Assert.Equal("Paused", page.Downloads[0].StateText);

        await page.Downloads[0].ResumeCommand.ExecuteAsync(null);

        Assert.Equal(["resume 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task ARefusedResumeShowsWhyOnItsRow()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)));
        fixture.Library.InstallAnswer = InstallAnswer.Refused("There is not enough space.") with { SpaceNeeded = 14_547_483_648, SpaceFree = 9_100_000_000 };

        await page.Downloads[0].ResumeCommand.ExecuteAsync(null);

        Assert.Equal("Needs 14.5 GB free, with room to spare for the game. Free now: 9.1 GB.", page.Downloads[0].AnswerText);
    }

    [Fact]
    public async Task ADownloadThatFinishesShowsCheckingTheFilesAndOffersNothing()
    {
        var download = SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 1) with { IsFinishing = true };
        var (_, page) = await OpenAsync(With(download));

        var row = Assert.Single(page.Downloads);
        Assert.Equal("Checking the files", row.FinishingText);
        Assert.False(row.CanPause || row.CanCancel || row.CanResume);
    }

    [Fact]
    public async Task ANoteOfAnActiveDownloadIsShown()
    {
        var download = SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading) with { Note = "Waiting for Steam" };
        var (_, page) = await OpenAsync(With(download));

        Assert.Equal("Waiting for Steam", Assert.Single(page.Downloads).NoteText);
    }

    [Fact]
    public async Task CancelAsksFirstWhenSomethingWasWrittenAndDeletesAfterTheAnswer()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)));
        var row = page.Downloads[0];

        await row.AskCancelCommand.ExecuteAsync(null);

        Assert.True(row.ConfirmsCancel);
        Assert.Contains("3.2 GB", row.CancelQuestion, StringComparison.Ordinal);
        Assert.Empty(fixture.Library.Calls);

        row.KeepDownloadCommand.Execute(null);
        Assert.False(row.ConfirmsCancel);

        await row.AskCancelCommand.ExecuteAsync(null);
        await row.AskCancelCommand.ExecuteAsync(null);
        Assert.Empty(fixture.Library.Calls);
        await row.CancelCommand.ExecuteAsync(null);

        Assert.Equal(["cancel 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task TheHoldReasonAndTheBackgroundWarningAreShownWhenTheyApply()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4)) with
        {
            HoldReason = "A game is running.",
            RunsInBackground = false,
        });

        Assert.Equal("A game is running.", page.HoldText);
        Assert.Equal("Downloads stop when you leave Paneport. iOS did not allow them in the background.", page.BackgroundText);

        fixture.Publish(With() with { RunsInBackground = true });
        Assert.Equal(string.Empty, page.HoldText);
        Assert.Equal(string.Empty, page.BackgroundText);

        fixture.Publish(With() with { RunsInBackground = null });
        Assert.Equal(string.Empty, page.BackgroundText);
    }

    [Fact]
    public async Task ARowKeepsItsObjectWhileTheProgressMovesAndTheListDoesNotChange()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.1)));
        var row = page.Downloads[0];
        var changes = new List<NotifyCollectionChangedEventArgs>();
        page.Downloads.CollectionChanged += (_, change) => changes.Add(change);

        fixture.Publish(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.6)));

        Assert.Empty(changes);
        Assert.Same(row, page.Downloads[0]);
        Assert.Equal(0.6, row.Progress, 3);
    }

    [Fact]
    public async Task RowsFollowTheOrderAndAFinishedDownloadLeaves()
    {
        var (fixture, page) = await OpenAsync(With(
            SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading),
            SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Queued, 0)));
        var harbor = page.Downloads[1];

        fixture.Publish(With(SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Downloading, 0.1)));

        Assert.Same(harbor, Assert.Single(page.Downloads));

        fixture.Publish(With());

        Assert.Empty(page.Downloads);
        Assert.NotEqual(string.Empty, page.EmptyText);
    }

    [Fact]
    public async Task TappingTheNameOpensTheTitle()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading)));

        await page.Downloads[0].OpenTitleCommand.ExecuteAsync(null);

        var details = Assert.IsType<SteamTitleDetailsViewModel>(Assert.Single(fixture.Navigator.Pushed));
        Assert.Equal("Lantern Test App", details.Header);
    }

    [Fact]
    public async Task TheCancelQuestionOfAnUpdateSaysThatTheInstalledGameStays()
    {
        var (_, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Paused, 0.4) with { IsUpdate = true }));
        var row = page.Downloads[0];

        await row.AskCancelCommand.ExecuteAsync(null);

        Assert.Equal("Cancel this update? The 3.2 GB that was written is deleted. The installed game stays.", row.CancelQuestion);
    }

    [Fact]
    public async Task AnOpenCancelQuestionFollowsWhatIsWritten()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.4)));
        var row = page.Downloads[0];
        await row.AskCancelCommand.ExecuteAsync(null);

        fixture.Publish(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.5)));

        Assert.True(row.ConfirmsCancel);
        Assert.Equal("Cancel this download? The 4.1 GB that was written is deleted.", page.Downloads[0].CancelQuestion);
    }

    [Theory]
    [InlineData(InstallStatus.Downloading, "Reading the list of files")]
    [InlineData(InstallStatus.Queued, "")]
    [InlineData(InstallStatus.Paused, "")]
    [InlineData(InstallStatus.Failed, "")]
    public async Task OnlyADownloadThatRunsReadsTheListOfFiles(InstallStatus status, string text)
    {
        var (_, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", status, 0) with { TotalBytes = null }));

        Assert.Equal(text, page.Downloads[0].ProgressText);
    }

    [Fact]
    public async Task EachActionThatFailsSaysSoOnItsRowUntilOneWorks()
    {
        var (fixture, page) = await OpenAsync(With(
            SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0),
            SteamSamples.Download(Id + 100, "Second Test App", InstallStatus.Queued, 0)));
        var row = page.Downloads[1];
        foreach (var command in new[] { row.PauseCommand, row.MoveToFrontCommand, row.AskCancelCommand })
        {
            fixture.Library.Failure = new IOException("detail that must not show");
            await command.ExecuteAsync(null);
            Assert.Equal("That did not work. Try again.", row.AnswerText);

            fixture.Library.Failure = null;
            await command.ExecuteAsync(null);
            Assert.Equal(string.Empty, row.AnswerText);
        }
    }

    [Fact]
    public async Task AnActionThatThrowsNeverReachesThePage()
    {
        var (fixture, page) = await OpenAsync(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading)));
        fixture.Library.Failure = new InvalidOperationException("detail that must not show");

        await page.Downloads[0].PauseCommand.ExecuteAsync(null);
        await page.Downloads[0].ResumeCommand.ExecuteAsync(null);

        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("detail that must not show", StringComparison.Ordinal));
        Assert.Equal("That did not work. Try again.", page.Downloads[0].AnswerText);
    }

    [Fact]
    public async Task ThePageFollowsTheLibraryOnlyWhileShown()
    {
        var (fixture, page) = await OpenAsync(With());
        Assert.Equal(1, fixture.Library.Listeners);

        page.NotifyHidden();
        Assert.Equal(0, fixture.Library.Listeners);
        fixture.Publish(With(SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading)));
        Assert.Empty(page.Downloads);

        page.NotifyShown();
        Assert.Single(page.Downloads);
    }
}
