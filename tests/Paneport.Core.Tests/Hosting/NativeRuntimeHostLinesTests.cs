// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Hosting;

// The adapter hands the host's lines and events to the UI thread through one queue: in order with
// each other, in batches, and with each line of its own and of the runtime also in the log.
public sealed class NativeRuntimeHostLinesTests
{
    private readonly FakeNativeHost _native = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly RecordingLog _log = new();
    private readonly NativeRuntimeHost _host;
    private readonly List<string> _seen = [];

    public NativeRuntimeHostLinesTests()
    {
        _host = new NativeRuntimeHost(_native, new HostAbiVersion(1, 4), _dispatcher, _log);
        _host.LinesReceived += (_, lines) => _seen.AddRange(lines.Select(line => $"line:{line.Source}:{line.Text}"));
        _host.EventReceived += (_, hostEvent) => _seen.Add($"event:{hostEvent.Kind}");
        _host.Attach();
    }

    [Fact]
    public void LinesAndEventsReachTheUiThreadInTheOrderTheHostSentThem()
    {
        var worker = new Thread(() =>
        {
            _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, "one", HostLineSource.GuestOutput, 3));
            _native.EventHandler!(new HostEventInfo(3, 0, 3, 0));
            _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "two", HostLineSource.GuestErrors, 3));
            _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, "three", HostLineSource.Runtime));
            _native.EventHandler!(new HostEventInfo(4, 1, 3, 0));
        });
        worker.Start();
        worker.Join();
        Assert.Empty(_seen);

        _dispatcher.RunPending();

        Assert.Equal(
            ["line:GuestOutput:one", "event:3", "line:GuestErrors:two", "line:Runtime:three", "event:4"],
            _seen);
        Assert.Equal(2, _host.EventCount);
        Assert.Equal(new HostEventInfo(4, 1, 3, 0), _host.LastEvent);
    }

    // The first try's program: Valve's library writes to the same output, and it can write anything.
    [Fact]
    public void ProgramLinesThatHaveAReceiverReachNeitherTheLogNorTheUiThread()
    {
        List<string> taken = [];
        _host.TakeProgramLines(line => taken.Add($"{line.Source}:{line.Text}:{line.IsContinuation}:{line.DroppedLines}"));

        _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, "one", HostLineSource.GuestOutput, 3));
        _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, "more", HostLineSource.GuestOutput, 3, true));
        _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, "two", HostLineSource.GuestErrors, 3));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "4 lines dropped", HostLineSource.GuestOutput, 3, false, 4));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "the runtime's", HostLineSource.Runtime));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "the host's"));
        _dispatcher.RunPending();

        Assert.Equal(
            ["GuestOutput:one:False:0", "GuestOutput:more:True:0", "GuestErrors:two:False:0", "GuestOutput:4 lines dropped:False:4"],
            taken);
        Assert.Equal(["line:Runtime:the runtime's", "line:Host:the host's"], _seen);
        Assert.Equal(["the runtime's", "the host's"], _log.Lines.Select(line => line.Message));
        Assert.Throws<InvalidOperationException>(() => _host.TakeProgramLines(_ => { }));
    }

    // A round with an account signed in: a line of the runtime can name a file of the account, with
    // and without the prefix of a captured one.
    [Fact]
    public void TheRuntimesLinesGoToTheReceiverAloneWhenItAsksForThem()
    {
        List<string> taken = [];
        _host.TakeProgramLines(line => taken.Add($"{line.Source}:{line.Text}"), withRuntime: true);

        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "the runtime's", HostLineSource.Runtime));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, HostLogEntry.CapturedPrefix + "captured", HostLineSource.Runtime));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "the program's", HostLineSource.GuestOutput, 3));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "the host's"));
        _dispatcher.RunPending();

        Assert.Equal(["Runtime:the runtime's", "Runtime:stderr: captured", "GuestOutput:the program's"], taken);
        Assert.Equal(["line:Host:the host's"], _seen);
        Assert.Equal(["the host's"], _log.Lines.Select(line => line.Message));
    }

    [Fact]
    public void ManyLinesPostOneDrainAtATime()
    {
        for (var index = 0; index < 700; index++)
        {
            _native.LogHandler!(new HostLogEntry(LogLevel.Information, 5, $"{index}"));
        }

        Assert.Equal(1, _dispatcher.Pending);
        _dispatcher.RunPending();
        Assert.Equal(700, _seen.Count);
    }

    [Fact]
    public void ALineOfTheRuntimeGoesToTheLogToo()
    {
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "to the log", HostLineSource.Runtime));

        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("to the log", line.Message);
    }

    // What a session prints to descriptor 2 and what a program prints can hold paths and names, so both go
    // to the session's record, which its export redacts, and to no other file.
    [Fact]
    public void AProgramsLineGoesToTheUiThreadAndNotToTheLog()
    {
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "stderr: 0024:err:module:loader_init failed", HostLineSource.Runtime));
        _native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "stderr: a program's own words", HostLineSource.GuestErrors, 3));
        _dispatcher.RunPending();

        Assert.Equal(
            ["line:Runtime:stderr: 0024:err:module:loader_init failed", "line:GuestErrors:stderr: a program's own words"],
            _seen);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public void TheDeviceTestFlavorKeepsTheLinesOfDescriptor2InTheLog()
    {
        var native = new FakeNativeHost();
        var log = new RecordingLog();
        new NativeRuntimeHost(native, new HostAbiVersion(1, 4), _dispatcher, log, logCaptured: true).Attach();

        native.LogHandler!(new HostLogEntry(LogLevel.Warning, 5, "stderr: kept", HostLineSource.Runtime));

        Assert.Equal("stderr: kept", Assert.Single(log.Lines).Message);
    }
}
