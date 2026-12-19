// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S3.0.1: the texts, flags and command of the JIT setup screen, for each state and failure of
// C-0006 section 5, and how the page follows the flow.
public sealed class JitSetupViewModelTests
{
    private readonly FakeServices _fakes = new();

    public static TheoryData<JitState, string, string, bool> States { get; } = new()
    {
        { JitState.NotDebugged, "Not enabled (not_debugged)", "JIT is not enabled. Follow the steps above, then tap Enable JIT.", false },
        { JitState.DebuggerAttached, "StikDebug is attached (debugger_attached)", "StikDebug is attached. Paneport is about to ask for memory that can run code.", true },
        { JitState.Requesting, "Getting memory (requesting)", "Paneport is asking for memory that can run code. This takes a few seconds.", true },
        { JitState.WaitingDetach, "Waiting for StikDebug to let go (waiting_detach)", "The memory is mapped. Waiting for StikDebug to let go of Paneport.", true },
        { JitState.Verifying, "Checking the memory (verifying)", "Checking that the memory runs code. This takes a moment.", true },
        { JitState.Ready, "Ready (ready)", "JIT is ready until Paneport is closed.", false },
        { JitState.Failed, "Failed (failed)", "JIT could not be set up.", false },
    };

    [Theory]
    [MemberData(nameof(States))]
    public void EachStateHasItsWordsAndItsProgressIndicator(JitState state, string text, string message, bool working)
    {
        var page = Create(Status(state));

        Assert.Equal("JIT setup", page.Header);
        Assert.Equal(text, page.StateText);
        Assert.Equal(message, page.StateMessage);
        Assert.Equal(working, page.IsWorking);
    }

    [Fact]
    public void AStateThatCannotBeReadSaysSo()
    {
        _fakes.Host.JitUnreadable = true;

        var page = Create();

        Assert.Equal("Unknown (cannot be read)", page.StateText);
        Assert.Contains("cannot read the JIT state", page.StateMessage, StringComparison.Ordinal);
        Assert.False(page.IsWorking);
        Assert.False(page.EnableCommand.CanExecute(null));
        Assert.Contains(page.DetailRows, row => row.Label == "JIT state" && row.Value == "Cannot be read");
    }

    [Theory]
    [InlineData(JitFailure.None, "JIT setup failed, and the host gave no reason.")]
    [InlineData(JitFailure.MemoryLimit, "iOS gives Paneport too little memory for the JIT pool, which needs at least 256 MiB and at most one eighth of the memory limit.")]
    [InlineData(JitFailure.PoolTimeout, "StikDebug did not hand over all the memory within 60 seconds.")]
    [InlineData(JitFailure.DetachTimeout, "StikDebug did not let go of Paneport within 30 seconds.")]
    [InlineData(JitFailure.RegionRefused, "StikDebug handed over memory that Paneport cannot use.")]
    [InlineData(JitFailure.Mapping, "Paneport could not map the memory that StikDebug handed over.")]
    [InlineData(JitFailure.DebuggerLost, "StikDebug left before it had handed over the memory.")]
    [InlineData(JitFailure.Verification, "The memory did not run code when Paneport tested it.")]
    [InlineData(JitFailure.SystemFailure, "iOS refused a call that JIT setup needs.")]
    public void EachFailureHasOneSentenceAndTheAdvice(JitFailure failure, string reason)
    {
        var page = Create(Status(JitState.Failed) with { Failure = failure });

        Assert.Equal(
            reason + " Close Paneport in the app switcher, open it again and tap Enable JIT again. If that does not help, close LocalDevVPN, StikDebug and Paneport, wait a moment, then turn LocalDevVPN on, open Paneport and tap Enable JIT.",
            page.FailureText);
    }

    [Theory]
    [InlineData(JitState.NotDebugged)]
    [InlineData(JitState.DebuggerAttached)]
    [InlineData(JitState.Requesting)]
    [InlineData(JitState.Ready)]
    public void NoFailureTextWithoutAFailedState(JitState state) =>
        Assert.Null(Create(Status(state)).FailureText);

    [Fact]
    public void EveryFailureValueHasADistinctSentence()
    {
        var sentences = Enum.GetValues<JitFailure>()
            .Select(failure => Create(Status(JitState.Failed) with { Failure = failure }).FailureText)
            .ToList();

        Assert.Equal(sentences.Count, sentences.Distinct().Count());
    }

    [Fact]
    public void ProgressNamesTheRegionsWhileRequesting()
    {
        var page = Create(Status(JitState.Requesting) with { RegionsPlanned = 4, RegionsMapped = 2 });

        Assert.Equal("2 of 4 regions", page.ProgressText);
    }

    [Theory]
    [InlineData(JitState.Requesting, 0u)]
    [InlineData(JitState.Verifying, 4u)]
    [InlineData(JitState.NotDebugged, 4u)]
    public void ProgressTextIsAbsentOutsideARequestWithRegions(JitState state, uint planned) =>
        Assert.Null(Create(Status(state) with { RegionsPlanned = planned }).ProgressText);

    [Fact]
    public void AForeignDebuggerIsExplainedAndEnableStaysAvailable()
    {
        var page = Create(Status(JitState.NotDebugged) with { AttachedNow = true, DebuggedSinceLaunch = true, ForeignDebugger = true });

        Assert.Equal(
            "A debugger other than StikDebug is attached, such as Xcode's. Paneport sends it nothing. Detach it, then tap Enable JIT.",
            page.ForeignDebuggerText);
        Assert.True(page.EnableCommand.CanExecute(null));
    }

    [Fact]
    public void NoForeignDebuggerMessageWithoutOne() =>
        Assert.Null(Create(Status(JitState.NotDebugged)).ForeignDebuggerText);

    [Theory]
    [InlineData(JitState.NotDebugged, true)]
    [InlineData(JitState.DebuggerAttached, false)]
    [InlineData(JitState.Requesting, false)]
    [InlineData(JitState.WaitingDetach, false)]
    [InlineData(JitState.Verifying, false)]
    [InlineData(JitState.Ready, false)]
    [InlineData(JitState.Failed, false)]
    public void EnableIsAvailableOnlyWhenNotDebugged(JitState state, bool enabled) =>
        Assert.Equal(enabled, Create(Status(state)).EnableCommand.CanExecute(null));

    [Fact]
    public async Task EnableOpensTheRequestAndIsUnavailableWhileTheSystemDecides()
    {
        _fakes.UrlOpener.Gate = new TaskCompletionSource<bool>();
        var page = Create(Status(JitState.NotDebugged));
        page.NotifyShown();

        var enabling = page.EnableCommand.ExecuteAsync(null);
        Assert.False(page.EnableCommand.CanExecute(null));
        _fakes.UrlOpener.Gate.SetResult(true);
        await enabling;

        Assert.Single(_fakes.UrlOpener.Opened);
        Assert.True(page.EnableCommand.CanExecute(null));
        Assert.Null(page.OpenFailedText);
    }

    [Fact]
    public async Task ARefusedOpeningTellsTheUserToCheckStikDebug()
    {
        _fakes.UrlOpener.Result = false;
        var page = Create(Status(JitState.NotDebugged));
        page.NotifyShown();

        await page.EnableCommand.ExecuteAsync(null);

        Assert.Equal("iOS did not open StikDebug. Check that StikDebug is installed, then tap Enable JIT again.", page.OpenFailedText);
    }

    [Fact]
    public void AnUnverifiedBuildGetsAWarningThatNamesTheVersionAndBuild()
    {
        var page = Create(Status(JitState.NotDebugged));

        Assert.Equal(
            "JIT has not been verified on iOS 26.1 (build 23B85). You can go on, but it may not work.",
            page.BuildWarning);
        Assert.True(page.EnableCommand.CanExecute(null));
    }

    [Fact]
    public void AVerifiedBuildGetsNoWarning()
    {
        _fakes.VerifiedBuilds = VerifiedIosBuilds.Parse("""
            { "schemaVersion": 1, "builds": [ { "iosVersion": "26.1", "iosBuild": "23B85", "deviceModel": "iPhone18,1", "evidence": ["docs/evidence/2026-12-01-l3-jit.md"] } ] }
            """u8);

        Assert.Null(Create(Status(JitState.NotDebugged)).BuildWarning);
    }

    [Fact]
    public void TheStepsAndTheIntroAreShort()
    {
        var page = Create(Status(JitState.NotDebugged));

        Assert.Equal(5, page.Steps.Count);
        Assert.Contains("LocalDevVPN", page.Steps[1], StringComparison.Ordinal);
        Assert.Contains("Enable JIT", page.Steps[2], StringComparison.Ordinal);
        Assert.Contains("ready", page.Steps[4], StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(page.Intro));
    }

    [Fact]
    public void TheDetailRowsHoldTheFiguresOfTheEvidenceRecord()
    {
        var page = Create(Status(JitState.Ready) with
        {
            DebuggedSinceLaunch = true,
            RequestedMiB = 512,
            PoolMiB = 512,
            RegionsPlanned = 4,
            RegionsMapped = 4,
            InStateMilliseconds = 9_000,
            DebuggerAttachedMilliseconds = 120,
            RequestingMilliseconds = 2_500,
            WaitingDetachMilliseconds = 300,
            VerifyingMilliseconds = 40,
            AuthorizationMilliseconds = 2_960,
        });

        var rows = page.DetailRows.ToDictionary(row => row.Label, row => row.Value);
        Assert.Equal("26.1", rows["iOS version"]);
        Assert.Equal("23B85", rows["iOS build"]);
        Assert.Equal("iPhone18,1", rows["Model identifier"]);
        Assert.Equal("Yes", rows["Debugged since launch"]);
        Assert.Equal("No", rows["Debugger attached now"]);
        Assert.Equal("512 MiB", rows["Pool asked"]);
        Assert.Equal("512 MiB", rows["Pool granted"]);
        Assert.Equal("4 of 4 mapped", rows["Regions"]);
        Assert.Equal("2,960 ms", rows["Authorization time"]);
        Assert.Equal("9,000 ms", rows["Time in the current state"]);
        Assert.Equal("120 ms", rows["Time in debugger_attached"]);
        Assert.Equal("2,500 ms", rows["Time in requesting"]);
        Assert.Equal("300 ms", rows["Time in waiting_detach"]);
        Assert.Equal("40 ms", rows["Time in verifying"]);
    }

    [Fact]
    public void TheAuthorizationTimeIsNotYetBeforeReady() =>
        Assert.Contains(Create(Status(JitState.Requesting)).DetailRows, row => row.Label == "Authorization time" && row.Value == "Not yet");

    [Fact]
    public void TheTimelineShowsUtcTimesToTheMillisecond()
    {
        var page = Create(Status(JitState.NotDebugged));

        Assert.Equal(["2026-11-15 12:00:00.000 UTC  not_debugged"], page.Timeline);
    }

    [Fact]
    public void NothingShownHoldsTheBundleIdentifierOrTheProcessIdentifier()
    {
        var page = Create(Status(JitState.Ready));
        var shown = page.Steps
            .Concat(page.DetailRows.SelectMany(row => new[] { row.Label, row.Value }))
            .Concat(page.Timeline)
            .Concat([page.Intro, page.StateText, page.StateMessage, page.BuildWarning ?? string.Empty]);

        Assert.All(shown, text =>
        {
            Assert.DoesNotContain("com.example.test", text, StringComparison.Ordinal);
            Assert.DoesNotContain("4242", text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void ThePageFollowsTheFlowOnlyWhileShown()
    {
        var page = Create(Status(JitState.NotDebugged));
        page.NotifyShown();

        Move(JitState.Requesting);
        _fakes.Jit.Refresh();
        Assert.Equal("Getting memory (requesting)", page.StateText);

        page.NotifyHidden();
        Move(JitState.Ready);
        _fakes.Jit.Refresh();

        Assert.Equal("Getting memory (requesting)", page.StateText);

        page.NotifyShown();
        Assert.Equal("Ready (ready)", page.StateText);
    }

    [Fact]
    public void ShowingThePageTellsTheHostThatTheAppIsInTheForeground()
    {
        var page = Create(Status(JitState.NotDebugged));

        page.NotifyShown();

        Assert.Equal(["NoteJitForeground"], _fakes.Host.JitCalls);
    }

    // The host reads the debugger flags only when it is told to while JIT is not enabled, as the
    // fake's JitStatusOnForeground shows, so the tick tells it, and only then.
    [Fact]
    public void TheMemoryTimelinesTickShowsAForeignDebuggerThatComesAndLeaves()
    {
        var page = Create(Status(JitState.NotDebugged));
        page.NotifyShown();
        Assert.Null(page.ForeignDebuggerText);

        _fakes.Host.JitStatusOnForeground = Status(JitState.NotDebugged) with { ForeignDebugger = true, AttachedNow = true };
        _fakes.Memory.Sample();
        Assert.NotNull(page.ForeignDebuggerText);

        _fakes.Host.JitStatusOnForeground = Status(JitState.NotDebugged);
        _fakes.Memory.Sample();
        Assert.Null(page.ForeignDebuggerText);

        _fakes.Host.JitStatusOnForeground = null;
        Move(JitState.Ready);
        _fakes.Memory.Sample();
        var calls = _fakes.Host.JitCalls.Count;
        _fakes.Memory.Sample();
        Assert.Equal(calls, _fakes.Host.JitCalls.Count);
    }

    // A mapped region raises no event, so the memory timeline's tick reads it.
    [Fact]
    public void TheMemoryTimelinesTickReadsTheStateWhileShown()
    {
        var page = Create(Status(JitState.Requesting) with { RegionsPlanned = 4, RegionsMapped = 1 });
        page.NotifyShown();
        Assert.Equal("1 of 4 regions", page.ProgressText);

        Move(JitState.Requesting, regionsMapped: 3);
        _fakes.Memory.Sample();
        Assert.Equal("3 of 4 regions", page.ProgressText);

        page.NotifyHidden();
        Move(JitState.Requesting, regionsMapped: 4);
        _fakes.Memory.Sample();
        Assert.Equal("3 of 4 regions", page.ProgressText);
    }

    [Fact]
    public void AnEventShowsTheNewStateAtOnce()
    {
        var page = Create(Status(JitState.NotDebugged));
        page.NotifyShown();

        Move(JitState.Verifying);
        _fakes.Host.Raise(new HostEventInfo(JitPool.StateChangedEvent, (long)JitState.Verifying, 0, 0));

        Assert.Equal("Checking the memory (verifying)", page.StateText);
        Assert.True(page.IsWorking);
        Assert.Equal(
            ["not_debugged", "verifying"],
            page.Timeline.Select(line => line[(line.LastIndexOf(' ') + 1)..]));
    }

    [Fact]
    public void ARejectedArgumentIsRefused()
    {
        Assert.Equal("flow", Assert.Throws<ArgumentNullException>(() => new JitSetupViewModel(null!, _fakes.Device, _fakes.Memory, _fakes.Log)).ParamName);
        Assert.Equal("device", Assert.Throws<ArgumentNullException>(() => new JitSetupViewModel(_fakes.Jit, null!, _fakes.Memory, _fakes.Log)).ParamName);
        Assert.Equal("memory", Assert.Throws<ArgumentNullException>(() => new JitSetupViewModel(_fakes.Jit, _fakes.Device, null!, _fakes.Log)).ParamName);
        Assert.Equal("log", Assert.Throws<ArgumentNullException>(() => new JitSetupViewModel(_fakes.Jit, _fakes.Device, _fakes.Memory, null!)).ParamName);
    }

    private JitSetupViewModel Create(JitStatus? status = null)
    {
        if (status is { } given)
        {
            _fakes.Host.JitStatus = given;
            _fakes.Jit.Refresh();
        }

        return new JitSetupViewModel(_fakes.Jit, _fakes.Device, _fakes.Memory, _fakes.Log);
    }

    private static JitStatus Status(JitState state) => new() { State = state };

    private void Move(JitState state, uint regionsMapped = 0) =>
        _fakes.Host.JitStatus = _fakes.Host.JitStatus with { State = state, RegionsMapped = regionsMapped == 0 ? _fakes.Host.JitStatus.RegionsMapped : regionsMapped };
}
