// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S4.0.2: the console page's view model over a fake session and the fake host: the output, the
// prefix, each way a run can be refused or fail, the events, and the summary of the run.
public sealed class ConsoleViewModelTests
{
    private readonly FakeServices _fakes = new();
    private readonly FakeGuestSession _session = new();
    private readonly FakeNavigator _navigator = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly LaunchSession _launchSession = new();
    private ConsoleViewModel? _console;
    private IGameScreen? _screen;
    private DetachClock? _clock;
    private Func<Task<string>>? _export;

    private ConsoleViewModel Console => _console ??= Create();

    private static HostEventInfo Event(uint kind, long code = 0, ulong handle = 0) => new(kind, code, handle, 0);

    // The event of a program that the launched one, 7, started.
    private static HostEventInfo Child(uint kind, long code, ulong handle) => new(kind, code, handle, 0, 7);

    private static HostLogEntry Out(string text, bool continuation = false, ulong process = 7) =>
        new(LogLevel.Information, 1, text, HostLineSource.GuestOutput, process, continuation);

    [Fact]
    public void TheConsoleStartsWithNothingRunAndNoSummary()
    {
        Assert.Equal("Console", Console.Header);
        Assert.Equal("Nothing has run yet.", Console.Status);
        Assert.Equal("The template prefix is being installed.", Console.PrefixText);
        Assert.Equal(string.Empty, Console.Output);
        Assert.False(Console.SummaryVisible);
        Assert.Empty(Console.SummaryRows);
        Assert.False(Console.JitOfferVisible);
        Assert.Null(Console.FailureText);
        Assert.Null(Console.RelaunchMessage);
        Assert.Equal("Windows programs need JIT. Open JIT setup, enable JIT, and come back.", Console.JitOfferText);
        Assert.Equal(_session.Programs, Console.Programs);
        Assert.False(Console.TerminateCommand.CanExecute(null));
        Assert.False(Console.StopSessionCommand.CanExecute(null));
    }

    // ---- the prefix ----

    [Fact]
    public void AnInstalledPrefixIsSaidOnceWithTheFilesAndTheTime()
    {
        Assert.Empty(Console.Output);

        _session.CompletePrefix(FakeGuestSession.Installed(files: 12, milliseconds: 3_456));

        const string Sentence = "The template prefix was installed into Library/Application Support/prefixes/default. 12 files were materialized in 3,456 ms.";
        Assert.Equal(Sentence, Console.PrefixText);
        Assert.Equal("console: " + Sentence, Console.Output);
    }

    [Theory]
    [InlineData(PrefixInstallOutcome.AlreadyCurrent, "The template prefix in prefixes/default is up to date; nothing was installed.")]
    [InlineData(PrefixInstallOutcome.Updated, "The template prefix in prefixes/default was updated.")]
    [InlineData(PrefixInstallOutcome.NoTemplate, "This build holds no template prefix, so nothing was installed.")]
    [InlineData(PrefixInstallOutcome.TemplateOlder, "The prefix in prefixes/default comes from a newer template than this build's; it was left as it is.")]
    [InlineData(PrefixInstallOutcome.Unmanaged, "The prefix in prefixes/default was not made by Paneport; it was left as it is.")]
    [InlineData(PrefixInstallOutcome.Failed, "Installing the template prefix failed: marker invalid.")]
    public void EachOutcomeOfTheInstallerHasItsOwnSentence(PrefixInstallOutcome outcome, string sentence)
    {
        _session.CompletePrefix(new PrefixInstallResult(outcome, "prefixes/default", 1, 1, "marker invalid"));

        Assert.Equal(sentence, Console.PrefixText);
        Assert.Equal("console: " + sentence, Console.Output);
    }

    [Fact]
    public void AFailedInstallerRunIsSaidWithItsTypeOnlyAndNeverEscapes()
    {
        _ = Console;

        _session.FailPrefix(new InvalidOperationException("/private/var/secret/path"));

        Assert.Equal("The template prefix could not be installed.", Console.PrefixText);
        Assert.DoesNotContain("secret", Console.Output, StringComparison.Ordinal);
        Assert.Contains(_fakes.Log.Lines, line => line.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        Assert.DoesNotContain(_fakes.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePrefixIsSaidOnceEvenWhenItWasDoneBeforeThePageExisted()
    {
        _session.CompletePrefix();

        var console = Create();

        Assert.DoesNotContain('\n', console.Output);
        Assert.StartsWith("console: The template prefix was installed", console.Output, StringComparison.Ordinal);
    }

    // ---- lines ----

    [Fact]
    public void LinesKeepTheirOrderAndGetThePrefixOfTheirSource()
    {
        _ = Console;
        _fakes.Host.RaiseLines(
            Out("hello"),
            new HostLogEntry(LogLevel.Warning, 1, "oops", HostLineSource.GuestErrors, 7),
            new HostLogEntry(LogLevel.Information, 1, "wine started", HostLineSource.Runtime),
            new HostLogEntry(LogLevel.Information, 1, "session up", HostLineSource.Host),
            Out("world"));

        Assert.Equal("hello\nstderr: oops\nruntime: wine started\nhost: session up\nworld", Console.Output);
    }

    [Fact]
    public void AContinuationGoesOntoTheLastLineOfTheSameSourceAndProcess()
    {
        _ = Console;
        _fakes.Host.RaiseLines(Out("a long li"), Out("ne that was cut", continuation: true));
        _fakes.Host.RaiseLines(Out(" and cut again", continuation: true));

        Assert.Equal("a long line that was cut and cut again", Console.Output);

        // Another process or another source starts a line of its own.
        _fakes.Host.RaiseLines(Out("tail", continuation: true, process: 8));
        _fakes.Host.RaiseLines(new HostLogEntry(LogLevel.Information, 1, "more", HostLineSource.GuestErrors, 8, true));
        Assert.Equal("a long line that was cut and cut again\ntail\nstderr: more", Console.Output);
    }

    // A program that never ends its line cannot grow one kept line without end.
    [Fact]
    public void ALineStopsGrowingAtItsBound()
    {
        _ = Console;
        var piece = new string('x', 511);
        _fakes.Host.RaiseLines([Out(piece), .. Enumerable.Range(0, 19).Select(_ => Out(piece, continuation: true))]);

        var lines = Console.Output.Split('\n');
        Assert.Equal([8 * 511, 8 * 511, 4 * 511], lines.Select(line => line.Length));
    }

    [Fact]
    public void ADropReportShowsTheCountWithThePrefixOfItsSource()
    {
        _ = Console;
        _fakes.Host.RaiseLines(
            Out("before"),
            new HostLogEntry(LogLevel.Warning, 0, "12 lines dropped", HostLineSource.GuestOutput, 7, DroppedLines: 12),
            new HostLogEntry(LogLevel.Warning, 0, "3 lines dropped", HostLineSource.GuestErrors, 7, DroppedLines: 3),
            new HostLogEntry(LogLevel.Warning, 0, "1 lines dropped", HostLineSource.Runtime, 0, DroppedLines: 1),
            Out("after", continuation: true));

        Assert.Equal("before\n[12 lines dropped]\nstderr: [3 lines dropped]\nruntime: [1 lines dropped]\nafter", Console.Output);
    }

    [Fact]
    public void TheAddressMapIsSkippedExceptItsMaximumAddress()
    {
        _ = Console;
        _fakes.Host.RaiseLines(
            new HostLogEntry(LogLevel.Information, 1, "address map: 0000000010000000-0000000010001000 free", HostLineSource.Host),
            new HostLogEntry(LogLevel.Information, 1, "address map: max_address 0x7ffffffeffff", HostLineSource.Host),
            new HostLogEntry(LogLevel.Information, 1, "address map: 0000000020000000-0000000020001000 used", HostLineSource.Host),
            Out("address map: shown, because a program wrote it"));

        Assert.Equal("host: address map: max_address 0x7ffffffeffff\naddress map: shown, because a program wrote it", Console.Output);
    }

    [Fact]
    public void OnlyTheLast500LinesShowAndTheFirstLineSaysHowManyDoNot()
    {
        _ = Console;
        _fakes.Host.RaiseLines([.. Enumerable.Range(0, 520).Select(index => Out($"line {index}"))]);

        var lines = Console.Output.Split('\n');
        Assert.Equal(ConsoleViewModel.MaxLines + 1, lines.Length);
        Assert.Equal("[20 earlier lines not shown]", lines[0]);
        Assert.Equal("line 20", lines[1]);
        Assert.Equal("line 519", lines[^1]);
    }

    [Fact]
    public void TheOutputChangesOncePerBatch()
    {
        var changes = 0;
        Console.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(ConsoleViewModel.Output) ? 1 : 0;

        _fakes.Host.RaiseLines(Out("a"), Out("b"), Out("c"), Out("d"));

        Assert.Equal(1, changes);
    }

    // ---- running ----

    [Fact]
    public async Task RunningTheSampleStartsTheSessionThenLaunchesAndSaysSo()
    {
        Ready();
        _session.CompletePrefix();
        var seenAtStart = string.Empty;
        _session.OnStart = () => seenAtStart = Console.Output;

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal(["Start", "Launch(console.exe)"], _session.Calls);
        Assert.DoesNotContain("Session started.", seenAtStart, StringComparison.Ordinal);
        Assert.EndsWith("console: Session started.", Console.Output, StringComparison.Ordinal);
        Assert.Equal("Running console.exe.", Console.Status);
        Assert.True(Console.SummaryVisible);
        Assert.True(Console.TerminateCommand.CanExecute(null));
        Assert.True(Console.StopSessionCommand.CanExecute(null));
        Assert.Null(Console.FailureText);
    }

    // The head keeps the screen on by it: iOS would lock the phone in a run that nobody touches.
    [Fact]
    public async Task ASessionCountsAsRunningUntilItHasEndedAndNotWhenItDoesNotStart()
    {
        Ready();
        _session.CompletePrefix();
        var seen = new List<bool>();
        Console.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ConsoleViewModel.IsSessionRunning))
            {
                seen.Add(Console.IsSessionRunning);
            }
        };
        _session.StartFailure = new NativeHostException("JitNotReady", "The JIT pool is not ready.", null);
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Empty(seen);

        _session.StartFailure = null;
        await Console.RunSampleCommand.ExecuteAsync(null);
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        Assert.Equal([true], seen);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal([true, false], seen);
    }

    [Fact]
    public async Task ARunFromTheListLaunchesThatProgram()
    {
        Ready();
        _session.CompletePrefix();

        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);

        Assert.Equal(["Start", "Launch(pool.exe requests)"], _session.Calls);
        Assert.Equal("pool.exe requests", Row("Program"));
    }

    [Fact]
    public async Task ARunWaitsForThePrefixAndRefusesWhenThereIsNone()
    {
        Ready();
        var running = Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Empty(_session.Calls);
        Assert.Equal("Starting console.exe.", Console.Status);

        _session.CompletePrefix(new PrefixInstallResult(PrefixInstallOutcome.Failed, "prefixes/default", null, null, "template marker invalid"));
        await running;

        Assert.Empty(_session.Calls);
        Assert.StartsWith("The template prefix is not installed, so the program cannot run.", Console.FailureText, StringComparison.Ordinal);
        Assert.False(Console.SummaryVisible);
        Assert.True(Console.RunSampleCommand.CanExecute(null));
    }

    [Fact]
    public async Task ARunWaitsForThePrefixAndGoesOnWhenItIsThere()
    {
        Ready();
        var running = Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Empty(_session.Calls);

        _session.CompletePrefix();
        await running;

        Assert.Equal(["Start", "Launch(console.exe)"], _session.Calls);
    }

    [Fact]
    public async Task AJitThatIsNotReadyOffersJitSetupAndStartsNothing()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        _session.CompletePrefix();

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Empty(_session.Calls);
        Assert.True(Console.JitOfferVisible);
        Assert.False(Console.SummaryVisible);
        Assert.Null(Console.FailureText);
        Assert.True(_fakes.Host.JitReads >= 2);
    }

    [Fact]
    public async Task AJitStateThatCannotBeReadOffersJitSetupToo()
    {
        _fakes.Host.JitUnreadable = true;
        _session.CompletePrefix();

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Empty(_session.Calls);
        Assert.True(Console.JitOfferVisible);
    }

    [Fact]
    public async Task TheHostRefusingForJitAlsoOffersJitSetup()
    {
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new NativeHostException("JitNotReady", "The JIT pool is not ready.", null);

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal(["Start"], _session.Calls);
        Assert.True(Console.JitOfferVisible);
        Assert.Null(Console.FailureText);
        Assert.False(Console.SummaryVisible);
        Assert.DoesNotContain("Session started.", Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOfferGoesAwayWhenJitReachesReady()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.True(Console.JitOfferVisible);

        Ready();
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));

        Assert.False(Console.JitOfferVisible);
    }

    [Fact]
    public async Task OpeningJitSetupPushesTheJitSetupPage()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);

        await Console.OpenJitSetupCommand.ExecuteAsync(null);

        Assert.IsType<JitSetupViewModel>(Assert.Single(_navigator.Pushed));
    }

    [Fact]
    public async Task ASecondRunTheHostRefusesShowsTheRelaunchMessageAndKeepsTheFirstRunsOutputAndSummary()
    {
        Ready();
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);
        _fakes.Host.RaiseLines(Out("first run output"));
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        var output = Console.Output;
        var summary = Console.SummaryRows;
        _session.StartFailure = new NativeHostException("SessionExists", "A session has already run.", null);

        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);

        Assert.Equal(ConsoleViewModel.RelaunchText, Console.RelaunchMessage);
        Assert.Equal("A session has already run in this launch. Close Paneport in the app switcher, open it again, enable JIT and run the program again.", Console.RelaunchMessage);
        Assert.Equal(output, Console.Output);
        Assert.Same(summary, Console.SummaryRows);
        Assert.Equal("console.exe", Row("Program"));
        Assert.Null(Console.FailureText);
        Assert.False(Console.JitOfferVisible);
    }

    // The launch's one session is shared with the games and with the first try of the Dock host.
    [Fact]
    public async Task NothingRunsWhileSomethingElseHasTheSession()
    {
        Ready();
        _session.CompletePrefix();
        Assert.True(Console.RunSampleCommand.CanExecute(null));

        _launchSession.TryHold(SessionUser.Game);
        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.Equal(ConsoleViewModel.TakenText, Console.RelaunchMessage);
        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);
        Assert.Empty(_session.Calls);

        _launchSession.Release(SessionUser.Game);
        Assert.True(Console.RunSampleCommand.CanExecute(null));
        Assert.Null(Console.RelaunchMessage);

        _launchSession.MarkUsed(SessionUser.Game);
        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.Equal(ConsoleViewModel.RelaunchText, Console.RelaunchMessage);
    }

    [Fact]
    public async Task ARunKeepsTheSessionAndARefusedOneGivesItBack()
    {
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Null(_launchSession.Holder);

        Ready();
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Equal((SessionUser.Console, true), (_launchSession.Holder, _launchSession.IsUsed));
    }

    // After a session ran, the host decides, whatever the JIT state looks like now.
    [Fact]
    public async Task AfterASessionRanTheHostIsAskedEvenWhenJitIsNotReady()
    {
        Ready();
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Failed };
        _session.StartFailure = new NativeHostException("SessionExists", "A session has already run.", null);

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal(["Start", "Launch(console.exe)", "Start"], _session.Calls);
        Assert.NotNull(Console.RelaunchMessage);
        Assert.False(Console.JitOfferVisible);
    }

    [Fact]
    public async Task ASuccessfulRunClearsTheMessagesOfAnEarlierRefusal()
    {
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new NativeHostException("SessionExists", "x", null);
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.NotNull(Console.RelaunchMessage);

        _session.StartFailure = null;
        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Null(Console.RelaunchMessage);
        Assert.Null(Console.FailureText);
    }

    [Fact]
    public async Task AnotherFailureShowsTheStatusNameAndTheHostsMessage()
    {
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new NativeHostException("InvalidArgument", "The runtime folder is not a folder.", null);

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal("Running the program failed (InvalidArgument): The runtime folder is not a folder.", Console.FailureText);
        Assert.Null(Console.RelaunchMessage);
        Assert.False(Console.JitOfferVisible);
        Assert.False(Console.SummaryVisible);
    }

    [Fact]
    public async Task AFailedLaunchAfterTheStartShowsItsStatusAndKeepsTheSessionStoppable()
    {
        Ready();
        _session.CompletePrefix();
        _session.LaunchFailure = new NativeHostException("NoSession", "No session runs.", null);

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal("Running the program failed (NoSession): No session runs.", Console.FailureText);
        Assert.Equal("console.exe did not start.", Console.Status);
        Assert.True(Console.StopSessionCommand.CanExecute(null));
        Assert.True(Console.SummaryVisible);
    }

    [Fact]
    public async Task AnotherKindOfExceptionShowsOnlyItsTypeName()
    {
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new InvalidOperationException("/private/var/containers/secret");

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal("Running the program failed (InvalidOperationException).", Console.FailureText);
        Assert.DoesNotContain(_fakes.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACancelledLaunchNeverEscapesTheCommand()
    {
        Ready();
        _session.CompletePrefix();
        _session.LaunchFailure = new OperationCanceledException();

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal("Running the program failed (OperationCanceledException).", Console.FailureText);
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.True(Console.RunSampleCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhileARunIsStartingNeitherRunCommandCanRun()
    {
        Ready();
        _session.CompletePrefix();
        _session.LaunchGate = new TaskCompletionSource();
        Assert.True(Console.RunSampleCommand.CanExecute(null));
        Assert.True(Console.RunCommand.CanExecute(FakeGuestSession.Pool));

        var running = Console.RunSampleCommand.ExecuteAsync(null);

        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.False(Console.RunCommand.CanExecute(FakeGuestSession.Pool));
        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);
        Assert.Equal(["Start", "Launch(console.exe)"], _session.Calls);

        _session.LaunchGate.SetResult();
        await running;

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.True(Console.RunSampleCommand.CanExecute(null));
        Assert.True(Console.RunCommand.CanExecute(FakeGuestSession.Pool));
    }

    [Fact]
    public void AnUnavailableSessionDisablesBothRunCommandsAndSaysWhy()
    {
        _session.Unavailable = "The iOS simulator has no JIT.";

        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.False(Console.RunCommand.CanExecute(FakeGuestSession.Pool));
        Assert.Equal("The iOS simulator has no JIT.", Console.UnavailableText);
        Assert.Equal("Programs cannot run in this build.", Console.Status);
    }

    [Fact]
    public void WithoutASampleTheSampleCommandCannotRun()
    {
        _session.Sample = null;

        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.True(Console.RunCommand.CanExecute(FakeGuestSession.Pool));
    }

    // ---- the game screen ----

    // A display program: the console shows the screen before the session starts and takes it away once.
    private static readonly GuestProgram s_triangle = new("d3d11_triangle.exe", "d3d11_triangle.exe", [], "Draws a triangle.")
    {
        UsesDisplay = true,
    };

    [Fact]
    public async Task AProgramThatUsesTheDisplayShowsTheScreenBeforeTheSessionStartsAndHidesItWhenTheSessionEnds()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        _session.OnStart = () => screen.Calls.Add("Start");
        Ready();
        _session.CompletePrefix();

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Equal(["Show", "Start"], screen.Calls);
        Assert.Equal(["Start", "Launch(d3d11_triangle.exe)"], _session.Calls);
        Assert.Null(Console.FailureText);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal(["Show", "Start", "Hide"], screen.Calls);
    }

    // S8.1.4: a launcher ends once its game runs, which goes on drawing.
    [Fact]
    public async Task TheScreenStaysForAProgramThatTheProgramStarted()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        await Console.RunCommand.ExecuteAsync(s_triangle);

        _fakes.Host.Raise(Child(SessionEvents.ProcessStarted, 0, 8));
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        Assert.Equal(["Show"], screen.Calls);
        _fakes.Host.Raise(Child(SessionEvents.ProcessExited, 0, 8));
        Assert.Equal(["Show"], screen.Calls);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal(["Show", "Hide"], screen.Calls);
    }

    [Fact]
    public async Task TheScreenGoesAwayWhenTheProcessExitsAndOnlyOnce()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        await Console.RunCommand.ExecuteAsync(s_triangle);

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        Assert.Equal(["Show", "Hide"], screen.Calls);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal(["Show", "Hide"], screen.Calls);
    }

    [Fact]
    public async Task AProgramThatExitsBeforeTheLaunchReturnsHidesTheScreenOnce()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        _session.LaunchGate = new TaskCompletionSource();
        var running = Console.RunCommand.ExecuteAsync(s_triangle);

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        _session.LaunchGate.SetResult();
        await running;

        Assert.Equal(["Show", "Hide"], screen.Calls);
    }

    [Theory]
    [InlineData("JitNotReady")]
    [InlineData("SessionExists")]
    [InlineData("InvalidArgument")]
    public async Task AStartTheHostRefusesTakesTheScreenAwayAgain(string status)
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new NativeHostException(status, "refused", null);

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Equal(["Show", "Hide"], screen.Calls);
        Assert.False(Console.SummaryVisible);
    }

    [Fact]
    public async Task AStartThatFailsInAnotherWayTakesTheScreenAwayAgain()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        _session.StartFailure = new InvalidOperationException("x");

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Equal(["Show", "Hide"], screen.Calls);
        Assert.Equal("Running the program failed (InvalidOperationException).", Console.FailureText);
    }

    [Fact]
    public async Task AFailedLaunchTakesTheScreenAwayAndKeepsTheSessionStoppable()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        _session.LaunchFailure = new NativeHostException("NoSession", "No session runs.", null);

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Equal(["Show", "Hide"], screen.Calls);
        Assert.True(Console.StopSessionCommand.CanExecute(null));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal(["Show", "Hide"], screen.Calls);
    }

    [Fact]
    public async Task AScreenThatCannotBeShownStartsNothingAndSaysSo()
    {
        var screen = new FakeGameScreen { ShowFailure = new InvalidOperationException("no screen") };
        _screen = screen;
        Ready();
        _session.CompletePrefix();

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Empty(_session.Calls);
        Assert.Equal(["Show"], screen.Calls);
        Assert.Equal("Running the program failed (InvalidOperationException).", Console.FailureText);
        Assert.False(Console.SummaryVisible);
        Assert.True(Console.RunCommand.CanExecute(s_triangle));
    }

    [Fact]
    public async Task ABuildWithoutAScreenRefusesAProgramThatUsesTheDisplay()
    {
        Ready();
        _session.CompletePrefix();

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Empty(_session.Calls);
        Assert.Equal(
            "d3d11_triangle.exe draws to the game screen, which this build does not have, so it cannot run.",
            Console.FailureText);
        Assert.False(Console.SummaryVisible);

        // A program without a display runs as before.
        await Console.RunSampleCommand.ExecuteAsync(null);
        Assert.Equal(["Start", "Launch(console.exe)"], _session.Calls);
    }

    [Fact]
    public async Task AProgramWithoutADisplayNeverTouchesTheScreen()
    {
        var screen = new FakeGameScreen();
        _screen = screen;

        await RunSampleAsync();
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));

        Assert.Empty(screen.Calls);
    }

    [Fact]
    public async Task NoScreenIsShownWhileJitIsNotReady()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        _fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        _session.CompletePrefix();

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.True(Console.JitOfferVisible);
        Assert.Empty(screen.Calls);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task NoScreenIsShownWhenThePrefixIsMissing()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix(new PrefixInstallResult(PrefixInstallOutcome.Failed, "prefixes/default", null, null, "template marker invalid"));

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.StartsWith("The template prefix is not installed", Console.FailureText, StringComparison.Ordinal);
        Assert.Empty(screen.Calls);
    }

    [Fact]
    public async Task ASecondRunTheHostRefusesLeavesTheScreenAlone()
    {
        var screen = new FakeGameScreen();
        _screen = screen;
        Ready();
        _session.CompletePrefix();
        await Console.RunCommand.ExecuteAsync(s_triangle);
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.Equal(["Show", "Hide"], screen.Calls);
        _session.StartFailure = new NativeHostException("SessionExists", "A session has already run.", null);

        await Console.RunCommand.ExecuteAsync(s_triangle);

        Assert.Equal(["Show", "Hide"], screen.Calls);
        Assert.Equal(ConsoleViewModel.RelaunchText, Console.RelaunchMessage);
    }

    // ---- the time since the detach ----

    [Fact]
    public void LinesCarryTheTimeSinceTheDetachOnceItIsKnown()
    {
        _clock = new DetachClock(_fakes.Jit, _fakes.Time);
        _ = Console;
        _fakes.Host.RaiseLines(Out("before"));
        Ready();
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));
        _fakes.Time.Advance(TimeSpan.FromMilliseconds(12_345));

        _fakes.Host.RaiseLines(
            Out("hello"),
            new HostLogEntry(LogLevel.Warning, 1, "oops", HostLineSource.GuestErrors, 7),
            new HostLogEntry(LogLevel.Information, 1, "wine started", HostLineSource.Runtime),
            new HostLogEntry(LogLevel.Information, 1, "session up", HostLineSource.Host),
            new HostLogEntry(LogLevel.Warning, 0, "2 lines dropped", HostLineSource.GuestOutput, 7, DroppedLines: 2));

        Assert.Equal(
            "before\n[00:12.3] hello\n[00:12.3] stderr: oops\n[00:12.3] runtime: wine started\n[00:12.3] host: session up\n[00:12.3] [2 lines dropped]",
            Console.Output);
    }

    [Fact]
    public void AContinuationPieceAddsNoPrefixButAnotherLineAndTheConsoleDo()
    {
        _clock = new DetachClock(_fakes.Jit, _fakes.Time);
        Ready();
        _ = Console;
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));
        _fakes.Time.Advance(TimeSpan.FromSeconds(65));

        _fakes.Host.RaiseLines(Out("a long li"), Out("ne that was cut", continuation: true));
        _session.CompletePrefix();

        Assert.Equal(
            "[01:05.0] a long line that was cut\n[01:05.0] console: " + Console.PrefixText,
            Console.Output);
    }

    [Fact]
    public void WithoutADetachClockTheLinesStayAsTheyAre()
    {
        Ready();
        _ = Console;
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));

        _fakes.Host.RaiseLines(Out("hello"));

        Assert.Equal("hello", Console.Output);
    }

    [Fact]
    public void TheExportGetsMoreLinesThanThePageShows()
    {
        _ = Console;
        Assert.Empty(Console.KeptLines);
        Assert.Equal(0, Console.RemovedLines);

        _fakes.Host.RaiseLines([.. Enumerable.Range(0, 503).Select(index => Out($"line {index}"))]);

        Assert.Equal(503, Console.KeptLines.Count);
        Assert.Equal("line 0", Console.KeptLines[0]);
        Assert.Equal(0, Console.RemovedLines);

        _fakes.Host.RaiseLines([.. Enumerable.Range(503, ConsoleViewModel.MaxKeptLines - 500).Select(index => Out($"line {index}"))]);

        Assert.Equal(ConsoleViewModel.MaxKeptLines, Console.KeptLines.Count);
        Assert.Equal("line 3", Console.KeptLines[0]);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"line {ConsoleViewModel.MaxKeptLines + 2}"), Console.KeptLines[^1]);
        Assert.Equal(3, Console.RemovedLines);
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"[{ConsoleViewModel.MaxKeptLines - 497} earlier lines not shown]\n"), Console.Output, StringComparison.Ordinal);
    }

    // ---- the export ----

    [Fact]
    public void WithoutAnExportTheButtonIsNotOffered()
    {
        Assert.False(Console.ExportVisible);
        Assert.Null(Console.ExportText);
    }

    [Fact]
    public async Task TheExportRunsAtAnyTimeAndShowsItsSentence()
    {
        var calls = 0;
        _export = () =>
        {
            calls++;
            return Task.FromResult("Wrote the export to evidence/paneport-evidence-1.txt.");
        };

        Assert.True(Console.ExportVisible);
        await Console.ExportCommand.ExecuteAsync(null);
        Assert.Equal("Wrote the export to evidence/paneport-evidence-1.txt.", Console.ExportText);

        // Also while a program runs.
        await RunSampleAsync();
        await Console.ExportCommand.ExecuteAsync(null);
        Assert.Equal(2, calls);
        Assert.True(Console.StopSessionCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFailedExportShowsOnlyTheTypeOfTheException()
    {
        _export = () => throw new IOException("/private/var/containers/secret/evidence");

        await Console.ExportCommand.ExecuteAsync(null);

        Assert.Equal("Writing the diagnostics export failed (IOException).", Console.ExportText);
        Assert.DoesNotContain(_fakes.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Warning && line.Message.Contains(nameof(IOException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecondExportWaitsForTheFirst()
    {
        var gate = new TaskCompletionSource<string>();
        _export = () => gate.Task;

        var first = Console.ExportCommand.ExecuteAsync(null);

        Assert.Equal("Writing the diagnostics export.", Console.ExportText);
        Assert.False(Console.ExportCommand.CanExecute(null));
        gate.SetResult("Done.");
        await first;
        Assert.Equal("Done.", Console.ExportText);
        Assert.True(Console.ExportCommand.CanExecute(null));
    }

    // ---- events ----

    [Fact]
    public async Task TheSessionsEventsBecomeLinesAndMoveTheStatus()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted, 0, 7));
        Assert.EndsWith("console: Process started.", Console.Output, StringComparison.Ordinal);
        Assert.True(Console.TerminateCommand.CanExecute(null));

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 3, 7));
        Assert.EndsWith("console: Process exited with exit code 3.", Console.Output, StringComparison.Ordinal);
        Assert.Equal("console.exe exited with exit code 3.", Console.Status);
        Assert.False(Console.TerminateCommand.CanExecute(null));
        Assert.True(Console.StopSessionCommand.CanExecute(null));

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.EndsWith("console: Session ended.", Console.Output, StringComparison.Ordinal);
        Assert.Equal("The session ended.", Console.Status);
        Assert.False(Console.StopSessionCommand.CanExecute(null));
    }

    // S8.1.4: the program that the page ran, 7, is a launcher, and 8 its game.
    [Fact]
    public async Task TheProgramsThatTheProgramStartedGetTheirOwnLinesAndLeaveItsStatusAlone()
    {
        await RunSampleAsync();
        Assert.DoesNotContain(Console.SummaryRows, row => row.Label == "Programs it started");
        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted, 0, 7));

        _fakes.Host.Raise(Child(SessionEvents.ProcessStarted, 0, 8));
        Assert.EndsWith("console: Process 8 started by process 7.", Console.Output, StringComparison.Ordinal);
        _fakes.Host.Raise(Child(SessionEvents.ProcessStarted, 0, 9) with { Role = ProgramRole.Helper });
        Assert.EndsWith("console: Process 9 started by process 7 as a helper.", Console.Output, StringComparison.Ordinal);
        Assert.Equal("Running console.exe.", Console.Status);
        Assert.Equal("Not yet", Row("Exit code"));

        _fakes.Host.Raise(Child(SessionEvents.ProcessExited, 3_221_225_477, 8));
        Assert.EndsWith("console: Process 8 exited with exit code 3221225477 (0xC0000005).", Console.Output, StringComparison.Ordinal);
        Assert.Equal("Running console.exe.", Console.Status);
        Assert.Equal("Not yet", Row("Exit code"));
        Assert.Equal("2 started, 1 ended", Row("Programs it started"));

        // The page still ends its own program.
        Console.TerminateCommand.Execute(null);
        Assert.Contains("Terminate(7)", _session.Calls);

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 1, 7));
        Assert.Equal("console.exe exited with exit code 1, and a program that it started still runs.", Console.Status);
        Assert.False(Console.TerminateCommand.CanExecute(null));
        Assert.True(Console.StopSessionCommand.CanExecute(null));

        _fakes.Host.Raise(Child(SessionEvents.ProcessExited, 1, 9));
        Assert.Equal("console.exe exited with exit code 1.", Console.Status);
        Assert.Equal("1", Row("Exit code"));
        Assert.Equal("2 started, 2 ended", Row("Programs it started"));
    }

    // One that could not be created, or that was ended before it ran, reports its end alone.
    [Fact]
    public async Task AProgramThatNeverRanIsNoStart()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Child(SessionEvents.ProcessExited, 1, 8));

        Assert.EndsWith("console: Process 8 exited with exit code 1 before it ran.", Console.Output, StringComparison.Ordinal);
        Assert.Equal("0 started, 0 ended, 1 never ran", Row("Programs it started"));
    }

    [Fact]
    public async Task ASessionThatLeftProcessesBehindSaysSo()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded) with { LeftBehind = 2 });

        Assert.EndsWith(
            "console: Session ended.\nconsole: Processes left behind: 2. Restarting Paneport frees their memory.",
            Console.Output,
            StringComparison.Ordinal);
        Assert.Equal("2", Row("Processes left behind"));
    }

    [Fact]
    public async Task AnExitCodeAbove255AlsoShowsAsAnUnsignedHexValue()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 3_221_225_477, 7));

        Assert.EndsWith("console: Process exited with exit code 3221225477 (0xC0000005).", Console.Output, StringComparison.Ordinal);
        Assert.Equal("3221225477 (0xC0000005)", Row("Exit code"));
    }

    [Fact]
    public async Task ANegativeExitCodeShowsItsUnsignedHexValue()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, -1_073_741_819, 7));

        Assert.EndsWith("(0xC0000005).", Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionThatEndedWithAStatusSaysSo()
    {
        await RunSampleAsync();

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded, -5));

        Assert.EndsWith("console: Session ended with status -5.", Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherKindsOfEventAreIgnored()
    {
        await RunSampleAsync();
        var output = Console.Output;
        var summary = Console.SummaryRows;

        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));
        _fakes.Host.Raise(Event(99, 1, 1));

        Assert.Equal(output, Console.Output);
        Assert.Same(summary, Console.SummaryRows);
        Assert.True(Console.StopSessionCommand.CanExecute(null));
    }

    [Fact]
    public void ANoteIsALineOfTheConsolesOwn()
    {
        Console.AddNote("The run made 3 scans.");

        Assert.EndsWith("console: The run made 3 scans.", Console.Output, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Console.AddNote(string.Empty));
    }

    [Fact]
    public async Task TerminateEndsTheProcessAndAFailureGoesToTheFailureText()
    {
        await RunSampleAsync();
        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted, 0, 42));

        Console.TerminateCommand.Execute(null);
        Assert.Equal("Terminate(42)", _session.Calls[^1]);
        Assert.Null(Console.FailureText);

        _session.TerminateFailure = new NativeHostException("InvalidHandle", "No such process.", null);
        Console.TerminateCommand.Execute(null);
        Assert.Equal("Ending the process failed (InvalidHandle): No such process.", Console.FailureText);
    }

    [Fact]
    public async Task NothingElseRunsWhileTheSessionRuns()
    {
        await RunSampleAsync();

        Assert.False(Console.RunSampleCommand.CanExecute(null));
        Assert.False(Console.RunCommand.CanExecute(FakeGuestSession.Pool));
        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);
        Assert.Equal(["Start", "Launch(console.exe)"], _session.Calls);
        Assert.Null(Console.RelaunchMessage);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.True(Console.RunSampleCommand.CanExecute(null));
    }

    [Fact]
    public async Task StopEndsTheSessionAndAFailureGoesToTheFailureText()
    {
        await RunSampleAsync();

        Console.StopSessionCommand.Execute(null);

        // The page says it before the call that blocks, which a background post makes.
        Assert.Equal("Stopping the session.", Console.Status);
        Assert.False(Console.StopSessionCommand.CanExecute(null));
        Assert.DoesNotContain("Stop", _session.Calls);
        Assert.Equal(1, _dispatcher.BackgroundPosts);
        _dispatcher.RunPending();
        Assert.Equal("Stop", _session.Calls[^1]);
        Assert.True(Console.StopSessionCommand.CanExecute(null));
        Assert.Null(Console.FailureText);

        _session.StopFailure = new NativeHostException("NoSession", "No session runs.", null);
        Console.StopSessionCommand.Execute(null);
        _dispatcher.RunPending();
        Assert.Equal("Stopping the session failed (NoSession): No session runs.", Console.FailureText);

        _session.StopFailure = new InvalidOperationException("secret");
        Console.StopSessionCommand.Execute(null);
        _dispatcher.RunPending();
        Assert.Equal("Stopping the session failed (InvalidOperationException).", Console.FailureText);
    }

    // ---- the summary ----

    [Fact]
    public async Task TheSummaryShowsTheFiguresOfTheRun()
    {
        Ready(poolMiB: 512);
        _session.CompletePrefix();
        _fakes.Host.Budget = Budget(limit: 6_144, footprint: 800);
        _fakes.Device.Thermal = ThermalState.Nominal;
        _session.LaunchGate = new TaskCompletionSource();

        var running = Console.RunSampleCommand.ExecuteAsync(null);
        _fakes.Time.Advance(TimeSpan.FromMilliseconds(200));
        _fakes.Host.RaiseLines(new HostLogEntry(LogLevel.Information, 1, "runtime line", HostLineSource.Runtime));
        _fakes.Host.RaiseLines(Out("first output"));
        _fakes.Time.Advance(TimeSpan.FromSeconds(12));
        _fakes.Host.Budget = Budget(limit: 6_000, footprint: 2_345);
        _fakes.Device.Thermal = ThermalState.Fair;
        _fakes.Memory.Sample();
        _fakes.Host.Budget = Budget(limit: 8_192, footprint: 1_000);
        _fakes.Time.Advance(TimeSpan.FromMilliseconds(500));
        _fakes.Host.RaiseLines(new HostLogEntry(LogLevel.Warning, 0, "4 lines dropped", HostLineSource.GuestOutput, 7, DroppedLines: 4));
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _session.LaunchGate.SetResult();
        await running;

        Assert.Equal("console.exe", Row("Program"));
        Assert.Equal("0", Row("Exit code"));
        Assert.Equal("200 ms", Row("Time from tap to first output line"));
        Assert.Equal("12,700 ms", Row("Run time"));
        Assert.Equal("2,345 MB", Row("Peak memory footprint"));
        Assert.Equal("lowest 6,000 MB, highest 8,192 MB", Row("Memory limit"));
        Assert.Equal("nominal at 0.0 s, fair at 12.2 s", Row("Thermal states"));
        Assert.Equal("512 MiB", Row("JIT pool granted"));
        Assert.Equal("4", Row("Lines dropped"));
    }

    [Fact]
    public async Task TheSummaryFollowsTheMemoryTimelineWhileTheRunLastsAndFreezesWhenTheSessionEnds()
    {
        await RunSampleAsync();
        Assert.Equal("1,024 MB", Row("Peak memory footprint"));

        _fakes.Host.Budget = Budget(limit: 6_144, footprint: 3_000);
        _fakes.Memory.Sample();
        Assert.Equal("3,000 MB", Row("Peak memory footprint"));

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        var frozen = Console.SummaryRows;
        _fakes.Host.Budget = Budget(limit: 6_144, footprint: 5_000);
        _fakes.Device.Thermal = ThermalState.Serious;
        _fakes.Memory.Sample();
        _fakes.Host.RaiseLines(Out("late"));
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 9, 7));

        Assert.Same(frozen, Console.SummaryRows);
        Assert.Equal("3,000 MB", Row("Peak memory footprint"));
        Assert.Equal("Not yet", Row("Exit code"));
    }

    [Fact]
    public async Task AReadingThatFailsIsSkipped()
    {
        Ready();
        _session.CompletePrefix();
        _fakes.Host.FailReads = true;

        await Console.RunSampleCommand.ExecuteAsync(null);

        Assert.Equal("Not read", Row("Peak memory footprint"));
        Assert.Equal("Not read", Row("Memory limit"));
        Assert.Equal("nominal at 0.0 s", Row("Thermal states"));
        Assert.Null(Console.FailureText);

        _fakes.Host.FailReads = false;
        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted, 0, 7));
        Assert.Equal("1,024 MB", Row("Peak memory footprint"));
    }

    [Fact]
    public async Task ARefusedSecondRunLeavesTheFirstSummaryAlone()
    {
        await RunSampleAsync();
        _fakes.Host.Raise(Event(SessionEvents.ProcessExited, 0, 7));
        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        var summary = Console.SummaryRows;
        _session.StartFailure = new NativeHostException("SessionExists", "x", null);
        _fakes.Host.Budget = Budget(limit: 9_000, footprint: 9_000);

        await Console.RunCommand.ExecuteAsync(FakeGuestSession.Pool);

        Assert.Same(summary, Console.SummaryRows);
        Assert.Equal("console.exe", Row("Program"));
    }

    [Fact]
    public void ThePageKeepsFollowingTheHostWithoutBeingShown()
    {
        _ = Console;

        _fakes.Host.RaiseLines(Out("while hidden"));

        Assert.Equal("while hidden", Console.Output);
    }

    private ConsoleViewModel Create() =>
        new(_session, _fakes.ToAppServices(), _navigator, _fakes.Time, _dispatcher, _screen, _clock, _export, _launchSession);

    // The JIT is ready, as after StikDebug's work.
    private void Ready(uint poolMiB = 512) =>
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Ready, RequestedMiB = poolMiB, PoolMiB = poolMiB };

    private async Task RunSampleAsync()
    {
        Ready();
        _session.CompletePrefix();
        await Console.RunSampleCommand.ExecuteAsync(null);
    }

    private static MemoryBudget Budget(ulong limit, ulong footprint) =>
        new(limit * FakeRuntimeHost.BytesPerMegabyte, (limit - footprint) * FakeRuntimeHost.BytesPerMegabyte, footprint * FakeRuntimeHost.BytesPerMegabyte, false);

    // A game screen that records its calls.
    private sealed class FakeGameScreen : IGameScreen
    {
        public List<string> Calls { get; } = [];

        public Exception? ShowFailure { get; init; }

        public double RefreshRate => 60;

        public ScreenPixels Pixels => ScreenPixels.Unknown;

        public Task HoldLandscapeAsync(CancellationToken cancellationToken)
        {
            Calls.Add("Hold");
            return Task.CompletedTask;
        }

        public Task ShowAsync(GameGraphics graphics, PresetMouse? touch = null)
        {
            Calls.Add("Show");
            return ShowFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
        }

        public void Hide() => Calls.Add("Hide");
    }

    private string Row(string label) => Assert.Single(Console.SummaryRows, row => row.Label == label).Value;
}
