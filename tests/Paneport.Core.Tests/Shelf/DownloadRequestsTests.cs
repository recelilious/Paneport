// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SteamTitle Absent => SteamSamples.Owned(Id, Name, size: 8_100_000_000);

    private static SteamTitle Outdated => SteamSamples.Installed(Id, Name) with { IsUpdatePending = true };

    private static InstallAnswer Lacks(SteamNeed need) => InstallAnswer.Refused("Made-up refusal.") with { Needs = need };

    private FakeSteamService Steam => _fixture.Fakes.Steam;

    private PageViewModel Top => _fixture.Frame.SelectedPages.Top;

    private DownloadItemViewModel Item => Assert.Single(Assert.Single(((DownloadsPageViewModel)Top).Groups).Rows);

    // A tap somewhere on a title in this state, and what it asks the library for.
    private async Task<string> TapAsync(FrameTabKind tab, ShelfAction action)
    {
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(tab);
        var status = action == ShelfAction.Resume ? InstallStatus.Paused : InstallStatus.Failed;
        switch (action)
        {
            case ShelfAction.Download:
                _fixture.Publish([Absent]);
                break;
            case ShelfAction.Update:
                _fixture.Publish([Outdated]);
                break;
            default:
                var install = status == InstallStatus.Paused ? InstallState.Paused(0.4) : InstallState.Failed(0.4);
                _fixture.Publish([Absent with { Install = install }], SteamSamples.Download(Id, Name, status, 0.4));
                break;
        }

        var row = tab == FrameTabKind.Downloads ? Item.RunCommand : _fixture.Row(Name).RunCommand;
        await row.ExecuteAsync(null);
        return action is ShelfAction.Download or ShelfAction.Update ? $"install {Id}" : $"resume {Id}";
    }

    // The player signs in on the page that shows. Its end comes from another thread.
    private void SignIn()
    {
        var page = Assert.IsType<SignInViewModel>(Top);
        page.UseQrCodeCommand.Execute(null);
        _fixture.SignedIn();
        _fixture.Library.InstallAnswer = InstallAnswer.Accepted;
        Steam.LastAttempt!.End(new(SignInOutcome.LoggedOn, TimeSpan.Zero, TimeSpan.Zero, Problem: null));
        Until(() => Top != page);
    }

    private void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(
        () =>
        {
            _fixture.Run();
            return done();
        },
        TimeSpan.FromSeconds(10)));

    // The size of an update is known only once it has begun, so it waits for another tap.
    [Theory]
    [InlineData(FrameTabKind.Library, ShelfAction.Download, "Once you are signed in, Paneport downloads Harbor Lights (8.1 GB).")]
    [InlineData(FrameTabKind.Library, ShelfAction.Resume, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Library, ShelfAction.Retry, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Library, ShelfAction.Update, null)]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Resume, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Retry, "Once you are signed in, Paneport downloads Harbor Lights (4.9 GB).")]
    [InlineData(FrameTabKind.Downloads, ShelfAction.Update, null)]
    public async Task WithoutAKeptSignInTheTapLeadsToOneAndBackAndGoesOnWhereItsSizeIsKnown(
        FrameTabKind tab, ShelfAction action, string? goesOn)
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.SignIn);

        var call = await TapAsync(tab, action);

        Assert.Equal(goesOn ?? "Sign in first, then you can update Harbor Lights.", Assert.IsType<SignInViewModel>(Top).Note);
        Assert.Equal(("", 0), (_fixture.Shelf.Refusal, Steam.ResumeCalls));
        Assert.Equal([call], _fixture.Library.Calls);

        SignIn();

        Assert.Equal((tab, 1), (_fixture.Frame.SelectedTab, _fixture.Frame.SelectedPages.Pages.Count));
        Assert.Equal(goesOn is null ? [call] : [call, call], _fixture.Library.Calls);
        Assert.Equal("", _fixture.Shelf.Refusal);
    }

    [Fact]
    public async Task ASignInThatIsLeftTakesTheTapWithIt()
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        var call = await TapAsync(FrameTabKind.Library, ShelfAction.Download);

        _fixture.Frame.SelectedPages.GoToRoot();
        _fixture.SignedIn();
        _fixture.Run();

        Assert.Equal([call], _fixture.Library.Calls);
        Assert.Equal(ShelfAction.Download, _fixture.Row(Name).Action);
    }

    // The answer of the library is that of a session that connects or is offline; only how the connection ends differs.
    [Fact]
    public async Task AKeptSignInConnectsAndTheRowSaysSoUntilTheDownloadIsAskedForAgain()
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tap = TapAsync(FrameTabKind.Library, ShelfAction.Download);
        Until(() => Steam.ResumeCalls == 1);
        var row = _fixture.Row(Name);
        Assert.Equal((ShelfAction.None, "Connecting to Steam"), (row.Action, row.Line));
        _fixture.Library.InstallAnswer = InstallAnswer.Accepted;
        Steam.ResumeGate.SetResult();
        var call = await tap;

        Assert.Equal([call, call], _fixture.Library.Calls);
        Assert.Equal((ShelfAction.Download, "8.1 GB", ""), (row.Action, row.Line, _fixture.Shelf.Refusal));
        Assert.IsNotType<SignInViewModel>(Top);
    }

    [Fact]
    public async Task AnUpdateThatWaitsForSteamKeepsItsPlaceAmongTheDownloads()
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tap = TapAsync(FrameTabKind.Downloads, ShelfAction.Update);
        Until(() => Steam.ResumeCalls == 1);
        Assert.Equal((false, "Connecting to Steam"), (Item.HasAction, Item.Line));
        Steam.ResumeGate.SetResult();
        await tap;

        Assert.Equal((ShelfAction.Update, "Update available"), (Item.Action, Item.Line));
    }

    [Fact]
    public async Task SteamOutOfReachIsSaidInTheAlertAndNoSignInIsAskedFor()
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);

        var call = await TapAsync(FrameTabKind.Library, ShelfAction.Download);

        Assert.Equal(("Not downloaded", "Made-up refusal."), (_fixture.Shelf.RefusalTitle, _fixture.Shelf.Refusal));
        Assert.Equal((1, ShelfAction.Download), (Steam.ResumeCalls, _fixture.Row(Name).Action));
        Assert.Equal([call, call], _fixture.Library.Calls);
        Assert.Same(_fixture.Shelf, Top);
    }

    // The app has just started, or Steam refused the sign-in that was kept: only the try shows that there is none.
    [Fact]
    public async Task ASignInThatTurnsOutNotToBeKeptIsAskedForOnThePageOfTheTap()
    {
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tap = TapAsync(FrameTabKind.Library, ShelfAction.Download);
        Until(() => Steam.ResumeCalls == 1);
        await _fixture.SelectAsync(FrameTabKind.Settings);

        _fixture.Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        Steam.ResumeGate.SetResult();
        await tap;

        Assert.IsNotType<SignInViewModel>(Top);
        await _fixture.SelectAsync(FrameTabKind.Library);
        Assert.IsType<SignInViewModel>(Top);
    }

    [Fact]
    public async Task TwoDownloadsThatWaitTogetherAskForOneSignIn()
    {
        await _fixture.ShowAsync();
        _fixture.Publish([Absent, SteamSamples.Owned(Id + 1, "Paper Harbor", size: 2_000_000_000)]);
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var taps = Task.WhenAll(
            _fixture.Row(Name).RunCommand.ExecuteAsync(null), _fixture.Row("Paper Harbor").RunCommand.ExecuteAsync(null));

        _fixture.Library.InstallAnswer = Lacks(SteamNeed.SignIn);
        Steam.ResumeGate.SetResult();
        await taps;

        Assert.IsType<SignInViewModel>(Top);
        Assert.Equal(2, _fixture.Frame.SelectedPages.Pages.Count);
    }

    // The library takes it, and it waits in the queue. Nothing else would connect again while the app is open.
    [Theory]
    [InlineData(SteamSessionState.Offline, 1)]
    [InlineData(SteamSessionState.Reconnecting, 0)]
    public async Task AResumeWithoutAConnectionAsksTheSessionToConnectAgainOnlyWhereItGaveUp(
        SteamSessionState state, int tries)
    {
        Steam.Status = new(state, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        _fixture.Library.InstallAnswer = InstallAnswer.Accepted with { Needs = SteamNeed.Connection };

        var call = await TapAsync(FrameTabKind.Downloads, ShelfAction.Resume);

        Assert.Equal((tries, ""), (Steam.ResumeCalls, _fixture.Shelf.Refusal));
        Assert.Equal([call], _fixture.Library.Calls);
    }

    // A pause has no use for a connection.
    [Fact]
    public async Task APauseWithoutAConnectionConnectsNothing()
    {
        Steam.Status = new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(FrameTabKind.Downloads);
        _fixture.Publish([Absent], SteamSamples.Download(Id, Name, InstallStatus.Downloading));

        await Item.RunCommand.ExecuteAsync(null);

        Assert.Equal([$"pause {Id}"], _fixture.Library.Calls);
        Assert.Equal(0, Steam.ResumeCalls);
    }

    [Fact]
    public async Task OnTheTitlesPageTheSignInLeadsBackToItAndTheDownloadGoesOn()
    {
        var page = await OpenTheTitleAsync();
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.SignIn);

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal("Once you are signed in, Paneport downloads Harbor Lights (8.1 GB).", Assert.IsType<SignInViewModel>(Top).Note);
        SignIn();

        Assert.Same(page, Top);
        Assert.Equal([$"install {Id}", $"install {Id}"], _fixture.Library.Calls);
        Assert.Equal((TitleAction.Download, true, ""), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task OnTheTitlesPageAKeptSignInIsWaitedForAndAFailureStandsUnderTheButton()
    {
        var page = await OpenTheTitleAsync();
        _fixture.Library.InstallAnswer = Lacks(SteamNeed.Connection);
        await page.ActCommand.ExecuteAsync(null);
        _fixture.Run();
        Assert.Equal(
            (TitleAction.Download, true, false, "Made-up refusal."),
            (page.Action, page.CanAct, page.IsBusy, page.Line));

        // What the last try said makes room for what this one waits for.
        Steam.ResumeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tap = page.ActCommand.ExecuteAsync(null);
        Until(() => page.IsBusy);
        Assert.Equal(
            (TitleAction.Download, false, "Connecting to Steam"), (page.Action, page.CanAct, page.Line));
        _fixture.Library.InstallAnswer = InstallAnswer.Accepted;
        Steam.ResumeGate.SetResult();
        await tap;
        _fixture.Run();

        Assert.Equal((2, true, false, ""), (Steam.ResumeCalls, page.CanAct, page.IsBusy, page.Line));
        Assert.Same(page, Top);
    }

    // The player signed out on another tab while the page was open, which took the game off the list.
    [Fact]
    public async Task APageWhoseGameLeftTheListWithASignOutLeadsToTheSignInAndBack()
    {
        _fixture.SignedIn();
        var page = await OpenTheTitleAsync();
        Steam.Status = SteamSessionStatus.Initial with { SignInSaved = false };
        _fixture.Library.Publish(SteamLibraryState.Empty);
        _fixture.Run();
        Assert.Equal(
            (TitleAction.SignIn, true, "Sign in to Steam", LibraryTexts.SignInToInstall),
            (page.Action, page.CanAct, page.ActionText, page.Line));

        await page.ActCommand.ExecuteAsync(null);
        SignIn();
        _fixture.Run();
        Assert.Same(page, Top);
        Assert.Equal(
            (TitleAction.Download, false, true, "Reading your library from Steam"),
            (page.Action, page.CanAct, page.IsBusy, page.Line));

        _fixture.Publish([Absent]);
        Assert.Equal((TitleAction.Download, true, "Download (8.1 GB)"), (page.Action, page.CanAct, page.ActionText));
        Assert.Empty(_fixture.Library.Calls);
    }

    [Fact]
    public async Task APageWhoseGameIsInNoListOffersAnotherTryWhereSteamIsOutOfReach()
    {
        var page = await OpenTheTitleAsync();
        Steam.Status = new(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: "Made up.");
        _fixture.Library.Publish(SteamLibraryState.Empty);
        _fixture.Run();

        Assert.Equal(
            (TitleAction.AskSteamAgain, true, "Try again", LibraryTexts.SteamNotReached),
            (page.Action, page.CanAct, page.ActionText, page.Line));
    }

    private async Task<TitlePageViewModel> OpenTheTitleAsync()
    {
        await _fixture.ShowAsync();
        _fixture.Publish([Absent]);
        await _fixture.Row(Name).OpenCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10), Token);
        _fixture.Run();
        return Assert.IsType<TitlePageViewModel>(Top);
    }
}
