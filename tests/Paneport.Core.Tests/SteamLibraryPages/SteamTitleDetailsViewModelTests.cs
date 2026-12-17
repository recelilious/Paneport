// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Tests.Compat;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.8: the page of one Steam title in every install state: its texts, the buttons that fit the
// state, the answers to a refused install, the questions before a removal or a cancel, and the
// following of the library while the page is shown.
public sealed class SteamTitleDetailsViewModelTests
{
    private const uint Id = SteamSamples.FirstId;

    private static SteamTitle NotInstalled => SteamSamples.Owned(Id, "Lantern Test App", size: 12_400_000_000);

    private static async Task<(SteamPageFixture Fixture, SteamTitleDetailsViewModel Page)> OpenAsync(
        SteamTitle title,
        params SteamDownload[] downloads)
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([title], downloads));
        var page = await fixture.ShowAsync(new SteamTitleDetailsViewModel(Id, title.Name, fixture.Services, fixture.Fakes.Log));
        return (fixture, page);
    }

    [Fact]
    public async Task ANotInstalledTitleOffersInstallOnly()
    {
        var (_, page) = await OpenAsync(NotInstalled);

        Assert.Equal("Lantern Test App", page.Header);
        Assert.Equal("Steam app 4100000100", page.SourceText);
        Assert.Equal("Not installed", page.StateText);
        Assert.Equal("12.4 GB", page.SizeText);
        Assert.True(page.CanInstall);
        Assert.False(page.CanPause || page.CanResume || page.CanCancel || page.CanRemove || page.CanUpdate);
        Assert.False(page.HasProgress);
        Assert.Equal(SteamTitleDetailsViewModel.CannotStartYet, page.LaunchText);
        Assert.Equal("This version installs Steam games. It cannot start them yet.", page.LaunchText);
        Assert.False(page.CanLaunch || page.CanCheckAgain);
    }

    [Fact]
    public async Task ATitleWithoutAKnownSizeSaysSo()
    {
        var (_, page) = await OpenAsync(SteamSamples.Owned(Id, "Lantern Test App"));

        Assert.Equal("Not known", page.SizeText);
    }

    [Fact]
    public async Task ATitleThatCannotBeInstalledShowsWhyAndNoInstallButton()
    {
        var (_, page) = await OpenAsync(NotInstalled with { InstallProblem = "This game has no files for Windows that Paneport can install." });

        Assert.False(page.CanInstall);
        Assert.Equal("This game has no files for Windows that Paneport can install.", page.ProblemText);
    }

    [Fact]
    public async Task InstallAsksTheLibraryAndAnAcceptedAnswerSaysNothing()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);

        await page.InstallCommand.ExecuteAsync(null);

        Assert.Equal(["install 4100000100"], fixture.Library.Calls);
        Assert.Equal(string.Empty, page.AnswerText);
    }

    [Fact]
    public async Task ARefusalShowsTheAnswersMessage()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);
        fixture.Library.InstallAnswer = InstallAnswer.Refused("Another game uses the same folder.");

        await page.InstallCommand.ExecuteAsync(null);

        Assert.Equal("Another game uses the same folder.", page.AnswerText);
    }

    [Fact]
    public async Task MissingSpaceShowsBothNumbers()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);
        fixture.Library.InstallAnswer = InstallAnswer.Refused("There is not enough space.") with
        {
            SpaceNeeded = 14_547_483_648,
            SpaceFree = 9_100_000_000,
        };

        await page.InstallCommand.ExecuteAsync(null);

        Assert.Equal("Needs 14.5 GB free, with room to spare for the game. Free now: 9.1 GB.", page.AnswerText);
    }

    [Fact]
    public async Task ACommandThatThrowsShowsAShortTextAndLogsTheTypeOnly()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);
        fixture.Library.Failure = new InvalidOperationException("detail that must not show");

        await page.InstallCommand.ExecuteAsync(null);
        await page.PauseCommand.ExecuteAsync(null);

        Assert.Equal("That did not work. Try again.", page.AnswerText);
        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("detail that must not show", StringComparison.Ordinal));
        Assert.Contains(fixture.Fakes.Log.Lines, line => line.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADownloadShowsItsProgressSpeedAndTheButtonsToPauseAndCancel()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Downloading(0.5));
        var download = SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.5) with { WrittenBytes = 3_200_000_000, TotalBytes = 8_100_000_000 };
        var (_, page) = await OpenAsync(title, download);

        Assert.Equal("Downloading, 39%", page.StateText);
        Assert.True(page.HasProgress);
        Assert.Equal("3.2 GB of 8.1 GB, 12.4 MB/s", page.ProgressText);
        Assert.InRange(page.ProgressValue, 0.39, 0.40);
        Assert.True(page.CanPause);
        Assert.True(page.CanCancel);
        Assert.False(page.CanInstall || page.CanResume || page.CanRemove);
    }

    [Fact]
    public async Task AFinishingDownloadCanNeitherPauseNorCancel()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Downloading(1));
        var download = SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 1) with { IsFinishing = true };
        var (_, page) = await OpenAsync(title, download);

        Assert.Equal("Checking the files", page.ProgressText);
        Assert.False(page.CanPause || page.CanCancel);
    }

    [Fact]
    public async Task AQueuedDownloadCanPauseAndCancel()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Queued(0));
        var (_, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Queued, 0));

        Assert.Equal("Queued", page.StateText);
        Assert.True(page.CanPause && page.CanCancel);
    }

    [Fact]
    public async Task APausedDownloadCanResumeAndCancel()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Paused(0.4));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Paused, 0.4));

        Assert.Equal("Paused, 40%", page.StateText);
        Assert.True(page.CanResume && page.CanCancel);
        Assert.False(page.CanPause);

        await page.ResumeCommand.ExecuteAsync(null);

        Assert.Equal(["resume 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task AFailedDownloadShowsItsTextAndCanResume()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Failed(0.4));
        var download = SteamSamples.Download(Id, title.Name, InstallStatus.Failed, 0.4) with { Note = "Steam's servers sent damaged data." };
        var (_, page) = await OpenAsync(title, download);

        Assert.Equal("Download failed", page.StateText);
        Assert.Equal("Steam's servers sent damaged data.", page.DownloadNote);
        Assert.True(page.IsFailed);
        Assert.True(page.CanResume);
    }

    [Fact]
    public async Task AnInstalledTitleCanBeRemovedAfterAQuestionThatSaysWhatStays()
    {
        var (fixture, page) = await OpenAsync(SteamSamples.Installed(Id, "Lantern Test App"));

        Assert.Equal("Installed", page.StateText);
        Assert.True(page.CanRemove);
        Assert.False(page.CanInstall || page.CanUpdate);
        Assert.Contains("Saves inside the game's folder go with it.", page.RemovalQuestion, StringComparison.Ordinal);
        Assert.Contains("Saves in the Windows files stay.", page.RemovalQuestion, StringComparison.Ordinal);

        page.AskRemovalCommand.Execute(null);
        Assert.True(page.ConfirmsRemoval);
        Assert.Empty(fixture.Library.Calls);

        await page.RemoveCommand.ExecuteAsync(null);

        Assert.False(page.ConfirmsRemoval);
        Assert.Equal(["remove 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task KeepingTheTitleAnswersNoRemoval()
    {
        var (fixture, page) = await OpenAsync(SteamSamples.Installed(Id, "Lantern Test App"));
        page.AskRemovalCommand.Execute(null);

        page.KeepTitleCommand.Execute(null);
        await page.RemoveCommand.ExecuteAsync(null);

        Assert.Empty(fixture.Library.Calls);
    }

    [Fact]
    public async Task ARemovalThatLeavesFilesBehindSaysSo()
    {
        var (fixture, page) = await OpenAsync(SteamSamples.Installed(Id, "Lantern Test App"));
        fixture.Library.RemoveFailure = new IOException("C:\\private\\path");
        page.AskRemovalCommand.Execute(null);

        // The title is still installed: the removal could not begin.
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.Equal("The game could not be removed. Try again.", page.AnswerText);

        // The title counts as not installed: only files are left.
        page.AskRemovalCommand.Execute(null);
        fixture.Library.Publish(new SteamLibraryState([], []));
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.Equal("The game was removed, but some of its files could not be deleted. Paneport tries again at its next start.", page.AnswerText);
        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("private", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateThatIsPendingSaysTheGameCannotStartAndOffersUpdate()
    {
        var title = SteamSamples.WithState(SteamSamples.Installed(Id, "Lantern Test App"), InstallState.UpdatePending) with { IsUpdatePending = true };
        var (fixture, page) = await OpenAsync(title);

        Assert.Equal("Update pending", page.StateText);
        Assert.Equal("An update is needed before this game can start.", page.UpdateText);
        Assert.True(page.CanUpdate);
        Assert.True(page.CanRemove);

        await page.InstallCommand.ExecuteAsync(null);

        Assert.Equal(["install 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task AnUpdateThatRunsShowsTheDownloadAndKeepsTheUpdateText()
    {
        var title = SteamSamples.WithState(SteamSamples.Installed(Id, "Lantern Test App"), InstallState.Downloading(0.3)) with { IsUpdatePending = true };
        var download = SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.3) with { IsUpdate = true };
        var (_, page) = await OpenAsync(title, download);

        Assert.Equal("Updating, 30%", page.StateText);
        Assert.Equal(SteamTitleDetailsViewModel.UpdateNeeded, page.UpdateText);
        Assert.True(page.CanPause && page.CanCancel);
        Assert.False(page.CanUpdate || page.CanRemove);
    }

    [Fact]
    public async Task CancellingAfterSomethingWasWrittenAsksFirst()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Paused(0.4));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Paused, 0.4));

        await page.AskCancelCommand.ExecuteAsync(null);

        Assert.True(page.ConfirmsCancel);
        Assert.True(page.CanCancel);
        Assert.Contains("3.2 GB", page.CancelQuestion, StringComparison.Ordinal);

        // A second tap on the first button only asks again.
        await page.AskCancelCommand.ExecuteAsync(null);

        Assert.True(page.ConfirmsCancel);
        Assert.Empty(fixture.Library.Calls);

        await page.CancelCommand.ExecuteAsync(null);

        Assert.False(page.ConfirmsCancel);
        Assert.Equal(["cancel 4100000100"], fixture.Library.Calls);
    }

    // P4: an open question says how much would be deleted now.
    [Fact]
    public async Task AnOpenCancelQuestionFollowsWhatIsWritten()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Downloading(0.4));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.4));
        await page.AskCancelCommand.ExecuteAsync(null);
        Assert.Contains("3.2 GB", page.CancelQuestion, StringComparison.Ordinal);

        fixture.Publish(SteamSamples.State([title], SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.5)));

        Assert.True(page.ConfirmsCancel);
        Assert.Equal("Cancel this download? The 4.1 GB that was written is deleted.", page.CancelQuestion);
    }

    [Fact]
    public async Task CancellingWhenNothingWasWrittenDoesNotAsk()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Queued(0));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Queued, 0));

        await page.AskCancelCommand.ExecuteAsync(null);

        Assert.False(page.ConfirmsCancel);
        Assert.Equal(["cancel 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task KeepingTheDownloadDropsTheQuestion()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Paused(0.4));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Paused, 0.4));
        await page.AskCancelCommand.ExecuteAsync(null);

        page.KeepDownloadCommand.Execute(null);

        Assert.False(page.ConfirmsCancel);
        Assert.True(page.CanCancel);

        // Without the question the confirming command does nothing.
        await page.CancelCommand.ExecuteAsync(null);
        Assert.Empty(fixture.Library.Calls);
    }

    [Fact]
    public async Task PauseAsksTheLibraryToPause()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Downloading(0.2));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.2));

        await page.PauseCommand.ExecuteAsync(null);

        Assert.Equal(["pause 4100000100"], fixture.Library.Calls);
    }

    [Fact]
    public async Task AQuestionGoesAwayWhenItsButtonDoes()
    {
        var title = SteamSamples.WithState(NotInstalled, InstallState.Paused(0.4));
        var (fixture, page) = await OpenAsync(title, SteamSamples.Download(Id, title.Name, InstallStatus.Paused, 0.4));
        await page.AskCancelCommand.ExecuteAsync(null);

        fixture.Publish(SteamSamples.State([NotInstalled]));

        Assert.False(page.ConfirmsCancel);
        Assert.True(page.CanInstall);
    }

    [Fact]
    public async Task ThePageFollowsTheLibraryOnlyWhileShown()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);
        Assert.Equal(1, fixture.Library.Listeners);

        fixture.Publish(SteamSamples.State([SteamSamples.WithState(NotInstalled, InstallState.Downloading(0.1))], SteamSamples.Download(Id, NotInstalled.Name, InstallStatus.Downloading, 0.1)));
        Assert.Equal("Downloading, 10%", page.StateText);

        page.NotifyHidden();
        Assert.Equal(0, fixture.Library.Listeners);
        fixture.Publish(SteamSamples.State([SteamSamples.Installed(Id, NotInstalled.Name)]));
        Assert.Equal("Downloading, 10%", page.StateText);

        page.NotifyShown();
        Assert.Equal("Installed", page.StateText);
    }

    [Fact]
    public async Task TheRatingAndTheLaunchPathComeFromTheCompatibilityDatabase()
    {
        using var device = new TemporaryFolder().WithFixtures("valid", "device");
        using var store = new DeviceLayerStore(device.Path);
        var database = new CompatDatabase(new BundledSnapshot(CompatTestFiles.Fixture("valid", "bundled")), store);
        var fixture = new SteamPageFixture();
        var title = SteamSamples.Owned(4_100_000_120, "Quarry Test App");
        fixture.Library.Publish(SteamSamples.State([title]));
        var services = new SteamLibraryServices(fixture.Library, fixture.Dispatcher, database, fixture.Time);
        var page = new SteamTitleDetailsViewModel(4_100_000_120, title.Name, services, fixture.Fakes.Log);

        await page.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(page.HasRating);
        Assert.Equal("Playable", page.RatingText);
        Assert.Equal("Dock", page.LaunchPathText);
    }

    [Fact]
    public async Task ATitleWithoutAnEntryShowsAsUntested()
    {
        using var device = new TemporaryFolder().WithFixtures("valid", "device");
        using var store = new DeviceLayerStore(device.Path);
        var database = new CompatDatabase(new BundledSnapshot(CompatTestFiles.Fixture("valid", "bundled")), store);
        var fixture = new SteamPageFixture();
        var services = new SteamLibraryServices(fixture.Library, fixture.Dispatcher, database, fixture.Time);
        var page = new SteamTitleDetailsViewModel(4_100_000_999, "Unlisted Test App", services, fixture.Fakes.Log);

        await page.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Untested", page.RatingText);
        Assert.Equal("Not classified yet", page.LaunchPathText);
    }

    [Fact]
    public async Task WithoutADatabaseThePageShowsNoRating()
    {
        var (_, page) = await OpenAsync(NotInstalled);

        Assert.False(page.HasRating);
    }

    [Fact]
    public async Task ATitleThatLeftTheLibraryShowsNoActions()
    {
        var (fixture, page) = await OpenAsync(NotInstalled);

        fixture.Publish(SteamLibraryState.Empty);

        Assert.False(page.IsKnown);
        Assert.Equal("This title is not in your library any more.", page.MissingText);
        Assert.False(page.CanInstall);
    }
}
