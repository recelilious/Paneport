// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The sheet that prepares the phone before a game, and how the frame brings it.</summary>
public sealed class PreparationViewModelTests : IDisposable
{
    private const uint Id = 4_100_000_200;

    private readonly SteamGameFixture _games = new();
    private readonly FakePresence _presence = new();
    private readonly FrameViewModel _frame;

    public PreparationViewModelTests()
    {
        var fakes = _games.Fakes;
        fakes.Games = _games.Games;
        fakes.Settings.Saved = AppSettings.Default with { FirstStart = FirstStartProgress.Done };
        _games.JitOff();
        _frame = new FrameViewModel(
            new AppServices(
                fakes.Host, fakes.Library, fakes.Steam, fakes.Settings, fakes.UserDefaults, fakes.Tokens, fakes.Log, fakes.ToDiagnosticsSources(), fakes.Jit)
            {
                Games = _games.Games,
                Presence = _presence,
            },
            fakes.Dispatcher,
            fakes.Time);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakeRuntimeHost Host => _games.Fakes.Host;

    private FakeUrlOpener Opener => _games.Fakes.UrlOpener;

    private GameSessionController Controller => _games.Controller;

    private bool Worked => _games.Fakes.Settings.Saved!.PreparationWorked;

    private PreparationViewModel Page => Assert.IsType<PreparationViewModel>(_frame.Preparation?.Pages[0]);

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task ItAsksFirstAndLeadsOnThroughTheStatesOfTheRequest()
    {
        await NeedJitAsync();
        var page = Page;
        AssertStep(page, PreparationStep.Asks, "Get ready to play", "Continue", null);
        Assert.StartsWith("The screen switches to the helper app", page.Text, StringComparison.Ordinal);
        Assert.Equal(("Get ready to play", "Not now", false), (page.Header, page.Later.Text, page.IsWaiting));
        Assert.Empty(Opener.Opened);

        var answer = Opener.Gate = new TaskCompletionSource<bool>();
        page.MainButton!.Command.Execute(null);
        AssertStep(page, PreparationStep.Waits, "Get ready to play", null, null);
        Assert.True(page.IsWaiting);
        answer.SetResult(true);
        AssertStep(page, PreparationStep.Waits, "Get ready to play", null, null);
        Assert.Single(Opener.Opened);

        // No game before the last state.
        foreach (var state in new[] { JitState.DebuggerAttached, JitState.Requesting, JitState.WaitingDetach, JitState.Verifying })
        {
            Become(state);
            AssertStep(page, PreparationStep.Works, "Getting ready", null, null);
        }

        Assert.True(page.IsWaiting);
        Assert.False(Worked);
        Assert.Empty(_games.Session.Calls);
    }

    [Fact]
    public async Task ARefusedOpeningOffersAnotherTryAndTheHelp()
    {
        await NeedJitAsync();
        Opener.Result = false;

        Page.MainButton!.Command.Execute(null);

        AssertStep(Page, PreparationStep.NotOpened, "StikDebug did not open", "Try again", "More help");

        Opener.Result = true;
        Page.MainButton!.Command.Execute(null);

        AssertStep(Page, PreparationStep.Waits, "Get ready to play", null, null);
        Assert.Equal(2, Opener.Opened.Count);
    }

    [Fact]
    public async Task AFailureOfAnEarlierSheetDoesNotShowBeforeThisOneAsked()
    {
        Opener.Result = false;
        await _games.Fakes.Jit.EnableAsync();

        await NeedJitAsync();

        AssertStep(Page, PreparationStep.Asks, "Get ready to play", "Continue", null);
    }

    [Fact]
    public async Task NotConnectedComesAfterTenSecondsInFrontSinceTheAnswer()
    {
        await NeedJitAsync();
        var answer = Opener.Gate = new TaskCompletionSource<bool>();
        Page.MainButton!.Command.Execute(null);
        Tick(TimeSpan.FromSeconds(20));
        answer.SetResult(true);

        Tick(TimeSpan.FromSeconds(9));
        Assert.Equal(PreparationStep.Waits, Page.Step);
        Tick(TimeSpan.FromSeconds(1));

        AssertStep(Page, PreparationStep.NotConnected, "Not connected yet", "Try again", "More help");
        Assert.False(Page.IsWaiting);
    }

    [Fact]
    public async Task TheTenSecondsCountOnlyInFrontAndBeginAnewOnAReturn()
    {
        await NeedJitAsync();
        Page.MainButton!.Command.Execute(null);
        Tick(TimeSpan.FromSeconds(8));
        _presence.Become(AppPresence.Background);
        var notes = Host.JitCalls.Count;
        Tick(TimeSpan.FromSeconds(60));
        Assert.Equal(PreparationStep.Waits, Page.Step);
        Assert.Equal(notes, Host.JitCalls.Count);

        _presence.Become(AppPresence.Active);
        Tick(TimeSpan.FromSeconds(9));
        Assert.Equal(PreparationStep.Waits, Page.Step);
        Assert.True(Host.JitCalls.Count > notes);
        Tick(TimeSpan.FromSeconds(1));

        Assert.Equal(PreparationStep.NotConnected, Page.Step);
    }

    // The sheet says to look after LocalDevVPN, which takes the player out of Paneport.
    [Fact]
    public async Task OnceItSaysNotConnectedAWayOutAndBackKeepsTheButton()
    {
        await NeedJitAsync();
        Page.MainButton!.Command.Execute(null);
        Tick(TimeSpan.FromSeconds(10));
        var steps = new List<PreparationStep>();
        Page.PropertyChanged += (_, _) => steps.Add(Page.Step);

        _presence.Become(AppPresence.Background);
        Tick(TimeSpan.FromSeconds(60));
        _presence.Become(AppPresence.Active);
        Tick(TimeSpan.FromSeconds(1));

        Assert.All(steps, step => Assert.Equal(PreparationStep.NotConnected, step));
        AssertStep(Page, PreparationStep.NotConnected, "Not connected yet", "Try again", "More help");

        Page.MainButton!.Command.Execute(null);

        Assert.Equal(PreparationStep.Waits, Page.Step);
        Tick(TimeSpan.FromSeconds(9));
        Assert.Equal(PreparationStep.Waits, Page.Step);
    }

    [Fact]
    public async Task TryAgainBeginsTheTenSecondsAnewAndALateAttachStillCounts()
    {
        await NeedJitAsync();
        Page.MainButton!.Command.Execute(null);
        Tick(TimeSpan.FromSeconds(10));

        var answer = Opener.Gate = new TaskCompletionSource<bool>();
        Page.MainButton!.Command.Execute(null);
        var steps = new List<PreparationStep>();
        Page.PropertyChanged += (_, _) => steps.Add(Page.Step);
        answer.SetResult(true);

        Assert.Equal(PreparationStep.Waits, Page.Step);
        Assert.DoesNotContain(PreparationStep.NotConnected, steps);
        Tick(TimeSpan.FromSeconds(9));
        Assert.Equal(PreparationStep.Waits, Page.Step);
        Tick(TimeSpan.FromSeconds(1));
        Assert.Equal(PreparationStep.NotConnected, Page.Step);

        Become(JitState.DebuggerAttached);

        Assert.Equal(PreparationStep.Works, Page.Step);
    }

    [Fact]
    public async Task OnceItHasWorkedItOpensTheHelperByItself()
    {
        _games.Fakes.Settings.Saved = _games.Fakes.Settings.Saved! with { PreparationWorked = true };
        var steps = new List<PreparationStep>();
        _frame.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FrameViewModel.Preparation) && _frame.Preparation is not null)
            {
                // What the page shows from the start and on.
                steps.Add(Page.Step);
                Page.PropertyChanged += (_, _) => steps.Add(Page.Step);
            }
        };

        await NeedJitAsync();

        Assert.Single(Opener.Opened);
        Assert.DoesNotContain(PreparationStep.Asks, steps);
        Assert.Equal(PreparationStep.Waits, Page.Step);
    }

    [Fact]
    public async Task ItOpensTheHelperByItselfOnlyOnceThePlayerIsBack()
    {
        _games.Fakes.Settings.Saved = _games.Fakes.Settings.Saved! with { PreparationWorked = true };
        _presence.Become(AppPresence.Background);

        await NeedJitAsync();

        Assert.Empty(Opener.Opened);
        AssertStep(Page, PreparationStep.Waits, "Get ready to play", null, null);

        _presence.Become(AppPresence.Active);
        Assert.Single(Opener.Opened);

        _presence.Become(AppPresence.Background);
        _presence.Become(AppPresence.Active);
        Assert.Single(Opener.Opened);
    }

    [Fact]
    public async Task TheGameStartsByItselfOnceAndTheSheetEnds()
    {
        await NeedJitAsync();
        Page.MainButton!.Command.Execute(null);

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Running);
        _games.Fakes.Memory.Sample();

        Assert.Null(_frame.Preparation);
        Assert.True(Worked);
        Assert.Equal(["Show", "Start", "Launch"], _games.Session.Calls);
    }

    [Fact]
    public async Task TheGameWaitsUntilThePlayerIsBack()
    {
        await NeedJitAsync();
        Page.MainButton!.Command.Execute(null);
        _presence.Become(AppPresence.Background);

        Become(JitState.Ready);
        _games.Fakes.Memory.Sample();
        _presence.Become(AppPresence.Inactive);
        Assert.Equal(PreparationStep.Works, Page.Step);
        Assert.False(Worked);
        Assert.Empty(_games.Session.Calls);

        _presence.Become(AppPresence.Active);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Running);
        Assert.Null(_frame.Preparation);
    }

    [Fact]
    public async Task TheSheetIsGoneBeforeTheGamesProgramStarts()
    {
        await NeedJitAsync();
        bool? gone = null;
        _games.Session.DuringLaunch = () => gone = _frame.Preparation is null;

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Running);

        Assert.True(gone);
    }

    [Theory]
    [InlineData(GameLaunchPhase.Refused)]
    [InlineData(GameLaunchPhase.Failed)]
    public async Task ALaunchThatComesToNothingEndsTheSheet(GameLaunchPhase phase)
    {
        await NeedJitAsync();
        if (phase == GameLaunchPhase.Refused)
        {
            await _games.PrepareAsync(
                Id, new SteamLaunchDecision(SteamLaunchVerdict.NotInstalled, [SteamLaunchReason.NotInstalled]));
        }
        else
        {
            _games.Prefixes.Outcome = PrefixInstallOutcome.NoTemplate;
        }

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == phase && _frame.Preparation is null);

        Assert.DoesNotContain("Start", _games.Session.Calls);
    }

    [Fact]
    public async Task ASaveThatFailsDoesNotHoldTheGameBack()
    {
        await NeedJitAsync();
        _games.Fakes.Settings.SaveFailure = new IOException("made up");

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Running);

        Assert.Null(_frame.Preparation);
        Assert.False(Worked);
        Assert.Contains(_games.Fakes.Log.Lines, line => line.Message.Contains(nameof(IOException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheSheetStaysAtWorksWhileTheLaunchPreparesAndLaterCancelsIt()
    {
        await NeedJitAsync();
        _games.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = Page;
        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Preparing);
        _games.Fakes.Memory.Sample();
        AssertStep(page, PreparationStep.Works, "Getting ready", null, null);
        Assert.Same(page, Page);

        page.Later.Command.Execute(null);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Idle);

        Assert.Null(_frame.Preparation);
        Assert.DoesNotContain("Start", _games.Session.Calls);
    }

    // The settings are the last thing that a launch reads.
    [Fact]
    public async Task LaterCountsUntilTheSessionStarts()
    {
        await NeedJitAsync();
        var later = Page.Later.Command;
        _games.Fakes.Settings.Loaded = () =>
        {
            if (Controller.Phase == GameLaunchPhase.Preparing)
            {
                later.Execute(null);
            }
        };

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase is GameLaunchPhase.Idle or GameLaunchPhase.Running);

        Assert.Equal(GameLaunchPhase.Idle, Controller.Phase);
        Assert.Null(_frame.Preparation);
        Assert.DoesNotContain("Start", _games.Session.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LaterOrASwipeGivesTheLaunchUpAndNoGameStartsAfterwards(bool swipe)
    {
        await NeedJitAsync();
        var page = Page;
        page.MainButton!.Command.Execute(null);
        Become(JitState.DebuggerAttached);

        if (swipe)
        {
            _frame.LeavePreparation();
        }
        else
        {
            page.Later.Command.Execute(null);
        }

        Assert.Null(_frame.Preparation);
        Assert.Equal((GameLaunchPhase.Idle, string.Empty), (Controller.Phase, Controller.Message));
        Become(JitState.Ready);
        _games.Fakes.Memory.Sample();
        Assert.Empty(_games.Session.Calls);
        Assert.False(Worked);
    }

    [Fact]
    public async Task LaterAtAsksOpensNothing()
    {
        await NeedJitAsync();

        Page.Later.Command.Execute(null);

        Assert.Null(_frame.Preparation);
        Assert.Equal(GameLaunchPhase.Idle, Controller.Phase);
        Assert.Empty(Opener.Opened);
    }

    [Fact]
    public async Task AFailedPreparationOffersToCloseTheApp()
    {
        await NeedJitAsync();

        Become(JitState.Failed);

        AssertStep(Page, PreparationStep.Failed, "It did not work this time", "Close Paneport", "More help");
        Page.MainButton!.Command.Execute(null);
        Assert.Equal(["EndApp"], _games.Session.Calls);
    }

    [Fact]
    public async Task UnderTheHelpThePageFollowsNothingAndLooksAgainOnReturn()
    {
        await NeedJitAsync();
        Opener.Result = false;
        var page = Page;
        page.MainButton!.Command.Execute(null);
        var pages = _frame.Preparation!;

        page.SecondButton!.Command.Execute(null);
        var help = Assert.IsType<HelpPageViewModel>(pages.Top);
        Become(JitState.Ready);
        Assert.Equal(PreparationStep.NotOpened, page.Step);
        Assert.Empty(_games.Session.Calls);

        pages.GoBackFrom(help);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.Running);

        Assert.Null(_frame.Preparation);
    }

    [Fact]
    public async Task ItComesOnlyWithTheFrameShown()
    {
        var id = await TitleAsync();
        await Controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.NeedsJit, Controller.Phase);
        Assert.Null(_frame.Preparation);

        await _frame.ShowAsync();
        var page = Page;

        // Hidden with the frame, and back with it.
        _frame.Hide();
        Become(JitState.Failed);
        Assert.Equal(PreparationStep.Asks, page.Step);
        await _frame.ShowAsync();
        Assert.Equal(PreparationStep.Failed, page.Step);
    }

    [Fact]
    public async Task ALaunchThatWaitsAgainBringsNoSecondSheet()
    {
        await NeedJitAsync();
        var page = Page;
        var id = Controller.Title!;

        await Controller.LaunchAsync(id, Token);
        await _frame.ShowAsync();

        Assert.Same(page, Page);
    }

    [Fact]
    public async Task NothingComesWhenThePhaseChangedWhileTheSettingsWereRead()
    {
        await Controller.LaunchAsync(await TitleAsync(), Token);
        var read = _games.Fakes.Settings.LoadGate = new TaskCompletionSource();

        var shown = _frame.ShowAsync();
        Controller.ForgetWaitingLaunch();
        read.SetResult();
        await shown;

        Assert.Null(_frame.Preparation);
    }

    // The host can refuse a session for JIT while its status says ready.
    [Fact]
    public async Task ARefusalOfTheHostWithJitReadyBringsNoNewSheet()
    {
        await NeedJitAsync();
        _games.Session.StartFailure = "JitNotReady";

        Become(JitState.Ready);
        await UntilAsync(() => Controller.Phase == GameLaunchPhase.NeedsJit && _frame.Preparation is null);

        Assert.Single(_games.Session.Calls, "Start");
    }

    private static void AssertStep(
        PreparationViewModel page, PreparationStep step, string heading, string? main, string? second) =>
        Assert.Equal((step, heading, main, second), (page.Step, page.Heading, page.MainButton?.Text, page.SecondButton?.Text));

    // Waits for a launch, which works with files on other threads.
    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 1000, "The launch never got there.");
            await Task.Delay(10, Token);
        }
    }

    private async Task<TitleId> TitleAsync()
    {
        await _games.Files.DirectAsync(Id);
        await _games.PrepareDirectAsync(Id);
        return TitleId.Steam(Id);
    }

    private async Task NeedJitAsync()
    {
        var id = await TitleAsync();
        await _frame.ShowAsync();
        await Controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.NeedsJit, Controller.Phase);
    }

    private void Become(JitState state)
    {
        Host.JitStatus = new JitStatus { State = state };
        _games.Fakes.Jit.Refresh();
    }

    private void Tick(TimeSpan time)
    {
        _games.Fakes.Time.Advance(time);
        _games.Fakes.Memory.Sample();
    }

    private sealed class FakePresence : IAppPresence
    {
        public AppPresence Current { get; private set; }

        public event EventHandler? Changed;

        public void Become(AppPresence presence)
        {
            Current = presence;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
