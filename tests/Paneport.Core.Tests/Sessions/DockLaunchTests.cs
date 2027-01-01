// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Diagnostics;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S8.0.1: the Dock path of the launch flow (docs/design/dock-host.md section 4), its order, each refusal
// and each way out, over fakes of everything that S8.2.3 and S8.2.4 build.
public sealed class DockLaunchTests : IDisposable
{
    private const ulong Host = 7;
    private const ulong Title = 8;

    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new() { Process = Host };
    private readonly FakePrefixInstaller _prefixes = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSteamLaunchSource _steam = new();
    private readonly FakeValveClientCacheCleaner _valveCache = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDock _dock;
    private readonly GameSessionController _controller;

    // What the Direct path uses at its end and its Quit, which the Dock path leaves alone.
    private readonly FakeCloseRequest _closer = new();
    private readonly FakeFrameSource _frames = new();

    public DockLaunchTests()
    {
        _dock = new FakeDock(_folder.Path, _dispatcher, _workspace.Log);
        _dock.StorePackage();
        _valveCache.OnCall = () => _dock.Calls.Add("CleanCache");
        _controller = Controller(_dock.Services);
        Prepare(SteamLaunchVerdict.Dock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Prefix => Path.Combine("/prefixes", "shared");

    public void Dispose()
    {
        _workspace.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task ADockTitleGoesThroughEveryStepInTheOrderOfTheDesign()
    {
        List<string> atHandOver = [];
        _dock.During["Client"] = () => Assert.Equal(["shared"], _prefixes.Installed);
        _dock.During["HandOver"] = () => atHandOver.AddRange(_session.Calls);

        await LaunchAsync();

        Assert.Equal(["RemoveDrive", "Client", "CleanCache", "CreateDrive", "SignOff", "HandOver"], _dock.Calls);
        Assert.Empty(atHandOver);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal("Steam is preparing the game.", _controller.Message);
        Assert.True(_dock.LeaseActive);
        Assert.True(_controller.SessionUsed);

        _dock.Calls.Clear();
        End(exit: 73);
        Assert.Empty(_dock.Calls);
        _dispatcher.RunPending();

        Assert.Equal(["CleanCache", "ClearToken", "RemoveDrive", "EndLease"], _dock.Calls);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(DockTexts.DescribeExit(73), _controller.Message);
        Assert.Equal(73, _controller.ExitCode);
        Assert.Null(_controller.MayBeIncompleteNote);
        Assert.False(_dock.LeaseActive);
        Assert.False(_dock.HasDrive);
    }

    // S8.6.4: the player's choice takes the Direct path although this head has a Dock path.
    [Fact]
    public async Task AStartWithoutSteamGoesPastTheDockPathToTheDirectOne()
    {
        Prepare(SteamLaunchVerdict.WithoutSteam);
        var check = new SteamStartWithoutSteam(
            new ProgramFilesComparison(ProgramFilesVerdict.Same, string.Empty), new FakeDownloadsHold());
        _steam.Preparation = _steam.Preparation! with { WithoutSteam = check };

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["RemoveDrive"], _dock.Calls);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.Equal("game.exe", _session.Config!.Program);
        Assert.False(_dock.LeaseActive);
        Assert.False(_dock.HasDrive);
    }

    [Fact]
    public async Task TheSessionStartsTheDockHostWithoutCapturedOutput()
    {
        await LaunchAsync();

        var config = _session.Config!;
        Assert.Equal(_dock.Services.HostFolder, config.ProgramFolder);
        Assert.Equal("dockhost.exe", config.Program);
        Assert.Equal(["--app", TestEntries.SteamAppId.ToString(CultureInfo.InvariantCulture), "--client", @"C:\Program Files (x86)\Steam"], config.Arguments);
        Assert.False(config.CapturesOutput);
        Assert.Null(_host.ProgramLines);
        Assert.Equal("9876", config.GameBuild);
        Assert.Equal(Prefix, _session.PrefixFolder);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
    }

    // S8.6.7: the title of the Dock path runs in the phone's language too while none is chosen.
    [Fact]
    public async Task TheDockPathTakesThePhonesLanguageWhereNoneIsChosen()
    {
        var controller = Controller(_dock.Services, _workspace.CompatOnPhone("ko-KR"));

        await controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Contains(new("LANG", "ko_KR.UTF-8"), _session.Config!.Environment);
    }

    // The game screen reads the touch mode after the client's preparation and the sign-off, so the record
    // takes the mode of that time too.
    [Theory]
    [InlineData("Client")]
    [InlineData("HandOver")]
    public async Task ATouchMouseChangedDuringTheDockStepsIsTheOneOfTheSession(string step)
    {
        _dock.During[step] = () => _workspace.UserDefaults.Saved =
            new() { ControlPresets = new() { Gamepad = new() { TouchMouse = true } } };

        await LaunchAsync();

        Assert.Equal(MouseMovement.Direct, _session.Config!.TouchMouse.Movement);
    }

    [Fact]
    public async Task ACancellationWhileTheSettingsAreReadLeavesNothingBehind()
    {
        using var stop = new CancellationTokenSource();
        _dock.During["HandOver"] = () => _settings.LoadGate = new TaskCompletionSource();

        var launch = _controller.LaunchAsync(TestEntries.SteamId, stop.Token);
        Assert.False(launch.IsCompleted);
        Assert.True(_dock.HostHasToken);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => launch);

        Assert.Equal(GameLaunchPhase.Idle, _controller.Phase);
        NothingStarted();
        ClearedOnce();
    }

    // The second wait for landscape comes after the token was handed over.
    [Fact]
    public async Task ACancellationWhileTheScreenTurnsBeforeTheGameShowsLeavesNothingBehind()
    {
        using var stop = new CancellationTokenSource();
        _session.DuringHold = token => _dock.HostHasToken ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask;

        var launch = _controller.LaunchAsync(TestEntries.SteamId, stop.Token);
        Assert.False(launch.IsCompleted);
        Assert.True(_dock.HostHasToken);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => launch);

        Assert.Equal(GameLaunchPhase.Idle, _controller.Phase);
        Assert.Equal(["Hide"], _session.Calls);
        NothingStarted();
        ClearedOnce();
    }

    // Section 6: once a process of the title ran, its exit counts, and the program that was launched is
    // not the game.
    [Fact]
    public async Task TheEndOfTheDockHostDoesNotEndTheGame()
    {
        await LaunchAsync();
        StartTitle();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Empty(_controller.Message);

        Exit(Host, 1);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Exit(Title, 3);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        EndSession();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended with exit code 3." + Environment.NewLine + DockTexts.HostEndedFirst, _controller.Message);
        Assert.Equal(3, _controller.ExitCode);
    }

    // Neither the Dock host's own start nor that of a helper which it started is the title's.
    [Fact]
    public async Task OnlyAProcessOfTheTitleEndsThePreparation()
    {
        await LaunchAsync();
        _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, Host, 0, Role: ProgramRole.DockHost));
        _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 9, 0, Parent: Host, Role: ProgramRole.Helper));
        Assert.Equal(DockTexts.PreparingGame, _controller.Message);

        StartTitle();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Empty(_controller.Message);
    }

    // The events can arrive before the launch call has returned here.
    [Fact]
    public async Task ADockHostThatEndedDuringItsLaunchIsStillTold()
    {
        _session.DuringLaunch = () => End(exit: 67);

        await LaunchAsync();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(DockTexts.DescribeExit(67), _controller.Message);
        Assert.Single(_session.Calls, call => call == "Stop");
        ClearedOnce();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AQuitStopsTheSessionAndNoProcessAlone(bool titleRan)
    {
        await LaunchAsync();
        if (titleRan)
        {
            StartTitle();
        }

        _controller.Quit();
        _dispatcher.RunPending();

        // The UI thread does not wait for the Dock host, which signs off. No key goes to the game.
        Assert.Equal(0, _closer.Asked);
        Assert.Null(_controller.QuitEnding);
        Assert.Equal(["Show", "Start", "Launch", "BeginStop"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.True(_dock.LeaseActive);

        End(exit: 0);
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "BeginStop", "Stop", "Hide"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(0, _time.ActiveTimers);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Null(_controller.ExitCode);
        ClearedOnce();
    }

    // The stop comes once whatever happens: when the host does not begin it, and when it never reports the
    // end of the session.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AQuitWithoutTheEndOfTheSessionStopsItAllTheSame(bool refused)
    {
        _session.BeginStopFailure = refused ? "SystemFailure" : null;
        await LaunchAsync();
        StartTitle();

        _controller.Quit();
        if (!refused)
        {
            _time.Advance(GameSessionController.QuitBound - TimeSpan.FromSeconds(1));
            _dispatcher.RunPending();
            Assert.DoesNotContain("Stop", _session.Calls);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        _dispatcher.RunPending();
        End(exit: 0);
        _dispatcher.RunPending();

        Assert.Single(_session.Calls, call => call == "Stop");
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Equal(0, _time.ActiveTimers);
        ClearedOnce();
    }

    // Section 4.4: Valve's client may still be signed in, so Paneport stays signed off.
    [Fact]
    public async Task AFailedStopKeepsTheLeaseAndTheDriveButNotTheToken()
    {
        _session.StopFailure = "SystemFailure";
        await LaunchAsync();
        _dock.Calls.Clear();

        End(exit: 71);
        _dispatcher.RunPending();

        Assert.Equal(["ClearToken"], _dock.Calls);
        Assert.True(_dock.LeaseActive);
        Assert.False(_dock.HostHasToken);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.EndsWith(DockTexts.CloseNow, _controller.Message, StringComparison.Ordinal);
    }

    // A Dock host that was left behind may write its login state again, and still holds its memory
    // (C-0005 section 2).
    [Fact]
    public async Task ADockHostThatWasLeftBehindIsTold()
    {
        await LaunchAsync();
        StartTitle();
        _controller.Quit();
        _dispatcher.RunPending();
        Assert.Null(_controller.Notice);

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1));

        Assert.Equal(GameSessionController.LeftBehindNotice, _controller.Notice);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    public static TheoryData<string> StartFailures => ["JitNotReady", "SessionExists", "InvalidArgument", "SystemFailure"];

    [Theory]
    [MemberData(nameof(StartFailures))]
    public async Task ASessionThatDoesNotStartLeavesNothingBehind(string status)
    {
        _session.StartFailure = status;

        await LaunchAsync();

        ClearedOnce();
        Assert.DoesNotContain("Launch", _session.Calls);
        Assert.Contains("Hide", _session.Calls);
        Assert.Equal(status is "SessionExists" or "SystemFailure", _controller.SessionUsed);
    }

    [Fact]
    public async Task AScreenThatCannotBeShownLeavesNothingBehind()
    {
        _session.ShowFailure = new InvalidOperationException("The test fails the call.");

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        NothingStarted();
        ClearedOnce();
    }

    [Fact]
    public async Task AnUnexpectedFaultDuringTheLaunchStopsTheSession()
    {
        _session.DuringLaunch = () => throw new InvalidOperationException("The test fails the call.");

        await LaunchAsync();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Contains("Stop", _session.Calls);
        ClearedOnce();
    }

    // A time limit deep in the network code ends in the same exception as a cancellation. Nobody asked for
    // one here, so the running session is stopped like after any other fault.
    [Fact]
    public async Task ACancellationThatNobodyAskedForStopsTheRunningSession()
    {
        _session.DuringLaunch = () => throw new TaskCanceledException();

        await LaunchAsync();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Contains("Stop", _session.Calls);
        ClearedOnce();
    }

    // A session that runs is never left alone, also when the caller did cancel.
    [Fact]
    public async Task ACancellationAfterTheStartStopsTheSessionToo()
    {
        using var stop = new CancellationTokenSource();
        _session.DuringLaunch = () =>
        {
            stop.Cancel();
            stop.Token.ThrowIfCancellationRequested();
        };

        await _controller.LaunchAsync(TestEntries.SteamId, stop.Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Contains("Stop", _session.Calls);
        ClearedOnce();
    }

    [Theory]
    [InlineData("SignOff", nameof(DockTexts.SignOffFailed))]
    [InlineData("HandOver", nameof(DockTexts.TokenNotHandedOver))]
    public async Task ATimeLimitBeforeTheStartIsAFailureWithItsMessage(string step, string message)
    {
        message = EnglishTexts.Text(typeof(DockTexts), message);
        _dock.Failures[step] = new TaskCanceledException();

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        NothingStarted();
        ClearedOnce();
    }

    // The first try and the Console page of the test flavor use the same one session.
    [Fact]
    public async Task ASessionThatSomethingElseHasStartsNoGame()
    {
        var shared = _controller.LaunchSession;
        Assert.True(shared.TryHold(SessionUser.FirstTry));
        Assert.False(_controller.CanLaunch);
        await LaunchAsync();
        Assert.Empty(_dock.Calls);
        Assert.Empty(_prefixes.Installed);

        shared.Release(SessionUser.FirstTry);
        Assert.True(_controller.CanLaunch);
        shared.MarkUsed(SessionUser.FirstTry);
        Assert.True(_controller.SessionUsed);
        Assert.False(_controller.CanLaunch);
    }

    [Fact]
    public async Task AGameThatIsRefusedGivesTheSessionBackAndOneThatRunsKeepsIt()
    {
        _dock.Client = DockClientOutcome.Failed;
        await LaunchAsync();
        Assert.Null(_controller.LaunchSession.Holder);

        _dock.Client = DockClientOutcome.Ready;
        await LaunchAsync();
        Assert.Equal((SessionUser.Game, true), (_controller.LaunchSession.Holder, _controller.LaunchSession.IsUsed));
        Assert.False(_controller.LaunchSession.TryHold(SessionUser.Console));
    }

    // A second launch must not meet the lease of the first, so the flow is busy until it has ended.
    [Fact]
    public async Task TheFlowStaysBusyUntilTheLeaseOfARefusedLaunchHasEnded()
    {
        _session.StartFailure = "InvalidArgument";
        _dock.LeaseGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var launch = LaunchAsync();
        Assert.False(launch.IsCompleted);
        Assert.False(_controller.CanLaunch);
        _dock.LeaseGate.SetResult();
        await launch;

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.True(_controller.CanLaunch);
        _session.StartFailure = null;
        await LaunchAsync();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    [Fact]
    public async Task ADockHostThatCannotBeLaunchedStopsTheSession()
    {
        _session.LaunchFailure = "SystemFailure";

        await LaunchAsync();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(DockTexts.Fault, _controller.Message);
        Assert.Contains("Stop", _session.Calls);
        ClearedOnce();
    }

    [Theory]
    [InlineData("CreateDrive", nameof(DockTexts.DriveNotMade))]
    [InlineData("SignOff", nameof(DockTexts.SignOffFailed))]
    [InlineData("HandOver", nameof(DockTexts.TokenNotHandedOver))]
    public async Task AStepThatFailsLeavesTheSessionUnusedAndNothingBehind(string step, string message)
    {
        message = EnglishTexts.Text(typeof(DockTexts), message);
        _dock.Failures[step] = new IOException("C:/private/path");

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        NothingStarted();
        ClearedOnce();
        Assert.All(_workspace.Log.Lines, line => Assert.DoesNotContain("private", line.Message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(DockTokenHandover.NothingSaved, GameLaunchPhase.Refused, nameof(DockTexts.NotSignedIn))]
    [InlineData(DockTokenHandover.NoChannel, GameLaunchPhase.Failed, nameof(DockTexts.TokenNotHandedOver))]
    [InlineData(DockTokenHandover.Failed, GameLaunchPhase.Failed, nameof(DockTexts.TokenNotHandedOver))]
    public async Task ATokenThatIsNotHandedOverStartsNoSession(DockTokenHandover handover, GameLaunchPhase phase, string message)
    {
        message = EnglishTexts.Text(typeof(DockTexts), message);
        _dock.Handover = handover;

        await LaunchAsync();

        Assert.Equal(phase, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        NothingStarted();
        ClearedOnce();
    }

    [Theory]
    [InlineData("Client")]
    [InlineData("CreateDrive")]
    [InlineData("SignOff")]
    [InlineData("HandOver")]
    public async Task ACancellationAtAnyStepLeavesNothingBehind(string step)
    {
        using var stop = new CancellationTokenSource();
        _dock.During[step] = stop.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _controller.LaunchAsync(TestEntries.SteamId, stop.Token));

        Assert.Equal(GameLaunchPhase.Idle, _controller.Phase);
        NothingStarted();
        Assert.False(_dock.LeaseActive);
        Assert.False(_dock.HostHasToken);
        Assert.False(_dock.HasDrive);
    }

    // A fault in one step of the way out must not keep the others from running.
    [Theory]
    [InlineData("ClearToken")]
    [InlineData("RemoveDrive")]
    [InlineData("EndLease")]
    public async Task AWayOutGoesOnWhenOneOfItsStepsThrows(string step)
    {
        await LaunchAsync();
        _dock.Calls.Clear();
        _dock.Failures[step] = new InvalidOperationException("The test fails the call.");

        End(exit: 72);
        _dispatcher.RunPending();

        Assert.Equal(["CleanCache", "ClearToken", "RemoveDrive", "EndLease"], _dock.Calls);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(DockTexts.DescribeExit(72), _controller.Message);
    }

    [Fact]
    public async Task ACacheCleanupThatFailsDoesNotStopTheLaunch()
    {
        _valveCache.Failure = new IOException("The test fails the call.");

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    [Fact]
    public async Task AClientThatCannotBePreparedStartsNothing()
    {
        _dock.Client = DockClientOutcome.Failed;

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(DockTexts.ClientNotPrepared, _controller.Message);
        Assert.Equal(["RemoveDrive", "Client"], _dock.Calls);
        NothingStarted();
        Assert.True(File.Exists(_dock.PackagePath));
    }

    [Theory]
    [InlineData(DockClientOutcome.PackageMissing, nameof(DockTexts.PackageMissing))]
    [InlineData(DockClientOutcome.ContentNotSupported, nameof(DockTexts.ContentNotSupported))]
    public async Task PackagesThatAreGoneOrOfNoUseHaveTheirOwnMessage(DockClientOutcome outcome, string message)
    {
        message = EnglishTexts.Text(typeof(DockTexts), message);
        _dock.Client = outcome;

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        NothingStarted();
    }

    // The package that does not match goes, so that the title page offers it again.
    [Fact]
    public async Task APackageThatDoesNotMatchIsDiscarded()
    {
        await File.WriteAllTextAsync(_dock.PackagePath, "damaged", Token);
        _dock.Client = DockClientOutcome.PackagesUnusable;

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(DockTexts.PackagesNotSupported, _controller.Message);
        Assert.False(File.Exists(_dock.PackagePath));
        NothingStarted();
    }

    [Theory]
    [InlineData(TitleArchitecture.X86, true, nameof(DockTexts.ThirtyBitSteam))]
    [InlineData(TitleArchitecture.X86, false, nameof(DockTexts.ThirtyBit))]
    public async Task AThirtyTwoBitTitleIsRefusedFirst(TitleArchitecture architecture, bool steamApi, string message)
    {
        message = EnglishTexts.Text(typeof(DockTexts), message);
        _dock.Tokens.SignIn = null;
        Prepare(SteamLaunchVerdict.Dock, architecture, steamApi);

        await LaunchAsync();

        RefusedUntouched(message);
    }

    [Fact]
    public async Task AnUnknownArchitectureGoesOn()
    {
        Prepare(SteamLaunchVerdict.Dock, architecture: null);

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    [Fact]
    public async Task WithoutASignInTheLaunchIsRefused()
    {
        _dock.Tokens.SignIn = null;

        await LaunchAsync();

        RefusedUntouched("Sign in to Steam to play this game.");
    }

    [Fact]
    public async Task MissingPackagesAreOfferedAndNeverFetchedByALaunch()
    {
        File.Delete(_dock.PackagePath);

        await LaunchAsync();

        RefusedUntouched(DockTexts.Offer(FakeDock.PackageSize));
        Assert.Empty(_dock.Requests);
    }

    // What ships today: the pin table is empty.
    [Fact]
    public async Task WithoutAPinnedBuildADockTitleIsNotSupportedYet()
    {
        var dock = new FakeDock(_folder.Path, _dispatcher, _workspace.Log, pinned: false);
        dock.Tokens.SignIn = null;
        var controller = Controller(dock.Services);

        await controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Refused, controller.Phase);
        Assert.Equal(
            "This game needs Steam's own software to run, and this version of Paneport does not support it yet.",
            controller.Message);
        Assert.Empty(dock.Calls);
        Assert.Empty(dock.Tokens.Calls);
        NothingStarted();
    }

    [Fact]
    public async Task ABuildWithoutTheDockHostRefuses()
    {
        File.Delete(Path.Combine(_dock.Services.HostFolder, "dockhost.exe"));

        await LaunchAsync();

        RefusedUntouched(DockTexts.Fault);
    }

    [Fact]
    public async Task WithoutJitNothingOfTheDockPathIsTouched()
    {
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Empty(_dock.Calls);
        NothingStarted();
    }

    // The session's start publishes every drive letter, so an old one goes before a Direct game too.
    [Fact]
    public async Task ADirectGameStartsOnlyOnceAnOldDriveIsGone()
    {
        Prepare(SteamLaunchVerdict.Direct);
        _dock.Removes = false;

        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(DockTexts.DriveNotRemoved, _controller.Message);
        NothingStarted();

        _dock.Removes = true;
        _dock.Calls.Clear();
        await LaunchAsync();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["RemoveDrive"], _dock.Calls);
        Assert.True(_session.Config!.CapturesOutput);

        // A Direct game still ends with its own program.
        _frames.Present(16);
        Exit(Host, 0);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended.", _controller.Message);
        Assert.False(_dock.LeaseActive);
    }

    [Fact]
    public async Task ALaunchStopsADownloadOfThePackages()
    {
        File.Delete(_dock.PackagePath);
        _dock.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var download = _dock.Services.Download.StartAsync();
        Assert.True(_dock.Services.Download.IsRunning);
        Prepare(SteamLaunchVerdict.Direct);

        await LaunchAsync();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.False(_dock.Services.Download.IsRunning);
        Assert.Equal(DockTexts.DownloadStoppedForGame, _dock.Services.Download.Note);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    // The page after a game on the Dock path, where nobody counts presents: by the title's exit code.
    [Theory]
    [InlineData(0, GameEndKind.Ended)]
    [InlineData(255, GameEndKind.Ended)]
    [InlineData(0xC0000005, GameEndKind.ClosedByItself)]
    public async Task ADockGameIsToldByItsTitlesExitCode(long code, GameEndKind kind)
    {
        await LaunchAsync();
        StartTitle();

        Exit(Title, code);
        End(exit: 70);
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(kind, kind == GameEndKind.Ended ? null : _controller.Message), _controller.End);
    }

    [Fact]
    public async Task ADockSessionThatEndedWithoutTheTitlesCodeClosedByItself()
    {
        await LaunchAsync();
        StartTitle();

        EndSession();
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.ClosedByItself, _controller.Message), _controller.End);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(71)]
    public async Task ADockSessionWhoseTitleNeverRanCouldNotStart(long exit)
    {
        await LaunchAsync();

        End(exit);
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.NotStarted, _controller.Message), _controller.End);
    }

    [Theory]
    [InlineData(false, GameEndKind.NotStarted)]
    [InlineData(true, GameEndKind.ClosedByItself)]
    public async Task ADocksOwnFaultIsToldByWhetherTheTitleRan(bool titleRan, GameEndKind kind)
    {
        _session.LaunchFailure = "SystemFailure";
        if (titleRan)
        {
            _session.DuringLaunch = StartTitle;
        }

        await LaunchAsync();
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(kind, DockTexts.Fault), _controller.End);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADockGameThatThePlayerQuitHasEnded(bool titleRan)
    {
        await LaunchAsync();
        if (titleRan)
        {
            StartTitle();
        }

        _controller.Quit();
        EndSession();
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.Ended, null), _controller.End);
    }

    [Theory]
    [InlineData(0, GameEndKind.Ended)]
    [InlineData(0xC0000005, GameEndKind.ClosedByItself)]
    public async Task AStopThatFailedAsksToCloseNow(long code, GameEndKind kind)
    {
        _session.StopFailure = "SystemFailure";
        await LaunchAsync();
        StartTitle();

        Exit(Title, code);
        End(exit: 70);
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(kind, kind == GameEndKind.Ended ? DockTexts.CloseNow : _controller.Message), _controller.End);
        Assert.EndsWith(DockTexts.CloseNow, _controller.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADockGamesTimeIsCountedFromItsOwnProgramOnAndItsPictureNotMissed(bool starts)
    {
        var store = new SessionRecordStore(Path.Combine(_workspace.Root, "sessions"), _workspace.Log);
        using var monitor = new SessionMonitor(
            _controller,
            _frames,
            new MemoryWatch(_host, _workspace.Log),
            _host,
            new FakeDeviceInfo(),
            new BuildStamp("0123456789abcdef0123456789abcdef01234567", "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
            [],
            store,
            _dispatcher,
            _time,
            _workspace.Log,
            Timeout.InfiniteTimeSpan);
        await LaunchAsync();
        _time.Advance(TimeSpan.FromMinutes(1));
        if (starts)
        {
            StartTitle();
        }

        _time.Advance(TimeSpan.FromMinutes(2));
        monitor.Tick();
        Assert.False(monitor.IsPictureMissing);
        Assert.False(monitor.IsAwaitingPicture);
        if (starts)
        {
            Exit(Title, 0);
        }

        End(exit: 70);
        _dispatcher.RunPending();

        Assert.Equal(starts ? TimeSpan.FromMinutes(2) : null, monitor.PlayedFor);
    }

    private Task LaunchAsync() => _controller.LaunchAsync(TestEntries.SteamId, Token);

    private void StartTitle() =>
        _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, Title, 0, Parent: Host));

    private void Exit(ulong process, long code) => _host.Raise(process == Host
        ? new HostEventInfo(SessionEvents.ProcessExited, code, Host, 0, Role: ProgramRole.DockHost)
        : new HostEventInfo(SessionEvents.ProcessExited, code, process, 0, Parent: Host));

    private void EndSession() => _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));

    // The Dock host's exit always comes before the end of the session.
    private void End(long exit)
    {
        Exit(Host, exit);
        EndSession();
    }

    private void NothingStarted()
    {
        Assert.DoesNotContain("Start", _session.Calls);
        Assert.False(_session.HoldsLandscape);
        Assert.False(_controller.SessionUsed);
        Assert.True(_controller.CanLaunch);
    }

    private void RefusedUntouched(string message)
    {
        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        Assert.Empty(_dock.Calls);
        Assert.Empty(_prefixes.Installed);
        NothingStarted();
    }

    private void ClearedOnce()
    {
        Assert.Single(_dock.Calls, call => call == "ClearToken");
        Assert.Equal(_dock.Calls.Count(call => call == "SignOff") - (_dock.Failures.ContainsKey("SignOff") ? 1 : 0), _dock.Calls.Count(call => call == "EndLease"));
        Assert.False(_dock.LeaseActive);
        Assert.False(_dock.HostHasToken);
        Assert.False(_dock.HasDrive);
    }

    private GameSessionController Controller(DockServices dock, CompatDatabase? compat = null) => new(
        compat ?? _workspace.Compat,
        _workspace.Importer,
        _host,
        new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log),
        _prefixes,
        _session,
        _session,
        _settings,
        Path.Combine(_workspace.Root, "shader-caches"),
        _dispatcher,
        _time,
        _workspace.Log,
        _steam,
        _valveCache,
        dock,
        frames: _frames,
        closer: _closer,
        ownPresets: _workspace.Presets);

    // What the Steam side of the launch answers.
    private void Prepare(
        SteamLaunchVerdict verdict, TitleArchitecture? architecture = TitleArchitecture.X64, bool steamApi = true)
    {
        var folder = Path.Combine(_folder.Path, "common", "Orchard");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "game.exe"), [0x4D, 0x5A]);
        var bundled = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = "game.exe" },
            Architecture = architecture,
            Drm = new DrmClassification { Ceg = CegStatus.No },
        };
        var device = TestEntries.Steam() with
        {
            Drm = new DrmClassification { SteamApi = steamApi, SteamStub = false, SteamAppIdFile = false },
        };
        var title = new CompatTitle(
            TitleEntryResult.Loaded(bundled),
            TitleEntryResult.Loaded(device),
            CompatPrecedence.Merge(TestEntries.SteamId, bundled, device));
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(verdict, verdict == SteamLaunchVerdict.Direct ? [] : [SteamLaunchReason.NeedsDockPath]),
            title,
            new SteamInstall(TestEntries.SteamAppId, folder, "content") { BuildId = 9876 });
    }
}
