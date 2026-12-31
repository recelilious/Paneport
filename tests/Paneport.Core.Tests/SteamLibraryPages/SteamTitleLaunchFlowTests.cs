// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.2.4 and the review of the title page: what the page of a Steam title lets the user do while the
// launch flow is real. The controller is a real GameSessionController over fakes (SteamGameFixture),
// so Play can be enabled, held in a phase, refused and ended.
public sealed class SteamTitleLaunchFlowTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;
    private const string Gone = "No game runs in this build.";

    private readonly SteamGameFixture _games = new();
    private readonly SteamPageFixture _fixture = new();
    private readonly FakeSteamClassification _classification = new();

    private SteamCompatFiles Files => _games.Files;

    public void Dispose() => _games.Dispose();

    private static SteamTitle Installed => SteamSamples.Installed(Id, "Lantern Test App");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SteamLibraryServices Services() =>
        new(_fixture.Library, _fixture.Dispatcher, Files.Database, _fixture.Time)
        {
            Classification = _classification,
            Games = _games.Games,
        };

    private async Task<SteamTitleDetailsViewModel> OpenAsync(
        SteamTitle title,
        INavigator? navigator = null,
        Func<PageViewModel>? jitSetup = null,
        params SteamDownload[] downloads)
    {
        if (_games.Source.Preparation is null)
        {
            await _games.PrepareDirectAsync(Id);
        }

        _fixture.Library.Publish(SteamSamples.State([title], downloads));
        return await ShowAsync(new SteamTitleDetailsViewModel(Id, title.Name, Services(), _fixture.Fakes.Log, navigator, jitSetup));
    }

    // Shows the page, and waits for both reads that showing starts: the one of the shell's load and the one that
    // the page starts itself, which nothing else awaits.
    private async Task<SteamTitleDetailsViewModel> ShowAsync(SteamTitleDetailsViewModel page)
    {
        await _fixture.ShowAsync(page);
        await EndOfShownReadAsync(page);
        return page;
    }

    // Waits for the read that the page started when it was shown, and runs what the dispatcher queued meanwhile.
    private async Task EndOfShownReadAsync(SteamTitleDetailsViewModel page)
    {
        await page.ShownRead.WaitAsync(TimeSpan.FromSeconds(10), Token);
        _fixture.Dispatcher.RunPending();
    }

    private static string[] Lines(SteamTitleDetailsViewModel page) => [.. page.LaunchReasonItems];

    private static SteamScan FailedScan() => new(Id, "content", null);

    private static SteamScan CleanScan(bool deviceEntryRejected = false) =>
        new(Id, "content", new ClassificationResult(new DrmClassification { SteamApi = false, SteamStub = false }, [], null))
        {
            DeviceEntryRejected = deviceEntryRejected,
        };

    // Taps Play and returns once the launch is held in its Preparing phase; the gate lets it go on.
    private async Task<(Task Running, TaskCompletionSource Gate)> HoldPreparingAsync(SteamTitleDetailsViewModel page)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _games.Prefixes.Gate = gate;
        var running = page.LaunchCommand.ExecuteAsync(null);
        await RunUntilAsync(() => _games.Controller.Phase == GameLaunchPhase.Preparing);
        return (running, gate);
    }

    // The dispatcher's queue runs between the checks, since a reload reads files.
    private async Task RunUntilAsync(Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done())
        {
            _fixture.Dispatcher.RunPending();
            await Task.Yield();
            timeout.Token.ThrowIfCancellationRequested();
        }
    }

    // Ends the running game the way the host does and lets the controller finish.
    private void EndGame()
    {
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        _games.Dispatcher.RunPending();
    }

    // Holds every read of the device layer until released: the store's gate stays taken by a change that waits.
    private ReadHold HoldReads()
    {
        var entered = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        var task = Task.Run(() => Files.Database.Device.UpdateAsync(
            TitleId.Steam(Id),
            _ =>
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(30));
                return null;
            },
            CancellationToken.None));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        return new ReadHold(release, task);
    }

    private sealed class ReadHold(ManualResetEventSlim release, Task task)
    {
        public async Task ReleaseAsync()
        {
            release.Set();
            await task;
        }
    }

    [Fact]
    public async Task ANewerScanWithNoClassifiedEventYetShowsCheckingWithPlayDisabledUntilTheReloadGivesDock()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        await Files.DockAsync(Id);
        _classification.SetLatest(Id, CleanScan());
        _classification.SetScanning(Id, false);
        _fixture.Dispatcher.RunPending();

        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.Empty(Lines(page));

        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock && !page.ShowsPlay && !page.CanLaunch);

        Assert.NotEmpty(Lines(page));
    }

    [Fact]
    public async Task AForgottenScanDoesNotLeaveThePageChecking()
    {
        await Files.DirectAsync(Id);
        _classification.SetLatest(Id, CleanScan());
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        _classification.SetLatest(Id, null);
        _fixture.Publish(SteamSamples.State([Installed with { Size = 1 }]));

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.True(page.CanLaunch);
    }

    [Fact]
    public async Task AShownAgainPageChecksUntilItsEntriesAreReadAgain()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        page.NotifyHidden();
        var hold = HoldReads();

        page.NotifyShown();

        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.Empty(Lines(page));

        await hold.ReleaseAsync();
        await EndOfShownReadAsync(page);

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.True(page.CanLaunch);
    }

    [Fact]
    public async Task ARefusalDoesNotComeBackWhenTheVerdictGoesDirectDockDirectWhileTheFlowStaysRefused()
    {
        await Files.DirectAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.NotInstalled, [SteamLaunchReason.NotInstalled]));
        var page = await OpenAsync(Installed);
        await page.LaunchCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);

        await Files.DockAsync(Id);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.Decision!.Verdict == SteamLaunchVerdict.Dock && !page.CanLaunch && page.LaunchText == SteamTitleDetailsViewModel.NeedsDock);
        await Files.DirectAsync(Id);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.Decision!.Verdict == SteamLaunchVerdict.Direct && page.CanLaunch);

        Assert.Equal(GameLaunchPhase.Refused, _games.Controller.Phase);
        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.Equal(string.Empty, page.LaunchStatus);
    }

    [Fact]
    public async Task CheckAgainEndsWithItsButtonsRightWhenTheFinalReadFails()
    {
        var page = await OpenAsync(Installed);
        _classification.SetLatest(Id, CleanScan());
        _classification.OnClassify = _ =>
        {
            Directory.CreateDirectory(BundledFile);
            return Task.CompletedTask;
        };

        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.False(page.IsChecking);
        Assert.Equal(SteamTitleDetailsViewModel.ClassificationUnreadable, page.LaunchText);
        Assert.True(page.ShowsCheckAgain);
        Assert.True(page.CanCheckAgain);
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task WhileTheTitleLaunchesTheRemovalIsNotAskedForAndRemoveDoesNothing()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        var (running, gate) = await HoldPreparingAsync(page);

        page.AskRemovalCommand.Execute(null);

        Assert.False(page.ConfirmsRemoval);
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.DoesNotContain(_fixture.Library.Calls, call => call.StartsWith("remove", StringComparison.Ordinal));

        gate.SetResult();
        await running;
    }

    [Fact]
    public async Task LaunchDoesNothingOnADockPageEvenWhenTheFlowWouldPrepareADirectLaunch()
    {
        await Files.DockAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.NotNull(_games.Source.Preparation);

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, _games.Source.Prepares);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    [Fact]
    public async Task LaunchDoesNothingOnAFailedScanPageEvenWhenTheFlowWouldPrepareADirectLaunch()
    {
        await Files.DirectAsync(Id);
        _classification.SetLatest(Id, FailedScan());
        var page = await OpenAsync(Installed);

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, _games.Source.Prepares);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    [Fact]
    public async Task AHeadWhoseClassifierFailedToStartSaysSoInsteadOfSayingItDoesNotClassify()
    {
        var services = new SteamLibraryServices(_fixture.Library, _fixture.Dispatcher, Files.Database, _fixture.Time)
        {
            ClassificationFailed = true,
        };
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var notClassified = await ShowAsync(new SteamTitleDetailsViewModel(Id, "Lantern Test App", services, _fixture.Fakes.Log));

        Assert.Equal([SteamTitleDetailsViewModel.ClassifierFailed], Lines(notClassified));

        await Files.DirectAsync(Id);
        var direct = await ShowAsync(new SteamTitleDetailsViewModel(Id, "Lantern Test App", services, _fixture.Fakes.Log));

        Assert.Equal([SteamTitleDetailsViewModel.ClassifierFailed], Lines(direct));
        Assert.False(direct.ShowsPlay);
        Assert.False(direct.ShowsCheckAgain);
    }

    [Fact]
    public async Task ARemovalsErrorAnswerSurvivesCheckAgainAndTheChecksOwnAnswerGoesWithTheNextCheck()
    {
        var page = await OpenAsync(Installed);
        _fixture.Library.RemoveFailure = new IOException("private");
        page.AskRemovalCommand.Execute(null);
        await page.RemoveCommand.ExecuteAsync(null);
        var removal = page.AnswerText;
        Assert.NotEqual(string.Empty, removal);

        _classification.SetLatest(Id, CleanScan());
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(removal, page.AnswerText);

        _classification.SetLatest(Id, null);
        await page.CheckAgainCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleDetailsViewModel.FilesNotFound, page.AnswerText);

        _classification.SetLatest(Id, CleanScan());
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, page.AnswerText);
    }

    [Fact]
    public async Task AReadThatThrowsAnyOtherExceptionLeavesTheEntriesUnreadableAndNotChecking()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        // A disposed device store makes the next read throw an ObjectDisposedException, which is no IOException.
        Files.Database.Device.Dispose();
        _classification.SetLatest(Id, CleanScan());
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.ClassificationUnreadable && !page.CanLaunch);

        Assert.NotEqual(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.True(page.ShowsCheckAgain);
        Assert.True(page.CanCheckAgain);
        Assert.False(page.ShowsPlay);
    }

    [Fact]
    public async Task UpdateDoesNothingDuringALaunchOfTheTitleAndReachesTheLibraryAfterIt()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        var (running, gate) = await HoldPreparingAsync(page);
        _fixture.Publish(SteamSamples.State([SteamSamples.WithState(Installed, InstallState.UpdatePending) with { IsUpdatePending = true }]));
        Assert.False(page.CanUpdate);

        await page.InstallCommand.ExecuteAsync(null);

        Assert.DoesNotContain(_fixture.Library.Calls, call => call.StartsWith("install", StringComparison.Ordinal));

        gate.SetResult();
        await running;
        EndGame();
        Assert.True(page.CanUpdate);

        await page.InstallCommand.ExecuteAsync(null);

        Assert.Contains($"install {Id}", _fixture.Library.Calls);
    }

    [Fact]
    public async Task ACheckAgainDoesNotClearTheDidNotWorkAnswerOfAFailedRemoval()
    {
        var page = await OpenAsync(Installed);
        _classification.Failure = new InvalidOperationException("detail");
        await page.CheckAgainCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleTexts.DidNotWork, page.AnswerText);

        _classification.Failure = null;
        _fixture.Library.RemoveFailure = new InvalidOperationException("detail");
        page.AskRemovalCommand.Execute(null);
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleTexts.DidNotWork, page.AnswerText);

        _classification.SetLatest(Id, CleanScan());
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(SteamTitleTexts.DidNotWork, page.AnswerText);
    }

    [Fact]
    public async Task ADirectEntryWithAFailedScanIsNotClassifiedSaysSoAndHasNoPlay()
    {
        await Files.DirectAsync(Id);
        _classification.SetLatest(Id, FailedScan());

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamLaunchVerdict.NotClassified, page.Decision!.Verdict);
        Assert.Equal([SteamLaunchDecision.TextOf(SteamLaunchReason.FilesUnreadable)], Lines(page));
        Assert.Equal("The game's folder could not be read.", Lines(page)[0]);
        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.True(page.ShowsCheckAgain);
        Assert.True(page.CanCheckAgain);
    }

    [Fact]
    public async Task APlayButtonShowsAndIsEnabledOnlyForADirectTitleWithAnIdleLaunchFlow()
    {
        await Files.DirectAsync(Id);
        var direct = await OpenAsync(Installed);

        Assert.True(direct.ShowsPlay);
        Assert.True(direct.CanLaunch);
        Assert.True(direct.LaunchCommand.CanExecute(null));
        Assert.False(direct.ShowsCheckAgain);

        await Files.DockAsync(Id);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => direct.Decision!.Verdict == SteamLaunchVerdict.Dock && !direct.CanLaunch);

        Assert.False(direct.ShowsPlay);
        Assert.False(direct.CanLaunch);
        Assert.False(direct.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task ADirectTitleBecomesDockWhenTheDeviceEntryChangesAndAClassifiedEventComes()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        await Files.DockAsync(Id);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock && !page.CanLaunch);

        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.NotEmpty(Lines(page));
    }

    [Fact]
    public async Task ADirectTitleLosesPlayWhenALibraryPublishComesAfterAFailedScan()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        _classification.SetLatest(Id, FailedScan());
        _fixture.Publish(SteamSamples.State([Installed with { Size = 1 }]));

        Assert.Equal(SteamLaunchVerdict.NotClassified, page.Decision!.Verdict);
        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task AnUpdateThatBecomesPendingTakesPlayAway()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        _fixture.Publish(SteamSamples.State([SteamSamples.WithState(Installed, InstallState.UpdatePending) with { IsUpdatePending = true }]));

        Assert.Equal(SteamLaunchVerdict.UpdatePending, page.Decision!.Verdict);
        Assert.Equal(string.Empty, page.LaunchText);
        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.False(page.ShowsLaunchPath);
    }

    [Fact]
    public async Task ARunningDownloadOfAnInstalledTitleTakesPlayAway()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        _fixture.Publish(SteamSamples.State([Installed], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.3)));

        Assert.Equal(SteamLaunchVerdict.UpdatePending, page.Decision!.Verdict);
        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);

        _fixture.Publish(SteamSamples.State([Installed]));

        Assert.True(page.CanLaunch);
    }

    [Fact]
    public async Task PlayStaysShownButDisabledWhileAScanOfTheTitleRunsAndComesBackWhenItEnds()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);

        _classification.SetScanning(Id, true);
        _fixture.Dispatcher.RunPending();

        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.Empty(Lines(page));

        _classification.SetScanning(Id, false);
        _fixture.Dispatcher.RunPending();

        Assert.True(page.ShowsPlay);
        Assert.True(page.CanLaunch);
        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
    }

    [Fact]
    public async Task AScanOfAnotherTitleDoesNotChangeThePage()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);

        _classification.SetScanning(Id + 1, true);

        Assert.Equal(0, _fixture.Dispatcher.Pending);
        Assert.True(page.CanLaunch);
    }

    [Fact]
    public async Task AScanOfANotClassifiedTitleShowsCheckingDisablesCheckAgainAndBringsTheDecisionBack()
    {
        await Files.DockAsync(Id);
        _classification.SetLatest(Id, FailedScan());
        var page = await OpenAsync(Installed);
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        Assert.True(page.CanCheckAgain);

        _classification.SetScanning(Id, true);
        _fixture.Dispatcher.RunPending();

        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.Empty(Lines(page));
        Assert.True(page.ShowsCheckAgain);
        Assert.False(page.CanCheckAgain);
        Assert.False(page.CheckAgainCommand.CanExecute(null));

        _classification.SetScanning(Id, false);
        _fixture.Dispatcher.RunPending();

        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        Assert.Equal([SteamLaunchDecision.TextOf(SteamLaunchReason.FilesUnreadable)], Lines(page));
        Assert.True(page.CanCheckAgain);
    }

    [Fact]
    public async Task PlayStaysShownButDisabledWhileTheLaunchFlowIsBusyAndTheLaunchEndsWithItsMessage()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);

        var (running, gate) = await HoldPreparingAsync(page);

        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.False(page.LaunchCommand.CanExecute(null));
        Assert.Equal("Preparing the Windows files.", page.LaunchText);
        Assert.Equal(string.Empty, page.LaunchStatus);

        gate.SetResult();
        await running;

        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);

        EndGame();

        Assert.Equal(GameLaunchPhase.Ended, _games.Controller.Phase);
        Assert.Equal("The game ended with exit code 3.", page.LaunchText);
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task AGameThatAlreadyRanInThisRunGivesTheSessionUsedTextAndNoLaunch()
    {
        await Files.DirectAsync(Id);
        await Files.DirectAsync(Id + 1);
        await _games.PrepareDirectAsync(Id + 1);
        await _games.Controller.LaunchAsync(TitleId.Steam(Id + 1), Token);
        Assert.True(_games.Controller.SessionUsed);

        var page = await OpenAsync(Installed);

        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.Equal(SteamTitleDetailsViewModel.SessionUsedText, page.LaunchStatus);
    }

    [Fact]
    public async Task AHeadThatCannotRunAGameGivesItsReasonInPlaceOfAnyLaunch()
    {
        await Files.DirectAsync(Id);
        _games.Session.Unavailable = Gone;

        var page = await OpenAsync(Installed);

        Assert.True(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.Equal(Gone, page.LaunchStatus);
    }

    [Fact]
    public async Task LaunchDoesNothingWhenTheTitleCannotLaunch()
    {
        await Files.DirectAsync(Id);
        _games.Session.Unavailable = Gone;
        var page = await OpenAsync(Installed);

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, _games.Source.Prepares);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
        Assert.Equal(Gone, page.LaunchStatus);
    }

    [Fact]
    public async Task AnUncertainSteamApiGivesDockWithTheNotRuledOutText()
    {
        await Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        var finding = new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.UnreadableProgram, "game.exe", false);
        _classification.SetLatest(
            Id,
            new SteamScan(Id, "content", new ClassificationResult(new DrmClassification { SteamApi = true, SteamStub = false }, [finding], null)));

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamLaunchVerdict.Dock, page.Decision!.Verdict);
        Assert.Contains(SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiNotRuledOut), Lines(page));
        Assert.DoesNotContain(SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound), Lines(page));
        Assert.False(page.ShowsPlay);
    }

    [Fact]
    public async Task ARejectedDeviceEntryIsNotClassifiedWithItsOwnReason()
    {
        _classification.SetLatest(Id, CleanScan(deviceEntryRejected: true));

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamLaunchVerdict.NotClassified, page.Decision!.Verdict);
        Assert.Equal([SteamLaunchDecision.TextOf(SteamLaunchReason.DeviceEntryRejected)], Lines(page));
        Assert.False(page.ShowsPlay);
        Assert.True(page.CanCheckAgain);
    }

    [Fact]
    public async Task ALaunchThatWaitsForJitShowsTheJitButtonWhenThePageCanOpenTheSetup()
    {
        await Files.DirectAsync(Id);
        _games.JitOff();
        var setup = new JitSetupViewModel(_games.Fakes.Jit, _games.Fakes.Device, _games.Fakes.Memory, _games.Fakes.Log);
        var page = await OpenAsync(Installed, _fixture.Navigator, () => setup);

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.NeedsJit, _games.Controller.Phase);
        Assert.True(page.NeedsJit);
        Assert.Equal("Finish getting ready, then start the game.", page.LaunchText);
        Assert.Equal(string.Empty, page.LaunchStatus);
        Assert.True(page.CanLaunch);

        await page.OpenJitSetupCommand.ExecuteAsync(null);

        Assert.Same(setup, Assert.Single(_fixture.Navigator.Pushed));
    }

    [Fact]
    public async Task ALaunchThatWaitsForJitShowsNoButtonWithoutANavigatorOrAJitPage()
    {
        await Files.DirectAsync(Id);
        _games.JitOff();
        var withoutNavigator = await OpenAsync(Installed, null, () => new JitSetupViewModel(_games.Fakes.Jit, _games.Fakes.Device, _games.Fakes.Memory, _games.Fakes.Log));
        await withoutNavigator.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.NeedsJit, _games.Controller.Phase);
        Assert.False(withoutNavigator.NeedsJit);
        Assert.Equal("Finish getting ready, then start the game.", withoutNavigator.LaunchText);
        withoutNavigator.NotifyHidden();

        var withoutPage = await OpenAsync(Installed, _fixture.Navigator, null);
        await withoutPage.LaunchCommand.ExecuteAsync(null);

        Assert.False(withoutPage.NeedsJit);
        Assert.Empty(_fixture.Navigator.Pushed);
    }

    [Fact]
    public async Task ARefusalShowsTheLinesThePageDoesNotListAndNotTheDockPathText()
    {
        await Files.DirectAsync(Id);
        await _games.PrepareAsync(
            Id,
            new SteamLaunchDecision(
                SteamLaunchVerdict.Dock,
                [SteamLaunchReason.SteamApiFound, SteamLaunchReason.CegUnknown, SteamLaunchReason.NeedsDockPath]));
        var page = await OpenAsync(Installed);

        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Refused, _games.Controller.Phase);
        Assert.Equal(
            string.Join(
                Environment.NewLine,
                SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound),
                SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown)),
            page.LaunchStatus);
        Assert.DoesNotContain(SteamLaunchDecision.TextOf(SteamLaunchReason.NeedsDockPath), page.LaunchStatus, StringComparison.Ordinal);
        Assert.Equal(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);
        Assert.False(page.NeedsJit);
    }

    [Fact]
    public async Task ARefusalIsDroppedWhenTheVerdictChangesAfterIt()
    {
        await Files.DirectAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.NotInstalled, [SteamLaunchReason.NotInstalled]));
        var page = await OpenAsync(Installed);
        await page.LaunchCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);
        Assert.Equal(SteamLaunchDecision.TextOf(SteamLaunchReason.NotInstalled), page.LaunchStatus);

        await Files.DockAsync(Id);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.Decision!.Verdict == SteamLaunchVerdict.Dock && page.LaunchStatus.Length == 0);

        Assert.Equal(string.Empty, page.LaunchStatus);
        Assert.NotEqual(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);
        Assert.False(page.NeedsJit);
    }

    [Fact]
    public async Task WhileALaunchOfTheTitleIsLiveItCannotBeRemovedOrUpdatedAndAnOpenQuestionCloses()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanRemove);
        page.AskRemovalCommand.Execute(null);
        Assert.True(page.ConfirmsRemoval);

        var (running, gate) = await HoldPreparingAsync(page);

        Assert.False(page.CanRemove);
        Assert.False(page.CanUpdate);
        Assert.False(page.ConfirmsRemoval);

        // An update that arrives meanwhile waits for the end of the launch.
        _fixture.Publish(SteamSamples.State([SteamSamples.WithState(Installed, InstallState.UpdatePending) with { IsUpdatePending = true }]));
        Assert.False(page.CanUpdate);
        Assert.False(page.CanRemove);

        gate.SetResult();
        await running;
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        Assert.False(page.CanRemove);
        Assert.False(page.CanUpdate);

        EndGame();

        Assert.Equal(GameLaunchPhase.Ended, _games.Controller.Phase);
        Assert.True(page.CanRemove);
        Assert.True(page.CanUpdate);
    }

    [Fact]
    public async Task ALaunchOfAnotherTitleDoesNotLockThisPage()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        await Files.DirectAsync(Id + 1);
        await _games.PrepareDirectAsync(Id + 1);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _games.Prefixes.Gate = gate;

        var running = _games.Controller.LaunchAsync(TitleId.Steam(Id + 1), Token);
        await RunUntilAsync(() => _games.Controller.Phase == GameLaunchPhase.Preparing);

        Assert.True(page.CanRemove);
        Assert.False(page.CanLaunch);
        Assert.Equal(string.Empty, page.LaunchStatus);

        gate.SetResult();
        await running;
    }

    [Fact]
    public async Task AnEntryWrittenWhileThePageWasHiddenShowsWhenItIsShownAgain()
    {
        var page = await OpenAsync(Installed);
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        page.NotifyHidden();

        await Files.DockAsync(Id);
        var hold = HoldReads();
        page.NotifyShown();

        // Until the entries are read again, the page says that it checks.
        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        await hold.ReleaseAsync();
        await EndOfShownReadAsync(page);

        // Before the page says why the title does not start, it has the files checked.
        await page.LineCheck.WaitAsync(TimeSpan.FromSeconds(10), Token);
        Assert.Equal([Id], _classification.Calls);
        Assert.Equal(SteamTitleDetailsViewModel.NeedsDock, page.LaunchText);
        Assert.False(page.CanCheckAgain);
    }

    private string BundledFile => Path.Combine(_games.Workspace.BundledFolder, $"steam-{Id}.json");

    [Fact]
    public async Task EntriesThatCannotBeReadShowTheUnreadableTextAndCheckAgainAndCheckAgainRecovers()
    {
        // A folder in the place of the file makes the read fail.
        await Files.DirectAsync(Id);
        await _games.PrepareDirectAsync(Id);
        File.Delete(BundledFile);
        Directory.CreateDirectory(BundledFile);
        _classification.SetLatest(Id, CleanScan());

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamTitleDetailsViewModel.ClassificationUnreadable, page.LaunchText);
        Assert.Null(page.Decision);
        Assert.False(page.HasRating);
        Assert.False(page.ShowsPlay);
        Assert.True(page.ShowsCheckAgain);
        Assert.True(page.CanCheckAgain);

        Directory.Delete(BundledFile);
        await Files.DirectAsync(Id);
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.True(page.ShowsPlay);
        Assert.False(page.ShowsCheckAgain);
    }

    [Fact]
    public async Task AReadThatFailsAfterAGoodOneClearsTheDecisionAndTheButtons()
    {
        await Files.DirectAsync(Id);
        var page = await OpenAsync(Installed);
        Assert.True(page.CanLaunch);

        File.Delete(BundledFile);
        Directory.CreateDirectory(BundledFile);
        _classification.RaiseOffThread(Id);
        await RunUntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.ClassificationUnreadable && !page.CanLaunch);

        Assert.Null(page.Decision);
        Assert.False(page.ShowsPlay);
        Assert.False(page.CanLaunch);
        Assert.True(page.CanCheckAgain);
        Assert.Contains(_fixture.Fakes.Log.Lines, line => line.Message.Contains("IOException", StringComparison.Ordinal) || line.Message.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckAgainClearsAnOldAnswerAndShowsFilesNotFoundWhenTheClassifierFindsNothing()
    {
        var page = await OpenAsync(Installed);
        _classification.Failure = new InvalidOperationException("detail");
        await page.CheckAgainCommand.ExecuteAsync(null);
        Assert.Equal(SteamTitleTexts.DidNotWork, page.AnswerText);

        _classification.Failure = null;
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(SteamTitleDetailsViewModel.FilesNotFound, page.AnswerText);
        Assert.False(page.IsChecking);

        _classification.SetLatest(Id, CleanScan());
        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, page.AnswerText);
    }

    [Fact]
    public async Task CheckAgainClearsTheOldAnswerAtOnce()
    {
        var page = await OpenAsync(Installed);
        _classification.Failure = new InvalidOperationException("detail");
        await page.CheckAgainCommand.ExecuteAsync(null);
        Assert.NotEqual(string.Empty, page.AnswerText);
        _classification.Failure = null;
        var hold = _classification.Hold();

        var running = page.CheckAgainCommand.ExecuteAsync(null);
        await _classification.Entered.Task;

        Assert.Equal(string.Empty, page.AnswerText);
        Assert.True(page.IsChecking);
        hold.SetResult();
        await running;
    }

    [Fact]
    public async Task HidingThePageCancelsTheCheck()
    {
        var page = await OpenAsync(Installed);
        _classification.Hold();

        var running = page.CheckAgainCommand.ExecuteAsync(null);
        await _classification.Entered.Task;
        Assert.False(_classification.LastToken.IsCancellationRequested);

        page.NotifyHidden();
        await running;

        Assert.True(_classification.LastToken.IsCancellationRequested);
        Assert.False(page.IsChecking);
        Assert.Equal(string.Empty, page.AnswerText);
    }

    [Fact]
    public async Task ATitlePageOpenedFromDownloadsGetsTheJitPageAndCanAskForIt()
    {
        await Files.DirectAsync(Id);
        _games.JitOff();
        await _games.PrepareDirectAsync(Id);
        var setup = new JitSetupViewModel(_games.Fakes.Jit, _games.Fakes.Device, _games.Fakes.Memory, _games.Fakes.Log);
        _fixture.Library.Publish(SteamSamples.State([Installed], SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.3)));
        var downloads = new DownloadsViewModel(Services(), _fixture.Navigator, _fixture.Fakes.Log, () => setup);
        await _fixture.ShowAsync(downloads);

        await downloads.Downloads[0].OpenTitleCommand.ExecuteAsync(null);

        var details = Assert.IsType<SteamTitleDetailsViewModel>(Assert.Single(_fixture.Navigator.Pushed));
        details.NotifyShown();
        await EndOfShownReadAsync(details);
        _fixture.Publish(SteamSamples.State([Installed]));
        await RunUntilAsync(() => details.CanLaunch);
        await details.LaunchCommand.ExecuteAsync(null);

        Assert.True(details.NeedsJit);
        await details.OpenJitSetupCommand.ExecuteAsync(null);
        Assert.Same(setup, _fixture.Navigator.Pushed[^1]);
    }
}
