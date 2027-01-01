// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>
/// Download, Update, Resume and Try again while the session is not logged on, on the shelf, among the downloads and on
/// the title's page: a kept sign-in connects by itself, and only a player without one signs in, where they tapped.
/// </summary>
public sealed class DownloadRequestsTests
{
    private const uint Id = SteamSamples.FirstId;
    private const string Name = "Harbor Lights";

    private readonly ShelfFixture _fixture = new();
    private readonly FakeUiThread _ui;

    public DownloadRequestsTests()
    {
        _ui = new FakeUiThread(_fixture.Fakes.Dispatcher);

        // Only a phone on which nothing was set up opens the first start once no sign-in is found.
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { FirstStart = FirstStartProgress.Done };
        Run(_fixture.ShowAsync);
    }

    private static SteamTitle Absent => SteamSamples.Owned(Id, Name, size: 8_100_000_000);

    private FakeSteamService Steam => _fixture.Fakes.Steam;

    private FakeSteamLibrary Library => _fixture.Library;

    private PageViewModel Top => _fixture.Frame.SelectedPages.Top;

    private ShelfRowViewModel Row => _fixture.Row(Name);

    private DownloadItemViewModel Item => Assert.Single(Assert.Single(((DownloadsPageViewModel)Top).Groups).Rows);

    private (string Title, string Sentence) Alert => (_fixture.Shelf.RefusalTitle, _fixture.Shelf.Refusal);

    // The size of an update is known only once it has begun, so it waits for another tap.
    [Theory]
    [InlineData(FrameTabKind.Library, ShelfAction.Download, "8.1 GB")]
    [InlineData(FrameTabKind.Library, ShelfAction.Resume, "4.9 GB")]
    [InlineData(FrameTabKind.Library, ShelfAction.Retry, "4.9 GB")]
    [InlineData(FrameTabKind.Library, ShelfAction.Update, null)]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Resume, "4.9 GB")]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Retry, "4.9 GB")]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Update, null)]
    public void WithoutAKeptSignInTheTapLeadsToOneAndBackAndGoesOnWhereItsSizeIsKnown(
        FrameTabKind tab, ShelfAction action, string? size)
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        var call = action is ShelfAction.Download or ShelfAction.Update ? $"install {Id}" : $"resume {Id}";

        End(Tap(tab, action));

        Assert.Equal(
            size is null
                ? "Sign in first, then you can update Harbor Lights."
                : $"Once you are signed in, Paneport downloads Harbor Lights ({size}).",
            Assert.IsType<SignInViewModel>(Top).Note);
        Assert.Equal(("", 0), (Alert.Sentence, Steam.ResumeCalls));
        Assert.Equal([call], Library.Calls);

        SignIn(InstallAnswer.Accepted);

        Assert.Equal((tab, 1), (_fixture.Frame.SelectedTab, _fixture.Frame.SelectedPages.Pages.Count));
        Assert.Equal(size is null ? [call] : [call, call], Library.Calls);
        Assert.Equal("", Alert.Sentence);
    }

    [Fact]
    public void ADownloadWhoseSizeIsNotKnownWaitsForAnotherTap()
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        _fixture.Publish([Absent with { Size = null }]);

        End(Begin(Row.RunCommand));
        Assert.Equal("Sign in first, then you can download Harbor Lights.", Assert.IsType<SignInViewModel>(Top).Note);
        SignIn(InstallAnswer.Accepted);

        Assert.Same(_fixture.Shelf, Top);
        Assert.Equal([$"install {Id}"], Library.Calls);
    }

    // The download waits in the queue, and Steam refused the sign-in that was kept. It goes on however much is known of
    // its size: the player asked for it before.
    [Theory]
    [InlineData(FrameTabKind.Library, false, true, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Downloads, false, true, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Downloads, true, true, "Once you are signed in, Paneport updates Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Downloads, false, false, "Once you are signed in, Paneport downloads Harbor Lights (8.1 GB).")]
    [InlineData(FrameTabKind.Downloads, true, false, "Once you are signed in, Paneport updates Harbor Lights.")]
    public void ADownloadInTheQueueThatNeedsASignInLeadsToItAndGoesOn(
        FrameTabKind tab, bool update, bool isPlanned, string note)
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        Run(() => _fixture.SelectAsync(tab));
        PublishWaiting(DownloadWait.SignIn, update, isPlanned);

        End(Begin(tab == FrameTabKind.Downloads ? Item.RunCommand : Row.RunCommand));
        Assert.Equal(note, Assert.IsType<SignInViewModel>(Top).Note);
        SignIn(InstallAnswer.Accepted);

        Assert.Equal((tab, 1), (_fixture.Frame.SelectedTab, _fixture.Frame.SelectedPages.Pages.Count));
        Assert.Equal([$"resume {Id}", $"resume {Id}"], Library.Calls);
        Assert.Equal("", Alert.Sentence);
    }

    // Its list may be forgotten as well, so that nothing tells the size.
    [Fact]
    public void ADownloadInTheQueueOfNoKnownSizeStillGoesOnAfterTheSignIn()
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        Run(() => _fixture.SelectAsync(FrameTabKind.Downloads));
        _fixture.Publish(
            [],
            SteamSamples.Waiting(
                SteamSamples.Download(Id, Name, InstallStatus.Queued, 0) with { TotalBytes = null }, DownloadWait.SignIn));

        End(Begin(Item.RunCommand));
        Assert.Equal("Once you are signed in, Paneport downloads Harbor Lights.", Assert.IsType<SignInViewModel>(Top).Note);
        SignIn(InstallAnswer.Accepted);

        Assert.Equal([$"resume {Id}", $"resume {Id}"], Library.Calls);
    }

    // Nothing else may connect again while the app is open. A sign-in that the player opened and left takes the problem
    // away.
    [Theory]
    [InlineData(FrameTabKind.Library, SteamSessionState.Offline, "Made up.")]
    [InlineData(FrameTabKind.Downloads, SteamSessionState.Offline, "Made up.")]
    [InlineData(FrameTabKind.Downloads, SteamSessionState.SignedOut, "Made up.")]
    [InlineData(FrameTabKind.Downloads, SteamSessionState.SignedOut, null)]
    public void ADownloadInTheQueueThatNothingConnectsHasItConnectedAgain(
        FrameTabKind tab, SteamSessionState state, string? problem)
    {
        Steam.Status = new(state, SignInSaved: true, SteamTransport.None, problem);
        Library.InstallAnswer = InstallAnswer.Accepted with { Needs = SteamNeed.Connection };
        Run(() => _fixture.SelectAsync(tab));
        PublishWaiting(DownloadWait.NewTry);

        End(Begin(tab == FrameTabKind.Downloads ? Item.RunCommand : Row.RunCommand));

        Assert.Equal((1, "", 1), (Steam.ResumeCalls, Alert.Sentence, _fixture.Frame.SelectedPages.Pages.Count));
        Assert.Equal([$"resume {Id}"], Library.Calls);
    }

    [Fact]
    public void ThePageOfADownloadInTheQueueLeadsToTheSignInAndBack()
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        PublishWaiting(DownloadWait.SignIn);
        End(Begin(Row.OpenCommand));
        var page = Assert.IsType<TitlePageViewModel>(Top);

        End(Begin(page.ActCommand));
        Assert.Equal(
            "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).",
            Assert.IsType<SignInViewModel>(Top).Note);
        SignIn(InstallAnswer.Accepted);

        Assert.Same(page, Top);
        Assert.Equal([$"resume {Id}", $"resume {Id}"], Library.Calls);
    }

    // The attempt can still end well after the player turned away from it.
    [Fact]
    public void ASignInThatIsLeftTakesTheTapWithIt()
    {
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        End(Tap(FrameTabKind.Library, ShelfAction.Download));
        var page = Assert.IsType<SignInViewModel>(Top);
        End(Begin(page.UseQrCodeCommand));

        _fixture.Frame.SelectedPages.GoToRoot();
        _fixture.SignedIn();
        Steam.LastAttempt!.End(new(SignInOutcome.LoggedOn, TimeSpan.Zero, TimeSpan.Zero, Problem: null));
        _fixture.Run();

        Assert.Equal([$"install {Id}"], Library.Calls);
        Assert.Equal(ShelfAction.Download, Row.Action);
    }

    [Fact]
    public void AKeptSignInConnectsAndTheRowSaysSoUntilTheDownloadIsAskedForAgain()
    {
        var tap = TapAndWait(FrameTabKind.Library, ShelfAction.Download);
        var row = Row;
        Assert.Equal((ShelfAction.None, "Connecting to Steam"), (row.Action, row.Line));
        Assert.Equal([$"install {Id}"], Library.Calls);

        EndTheWait(tap, InstallAnswer.Accepted);

        Assert.Equal([$"install {Id}", $"install {Id}"], Library.Calls);
        Assert.Equal((ShelfAction.Download, "8.1 GB", ""), (row.Action, row.Line, Alert.Sentence));
        Assert.Same(_fixture.Shelf, Top);
    }

    [Fact]
    public void AnUpdateThatWaitsForSteamKeepsItsPlaceAmongTheDownloads()
    {
        var tap = TapAndWait(FrameTabKind.Downloads, ShelfAction.Update);
        Assert.Equal((false, "Connecting to Steam"), (Item.HasAction, Item.Line));

        EndTheWait(tap, InstallAnswer.Accepted);

        Assert.Equal((ShelfAction.Update, "Update available"), (Item.Action, Item.Line));
    }

    [Fact]
    public void SteamOutOfReachIsSaidInTheAlertAndNoSignInIsAskedFor()
    {
        EndTheWait(TapAndWait(FrameTabKind.Library, ShelfAction.Download), Lacks(SteamNeed.Connection));

        Assert.Equal(("Not downloaded", "Made-up refusal."), Alert);
        Assert.Equal((1, ShelfAction.Download), (Steam.ResumeCalls, Row.Action));
        Assert.Same(_fixture.Shelf, Top);
    }

    [Fact]
    public void ATryToConnectThatFailsEndsTheWaitAsWell()
    {
        var tap = TapAndWait(FrameTabKind.Library, ShelfAction.Download);

        Steam.ResumeGate!.SetException(new IOException("/private/path"));
        End(tap);

        Assert.Equal(("Not downloaded", "Made-up refusal."), Alert);
        Assert.Equal(ShelfAction.Download, Row.Action);
        Assert.DoesNotContain(
            _fixture.Fakes.Log.Lines, line => line.Message.Contains("private", StringComparison.Ordinal));
    }

    // Only the try shows that no sign-in is kept: the app has just started, or Steam refused the one that was. A player
    // who signs out while the download waits wants neither.
    [Theory]
    [InlineData(null, null, true)]
    [InlineData(true, "Made up.", true)]
    [InlineData(true, null, false)]
    public void ASignInThatTurnsOutNotToBeKeptIsAskedForOnTheTabOfTheTap(bool? kept, string? problem, bool asks)
    {
        Steam.Status = new(SteamSessionState.Connecting, kept, SteamTransport.None, Problem: null);
        var tap = TapAndWait(FrameTabKind.Library, ShelfAction.Download);
        Run(() => _fixture.SelectAsync(FrameTabKind.Settings));

        Steam.Status = new(SteamSessionState.SignedOut, SignInSaved: false, SteamTransport.None, problem);
        EndTheWait(tap, Lacks(SteamNeed.SignIn));

        Assert.IsNotType<SignInViewModel>(Top);
        Run(() => _fixture.SelectAsync(FrameTabKind.Library));
        Assert.Equal(asks, Top is SignInViewModel);
        Assert.Equal(("", ShelfAction.Download), (Alert.Sentence, Row.Action));
    }

    [Fact]
    public void TwoDownloadsThatWaitTogetherAskForOneSignIn()
    {
        HoldTheConnection();
        _fixture.Publish([Absent, SteamSamples.Owned(Id + 1, "Paper Harbor", size: 2_000_000_000)]);
        var taps = Task.WhenAll(Begin(Row.RunCommand), Begin(_fixture.Row("Paper Harbor").RunCommand));

        EndTheWait(taps, Lacks(SteamNeed.SignIn));

        Assert.IsType<SignInViewModel>(Top);
        Assert.Equal(2, _fixture.Frame.SelectedPages.Pages.Count);
    }

    // The library takes it, and it waits in the queue. Nothing else may connect again while the app is open.
    [Theory]
    [InlineData(SteamSessionState.Offline, 1)]
    [InlineData(SteamSessionState.Reconnecting, 0)]
    public void AResumeWithoutAConnectionAsksTheSessionToConnectAgainOnlyWhereItGaveUp(
        SteamSessionState state, int tries)
    {
        Steam.Status = new(state, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        Library.InstallAnswer = InstallAnswer.Accepted with { Needs = SteamNeed.Connection };

        End(Tap(FrameTabKind.Downloads, ShelfAction.Resume));

        Assert.Equal((tries, ""), (Steam.ResumeCalls, Alert.Sentence));
        Assert.Equal([$"resume {Id}"], Library.Calls);
    }

    // A pause has no use for a connection.
    [Fact]
    public void APauseWithoutAConnectionConnectsNothing()
    {
        Steam.Status = new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        Run(() => _fixture.SelectAsync(FrameTabKind.Downloads));
        _fixture.Publish([Absent], SteamSamples.Download(Id, Name, InstallStatus.Downloading));

        End(Begin(Item.RunCommand));

        Assert.Equal([$"pause {Id}"], Library.Calls);
        Assert.Equal(0, Steam.ResumeCalls);
    }

    [Fact]
    public void OnTheTitlesPageTheSignInLeadsBackToItAndTheDownloadGoesOn()
    {
        var page = OpenTheTitle();
        Library.InstallAnswer = Lacks(SteamNeed.SignIn);

        End(Begin(page.ActCommand));
        Assert.Equal(
            "Once you are signed in, Paneport downloads Harbor Lights (8.1 GB).",
            Assert.IsType<SignInViewModel>(Top).Note);
        SignIn(InstallAnswer.Accepted);

        Assert.Same(page, Top);
        Assert.Equal([$"install {Id}", $"install {Id}"], Library.Calls);
        Assert.Equal((TitleAction.Download, true, ""), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public void OnTheTitlesPageAKeptSignInIsWaitedForAndAFailureStandsUnderTheButton()
    {
        var page = OpenTheTitle();
        EndTheWait(BeginAndWait(page.ActCommand), Lacks(SteamNeed.Connection));
        Assert.Equal(
            (TitleAction.Download, true, false, "Made-up refusal."),
            (page.Action, page.CanAct, page.IsBusy, page.Line));

        // What the last try said makes room for what this one waits for.
        var tap = BeginAndWait(page.ActCommand);
        Assert.Equal(
            (TitleAction.Download, false, true, "Connecting to Steam"),
            (page.Action, page.CanAct, page.IsBusy, page.Line));
        EndTheWait(tap, InstallAnswer.Accepted);

        Assert.Equal((true, false, ""), (page.CanAct, page.IsBusy, page.Line));
        Assert.Equal(("", 2), (Alert.Sentence, Steam.ResumeCalls));
        Assert.Same(page, Top);
    }

    [Theory]
    [InlineData(SteamNeed.Connection)]
    [InlineData(SteamNeed.SignIn)]
    public void APageThatIsLeftDuringTheWaitLeavesTheAnswerToTheAlertOfTheLists(SteamNeed need)
    {
        var page = OpenTheTitle();
        var tap = BeginAndWait(page.ActCommand);

        _fixture.Frame.SelectedPages.GoToRoot();
        EndTheWait(tap, Lacks(need));
        if (need == SteamNeed.SignIn)
        {
            Assert.Equal("", Alert.Sentence);
            SignIn(InstallAnswer.Refused("Made-up refusal."));
        }

        Assert.Equal(("Not downloaded", "Made-up refusal."), Alert);
        Assert.Same(_fixture.Shelf, Top);
    }

    // The player signed out on another tab while the page was open, which took the game off the list.
    [Fact]
    public void APageWhoseGameLeftTheListWithASignOutLeadsToTheSignInAndBack()
    {
        _fixture.SignedIn();
        var page = OpenTheTitle();
        Steam.Status = SteamSessionStatus.Initial with { SignInSaved = false };
        ForgetTheList();
        Assert.Equal(
            (TitleAction.SignIn, true, "Sign in to Steam", LibraryTexts.SignInToInstall),
            (page.Action, page.CanAct, page.ActionText, page.Line));

        End(Begin(page.ActCommand));
        SignIn(InstallAnswer.Accepted);
        Assert.Same(page, Top);
        Assert.Equal(
            (TitleAction.Download, false, true, "Reading your library from Steam"),
            (page.Action, page.CanAct, page.IsBusy, page.Line));

        _fixture.Publish([Absent]);
        Assert.Equal((TitleAction.Download, true, "Download (8.1 GB)"), (page.Action, page.CanAct, page.ActionText));
        Assert.Empty(Library.Calls);
    }

    [Fact]
    public void APageWhoseGameIsInNoListOffersAnotherTryWhereSteamIsOutOfReach()
    {
        var page = OpenTheTitle();
        Steam.Status = new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        ForgetTheList();

        Assert.Equal(
            (TitleAction.AskSteamAgain, true, "Try again", LibraryTexts.SteamNotReached),
            (page.Action, page.CanAct, page.ActionText, page.Line));
    }

    private static InstallAnswer Lacks(SteamNeed need) => InstallAnswer.Refused("Made-up refusal.") with { Needs = need };

    // The title has a download in the queue that waits for this. The size of one is known once it was planned.
    private void PublishWaiting(DownloadWait wait, bool update = false, bool isPlanned = true)
    {
        var title = update ? SteamSamples.Installed(Id, Name) with { IsUpdatePending = true } : Absent;
        var progress = isPlanned ? 0.4 : 0;
        var download = SteamSamples.Download(Id, Name, InstallStatus.Queued, progress);
        _fixture.Publish(
            [title with { Install = InstallState.Queued(progress) }],
            SteamSamples.Waiting(
                download with { IsUpdate = update, TotalBytes = isPlanned ? download.TotalBytes : null }, wait));
    }

    // Begins a tap in this tab on a title that offers this.
    private Task Tap(FrameTabKind tab, ShelfAction action)
    {
        Run(() => _fixture.SelectAsync(tab));
        switch (action)
        {
            case ShelfAction.Download:
                _fixture.Publish([Absent]);
                break;
            case ShelfAction.Update:
                _fixture.Publish([SteamSamples.Installed(Id, Name) with { IsUpdatePending = true }]);
                break;
            default:
                var (install, status) = action == ShelfAction.Resume
                    ? (InstallState.Paused(0.4), InstallStatus.Paused)
                    : (InstallState.Failed(0.4), InstallStatus.Failed);
                _fixture.Publish([Absent with { Install = install }], SteamSamples.Download(Id, Name, status, 0.4));
                break;
        }

        return Begin(tab == FrameTabKind.Downloads ? Item.RunCommand : Row.RunCommand);
    }

    // The same with a sign-in that is kept and a connection that is held: the tap waits for it.
    private Task TapAndWait(FrameTabKind tab, ShelfAction action)
    {
        HoldTheConnection();
        return Waits(Tap(tab, action));
    }

    private Task BeginAndWait(ICommand command)
    {
        HoldTheConnection();
        return Waits(Begin(command));
    }

    private void HoldTheConnection()
    {
        Library.InstallAnswer = Lacks(SteamNeed.Connection);
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private Task Waits(Task tap)
    {
        _fixture.Run();
        Assert.False(tap.IsCompleted);
        return tap;
    }

    // The try to connect ends, and the library then answers this.
    private void EndTheWait(Task tap, InstallAnswer answer)
    {
        Library.InstallAnswer = answer;
        Steam.ResumeGate!.SetResult();
        End(tap);
    }

    // The player signs in on the page that shows, and the library then answers this.
    private void SignIn(InstallAnswer answer)
    {
        var page = Assert.IsType<SignInViewModel>(Top);
        End(Begin(page.UseQrCodeCommand));
        _fixture.SignedIn();
        Library.InstallAnswer = answer;
        Steam.LastAttempt!.End(new(SignInOutcome.LoggedOn, TimeSpan.Zero, TimeSpan.Zero, Problem: null));
        _ui.RunUntil(() => Top != page, TestContext.Current.CancellationToken);
        _fixture.Run();
    }

    // As after a sign-out, or before the first list.
    private void ForgetTheList()
    {
        Library.Publish(SteamLibraryState.Empty);
        _fixture.Run();
    }

    private TitlePageViewModel OpenTheTitle()
    {
        _fixture.Publish([Absent]);
        End(Begin(Row.OpenCommand));
        return Assert.IsType<TitlePageViewModel>(Top);
    }

    private Task Begin(ICommand command) => _ui.Begin(() =>
    {
        command.Execute(null);
        return (command as CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)?.ExecutionTask ?? Task.CompletedTask;
    });

    private void Run(Func<Task> work) => End(_ui.Begin(work));

    // Everything runs on the one UI thread, as in the app.
    private void End(Task work)
    {
        _ui.RunUntil(() => work.IsCompleted, TestContext.Current.CancellationToken);
        Assert.Null(work.Exception);
        _fixture.Run();
    }
}
