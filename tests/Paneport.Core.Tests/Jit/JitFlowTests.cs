// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Jit;

// S3.0.1: the flow that opens StikDebug, follows the host's JIT state and asks for the pool
// (C-0006 section 3). Every test drives it over the fake host and the fake opener, on one thread,
// as the UI thread does.
public sealed class JitFlowTests
{
    private const string ExpectedUrl = "stikdebug://enable-jit?bundle-id=com.example.test&pid=4242&script-name=universal.js";

    private readonly FakeRuntimeHost _host = new();
    private readonly FakeUrlOpener _opener;
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLog _log = new();

    public JitFlowTests()
    {
        _opener = new FakeUrlOpener(_host);
    }

    [Fact]
    public async Task EnableTellsTheHostRightBeforeItOpensTheExactUrl()
    {
        var flow = Create();

        await flow.EnableAsync();

        Assert.Equal(["SetJitEnablerOpened(True)", "OpenAsync"], _host.JitCalls);
        Assert.Equal([ExpectedUrl], _opener.Opened);
        Assert.False(flow.Opening);
        Assert.False(flow.OpenFailed);
    }

    [Fact]
    public async Task ARefusalTakesTheEnablerBackAndIsShown()
    {
        _opener.Result = false;
        var flow = Create();

        await flow.EnableAsync();

        Assert.Equal(["SetJitEnablerOpened(True)", "OpenAsync", "SetJitEnablerOpened(False)"], _host.JitCalls);
        Assert.True(flow.OpenFailed);
        Assert.False(flow.Opening);
    }

    [Fact]
    public async Task AnExceptionFromTheSystemTakesTheEnablerBackAndNeverEscapes()
    {
        _opener.Failure = new InvalidOperationException("holds " + ExpectedUrl);
        var flow = Create();

        await flow.EnableAsync();

        Assert.Equal(["SetJitEnablerOpened(True)", "OpenAsync", "SetJitEnablerOpened(False)"], _host.JitCalls);
        Assert.True(flow.OpenFailed);
        Assert.Contains(_log.Lines, line => line.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        AssertLogHoldsNoRequest();
    }

    [Fact]
    public async Task AHostThatRefusesTheCallStopsTheAttemptWithoutOpeningAnything()
    {
        _host.JitCallFailure = new NativeHostException("Unsupported", "The test host has no JIT group.", null);
        var flow = Create();

        await flow.EnableAsync();

        Assert.Equal(["SetJitEnablerOpened(True)"], _host.JitCalls);
        Assert.Empty(_opener.Opened);
        Assert.False(flow.OpenFailed);
        Assert.False(flow.Opening);
        Assert.Contains(_log.Lines, line => line.Message.Contains("Unsupported", StringComparison.Ordinal));
    }

    [Fact]
    public void ARefusedForegroundNoteIsLoggedOnceUntilACallWorks()
    {
        var flow = Create();
        _host.JitCallFailure = new NativeHostException("WrongThread", "The test host refuses.", null);
        flow.NoteForeground();
        flow.NoteForeground();
        Assert.Single(_log.Lines, line => line.Message.Contains("WrongThread", StringComparison.Ordinal));

        _host.JitCallFailure = null;
        flow.NoteForeground();
        _host.JitCallFailure = new NativeHostException("WrongThread", "The test host refuses.", null);
        flow.NoteForeground();
        Assert.Equal(2, _log.Lines.Count(line => line.Message.Contains("WrongThread", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AHostThatRefusesToTakeTheEnablerBackIsLoggedAndTheFlowGoesOn()
    {
        _opener.Result = false;
        _host.JitCallFailureFor = call => call == "SetJitEnablerOpened(False)"
            ? new NativeHostException("JitState", "The state does not take it.", null)
            : null;
        var flow = Create();

        await flow.EnableAsync();

        Assert.True(flow.OpenFailed);
        Assert.Contains(_log.Lines, line => line.Message.Contains("JitState", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EnableIsNotReentrant()
    {
        _opener.Gate = new TaskCompletionSource<bool>();
        var flow = Create();

        var first = flow.EnableAsync();
        Assert.True(flow.Opening);
        await flow.EnableAsync();
        Assert.Single(_opener.Opened);

        _opener.Gate.SetResult(true);
        await first;

        Assert.False(flow.Opening);
        Assert.Single(_opener.Opened);
        Assert.Equal(["SetJitEnablerOpened(True)", "OpenAsync"], _host.JitCalls);
    }

    [Fact]
    public async Task ANewAttemptClearsTheLastRefusal()
    {
        _opener.Result = false;
        var flow = Create();
        await flow.EnableAsync();
        Assert.True(flow.OpenFailed);
        _opener.Result = true;

        await flow.EnableAsync();

        Assert.False(flow.OpenFailed);
    }

    [Fact]
    public async Task ChangedIsRaisedWhenTheOpeningStartsAndEnds()
    {
        _opener.Gate = new TaskCompletionSource<bool>();
        var flow = Create();
        var seen = new List<bool>();
        flow.Changed += (_, _) => seen.Add(flow.Opening);

        var enabling = flow.EnableAsync();
        _opener.Gate.SetResult(true);
        await enabling;

        Assert.True(seen[0]);
        Assert.False(seen[^1]);
    }

    [Theory]
    [InlineData(null, 4242)]
    [InlineData("", 4242)]
    [InlineData("com.example.test", 0)]
    public async Task WithoutABundleIdentifierOrProcessIdentifierEnableFailsQuietly(string? bundleIdentifier, int processId)
    {
        var flow = Create(bundleIdentifier, processId);

        await flow.EnableAsync();

        Assert.Empty(_host.JitCalls);
        Assert.Empty(_opener.Opened);
        Assert.True(flow.OpenFailed);
    }

    [Fact]
    public void TheDebuggerAttachedEventAsksForThePoolOnce()
    {
        var flow = Create();
        MoveTo(JitState.DebuggerAttached);

        _host.Raise(StateChanged(JitState.DebuggerAttached));
        _host.Raise(StateChanged(JitState.DebuggerAttached));

        Assert.Equal(["RequestJitPool(512)"], _host.JitCalls);
        Assert.Equal(JitState.DebuggerAttached, flow.Status?.State);
    }

    [Fact]
    public void ALaterAttachAsksAgain()
    {
        _ = Create();
        MoveTo(JitState.DebuggerAttached);
        _host.Raise(StateChanged(JitState.DebuggerAttached));
        MoveTo(JitState.Requesting);
        _host.Raise(StateChanged(JitState.Requesting));
        MoveTo(JitState.NotDebugged);
        _host.Raise(StateChanged(JitState.NotDebugged));
        MoveTo(JitState.DebuggerAttached);

        _host.Raise(StateChanged(JitState.DebuggerAttached));

        Assert.Equal(["RequestJitPool(512)", "RequestJitPool(512)"], _host.JitCalls);
    }

    [Theory]
    [InlineData(JitState.NotDebugged)]
    [InlineData(JitState.Requesting)]
    [InlineData(JitState.WaitingDetach)]
    [InlineData(JitState.Verifying)]
    [InlineData(JitState.Ready)]
    [InlineData(JitState.Failed)]
    public void NoOtherStateAsksForThePool(JitState state)
    {
        _ = Create();
        MoveTo(state);

        _host.Raise(StateChanged(state));

        Assert.Empty(_host.JitCalls);
    }

    [Fact]
    public void AnEventOfAnotherKindIsIgnored()
    {
        var flow = Create();
        var reads = _host.JitReads;
        MoveTo(JitState.DebuggerAttached);

        _host.Raise(new HostEventInfo(Kind: 2, Code: 1, Handle: 0, Address: 0));

        Assert.Equal(reads, _host.JitReads);
        Assert.Empty(_host.JitCalls);
        Assert.Equal(JitState.NotDebugged, flow.Status?.State);
    }

    [Fact]
    public void ARefusedRequestIsLoggedAndTheStateIsReadAgain()
    {
        var flow = Create();
        MoveTo(JitState.DebuggerAttached);
        _host.JitCallFailureFor = _ =>
        {
            // The host's thread moved on while the call was on its way.
            MoveTo(JitState.Failed);
            return new NativeHostException("JitState", "The state does not take it.", null);
        };

        _host.Raise(StateChanged(JitState.DebuggerAttached));

        Assert.Equal(JitState.Failed, flow.Status?.State);
        Assert.Single(_host.JitCalls);
        Assert.Contains(_log.Lines, line => line.Message.Contains("JitState", StringComparison.Ordinal));
    }

    [Fact]
    public void AnAttachSeenOnTheReturnToTheForegroundAsksOnceEvenWhenTheEventFollows()
    {
        var flow = Create();
        MoveTo(JitState.DebuggerAttached);

        flow.NoteForeground();
        _host.Raise(StateChanged(JitState.DebuggerAttached));
        flow.NoteForeground();

        Assert.Equal(["NoteJitForeground", "RequestJitPool(512)", "NoteJitForeground"], _host.JitCalls);
    }

    [Fact]
    public void TheForegroundTellsTheHostAndReadsTheState()
    {
        var flow = Create();
        var reads = _host.JitReads;
        MoveTo(JitState.Verifying);

        flow.NoteForeground();

        Assert.Equal(["NoteJitForeground"], _host.JitCalls);
        Assert.True(_host.JitReads > reads);
        Assert.Equal(JitState.Verifying, flow.Status?.State);
    }

    [Fact]
    public void AHostThatRefusesTheForegroundCallStillGetsItsStateRead()
    {
        var flow = Create();
        _host.JitCallFailure = new NativeHostException("Unsupported", "No.", null);
        MoveTo(JitState.Requesting);

        flow.NoteForeground();

        Assert.Equal(JitState.Requesting, flow.Status?.State);
    }

    [Fact]
    public void AnUnreadableStateLeavesNoStatusAndNeverThrows()
    {
        _host.JitUnreadable = true;
        var flow = Create();

        flow.Refresh();
        flow.NoteForeground();
        _host.Raise(StateChanged(JitState.DebuggerAttached));

        Assert.Null(flow.Status);
        Assert.DoesNotContain(_host.JitCalls, call => call.StartsWith("RequestJitPool", StringComparison.Ordinal));
        // One line for the first failure, not one for each second.
        Assert.Single(_log.Lines, line => line.Message.StartsWith("Reading the JIT state failed", StringComparison.Ordinal));
    }

    [Fact]
    public void ARecoveredReadingFillsTheStatusAgain()
    {
        _host.JitUnreadable = true;
        var flow = Create();
        _host.JitUnreadable = false;
        MoveTo(JitState.Requesting);

        flow.Refresh();

        Assert.Equal(JitState.Requesting, flow.Status?.State);
    }

    [Fact]
    public void ChangedIsRaisedOnlyWhenTheReadingDiffers()
    {
        var flow = Create();
        var raised = 0;
        flow.Changed += (_, _) => raised++;

        flow.Refresh();
        Assert.Equal(0, raised);
        MoveTo(JitState.Requesting);
        flow.Refresh();
        flow.Refresh();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void AFirstFailedReadingRaisesChangedForTheFlowThatWasReadable()
    {
        var flow = Create();
        var raised = 0;
        flow.Changed += (_, _) => raised++;
        _host.JitUnreadable = true;

        flow.Refresh();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void TheTimelineHoldsEachEventsStateWithItsTimeAndNotRepeats()
    {
        var flow = Create();
        Assert.Equal([JitState.NotDebugged], flow.Timeline.Select(entry => entry.State));
        var start = _time.GetUtcNow();

        _time.Advance(TimeSpan.FromMilliseconds(1500));
        MoveTo(JitState.DebuggerAttached);
        _host.Raise(StateChanged(JitState.DebuggerAttached));
        _host.Raise(StateChanged(JitState.DebuggerAttached));
        _time.Advance(TimeSpan.FromMilliseconds(250));
        MoveTo(JitState.Requesting);
        _host.Raise(StateChanged(JitState.Requesting));

        Assert.Equal(
            [
                (start, JitState.NotDebugged),
                (start.AddMilliseconds(1500), JitState.DebuggerAttached),
                (start.AddMilliseconds(1750), JitState.Requesting),
            ],
            flow.Timeline.Select(entry => (entry.Time, entry.State)));
    }

    // A reading can show a state whose event is still queued, behind those of the states before it.
    [Fact]
    public void AReadingThatOvertakesTheEventsDoesNotDisturbTheTimeline()
    {
        var flow = Create();
        MoveTo(JitState.Ready);
        flow.Refresh();

        _host.Raise(StateChanged(JitState.Verifying));
        _host.Raise(StateChanged(JitState.Ready));

        Assert.Equal(
            [JitState.NotDebugged, JitState.Verifying, JitState.Ready],
            flow.Timeline.Select(entry => entry.State));
    }

    [Fact]
    public void TheTimelineIsBoundedAndKeepsTheNewest()
    {
        var flow = Create();
        var start = _time.GetUtcNow();
        for (var step = 1; step <= 100; step++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            var state = step % 2 == 0 ? JitState.NotDebugged : JitState.Requesting;
            MoveTo(state);
            _host.Raise(StateChanged(state));
        }

        var timeline = flow.Timeline;
        Assert.Equal(JitFlow.TimelineLimit, timeline.Count);
        Assert.Equal(start.AddSeconds(100), timeline[^1].Time);
        Assert.Equal(start.AddSeconds(100 - JitFlow.TimelineLimit + 1), timeline[0].Time);
    }

    [Fact]
    public void TheLogHoldsStateAndStatusNamesOnly()
    {
        var flow = Create();
        MoveTo(JitState.DebuggerAttached);
        flow.NoteForeground();
        _host.Raise(StateChanged(JitState.DebuggerAttached));
        _host.JitCallFailure = new NativeHostException("JitState", "refused", null);
        flow.NoteForeground();

        AssertLogHoldsNoRequest();
        Assert.Contains(_log.Lines, line => line.Message == "The JIT state is DebuggerAttached.");
    }

    [Fact]
    public void ARejectedArgumentIsRefused()
    {
        var verified = VerifiedIosBuilds.Empty;

        Assert.Equal("host", Assert.Throws<ArgumentNullException>(() => new JitFlow(null!, _opener, verified, "a", 1, _time, _log)).ParamName);
        Assert.Equal("opener", Assert.Throws<ArgumentNullException>(() => new JitFlow(_host, null!, verified, "a", 1, _time, _log)).ParamName);
        Assert.Equal("verifiedBuilds", Assert.Throws<ArgumentNullException>(() => new JitFlow(_host, _opener, null!, "a", 1, _time, _log)).ParamName);
        Assert.Equal("time", Assert.Throws<ArgumentNullException>(() => new JitFlow(_host, _opener, verified, "a", 1, null!, _log)).ParamName);
        Assert.Equal("log", Assert.Throws<ArgumentNullException>(() => new JitFlow(_host, _opener, verified, "a", 1, _time, null!)).ParamName);
    }

    private JitFlow Create(string? bundleIdentifier = "com.example.test", int processId = 4242) =>
        new(_host, _opener, VerifiedIosBuilds.Empty, bundleIdentifier, processId, _time, _log);

    private void MoveTo(JitState state) => _host.JitStatus = _host.JitStatus with { State = state };

    private static HostEventInfo StateChanged(JitState state) =>
        new(Kind: JitPool.StateChangedEvent, Code: (long)state, Handle: 0, Address: 0);

    private void AssertLogHoldsNoRequest() =>
        Assert.All(_log.Lines, line =>
        {
            Assert.DoesNotContain("com.example.test", line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("4242", line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("stikdebug://", line.Message, StringComparison.OrdinalIgnoreCase);
        });
}
