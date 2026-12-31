// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The first start (<c>docs/design/native-pages.md</c>).</summary>
public sealed class FirstStartTests : IDisposable
{
    private const uint Id = 4_100_000_100;

    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public FirstStartTests() => _fixture.Fakes.Games = _games.Games;

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task ANewPhoneSeesItAndItIsWrittenAsBegun()
    {
        var saved = AppSettings.Default with { Locale = "de-DE", ShelfView = ShelfView.Covers };
        _fixture.Fakes.Settings.Saved = saved;
        NothingSaved();

        var page = await OpenAsync();

        Assert.Equal(saved with { FirstStart = FirstStartProgress.Begun }, _fixture.Fakes.Settings.Saved);
        Assert.Equal(("Welcome to Paneport", "Play the games of your PC on your iPhone. Three steps, and only once."), (page.Header, page.Introduction));

        page.Later.Command.Execute(null);

        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Equal(saved with { FirstStart = FirstStartProgress.Done }, _fixture.Fakes.Settings.Saved);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
    }

    // S8.5.23: every phone has the check program, so it is no sign of a phone that was set up, and no first step done.
    [Fact]
    public async Task TheCheckProgramDoesNotCount()
    {
        _fixture.Added.Add(ShelfFixture.Check);
        NothingSaved();

        var page = await OpenAsync();

        Assert.Equal("Sign in to Steam", page.MainButton.Text);
    }

    [Theory]
    [InlineData(FirstStartProgress.Done, false)]
    [InlineData(FirstStartProgress.Begun, true)]
    public async Task TheStoredProgressCountsBeforeWhatThePhoneHolds(FirstStartProgress stored, bool shown)
    {
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { FirstStart = stored };
        _fixture.SignedIn();
        _fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));

        await _fixture.ShowAsync();

        Assert.Equal(shown, _fixture.Frame.FirstStart is not null);
    }

    [Theory]
    [InlineData("signed in")]
    [InlineData("saved sign-in")]
    [InlineData("on the phone")]
    [InlineData("added")]
    public async Task APhoneThatWasSetUpDoesNotSeeIt(string what)
    {
        NothingSaved();
        switch (what)
        {
            case "signed in":
                _fixture.SignedIn();
                break;
            case "saved sign-in":
                _fixture.Fakes.Steam.Status = _fixture.Fakes.Steam.Status with { SignInSaved = true };
                break;
            case "on the phone":
                _fixture.Library.Publish(SteamSamples.State([SteamSamples.Installed(Id, "Alpha")]));
                break;
            default:
                _fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard", gone: true));
                break;
        }

        await _fixture.ShowAsync();

        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Equal(0, _fixture.Fakes.Settings.SaveCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItWaitsUntilTheServiceSaysWhetherASignInIsSaved(bool saved)
    {
        await _fixture.ShowAsync();
        Assert.Null(_fixture.Frame.FirstStart);

        _fixture.Fakes.Steam.Status = _fixture.Fakes.Steam.Status with { SignInSaved = saved };
        _fixture.Run();

        Assert.Equal(!saved, _fixture.Frame.FirstStart is not null);
    }

    [Fact]
    public async Task ItComesOverTheShelfWhereverThePlayerWentMeanwhile()
    {
        await _fixture.ShowAsync();
        await _fixture.Shelf.SignInCommand.ExecuteAsync(null);
        await _fixture.SelectAsync(FrameTabKind.Settings);

        NothingSaved();
        _fixture.Run();

        Assert.NotNull(_fixture.Frame.FirstStart);
        Assert.Equal(FrameTabKind.Library, _fixture.Frame.SelectedTab);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task ProgramsThatCannotBeListedGiveNoFirstStart()
    {
        NothingSaved();
        _fixture.Programs.Failure = new IOException("made up");

        await _fixture.ShowAsync();

        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Equal(0, _fixture.Fakes.Settings.SaveCount);
    }

    [Fact]
    public async Task ItIsDecidedOnlyOnce()
    {
        NothingSaved();
        var page = await OpenAsync();
        page.Later.Command.Execute(null);

        NothingSaved();
        await _fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        _fixture.Run();

        Assert.Null(_fixture.Frame.FirstStart);
    }

    [Fact]
    public async Task APhoneWithNeitherALibraryNorAWayToAddGetsNone()
    {
        _fixture.Fakes.UseSteamLibrary = false;
        _fixture.Fakes.Games = null;
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { FirstStart = FirstStartProgress.Begun };

        await _fixture.ShowAsync();

        Assert.Null(_fixture.Frame.FirstStart);
    }

    [Fact]
    public async Task TheThreeStepsGoInOrderWithTheirButtons()
    {
        NothingSaved();
        var page = await OpenAsync();
        Assert.Equal([1, 2, 3], page.Steps.Select(step => step.Number));
        Assert.Equal(["Bring your games in", "Set up the helper apps", "Choose a game"], page.Steps.Select(step => step.Name));
        Assert.Equal("Sign in to Steam, or add a program from a file.", page.Steps[0].Detail);
        AssertStep(page, "Current Open Open", "Sign in to Steam", "Add a program from a file");

        _fixture.SignedIn();
        _fixture.Run();
        AssertStep(page, "Done Current Open", "The helper apps are set up", "Why are they needed?");

        page.MainButton.Command.Execute(null);
        AssertStep(page, "Done Done Current", "Go to the library", null);

        _fixture.Fakes.Steam.SignInState = SteamSignInState.SignedOut;
        NothingSaved();
        _fixture.Run();
        AssertStep(page, "Current Done Open", "Sign in to Steam", "Add a program from a file");

        _fixture.SignedIn();
        _fixture.Run();
        page.MainButton.Command.Execute(null);
        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Equal(FirstStartProgress.Done, _fixture.Fakes.Settings.Saved!.FirstStart);
    }

    [Theory]
    [InlineData(SteamSessionState.Connecting)]
    [InlineData(SteamSessionState.Offline)]
    public async Task AKeptSignInDoesTheFirstStepWhileTheSessionIsNotUp(SteamSessionState state)
    {
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { FirstStart = FirstStartProgress.Begun };
        _fixture.Fakes.Steam.Status = SteamSessionStatus.Initial with { State = state, SignInSaved = true };

        var page = await OpenAsync();

        AssertStep(page, "Done Current Open", "The helper apps are set up", "Why are they needed?");
    }

    [Fact]
    public async Task APageAtTheSecondStepStaysThereWhileTheSessionConnectsAgain()
    {
        NothingSaved();
        var page = await OpenAsync();
        _fixture.SignedIn();
        _fixture.Run();
        AssertStep(page, "Done Current Open", "The helper apps are set up", "Why are they needed?");

        _fixture.Fakes.Steam.SignInState = SteamSignInState.SignedOut;
        _fixture.Fakes.Steam.Status = _fixture.Fakes.Steam.Status with { State = SteamSessionState.Connecting };
        _fixture.Run();

        AssertStep(page, "Done Current Open", "The helper apps are set up", "Why are they needed?");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task NotNowEndsItAtALaterStepToo(int step)
    {
        NothingSaved();
        var page = await OpenAsync();
        _fixture.SignedIn();
        _fixture.Run();
        if (step == 3)
        {
            page.MainButton.Command.Execute(null);
        }

        page.Later.Command.Execute(null);

        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Equal(FirstStartProgress.Done, _fixture.Fakes.Settings.Saved!.FirstStart);
    }

    [Fact]
    public async Task ATitleThatArrivesDoesTheFirstStep()
    {
        NothingSaved();
        var page = await OpenAsync();

        _fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);

        Assert.Equal(FirstStartStepState.Done, page.Steps[0].State);

        // A check mark says nothing to a screen reader.
        Assert.Equal("Done. Sign in to Steam, or add a program from a file.", page.Steps[0].SpokenDetail);
        Assert.Equal(page.Steps[1].Detail, page.Steps[1].SpokenDetail);
    }

    [Fact]
    public async Task ItEndsAtTheShelfAlsoAfterAProgramWasAdded()
    {
        NothingSaved();
        _fixture.Fakes.ImportedTitles = _games.Workspace.Library;
        _games.Workspace.InImport("Orchard", "clean");
        var page = await OpenAsync();
        var library = _fixture.Frame.SelectedPages;
        page.SecondButton!.Command.Execute(null);
        var adding = _fixture.Shelf.Adding!;
        await adding.ChooseCommand.ExecuteAsync(Assert.Single(adding.Folders));
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        library.TopChanged += (_, _) => opened.TrySetResult();
        await adding.ImportCommand.ExecuteAsync(null);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal("Orchard", library.Top.Header);
        AssertStep(page, "Done Current Open", "The helper apps are set up", "Why are they needed?");

        page.MainButton.Command.Execute(null);
        page.MainButton.Command.Execute(null);

        Assert.Null(_fixture.Frame.FirstStart);
        Assert.Same(_fixture.Shelf, library.Top);
        Assert.Equal(["Orchard"], _fixture.OnDevice);
    }

    [Fact]
    public async Task WithoutASteamLibraryAddingIsTheOnlyWay()
    {
        _fixture.Fakes.UseSteamLibrary = false;

        var page = await OpenAsync();

        AssertStep(page, "Current Open Open", "Add a program from a file", null);
    }

    [Fact]
    public async Task WithoutAWayToAddThereIsNoSecondButton()
    {
        _fixture.Fakes.Games = null;
        NothingSaved();

        var page = await OpenAsync();

        AssertStep(page, "Current Open Open", "Sign in to Steam", null);
    }

    [Fact]
    public async Task TheSignInAndTheHelpOpenOnItsOwnPagesAndAddingIsTheShelfs()
    {
        NothingSaved();
        var page = await OpenAsync();
        var pages = _fixture.Frame.FirstStart!;

        page.MainButton.Command.Execute(null);
        Assert.IsType<SignInViewModel>(pages.Top);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
        pages.GoBackFrom(pages.Top);

        page.SecondButton!.Command.Execute(null);
        Assert.NotNull(_fixture.Shelf.Adding);
        _fixture.Shelf.CloseAddingCommand.Execute(null);

        _fixture.SignedIn();
        _fixture.Run();
        page.SecondButton!.Command.Execute(null);
        Assert.IsType<HelpPageViewModel>(pages.Top);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task ItIsShownAndHiddenWithTheFrameAndCatchesUp()
    {
        NothingSaved();
        var page = await OpenAsync();
        Assert.Equal(1, _fixture.Fakes.Time.ActiveTimers);

        _fixture.Frame.Hide();
        Assert.Equal((0, 0), (_fixture.Fakes.Time.ActiveTimers, _fixture.Library.Listeners));
        _fixture.SignedIn();
        _fixture.Run();
        Assert.Equal(FirstStartStepState.Current, page.Steps[0].State);
        await _fixture.ShowAsync();
        Assert.Equal(FirstStartStepState.Done, page.Steps[0].State);

        // Once ended, the shelf alone follows its sources.
        page.Later.Command.Execute(null);
        _fixture.Frame.Hide();
        Assert.Equal((0, 0), (_fixture.Fakes.Time.ActiveTimers, _fixture.Library.Listeners));
    }

    [Fact]
    public async Task ItIsChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();
        NothingSaved();

        var page = await OpenAsync();

        Assert.Equal(("欢迎使用 Paneport", "接入你的游戏", "以后再说"), (page.Header, page.Steps[0].Name, page.Later.Text));
        Assert.Equal("登录 Steam", page.MainButton.Text);
    }

    private static void AssertStep(FirstStartViewModel page, string states, string main, string? second)
    {
        Assert.Equal(states, string.Join(' ', page.Steps.Select(step => step.State)));
        Assert.Equal((main, second), (page.MainButton.Text, page.SecondButton?.Text));
    }

    // The service has looked and found no saved sign-in.
    private void NothingSaved() => _fixture.Fakes.Steam.Status = SteamSessionStatus.Initial with { SignInSaved = false };

    private async Task<FirstStartViewModel> OpenAsync()
    {
        await _fixture.ShowAsync();
        return Assert.IsType<FirstStartViewModel>(_fixture.Frame.FirstStart!.Top);
    }
}
