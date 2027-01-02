// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Core.Texts;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// How a session on the Direct path ends and what the player and the record are told of it: the cause, a
// game without a picture, and Quit (session-flow.md sections 3, 6 and 8). The session is the real
// launch flow and monitor over fakes.
public sealed class SessionEndTests : IDisposable
{
    private const string Library =
        "0024:err:module:import_dll Library example.dll (which is needed by L\"D:\\\\Example.exe\") not found";

    private const long NotFound = 0xC0000135;

    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFrameSource _frames = new();
    private readonly FakeCloseRequest _closer = new();
    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly SessionRecordStore _records;

    public SessionEndTests()
    {
        var jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = Controller(jit, _frames, _closer);
        _records = new SessionRecordStore(Path.Combine(_workspace.Root, "sessions"), _workspace.Log);
        _monitor = new SessionMonitor(
            _controller,
            _frames,
            new MemoryWatch(_host, _workspace.Log),
            _host,
            new FakeDeviceInfo(),
            new BuildStamp("0123456789abcdef0123456789abcdef01234567", "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
            [],
            _records,
            _dispatcher,
            _time,
            _workspace.Log,
            Timeout.InfiniteTimeSpan);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Missing => new EndReason(EndCause.MissingLibrary, "example.dll", NotFound).Describe();

    public void Dispose()
    {
        _monitor.Dispose();
        _workspace.Dispose();
    }

    [Fact]
    public async Task ACauseKnownAtTheEndComesInFrontOfTheCode()
    {
        await RunAsync();
        Lines(Library);

        await EndAsync(NotFound);

        Assert.Equal($"{Missing} The game stopped with exit code 0xC0000135.", _controller.Message);
        Assert.Null(_controller.Notice);
        var record = await ExportAsync();
        Assert.Equal(
            """{"type":"cause","s":0,"kind":"missingLibrary","exitCode":3221225781,"name":"example.dll"}""", record[^2]);
        Assert.StartsWith("""{"type":"end",""", record[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACrashSaysWhatHappenedBeforeWhatToDo()
    {
        await RunAsync();
        Lines("wine: Unhandled page fault on read access to 0000000000000000 at address 0000000000001000 (thread 0024), starting debugger...");

        await EndAsync(0xC0000005);

        Assert.Equal(
            "The game crashed (exit code 0xC0000005). You can close Paneport, open it again and try once more. If it happens again, send a problem report from Settings, under Help.",
            _controller.Message);
    }

    [Theory]
    [InlineData(0, "The game ended.")]
    [InlineData(3, "The game ended with exit code 3.")]
    [InlineData(-1, "The game stopped with exit code 0xFFFFFFFF.")]
    [InlineData(0x40010004, "The game stopped with exit code 0x40010004.")]
    [InlineData(0xC0000005, "The game crashed (exit code 0xC0000005).")]
    [InlineData(-1073741819, "The game crashed (exit code 0xC0000005).")]
    [InlineData(0xE06D7363, "The game crashed (exit code 0xE06D7363).")]
    [InlineData(0xC0000018, "The game stopped with exit code 0xC0000018.")]
    [InlineData(0xC000007B, "The game stopped with exit code 0xC000007B.")]
    [InlineData(0xC0000135, "The game stopped with exit code 0xC0000135.")]
    [InlineData(0xC0000139, "The game stopped with exit code 0xC0000139.")]
    [InlineData(0xC000013A, "The game stopped with exit code 0xC000013A.")]
    [InlineData(0xC0000142, "The game stopped with exit code 0xC0000142.")]
    public void OnlyTheCodeOfAnUnhandledExceptionIsCalledACrash(long code, string message) =>
        Assert.Equal(message, GameSessionController.ExitMessage(code));

    [Fact]
    public async Task ASessionThatEndedWithZeroNamesNoCause()
    {
        await RunAsync();
        _frames.Present(10);
        Lines(Library, "wine: Unhandled exception");

        await EndAsync(0);

        Assert.Equal("The game ended.", _controller.Message);
        Assert.DoesNotContain(await ExportAsync(), line => line.Contains("\"cause\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LinesBetweenTheStopAndItsEndStillReachTheMessage()
    {
        await RunAsync();
        Exit(NotFound);
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        Lines(Library);

        _dispatcher.RunPending();

        Assert.Equal($"{Missing} The game stopped with exit code 0xC0000135.", _controller.Message);
        Assert.Null(_controller.Notice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACauseAfterTheEndGoesIntoTheNoticeBesideAProcessLeftBehind(bool leftBehindFirst)
    {
        await RunAsync();
        await EndAsync(NotFound);
        Assert.Null(_controller.Notice);

        if (leftBehindFirst)
        {
            _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1));
            Lines(Library);
        }
        else
        {
            Lines(Library);
            _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1));
        }

        Assert.Equal(Missing + Environment.NewLine + GameSessionController.LeftBehindNotice, _controller.Notice);
        Assert.Equal("The game stopped with exit code 0xC0000135.", _controller.Message);
    }

    [Fact]
    public async Task ALateCauseIsInTheRecordAndToldOnce()
    {
        await RunAsync();
        await EndAsync(NotFound);
        var changes = 0;
        _controller.PropertyChanged += (_, change) =>
            changes += change.PropertyName == nameof(GameSessionController.Notice) ? 1 : 0;

        Lines(Library);
        Lines(Library);
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));

        Assert.Equal(1, changes);
        Assert.Equal(Missing, _controller.Notice);
        Assert.Contains(await ExportAsync(), line => line.Contains("\"cause\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedStartTellsItsCauseWithTheCodeOfTheEventOrOfTheHostsMessage(bool fromEvent)
    {
        _session.LaunchFailure = "SystemFailure";
        var id = await PlayableAsync();
        if (fromEvent)
        {
            // The exit's event arrived before the launch call failed.
            _session.DuringLaunch = () => Exit(NotFound);
        }
        else
        {
            _session.LaunchFailureMessage =
                "The program ended before it finished its start, with exit code 0xc0000135.";
        }

        await _controller.LaunchAsync(id, Token);
        Lines(Library);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(
            $"{Missing} The game's program could not start (exit code 0xC0000135).", _controller.Message);
    }

    // The runtime reports a start before it loads the libraries of the program, so a missing one ends a
    // program whose launch succeeded, often before the launch call has returned.
    [Fact]
    public async Task AProgramThatEndsWhileItsLaunchSucceedsTellsItsCause()
    {
        _session.DuringLaunch = () =>
        {
            Lines(Library);
            Exit(NotFound);
        };

        await _controller.LaunchAsync(await PlayableAsync(), Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal($"{Missing} The game stopped with exit code 0xC0000135.", _controller.Message);
    }

    [Fact]
    public async Task AFailedStartWithNoCauseNamesItsCode()
    {
        _session.LaunchFailure = "SystemFailure";
        _session.LaunchFailureMessage = "The program ended before it finished its start, with exit code 0xc000007b.";

        await _controller.LaunchAsync(await PlayableAsync(), Token);
        _dispatcher.RunPending();

        Assert.Equal("The game's program could not start (exit code 0xC000007B).", _controller.Message);
    }

    [Fact]
    public async Task TheExportRedactsTheNameOfACause()
    {
        await RunAsync();
        Lines("err: Library player" + "@example.invalid (which is needed by \"x\") not found");

        await EndAsync(NotFound);

        var cause = Assert.Single(await ExportAsync(), line => line.Contains("\"type\":\"cause\"", StringComparison.Ordinal));
        Assert.DoesNotContain("player@", cause, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"missingLibrary\"", cause, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThirtySecondsWithoutAPresentAreNotedOnce()
    {
        await RunAsync();

        Tick(TimeSpan.FromSeconds(29));
        Assert.False(_monitor.IsPictureMissing);
        Tick(TimeSpan.FromSeconds(1));
        Assert.True(_monitor.IsPictureMissing);
        Tick(TimeSpan.FromSeconds(60));
        _frames.Present(10);
        Tick(TimeSpan.Zero);
        Assert.False(_monitor.IsPictureMissing);

        await EndAsync(1);
        Assert.Equal(
            """{"type":"picture","s":30,"state":"none"}""",
            Assert.Single(await ExportAsync(), line => line.Contains("\"type\":\"picture\"", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task APictureIsAwaitedFromTheStartOfASessionUntilItsFirstPresent()
    {
        Assert.False(_monitor.IsAwaitingPicture);
        _frames.Present(10);
        await RunAsync();
        Tick(TimeSpan.FromSeconds(600));
        Assert.True(_monitor.IsAwaitingPicture);

        _frames.Present(10);
        Tick(TimeSpan.Zero);

        Assert.False(_monitor.IsAwaitingPicture);
    }

    [Fact]
    public async Task NoPictureIsAwaitedOnceTheSessionIsOver()
    {
        await RunAsync();

        await EndAsync(1);

        Assert.False(_monitor.IsAwaitingPicture);
    }

    [Fact]
    public async Task APresentBeforeTheTimeIsUpLeavesNothingToSay()
    {
        await RunAsync();
        Tick(TimeSpan.FromSeconds(29));
        _frames.Present(10);

        Tick(TimeSpan.FromSeconds(1));
        Tick(TimeSpan.FromSeconds(60));

        Assert.False(_monitor.IsPictureMissing);
    }

    [Fact]
    public async Task TheTimeAwayFromTheAppDoesNotCount()
    {
        await RunAsync();
        Tick(TimeSpan.FromSeconds(20));
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Background);
        _time.Advance(TimeSpan.FromMinutes(5));
        _monitor.Tick();
        _monitor.NotePresence(AppPresence.Active);

        Tick(TimeSpan.FromSeconds(9));
        Assert.False(_monitor.IsPictureMissing);
        Tick(TimeSpan.FromSeconds(1));
        Assert.True(_monitor.IsPictureMissing);
    }

    [Fact]
    public async Task AReadingThatFailsIsNoSignOfAMissingPicture()
    {
        await RunAsync();
        _frames.Failure = "SystemFailure";

        Tick(TimeSpan.FromSeconds(60));
        Assert.False(_monitor.IsPictureMissing);
        await EndAsync(0);

        Assert.Equal("The game ended.", _controller.Message);
        Assert.DoesNotContain(await ExportAsync(), line => line.Contains("\"type\":\"picture\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, "The game ended. Paneport did not see a picture from it.")]
    [InlineData(true, "The game ended.")]
    public async Task AnEndWithZeroSaysWhetherAPictureWasSeen(bool presented, string message)
    {
        // A present of before the session is none of its pictures.
        _frames.Present(10);
        await RunAsync();
        if (presented)
        {
            _frames.Present(10);
        }

        await EndAsync(0);

        Assert.Equal(message, _controller.Message);
    }

    [Fact]
    public async Task WithoutAFrameSourceAnEndWithZeroIsToldAsBefore()
    {
        var controller = Controller(
            new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log),
            null,
            null);

        await controller.LaunchAsync(await PlayableAsync(), Token);
        Exit(0);
        _dispatcher.RunPending();

        Assert.Equal("The game ended.", controller.Message);
    }

    [Fact]
    public async Task AGameThatClosesWhenAskedIsNotTerminated()
    {
        await RunAsync();
        Lines("wine: Unhandled exception");

        _controller.Quit();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal("Asking the game to close.", _controller.Message);
        Assert.Equal(1, _closer.Asked);
        Exit(0xC0000005);
        _dispatcher.RunPending();
        _time.Advance(GameSessionController.CloseBound);
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Equal(0xC0000005, _controller.ExitCode);
        Assert.Null(_controller.Cause);
        Assert.Equal(0, _time.ActiveTimers);
        var record = await ExportAsync();
        Assert.Contains("\"quit\":\"closed\"", record[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(record, line => line.Contains("\"type\":\"cause\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AGameThatDoesNotCloseIsTerminatedAfterFiveSeconds()
    {
        await RunAsync();

        _controller.Quit();
        _time.Advance(GameSessionController.CloseBound - TimeSpan.FromMilliseconds(1));
        _dispatcher.RunPending();
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        _dispatcher.RunPending();

        Assert.Equal(TimeSpan.FromSeconds(5), GameSessionController.CloseBound);
        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], _session.Calls);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Contains("\"quit\":\"timeout\"", (await ExportAsync())[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecondQuitEndsTheGameAtOnce()
    {
        await RunAsync();

        _controller.Quit();
        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(1, _closer.Asked);
        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], _session.Calls);
        Assert.Contains("\"quit\":\"again\"", (await ExportAsync())[^1], StringComparison.Ordinal);

        // The bound of the first Quit is gone, and the record was ended.
        Assert.Equal(0, _time.ActiveTimers);
    }

    [Fact]
    public async Task AGameThatCannotBeAskedIsTerminatedAtOnce()
    {
        _closer.Passes = () => false;
        await RunAsync();

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], _session.Calls);
        Assert.Contains("\"quit\":\"direct\"", (await ExportAsync())[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGameWhoseLauncherEndedClosesWithTheSessionsLastProgram()
    {
        await RunAsync();
        _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 8, 0, 7));
        Exit(0);

        _controller.Quit();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 8, 0, 7));
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Equal(GameQuit.Closed, _controller.QuitEnding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEndAtTheSameMomentAsTheBoundEndsTheSessionOnce(bool exitFirst)
    {
        await RunAsync();
        _controller.Quit();

        // The timer's callback waits for the UI thread while the exit's event arrives, or runs first.
        _time.Advance(GameSessionController.CloseBound);
        if (!exitFirst)
        {
            _dispatcher.RunPending();
        }

        Exit(0);
        _dispatcher.RunPending();

        Assert.Single(_session.Calls, "Stop");
        Assert.Equal(exitFirst ? 0 : 1, _session.Calls.Count(call => call == "Terminate(7)"));
        Assert.Equal(exitFirst ? GameQuit.Closed : GameQuit.Timeout, _controller.QuitEnding);
        Assert.Equal("The game was quit.", _controller.Message);
    }

    // What the page after a game says of the end.
    [Theory]
    [InlineData(0, GameEndKind.Ended)]
    [InlineData(3, GameEndKind.Ended)]
    [InlineData(255, GameEndKind.Ended)]
    [InlineData(256, GameEndKind.ClosedByItself)]
    [InlineData(-1, GameEndKind.ClosedByItself)]
    [InlineData(0xC0000005, GameEndKind.ClosedByItself)]
    public async Task AGameThatShowedAPictureIsToldByItsExitCode(long code, GameEndKind kind)
    {
        await RunAsync();
        _frames.Present(10);
        Assert.Null(_controller.End);
        var seen = new List<GameEnd?>();
        _controller.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(GameSessionController.Phase) && _controller.Phase == GameLaunchPhase.Ended)
            {
                seen.Add(_controller.End);
            }
        };

        await EndAsync(code);

        var end = new GameEnd(kind, kind == GameEndKind.Ended ? null : _controller.Message);
        Assert.Equal(end, Assert.Single(seen));
    }

    // The cause of a code from 1 to 255, after a game that showed a picture: the page after the game has it.
    [Fact]
    public async Task ACauseKnownBeforeAnEndThatCountsAsEndedIsOnThePageOnce()
    {
        await RunAsync();
        _frames.Present(10);
        Lines("0024:err:mscoree:CLRRuntimeInfo_GetRuntimeHost Wine Mono is not installed");

        await EndAsync(1);

        var cause = new EndReason(EndCause.DotNet, null, 1).Describe();
        Assert.Equal(new GameEnd(GameEndKind.Ended, cause), _controller.End);
        Assert.Null(_controller.Notice);
    }

    // A program that draws with GDI alone reports no present either, so its time and its code decide.
    [Theory]
    [InlineData(0, 59, GameEndKind.Ended, "Paneport saw no picture from it this time.")]
    [InlineData(3, 59, GameEndKind.NotStarted, "The game ended with exit code 3.")]
    [InlineData(0xC0000005, 59, GameEndKind.NotStarted, "The game crashed (exit code 0xC0000005).")]
    [InlineData(0, 60, GameEndKind.Ended, null)]
    [InlineData(3, 60, GameEndKind.Ended, null)]
    [InlineData(0xC0000005, 60, GameEndKind.ClosedByItself, "The game crashed (exit code 0xC0000005).")]
    public async Task WithoutAPictureItIsToldByItsTimeAndItsExitCode(
        long code, int seconds, GameEndKind kind, string? detail)
    {
        // A present of before the session is none of its pictures.
        _frames.Present(10);
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(seconds));

        await EndAsync(code);

        Assert.Equal(new GameEnd(kind, detail), _controller.End);
    }

    [Theory]
    [InlineData(0, GameEndKind.Ended)]
    [InlineData(0xC0000005, GameEndKind.ClosedByItself)]
    public async Task WithoutAFrameSourceAPictureIsNotMissed(long code, GameEndKind kind)
    {
        var controller = Controller(
            new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log),
            null,
            null);
        await controller.LaunchAsync(await PlayableAsync(), Token);

        Exit(code);
        _dispatcher.RunPending();

        Assert.Equal(kind, controller.End?.Kind);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task ASessionThatEndedWithoutACodeOfTheProgramClosedByItself(long status)
    {
        await RunAsync();
        _frames.Present(10);

        // The launcher ended with 0 and its game still runs, or nothing has ended yet.
        if (status != 0)
        {
            _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 8, 0, 7));
            Exit(0);
        }

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, status, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.ClosedByItself, _controller.Message), _controller.End);
    }

    // However the player quits, and whatever the program then answers.
    [Theory]
    [InlineData("closed")]
    [InlineData("timeout")]
    [InlineData("again")]
    [InlineData("direct")]
    public async Task AGameThatThePlayerQuitHasEnded(string how)
    {
        _closer.Passes = () => how != "direct";
        await RunAsync();

        _controller.Quit();
        if (how == "closed")
        {
            Exit(0xC0000005);
        }
        else if (how == "timeout")
        {
            _time.Advance(GameSessionController.CloseBound);
        }
        else if (how == "again")
        {
            _controller.Quit();
        }

        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.Ended, null), _controller.End);
        Assert.Null(_controller.MayBeIncompleteNote);
    }

    [Fact]
    public async Task AProgramThatDoesNotStartCouldNotStart()
    {
        _session.LaunchFailure = "SystemFailure";
        _session.DuringLaunch = () => _frames.Present(10);

        await _controller.LaunchAsync(await PlayableAsync(), Token);
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.NotStarted, _controller.Message), _controller.End);
    }

    [Fact]
    public async Task ASessionThatEndsWhileTheProgramStartsCouldNotStart()
    {
        _session.DuringLaunch = () =>
        {
            _frames.Present(10);
            _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        };

        await _controller.LaunchAsync(await PlayableAsync(), Token);
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.NotStarted, _controller.Message), _controller.End);
    }

    [Theory]
    [InlineData("SessionExists")]
    [InlineData("SystemFailure")]
    public async Task AStartThatUsesTheSessionUpCouldNotStart(string status)
    {
        _session.StartFailure = status;

        await _controller.LaunchAsync(await PlayableAsync(), Token);

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(new GameEnd(GameEndKind.NotStarted, _controller.Message), _controller.End);
    }

    // What may be wrong with an added game is said only where the player cannot have played it. One who reads a
    // message box before they tap it away takes longer, where no picture came and the code is not 0.
    [Theory]
    [InlineData(0, 59, false, true)]
    [InlineData(1, 59, false, true)]
    [InlineData(0xC0000005, 59, false, true)]
    [InlineData(1, 59, true, true)]
    [InlineData(0, 59, true, false)]
    [InlineData(0, 60, false, false)]
    [InlineData(0, 299, false, false)]
    [InlineData(1, 60, false, true)]
    [InlineData(1, 299, false, true)]
    [InlineData(0xC0000005, 299, false, true)]
    [InlineData(1, 300, false, false)]
    [InlineData(1, 60, true, false)]
    [InlineData(0xC0000005, 60, true, false)]
    public async Task AnAddedGameThatEndedSoonMayBeIncomplete(long code, int seconds, bool presented, bool told)
    {
        // A present of before the session is none of its pictures.
        _frames.Present(10);
        await RunAsync();
        if (presented)
        {
            _frames.Present(10);
        }

        _time.Advance(TimeSpan.FromSeconds(seconds));

        await EndAsync(code);

        Assert.Equal(told ? GameEndTexts.FilesMayBeIncomplete : null, _controller.MayBeIncompleteNote);
    }

    [Fact]
    public async Task WhereThePresentsCannotBeReadOneMinuteIsSoon()
    {
        _frames.Failure = "SystemFailure";
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(60));

        await EndAsync(1);

        Assert.Null(_controller.MayBeIncompleteNote);
    }

    // The longer time is for the likely cause alone: the end itself reads as that of a game that ran.
    [Fact]
    public async Task ALaterEndWithALikelyCauseIsNoFailureToStart()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(120));

        await EndAsync(1);

        Assert.Equal(new GameEnd(GameEndKind.Ended, null), _controller.End);
        Assert.Equal(GameEndTexts.FilesMayBeIncomplete, _controller.MayBeIncompleteNote);
    }

    [Fact]
    public async Task AnAddedGameWhoseStartFailedMayBeIncomplete()
    {
        _session.LaunchFailure = "SystemFailure";

        await _controller.LaunchAsync(await PlayableAsync(), Token);
        _dispatcher.RunPending();

        Assert.Equal(GameEndTexts.FilesMayBeIncomplete, _controller.MayBeIncompleteNote);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-9, false)]
    public async Task ASessionThatFailedIsACauseByItself(long status, bool told)
    {
        await RunAsync();

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, status, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal(told, _controller.MayBeIncompleteNote is not null);
    }

    // An exact cause says more than a guess. A crash says nothing of why, and a line that names a library
    // says which file to look for.
    [Theory]
    [InlineData(0xC0000135, true, null)]
    [InlineData(0xC0000005, true, "example.dll")]
    [InlineData(1, false, "example.dll")]
    public async Task ALibraryThatALineNamedIsSaidUnlessTheCauseIsExact(long code, bool crashed, string? named)
    {
        await RunAsync();
        Lines(Library);
        if (crashed)
        {
            Lines("wine: Unhandled page fault on read access to 0000000000000000");
        }

        await EndAsync(code);

        Assert.Equal(named is null ? null : GameEndTexts.FileMayBeMissing(named), _controller.MayBeIncompleteNote);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(NotFound, false)]
    public async Task ALibraryNamedAfterTheEndChangesTheNoteOrTakesItAway(long code, bool stays)
    {
        await RunAsync();
        await EndAsync(code);
        Assert.Equal(GameEndTexts.FilesMayBeIncomplete, _controller.MayBeIncompleteNote);
        var changes = 0;
        _controller.PropertyChanged += (_, change) =>
            changes += change.PropertyName == nameof(GameSessionController.Guess) ? 1 : 0;

        Lines(Library);
        Lines(Library);

        Assert.Equal(1, changes);
        Assert.Equal(stays ? GameEndTexts.FileMayBeMissing("example.dll") : null, _controller.MayBeIncompleteNote);
    }

    [Fact]
    public async Task AGameWithMoreThanOneProgramNamesTheOtherWayToo()
    {
        var id = await PlayableAsync();
        _workspace.AddProgram(id, "bin/orchard.exe");
        await _controller.LaunchAsync(id, Token);

        await EndAsync(1);

        Assert.Equal(
            "The game's files may be incomplete. If you have a complete copy, remove this game and add that copy. "
            + "You can also choose another program on the game's page.",
            _controller.MayBeIncompleteNote);
        using (EnglishTexts.Chinese())
        {
            Assert.Equal(
                "可能是游戏文件不全。如果你有完整的一份，先删掉现在这个，再导入那一份。"
                + "也可以在游戏页面换一个程序试试。",
                _controller.MayBeIncompleteNote);
        }
    }

    // What was found in the program says more than a guess at its files.
    [Fact]
    public async Task AWrapperIsSaidToHaveBeenStoppedByItsProtection()
    {
        await _controller.LaunchAsync(await _workspace.ImportAsync("Orchard", "wrapper"), Token);
        Lines(Library);

        await EndAsync(1);

        Assert.Equal(GameEndTexts.CopyProtectionMayHaveStopped, _controller.MayBeIncompleteNote);
    }

    // S8.6.6: a game that names a graphics API that Paneport cannot show yet. It is said only where nothing
    // was seen, however long the game ran, and then nobody guesses that its files are incomplete.
    [Theory]
    [InlineData(0, 5, false, "This game may use DirectX 9, which Paneport does not support yet.")]
    [InlineData(1, 5, false, "This game may use DirectX 9, which Paneport does not support yet.")]
    [InlineData(0xC0000005, 5, false, "This game may use DirectX 9, which Paneport does not support yet.")]
    [InlineData(1, 600, false, "This game may use DirectX 9, which Paneport does not support yet.")]
    [InlineData(1, 5, true, "The game's files may be incomplete. If you have a complete copy, remove this game and add that copy.")]
    [InlineData(1, 600, true, null)]
    [InlineData(0, 5, true, null)]
    public async Task AGameThatNamesDirectX9AndShowsNothingMayUseIt(long code, int seconds, bool presented, string? guess)
    {
        await RunAsync("d3d9.dll");
        if (presented)
        {
            _frames.Present(10);
        }

        _time.Advance(TimeSpan.FromSeconds(seconds));

        await EndAsync(code);

        Assert.Equal("DirectX 9", _controller.UnsupportedGraphics);
        Assert.Equal(guess, _controller.Guess);
    }

    [Theory]
    [InlineData("d3d8.dll", "DirectX 8")]
    [InlineData("d3d12.dll", "DirectX 12")]
    [InlineData("vulkan-1.dll", "Vulkan")]
    [InlineData("d3d11.dll", null)]
    public async Task TheApiIsNamedAsPlayersKnowIt(string library, string? name)
    {
        await RunAsync(library);
        await EndAsync(1);

        Assert.Equal(name, _controller.UnsupportedGraphics);
        Assert.Equal(name is null ? GameEndTexts.FilesMayBeIncomplete : GameEndTexts.MayUse(name), _controller.Guess);
        Assert.Equal(
            name is null ? 0 : 1,
            _workspace.Log.Lines.Count(line => line.Message == $"The program names {name}, which Paneport cannot show yet."));
    }

    // A player gives up a game that shows nothing, and then wants to know why.
    [Fact]
    public async Task AGameWithoutAPictureThatThePlayerQuitSaysItToo()
    {
        await RunAsync("d3d9.dll");
        _time.Advance(TimeSpan.FromMinutes(3));

        _controller.Quit();
        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(new GameEnd(GameEndKind.Ended, null), _controller.End);
        Assert.Equal(GameEndTexts.MayUse("DirectX 9"), _controller.Guess);
        using (EnglishTexts.Chinese())
        {
            Assert.Equal("这个游戏可能用的是 DirectX 9，Paneport 现在还不支持。", _controller.Guess);
        }
    }

    // S8.6.6: a game on a browser engine. It is said where the game failed or ended soon, and where nothing of it was
    // seen, and then alone: neither the API that its files name nor the files themselves are to blame.
    [Theory]
    [InlineData(0, 5, false, true)]
    [InlineData(1, 5, false, true)]
    [InlineData(0x80000003, 5, false, true)]
    [InlineData(1, 5, true, true)]
    [InlineData(1, 600, false, true)]
    [InlineData(0, 5, true, false)]
    [InlineData(1, 600, true, false)]
    public async Task AGameOnABrowserEngineThatDidNotGoWellNamesThatAlone(
        long code, int seconds, bool presented, bool told)
    {
        await RunOnAnEngineAsync();
        if (presented)
        {
            _frames.Present(10);
        }

        _time.Advance(TimeSpan.FromSeconds(seconds));
        Assert.Null(_controller.Guess);

        await EndAsync(code);

        Assert.Equal(
            told ? "This game runs in a web browser of its own, which Paneport most likely cannot run yet." : null,
            _controller.Guess);
        using (EnglishTexts.Chinese())
        {
            Assert.Equal(told ? "这个游戏是在自带的浏览器里运行的，Paneport 现在多半还跑不了。" : null, _controller.Guess);
        }

        // The notice in the game names no API either.
        Assert.Null(_controller.UnsupportedGraphics);
        Assert.Single(
            _workspace.Log.Lines,
            line => line.Message == "The game is built on NW.js, which Paneport most likely cannot run yet.");
    }

    [Fact]
    public async Task AGameOnABrowserEngineWithoutAPictureThatThePlayerQuitSaysItToo()
    {
        await RunOnAnEngineAsync();
        _time.Advance(TimeSpan.FromMinutes(3));

        _controller.Quit();
        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(GameEndTexts.RunsInABrowser, _controller.Guess);
    }

    [Fact]
    public async Task AGameOnABrowserEngineWhoseStartFailedSaysItAndAnExactCauseTakesItAway()
    {
        _session.LaunchFailure = "SystemFailure";
        await _controller.LaunchAsync(await OnAnEngineAsync(), Token);
        _dispatcher.RunPending();
        Assert.Equal(GameEndTexts.RunsInABrowser, _controller.Guess);

        // A line that names a library is no guess of its own, and with the code of a missing one it is the cause.
        using var other = new SessionEndTests();
        await other.RunOnAnEngineAsync();
        await other.EndAsync(NotFound);
        Assert.Equal(GameEndTexts.RunsInABrowser, other._controller.Guess);
        other.Lines(Library);
        Assert.Null(other._controller.Guess);
    }

    [Fact]
    public async Task ABrowserEngineOfAGameThatDidNotGetAsFarIsNotSaidOfTheNextOne()
    {
        var engine = await OnAnEngineAsync();
        var next = await _workspace.ImportAsync("Quarry", "clean");
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        await _controller.LaunchAsync(engine, Token);
        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);

        _host.JitStatus = new JitStatus { State = JitState.Ready };
        await _controller.LaunchAsync(next, Token);
        await EndAsync(1);

        Assert.Equal(GameEndTexts.FilesMayBeIncomplete, _controller.Guess);
    }

    [Fact]
    public async Task AMissingFileIsSaidBesideTheApiAndAnExactCauseAlone()
    {
        await RunAsync("d3d9.dll");
        Lines(Library);
        await EndAsync(1);
        Assert.Equal(
            GameEndTexts.MayUse("DirectX 9") + " " + GameEndTexts.FileMayBeMissing("example.dll"), _controller.Guess);

        // The exact cause comes with a line after the end.
        using var other = new SessionEndTests();
        await other.RunAsync("d3d9.dll");
        await other.EndAsync(NotFound);
        Assert.Equal(GameEndTexts.MayUse("DirectX 9"), other._controller.Guess);
        other.Lines(Library);
        Assert.Null(other._controller.Guess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AProgramThatNeverRanSaysNothingOfItsPicture(bool failed)
    {
        // The launch fails, or the session ends during the launch and no program was seen.
        _session.LaunchFailure = failed ? "SystemFailure" : null;
        _session.DuringLaunch = () =>
        {
            if (!failed)
            {
                _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
            }
        };

        await _controller.LaunchAsync(await PlayableAsync("d3d9.dll"), Token);
        _dispatcher.RunPending();

        Assert.Equal(GameEndKind.NotStarted, _controller.End?.Kind);
        Assert.Equal(failed ? GameEndTexts.FilesMayBeIncomplete : null, _controller.Guess);
    }

    [Fact]
    public async Task ASessionThatTheHostEndedWithAStatusSaysNothingOfThePicture()
    {
        await RunAsync("d3d9.dll");

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 5, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Null(_controller.Guess);
    }

    [Fact]
    public async Task TheCheckProgramIsNoGameOfThePlayers()
    {
        _workspace.ReviewGameCheck(_workspace.BringGameCheck());
        await _workspace.Importer.PlaceGameCheckAsync();
        await _controller.LaunchAsync(GameCheck.Id, Token);

        await EndAsync(1);

        Assert.Null(_controller.MayBeIncompleteNote);
    }

    private GameSessionController Controller(JitFlow jit, IFrameSource? frames, FakeCloseRequest? closer) => new(
        _workspace.Compat,
        _workspace.Importer,
        _host,
        jit,
        new FakePrefixInstaller(),
        _session,
        _session,
        new FakeSettingsStore(),
        Path.Combine(_workspace.Root, "shader-caches"),
        _dispatcher,
        _time,
        _workspace.Log,
        frames: frames,
        closer: closer);

    // An added game whose program also imports a library, or none.
    private async Task<TitleId> PlayableAsync(string? library = null)
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        if (library is not null)
        {
            var image = new SyntheticImage();
            image.Imports.Add("KERNEL32.dll");
            image.Imports.Add(library);
            await File.WriteAllBytesAsync(
                Path.Combine(_workspace.Importer.InstallFolderOf(id), SyntheticFolder.MainProgram), image.Build(), Token);
        }

        return id;
    }

    // Its program names DirectX 9 too, as an engine's files may.
    private async Task<TitleId> OnAnEngineAsync()
    {
        var id = await PlayableAsync("d3d9.dll");
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace.Importer.InstallFolderOf(id), "nw.dll"), [], Token);
        return id;
    }

    private async Task RunOnAnEngineAsync()
    {
        await _controller.LaunchAsync(await OnAnEngineAsync(), Token);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    private async Task RunAsync(string? library = null)
    {
        await _controller.LaunchAsync(await PlayableAsync(library), Token);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    private void Exit(long code) => _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, code, 7, 0));

    private Task EndAsync(long code)
    {
        Exit(code);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        return Task.CompletedTask;
    }

    private void Lines(params string[] lines) => _host.RaiseLines([.. lines.Select(line =>
        new HostLogEntry(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + line, HostLineSource.Runtime))]);

    private void Tick(TimeSpan time)
    {
        _time.Advance(time);
        _monitor.Tick();
    }

    // The export of the record, one string for each line, once the record has its end.
    private async Task<string[]> ExportAsync()
    {
        _monitor.Dispose();
        var export = await _records.ExportAsync(Assert.Single(_records.List()), new PersonalDataRedactor([]), Token);
        return await File.ReadAllLinesAsync(export, Token);
    }
}
