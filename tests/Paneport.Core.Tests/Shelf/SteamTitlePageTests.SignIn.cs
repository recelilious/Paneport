// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// What the button does for a game that starts only while the player's list has it, where the list
// does not (start-without-steam.md section 6): it asks for a sign-in only where none is kept.
public sealed partial class SteamTitlePageTests
{
    // The game's files are on the phone, and no list was read since a sign-out.
    private static SteamLibraryState WithoutAList => SteamSamples.State([NotInTheList]) with { SyncedAt = null };

    // The last two are a sign-out that could not delete the sign-in, and a sign-in that never ended.
    [Theory]
    [InlineData(SteamSessionState.SignedOut, false)]
    [InlineData(SteamSessionState.SigningOut, true)]
    [InlineData(SteamSessionState.SignedOut, true)]
    [InlineData(SteamSessionState.Offline, false)]
    public async Task APlayerWithoutAKeptSignInSignsInFromTheButton(SteamSessionState state, bool saved)
    {
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        _fixture.Steam.Status = SteamSessionStatus.Initial with { State = state, SignInSaved = saved, SignOutFailed = saved };

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.SignIn, true, "Sign in to Steam", TitlePageTexts.SignInToTry),
            (page.Action, page.CanAct, page.ActionText, page.Line));
        Assert.Equal((false, false), (page.IsBusy, page.HasSection));
        await page.ActCommand.ExecuteAsync(null);
        Assert.IsType<SignInViewModel>(Assert.Single(_fixture.Navigator.Pushed));
        Assert.Equal((null, GameLaunchPhase.Idle, 0), (page.Question, _games.Controller.Phase, _asksOfSteam));
    }

    // The last one is an app that starts and has yet to look for a kept sign-in.
    [Theory]
    [InlineData(SteamSessionState.Connecting, true)]
    [InlineData(SteamSessionState.LoggingOn, true)]
    [InlineData(SteamSessionState.Reconnecting, true)]
    [InlineData(SteamSessionState.SignedOut, null)]
    public async Task AKeptSignInThatConnectsIsWaitedFor(SteamSessionState state, bool? saved)
    {
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        _fixture.Steam.Status = SteamSessionStatus.Initial with { State = state, SignInSaved = saved };

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.Start, false, true, "Connecting to Steam"),
            (page.Action, page.CanAct, page.IsBusy, page.Line));
    }

    // Without a network, after another client took the session, and after the player opened a new sign-in and left it.
    [Theory]
    [InlineData(SteamSessionState.Offline, "Made up.")]
    [InlineData(SteamSessionState.SignedOut, "Made up.")]
    [InlineData(SteamSessionState.SignedOut, null)]
    public async Task AKeptSignInThatIsCutOffOffersAnotherTryAndNoNewSignIn(SteamSessionState state, string? problem)
    {
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        _fixture.Steam.Status = new(state, SignInSaved: true, SteamTransport.None, problem);

        var page = await OpenAsync();

        await TriesAgainAsync(page);
    }

    [Fact]
    public async Task AListThatCouldNotBeReadOffersAnotherTry()
    {
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList with { SyncProblem = "Made up." });
        _fixture.SignedIn();

        var page = await OpenAsync();

        await TriesAgainAsync(page);
    }

    // Start on the shelf was tapped while the app still started and iOS had emptied the list.
    [Fact]
    public async Task ThePageFollowsTheSessionAndTheListAndThenGoesOnWithTheStart()
    {
        await TriableAsync();
        _fixture.Library.Publish(WithoutAList);
        _fixture.Steam.Status = SteamSessionStatus.Initial;
        var page = await OpenAsync(mayStart: () => true);
        Assert.Equal((true, "Connecting to Steam", null), (page.IsBusy, page.Line, page.Question));

        _fixture.Steam.Status = SteamSessionStatus.Initial with { State = SteamSessionState.Connecting, SignInSaved = true };
        _fixture.Dispatcher.RunPending();
        Assert.True(page.IsBusy);

        _fixture.SignedIn();
        _fixture.Dispatcher.RunPending();
        Assert.Equal((true, "Reading your library from Steam", null), (page.IsBusy, page.Line, page.Question));

        _fixture.Publish(WithoutAList with { IsSyncing = true });
        Assert.True(page.IsBusy);

        _fixture.Publish(SteamSamples.State([Installed]));
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);
        Assert.Equal((TitleAction.Start, true, "Try it"), (page.Action, page.CanAct, page.Question?.YesText));
    }

    [Fact]
    public async Task APageThatIsLeftLetsGoOfTheSession()
    {
        await TriableAsync();
        var before = _fixture.Steam.Listeners;
        var page = await OpenAsync();
        Assert.Equal(before + 1, _fixture.Steam.Listeners);

        page.NotifyHidden();

        Assert.Equal(before, _fixture.Steam.Listeners);
    }

    private async Task TriesAgainAsync(TitlePageViewModel page)
    {
        Assert.Equal(
            (TitleAction.AskSteamAgain, true, "Try again", TitlePageTexts.ListOutOfReach),
            (page.Action, page.CanAct, page.ActionText, page.Line));
        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((1, null, GameLaunchPhase.Idle), (_asksOfSteam, page.Question, _games.Controller.Phase));
        Assert.Empty(_fixture.Navigator.Pushed);
    }
}
