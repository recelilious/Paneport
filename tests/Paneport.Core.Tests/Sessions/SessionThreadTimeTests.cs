// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Nodes;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// The `cpu` lines of a session's record (docs/design/session-flow.md section 8): when the monitor reads
// the threads' processor times and what each interval holds. The session is the real launch flow over
// fakes.
public sealed class SessionThreadTimeTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFrameSource _frames = new();
    private readonly FakeThreadTimes _threads = new();
    private readonly GameSessionController _controller;
    private readonly SessionRecordStore _records;
    private SessionMonitor _monitor;

    public SessionThreadTimeTests()
    {
        var jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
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
            TimeProvider.System,
            _workspace.Log);
        _records = new SessionRecordStore(Path.Combine(_workspace.Root, "sessions"), _workspace.Log);
        _monitor = Monitor(_threads);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _monitor.Dispose();
        _workspace.Dispose();
    }

    [Fact]
    public async Task ALineComesEveryTwoSeconds()
    {
        _threads.Use(1, ThreadTimeGroup.Wineserver, 5);
        await RunAsync();
        Assert.Equal(1, _threads.Reads);

        _frames.PresentMany(30, 20);
        Ticks(3);
        Assert.Equal(1, _threads.Reads);

        _threads.Use(1, ThreadTimeGroup.Wineserver, 12.34);
        _threads.Use(2, ThreadTimeGroup.DxmtEncode, 20);
        _threads.Use(3, ThreadTimeGroup.DxmtFinish, 3);
        _threads.Use(4, ThreadTimeGroup.GuestHighest, 400);
        _threads.Use(5, ThreadTimeGroup.Guest, 100, "wine_threadpool_worker");
        _threads.Use(6, ThreadTimeGroup.Main, 7);
        _threads.Use(7, ThreadTimeGroup.Host, 1);
        _threads.Use(8, ThreadTimeGroup.Other, 2);
        Ticks(1);
        _frames.PresentMany(10, 20);
        Ticks(4);

        Assert.Equal(
            [
                """{"type":"cpu","s":2,"seconds":2,"frames":30,"ms":{"server":7.3,"encode":20,"finish":3,"guestHighest":400,"guest":100,"busiest":400,"main":7,"host":1,"other":2},"top":[{"n":1,"name":"game","ms":400},{"n":2,"name":"wine_threadpool_worker","ms":100}]}""",
                """{"type":"cpu","s":4,"seconds":2,"frames":10,"ms":{"server":0,"encode":0,"finish":0,"guestHighest":0,"guest":0,"busiest":0,"main":0,"host":0,"other":0},"top":[]}""",
            ],
            await LinesAsync("cpu"));
    }

    // The reading at a measurement's edge stands before its line, so no interval lies half in it; and the
    // regular reading does not come right after it.
    [Fact]
    public async Task AnIntervalEndsAtEachEdgeOfAMeasurement()
    {
        _threads.Use(1, ThreadTimeGroup.Guest, 0);
        await RunAsync();
        _frames.PresentMany(5, 20);
        Ticks(3);
        _threads.Use(1, ThreadTimeGroup.Guest, 100);
        _monitor.StartMeasurement();

        // Half a second later the fourth tick is due.
        Ticks(1);
        Assert.Equal(2, _threads.Reads);
        _frames.PresentMany(50, 20);
        _threads.Use(1, ThreadTimeGroup.Guest, 600);
        Ticks(4);
        _frames.PresentMany(10, 20);
        _threads.Use(1, ThreadTimeGroup.Guest, 700);
        Ticks(1);
        _monitor.StopMeasurement();
        _frames.PresentMany(3, 20);
        Ticks(3);

        Assert.Equal(
            [
                "cpu 1.5 1.5 5 100",
                "measurement start",
                "cpu 4 2.5 50 500",
                "cpu 4.5 0.5 10 100",
                "measurement end",
                "cpu 6 1.5 3 0",
            ],
            await OutlineAsync());

        // The tool takes the two intervals between the measurement's lines.
        var table = (await ReportAsync()).ProcessorTime();
        Assert.Contains("| All other guest threads | 10.00 | 20.0% | 10.29 | 11.7% |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMeasurementThatEndsByItselfEndsItsLastIntervalFirst()
    {
        await RunAsync();
        _monitor.StartMeasurement();
        _time.Advance(SessionMonitor.MeasurementSpan);
        Ticks(1);

        Assert.False(_monitor.IsMeasuring);
        Assert.Equal(["cpu 0 0 0 0", "measurement start", "cpu 600.5 600.5 0 0", "measurement end"], await OutlineAsync());
    }

    [Fact]
    public async Task NoIntervalReachesOverATripOutOfTheApp()
    {
        _threads.Use(1, ThreadTimeGroup.Guest, 0);
        await RunAsync();
        Ticks(5);
        _frames.PresentMany(4, 20);
        _threads.Use(1, ThreadTimeGroup.Guest, 40);
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Background);
        var reads = _threads.Reads;

        // What happens while the app is away is in no interval, also when a tick still comes.
        _frames.PresentMany(7, 20);
        _threads.Use(1, ThreadTimeGroup.Guest, 9000);
        _time.Advance(TimeSpan.FromSeconds(30));
        Ticks(1);
        Assert.Equal(reads, _threads.Reads);
        _monitor.NotePresence(AppPresence.Active);
        _frames.PresentMany(2, 20);
        _threads.Use(1, ThreadTimeGroup.Guest, 9005);
        Ticks(2);

        Assert.Equal(["cpu 2 2 0 0", "cpu 2.5 0.5 4 40", "cpu 34 1 2 5"], await OutlineAsync());
    }

    [Fact]
    public async Task AThreadsNumberLastsForTheSession()
    {
        _threads.Use(21, ThreadTimeGroup.Guest, 0);
        await RunAsync();
        _threads.Use(21, ThreadTimeGroup.Guest, 1);
        Ticks(4);
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Active);
        _threads.Use(21, ThreadTimeGroup.Guest, 2);
        _threads.Use(22, ThreadTimeGroup.Guest, 3);
        Ticks(4);

        var lines = await LinesAsync("cpu");
        Assert.Contains(""""top":[{"n":1,"name":"game","ms":1}]"""", lines[0], StringComparison.Ordinal);
        Assert.Contains(""""top":[{"n":2,"name":"game","ms":3},{"n":1,"name":"game","ms":1}]"""", lines[^1], StringComparison.Ordinal);
        // The system's identifiers are not in the record.
        Assert.DoesNotContain(lines, line => line.Contains("21", StringComparison.Ordinal) || line.Contains("22", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("System")]
    [InlineData(HostExports.UnsupportedStatus)]
    public async Task ASourceThatFailsIsSaidOnceAndReadNoMore(string status)
    {
        _threads.Failure = status;
        await RunAsync();
        Ticks(12);
        _monitor.StartMeasurement();
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Active);

        Assert.Equal(1, _threads.Reads);
        Assert.Empty(await LinesAsync("cpu"));
        Assert.Single(_workspace.Log.Lines, line => line.ToString()!.Contains("thread times", StringComparison.Ordinal));
        Assert.True(_monitor.IsRunning);
    }

    [Fact]
    public async Task WithoutASourceTheRecordHasNoSuchLine()
    {
        _monitor.Dispose();
        _monitor = Monitor(threads: null);
        await RunAsync();
        Ticks(8);
        _monitor.StartMeasurement();
        _monitor.StopMeasurement();

        Assert.Equal(["measurement start", "measurement end"], await OutlineAsync());
    }

    [Fact]
    public async Task NoLineComesAtTheSessionsEndOrAfterIt()
    {
        await RunAsync();
        _monitor.StartMeasurement();
        Ticks(4);
        var reads = _threads.Reads;
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        _dispatcher.RunPending();
        Assert.False(_monitor.IsRunning);

        // The record is still open for the last lines.
        Ticks(8);
        _monitor.StartMeasurement();
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Active);
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));

        Assert.Equal(reads, _threads.Reads);
        Assert.Equal(
            ["cpu 0 0 0 0", "measurement start", "cpu 2 2 0 0", "measurement end"], await OutlineAsync());
    }

    private SessionMonitor Monitor(IThreadTimeSource? threads) => new(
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
        Timeout.InfiniteTimeSpan,
        threadTimes: threads);

    private async Task RunAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        Assert.True(_monitor.IsRunning);
    }

    private void Ticks(int count)
    {
        for (var index = 0; index < count; index++)
        {
            _time.Advance(SessionMonitor.TickPeriod);
            _monitor.Tick();
        }
    }

    private async Task<string> ExportAsync() => await File.ReadAllTextAsync(
        await _records.ExportAsync(Assert.Single(_records.List()), new PersonalDataRedactor([]), Token), Token);

    private async Task<SessionReport> ReportAsync() =>
        SessionReport.Read((await ExportAsync()).ReplaceLineEndings("\n").Split('\n'));

    private async Task<string[]> LinesAsync(string type) =>
        [.. (await ExportAsync()).ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.StartsWith($"{{\"type\":\"{type}\"", StringComparison.Ordinal))];

    // The measurement's lines and, of each cpu line, its time, length, presents and guest milliseconds, in
    // their order.
    private async Task<string[]> OutlineAsync() =>
        [.. (await ExportAsync()).ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.Length > 0)
            .Select(line => JsonNode.Parse(line)!)
            .Select(entry => (string)entry["type"]! switch
            {
                "measurement" => $"measurement {(string)entry["state"]!}",
                "cpu" => FormattableString.Invariant(
                    $"cpu {(double)entry["s"]!} {(double)entry["seconds"]!} {(long)entry["frames"]!} {(double)entry["ms"]!["guest"]!}"),
                _ => string.Empty,
            })
            .Where(line => line.Length > 0)];

    private sealed class FakeThreadTimes : IThreadTimeSource
    {
        private readonly Dictionary<ulong, ThreadTime> _threads = [];

        public string? Failure { get; set; }

        public int Reads { get; private set; }

        // The thread's time since it started, in milliseconds.
        public void Use(ulong thread, ThreadTimeGroup group, double milliseconds, string name = "") =>
            _threads[thread] = new ThreadTime(group, thread, (ulong)Math.Round(milliseconds * 1e6), name);

        public IReadOnlyList<ThreadTime> Read()
        {
            Reads++;
            return Failure is null ? [.. _threads.Values] : throw new NativeHostException(Failure, "The test fails the call.", null);
        }
    }
}
