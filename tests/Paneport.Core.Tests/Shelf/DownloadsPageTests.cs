// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The native Downloads page: its groups, its rows, its requests and its empty page.</summary>
public sealed class DownloadsPageTests
{
    private const uint Id = SteamSamples.FirstId;
    private const string Name = "Harbor Lights";

    private static SteamTitle Absent => SteamSamples.Owned(Id, Name, size: 8_100_000_000);

    private static SteamDownload Download(InstallStatus status, double progress = 0.4) =>
        SteamSamples.Download(Id, Name, status, progress);

    private static async Task<(ShelfFixture Fixture, DownloadsPageViewModel Page)> ShowAsync()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        await fixture.SelectAsync(FrameTabKind.Downloads);
        return (fixture, (DownloadsPageViewModel)fixture.Frame.SelectedPages.Top);
    }

    private static DownloadItemViewModel Item(DownloadsPageViewModel page) =>
        Assert.Single(Assert.Single(page.Groups).Rows);

    private static Task ExecuteAsync(ShelfMenuItem entry) => ((IAsyncRelayCommand)entry.Command).ExecuteAsync(null);

    private static ShelfMenuItem Cancel(DownloadItemViewModel item) => item.Menu[^1];

    [Fact]
    public async Task TheDownloadsAndTheKnownUpdatesStandInGroups()
    {
        var (fixture, page) = await ShowAsync();
        var waiting = SteamSamples.Download(Id + 1, "Quiet Orchard", InstallStatus.Queued);
        var failed = SteamSamples.Download(Id + 2, "Paper Kite", InstallStatus.Failed);
        var paused = SteamSamples.Download(Id + 3, "Amber Road", InstallStatus.Paused);

        fixture.Publish(
            [
                SteamSamples.Installed(Id + 5, "Tide Tables") with { IsUpdatePending = true },
                SteamSamples.Installed(Id + 4, "Lantern Bay") with { IsUpdatePending = true },
                SteamSamples.Installed(Id + 6, "Night Ferry"),
            ],
            failed, waiting, Download(InstallStatus.Downloading), paused);

        Assert.Equal(
            [DownloadGroupKind.Running, DownloadGroupKind.Next, DownloadGroupKind.Stopped, DownloadGroupKind.Updates],
            page.Groups.Select(group => group.Kind));
        Assert.Equal(["", "Next", "Stopped", "Updates"], page.Groups.Select(group => group.Title));
        Assert.Equal(
            ["Harbor Lights", "Quiet Orchard", "Paper Kite,Amber Road", "Lantern Bay,Tide Tables"],
            page.Groups.Select(group => string.Join(',', group.Rows.Select(row => row.Name))));
        Assert.Null(page.Empty);
    }

    [Fact]
    public async Task AnUpdateThatIsADownloadStandsOnlyWithTheDownloads()
    {
        var (fixture, page) = await ShowAsync();
        var title = SteamSamples.Installed(Id, Name) with { IsUpdatePending = true };

        fixture.Publish([title], Download(InstallStatus.Paused) with { IsUpdate = true });

        Assert.Equal(DownloadGroupKind.Stopped, Assert.Single(page.Groups).Kind);
    }

    [Fact]
    public async Task AnItemKeepsItsObjectAcrossGroupsAndProgressReplacesNoList()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([Absent], Download(InstallStatus.Queued));
        var item = Item(page);
        fixture.Publish([Absent], Download(InstallStatus.Downloading));
        Assert.Same(item, Item(page));
        var groups = page.Groups;
        var menu = item.Menu;

        fixture.Publish([Absent], Download(InstallStatus.Downloading, 0.6));

        Assert.Same(groups, page.Groups);
        Assert.Same(menu, item.Menu);
        Assert.Equal("60%", item.PercentText);
    }

    [Fact]
    public async Task AnUnchangedStateRaisesNoEvent()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([Absent], Download(InstallStatus.Downloading));
        var events = new List<string?>();
        PropertyChangedEventHandler heard = (_, e) => events.Add(e.PropertyName);
        page.PropertyChanged += heard;
        Item(page).PropertyChanged += heard;

        fixture.Publish([Absent], Download(InstallStatus.Downloading));

        Assert.Empty(events);
    }

    [Theory]
    [InlineData(true, "You can leave Paneport, and the download goes on. It pauses while you play.")]
    [InlineData(false, "Downloads stop when you leave Paneport. iOS did not allow them in the background.")]
    [InlineData(null, "")]
    public async Task TheRunningGroupSaysWhetherTheDownloadGoesOnWithoutTheApp(bool? runs, string footer)
    {
        var (fixture, page) = await ShowAsync();

        fixture.Library.Publish(SteamSamples.State(
                [],
                Download(InstallStatus.Downloading),
                SteamSamples.Download(Id + 1, "Paper Kite", InstallStatus.Queued))
            with
        { RunsInBackground = runs });
        fixture.Run();

        Assert.Equal([footer, ""], page.Groups.Select(group => group.Footer));
    }

    // It goes on neither with the app nor without it, before the player has done something.
    [Theory]
    [InlineData(DownloadWait.Connection, true)]
    [InlineData(DownloadWait.NewTry, false)]
    [InlineData(DownloadWait.SignIn, false)]
    public async Task ADownloadThatNeedsThePlayerSaysNothingOfGoingOnWithoutTheApp(DownloadWait wait, bool says)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        foreach (var runs in (bool[])[true, false])
        {
            var state = SteamSamples.State([], SteamSamples.Waiting(Download(InstallStatus.Downloading), wait));
            fixture.Library.Publish(state with { RunsInBackground = runs });
            fixture.Run();

            Assert.Equal(says, Assert.Single(page.Groups).Footer.Length > 0);
        }
    }

    public static TheoryData<InstallStatus, long, long?, long, string?, bool, bool, string, ShelfAction> Lines => new()
    {
        { InstallStatus.Downloading, 100, 100, 0, null, true, false, "Checking the files", ShelfAction.None },
        { InstallStatus.Downloading, 40, 100, 5, "Waiting for Steam", false, true,
            "Waiting for Steam", ShelfAction.Pause },
        { InstallStatus.Downloading, 0, null, 0, "Waiting for Steam", false, false,
            "Waiting for Steam", ShelfAction.Pause },
        { InstallStatus.Downloading, 0, null, 5, null, false, false, "Reading the list of files", ShelfAction.Pause },
        { InstallStatus.Downloading, 0, 1_200_000, 1000, null, false, true,
            "20 minutes left · 1.0 KB/s", ShelfAction.Pause },
        { InstallStatus.Downloading, 40, 100, 0, null, false, true, "Downloading", ShelfAction.Pause },
        { InstallStatus.Queued, 40, 100, 0, "Waiting for Steam", false, false, "Waiting for Steam", ShelfAction.None },
        { InstallStatus.Queued, 40, 100, 0, null, false, false, "Queued · 40%", ShelfAction.None },
        { InstallStatus.Queued, 0, 100, 0, null, false, false, "Queued · 100 B", ShelfAction.None },
        { InstallStatus.Queued, 0, null, 0, null, false, false, "Queued", ShelfAction.None },
        { InstallStatus.Paused, 40, 100, 0, null, false, false, "Paused, 40%", ShelfAction.Resume },
        { InstallStatus.Paused, 40, 100, 0, "Signed out of Steam", false, false,
            "Paused, 40% · Signed out of Steam", ShelfAction.Resume },
        { InstallStatus.Failed, 40, 100, 0, null, false, false, "The download stopped.", ShelfAction.Retry },
        { InstallStatus.Failed, 40, 100, 0, "There is not enough free space.", false, false,
            "There is not enough free space.", ShelfAction.Retry },
    };

    // The button brings what is missing where only the player can, and the menu pauses while no button does.
    [Theory]
    [InlineData(InstallStatus.Queued, DownloadWait.Connection, "", "", "Pause,Cancel download")]
    [InlineData(InstallStatus.Queued, DownloadWait.NewTry, "Try again", "resume", "Pause,Cancel download")]
    [InlineData(InstallStatus.Queued, DownloadWait.SignIn, "Sign in", "resume", "Pause,Cancel download")]
    [InlineData(InstallStatus.Downloading, DownloadWait.Connection, "Pause", "pause", "Cancel download")]
    [InlineData(InstallStatus.Downloading, DownloadWait.NewTry, "Try again", "resume", "Pause,Cancel download")]
    [InlineData(InstallStatus.Downloading, DownloadWait.SignIn, "Sign in", "resume", "Pause,Cancel download")]
    public async Task ADownloadThatWaitsForTheSessionSaysWhatItLacksAndOffersIt(
        InstallStatus status, DownloadWait wait, string button, string call, string menu)
    {
        var (fixture, page) = await ShowAsync();

        fixture.Publish([Absent], SteamSamples.Waiting(Download(status), wait));
        var item = Item(page);
        Assert.Equal((DownloadTexts.WaitingFor(wait), button), (item.Line, item.ActionText));
        Assert.Equal((button.Length > 0, button.Length > 0), (item.HasAction, item.ActionLabel.Contains(Name, StringComparison.Ordinal)));
        Assert.Equal(menu, string.Join(',', item.Menu.Select(entry => entry.Text)));
        Assert.Equal(status == InstallStatus.Downloading, item.ShowsProgress);

        await item.RunCommand.ExecuteAsync(null);
        Assert.Equal(call.Length > 0 ? [$"{call} {Id}"] : [], fixture.Library.Calls);

        // It goes on by itself once the session is there.
        fixture.Publish([Absent], Download(InstallStatus.Downloading));
        Assert.Equal(("Pause", "Cancel download"), (item.ActionText, Assert.Single(item.Menu).Text));
    }

    // One that ran stands among the next ones then, without its bar, so its line says how far it is. It goes on by
    // itself, and the group says what that takes and where the switch is.
    [Fact]
    public async Task DownloadsThatWaitForWifiSayHowFarTheyAreAndWhereTheSwitchIs()
    {
        var (fixture, page) = await ShowAsync();

        fixture.Publish(
            [Absent],
            SteamSamples.Waiting(Download(InstallStatus.Queued, 0.4), DownloadWait.Wifi),
            SteamSamples.Waiting(SteamSamples.Download(Id + 1, "Paper Kite", InstallStatus.Queued, 0), DownloadWait.Wifi));

        var group = Assert.Single(page.Groups);
        Assert.Equal(["Waiting for Wi-Fi · 40%", "Waiting for Wi-Fi"], group.Rows.Select(row => row.Line));
        Assert.Equal(
            "They go on once there is Wi-Fi and Paneport is open. To use cellular data, turn off \"Download on Wi-Fi "
                + "only\" in the settings.",
            group.Footer);
        Assert.All(group.Rows, row => Assert.False(row.HasAction));
        Assert.Equal(["Pause", "Cancel download"], group.Rows[0].Menu.Select(entry => entry.Text));

        fixture.Publish([Absent], Download(InstallStatus.Queued, 0.4));
        Assert.Equal(("Queued · 40%", string.Empty), (Item(page).Line, Assert.Single(page.Groups).Footer));
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public async Task ARowSaysWhereItsDownloadStands(
        InstallStatus status, long written, long? total, long speed, string? note, bool finishing, bool bar,
        string line,
        ShelfAction action)
    {
        var (fixture, page) = await ShowAsync();

        fixture.Publish([], new SteamDownload(Id, Name, status)
        {
            WrittenBytes = written,
            TotalBytes = total,
            BytesPerSecond = speed,
            Note = note,
            IsFinishing = finishing,
        });

        var item = Item(page);
        Assert.Equal((line, action, bar), (item.Line, item.Action, item.ShowsProgress));
        Assert.Equal(action != ShelfAction.None, item.HasAction);
        if (!bar)
        {
            Assert.Equal(("", "", 0d), (item.AmountText, item.PercentText, item.Progress));
        }
    }

    [Fact]
    public async Task TheBarHasTheAmountAndThePercentageBelowIt()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading, 0));
        var item = Item(page);
        Assert.Equal(("8.1 GB to download", "0%"), (item.AmountText, item.PercentText));

        fixture.Publish([], Download(InstallStatus.Downloading) with { BytesPerSecond = 0, IsUpdate = true });

        Assert.Equal(("3.2 GB of 8.1 GB", "40%", 0.4), (item.AmountText, item.PercentText, item.Progress));
        Assert.Equal("Updating", item.Line);
    }

    [Theory]
    [InlineData(InstallStatus.Downloading, "Pause", "Pause the download of Harbor Lights", "pause")]
    [InlineData(InstallStatus.Paused, "Resume", "Resume the download of Harbor Lights", "resume")]
    [InlineData(InstallStatus.Failed, "Try again", "Try the download of Harbor Lights again", "resume")]
    public async Task TheButtonDoesWhatItSays(InstallStatus status, string text, string label, string call)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(status));
        var item = Item(page);
        Assert.Equal((text, label), (item.ActionText, item.ActionLabel));

        await item.RunCommand.ExecuteAsync(null);

        Assert.Equal([$"{call} {Id}"], fixture.Library.Calls.Where(entry => entry != "sync"));
    }

    [Fact]
    public async Task AKnownUpdateHasTheShelfsLineAnUpdateButtonAndNoMenu()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([SteamSamples.Installed(Id, Name) with { IsUpdatePending = true }]);
        var item = Item(page);
        Assert.Equal(
            ("Update available", "Update", "Update Harbor Lights"), (item.Line, item.ActionText, item.ActionLabel));
        Assert.Empty(item.Menu);

        await item.RunCommand.ExecuteAsync(null);

        Assert.Contains($"install {Id}", fixture.Library.Calls);
    }

    [Fact]
    public async Task ATitleWithoutANameIsCalledByItsNumber()
    {
        var (fixture, page) = await ShowAsync();

        fixture.Publish([], Download(InstallStatus.Paused) with { Name = " " });

        Assert.Equal($"Steam app {Id}", Item(page).Name);
    }

    [Fact]
    public async Task TheMenuHoldsWhatIsPossibleNow()
    {
        var (fixture, page) = await ShowAsync();
        var first = SteamSamples.Download(Id + 1, "Paper Kite", InstallStatus.Queued);

        fixture.Publish([], first, Download(InstallStatus.Queued) with { IsUpdate = true });

        var rows = Assert.Single(page.Groups).Rows;
        Assert.Equal(["Pause", "Cancel download"], rows[0].Menu.Select(entry => entry.Text));
        Assert.Equal(["Download next", "Pause", "Cancel update"], rows[1].Menu.Select(entry => entry.Text));
        Assert.Equal([false, false, true], rows[1].Menu.Select(entry => entry.IsDestructive));
        await ExecuteAsync(rows[1].Menu[0]);
        await ExecuteAsync(rows[1].Menu[1]);
        Assert.Equal([$"front {Id}", $"pause {Id}"], fixture.Library.Calls.Where(entry => entry != "sync"));

        fixture.Publish([], Download(InstallStatus.Downloading));
        Assert.Equal(["Cancel download"], Item(page).Menu.Select(entry => entry.Text));

        fixture.Publish([], Download(InstallStatus.Downloading) with { IsFinishing = true });
        Assert.Empty(Item(page).Menu);
    }

    [Fact]
    public async Task CancellingWithNothingWrittenDoesNotAsk()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Paused, 0));

        await ExecuteAsync(Cancel(Item(page)));

        Assert.Null(page.Question);
        Assert.Contains($"cancel {Id}", fixture.Library.Calls);
    }

    [Theory]
    [InlineData(
        false, InstallStatus.Queued, "Cancel the download of \"Harbor Lights\"?",
        "The 3.2 GB that was written is deleted.", "Cancel download", "Keep downloading")]
    [InlineData(
        true, InstallStatus.Paused, "Cancel the update of \"Harbor Lights\"?",
        "The 3.2 GB that was written is deleted. The installed game stays.", "Cancel update", "Keep it")]
    [InlineData(
        false, InstallStatus.Failed, "Cancel the download of \"Harbor Lights\"?",
        "The 3.2 GB that was written is deleted.", "Cancel download", "Keep it")]
    public async Task CancellingAsksFirstAndYesCancels(
        bool update, InstallStatus status, string title, string text, string yes, string no)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(status) with { IsUpdate = update });
        await ExecuteAsync(Cancel(Item(page)));
        var question = page.Question!;
        Assert.Equal((title, text, yes), (question.Title, question.Text, question.YesText));
        Assert.Equal((no, true), (question.NoText, question.IsDestructive));
        Assert.DoesNotContain($"cancel {Id}", fixture.Library.Calls);

        await ((IAsyncRelayCommand)question.Yes).ExecuteAsync(null);

        Assert.Null(page.Question);
        Assert.Contains($"cancel {Id}", fixture.Library.Calls);
    }

    [Fact]
    public async Task TheQuestionStaysTheSameWhileTheDownloadGoesOnAndNoChangesNothing()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        await ExecuteAsync(Cancel(Item(page)));
        var question = page.Question;

        fixture.Publish([], Download(InstallStatus.Downloading, 0.6));
        Assert.Same(question, page.Question);
        question!.No.Execute(null);

        Assert.Null(page.Question);
        Assert.DoesNotContain($"cancel {Id}", fixture.Library.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheQuestionGoesWithWhatItIsAbout(bool finishing)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        await ExecuteAsync(Cancel(Item(page)));

        fixture.Publish([], finishing ? [Download(InstallStatus.Downloading, 1) with { IsFinishing = true }] : []);

        Assert.Null(page.Question);
    }

    [Fact]
    public async Task AHiddenPageDropsItsQuestionAndFollowsNothing()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Paused));
        await ExecuteAsync(Cancel(Item(page)));

        await fixture.SelectAsync(FrameTabKind.Settings);

        Assert.Null(page.Question);
        Assert.Equal(0, fixture.Library.Listeners);
    }

    // The alert can still be on its way out, and its button tapped, when the page has taken its question away.
    [Fact]
    public async Task AYesToAQuestionThatWasTakenAwayCancelsNothing()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        await ExecuteAsync(Cancel(Item(page)));
        var question = page.Question!;
        fixture.Publish([]);

        await ((IAsyncRelayCommand)question.Yes).ExecuteAsync(null);

        Assert.DoesNotContain($"cancel {Id}", fixture.Library.Calls);
    }

    // iOS may say only after the download began whether it goes on without the app.
    [Fact]
    public async Task TheFooterOfTheRunningDownloadFollowsALaterAnswer()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        Assert.Equal("", Assert.Single(page.Groups).Footer);

        fixture.Library.Publish(
            SteamSamples.State([], Download(InstallStatus.Downloading)) with { RunsInBackground = true });
        fixture.Run();

        Assert.Equal(DownloadTexts.RunsWithoutTheApp, Assert.Single(page.Groups).Footer);
    }

    [Fact]
    public async Task ARefusedUpdateShowsInTheAlert()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([SteamSamples.Installed(Id, Name) with { IsUpdatePending = true }]);
        fixture.Library.InstallAnswer = new InstallAnswer(false, "No room.");

        await Item(page).RunCommand.ExecuteAsync(null);

        Assert.Equal(("Not updated", "No room."), (page.RefusalTitle, page.Refusal));
    }

    [Theory]
    [InlineData(false, "Not downloaded")]
    [InlineData(true, "Not updated")]
    public async Task ARefusedResumeShowsInTheAlert(bool update, string heading)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Paused) with { IsUpdate = update });
        fixture.Library.InstallAnswer = new InstallAnswer(false, "No room.");

        await Item(page).RunCommand.ExecuteAsync(null);

        Assert.Equal((heading, "No room."), (page.RefusalTitle, page.Refusal));
        page.DismissRefusalCommand.Execute(null);
        Assert.Equal("", page.Refusal);
    }

    [Fact]
    public async Task AFailedRequestThatOnlyChangesADownloadHasItsOwnHeading()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([], Download(InstallStatus.Downloading));
        fixture.Library.Failure = new IOException("made up");

        await Item(page).RunCommand.ExecuteAsync(null);

        Assert.Equal(("The download was not changed", TitleTexts.DidNotWork), (page.RefusalTitle, page.Refusal));
    }

    [Fact]
    public async Task ATapOnARowOpensTheTitlesPageInThisTabAndItsPercentageLeadsBack()
    {
        var (fixture, page) = await ShowAsync();
        fixture.Publish([Absent], Download(InstallStatus.Downloading));

        await Item(page).OpenCommand.ExecuteAsync(null);

        Assert.Equal(FrameTabKind.Downloads, fixture.Frame.SelectedTab);
        var title = Assert.IsType<TitlePageViewModel>(fixture.Frame.SelectedPages.Top);
        await title.ActCommand.ExecuteAsync(null);
        Assert.Same(page, fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task PullingTheListDownReadsTheLibraryAgain()
    {
        var (fixture, page) = await ShowAsync();
        fixture.SignedIn();

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Contains("sync", fixture.Library.Calls);
    }

    // Steam refused the logon, another client took the session, or the player opened a new sign-in and left it:
    // nothing connects again by itself. The last one signed out, and the sign-in could not be deleted.
    [Theory]
    [InlineData(true, "Made up.", false, 1)]
    [InlineData(true, null, false, 1)]
    [InlineData(false, "Made up.", false, 0)]
    [InlineData(true, null, true, 0)]
    public async Task PullingTheListDownConnectsAgainWithAKeptSignIn(
        bool saved, string? problem, bool signOutFailed, int resumes)
    {
        var (fixture, page) = await ShowAsync();
        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with
        {
            SignInSaved = saved,
            Problem = problem,
            SignOutFailed = signOutFailed,
        };

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(resumes, fixture.Fakes.Steam.ResumeCalls);
    }

    [Fact]
    public async Task ASignedInPlayerWithoutADownloadIsSentToTheSearch()
    {
        var (fixture, page) = await ShowAsync();
        fixture.SignedIn();
        fixture.Publish([Absent]);
        var empty = page.Empty!;
        Assert.Equal(("No downloads", DownloadTexts.HowToDownload), (empty.Title, empty.Detail));

        fixture.Publish([Absent]);
        Assert.Same(empty, page.Empty);
        var button = Assert.Single(empty.Buttons);
        Assert.Equal("Find games", button.Text);
        button.Command.Execute(null);

        Assert.Equal(FrameTabKind.Search, fixture.Frame.SelectedTab);
        Assert.Equal(ShelfScope.NotDownloaded, fixture.Frame.Search.Scope);
    }

    [Theory]
    [InlineData(SteamSessionState.Connecting)]
    [InlineData(SteamSessionState.Offline)]
    public async Task APlayerWithAKeptSignInIsNotAskedToSignInAgain(SteamSessionState state)
    {
        var (fixture, page) = await ShowAsync();

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = state, SignInSaved = true };
        fixture.Run();

        Assert.Equal(SteamSignInState.SignedOut, fixture.Fakes.Steam.SignInState);
        Assert.Equal(DownloadTexts.HowToDownload, page.Empty!.Detail);
        Assert.Equal("Find games", Assert.Single(page.Empty.Buttons).Text);
    }

    [Fact]
    public async Task APlayerWhoIsNotSignedInCanSignInFromTheEmptyPage()
    {
        var (fixture, page) = await ShowAsync();
        Assert.Equal(SteamSignInState.SignedOut, fixture.Fakes.Steam.SignInState);
        Assert.Equal("Sign in to Steam to download your games.", page.Empty!.Detail);
        var button = Assert.Single(page.Empty.Buttons);
        Assert.Equal("Sign in to Steam", button.Text);

        await ExecuteAsync(button);

        Assert.IsType<SignInViewModel>(fixture.Frame.SelectedPages.Top);
        Assert.Equal(FrameTabKind.Downloads, fixture.Frame.SelectedTab);
    }
}
