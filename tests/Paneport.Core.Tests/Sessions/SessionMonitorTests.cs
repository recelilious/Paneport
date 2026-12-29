// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Diagnostics;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Input;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.7 and S6.5.8: the monitor's frame rates and measurement, the record of a session, its export
// after a relaunch, and what tools/SessionMetrics.cs makes of the export. The session is the real
// launch flow over fakes.
public sealed class SessionMonitorTests : IDisposable
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFrameSource _frames = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FakeFileSystem _ownRateFiles = new();
    private readonly FileOwnRateStore _ownRates;
    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly SessionRecordStore _records;
    private readonly string _recordFolder;
    private readonly GameInputRouter _router;

    public SessionMonitorTests()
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
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log,
            ownPresets: _workspace.Presets);
        _recordFolder = Path.Combine(_workspace.Root, "sessions");
        _records = new SessionRecordStore(_recordFolder, _workspace.Log);
        _router = new GameInputRouter(new RecordingInputSink(), _time, new ManualScheduler(_time).Schedule);
        _ownRates = new FileOwnRateStore(_workspace.Root, _ownRateFiles, _workspace.Log);
        _monitor = new SessionMonitor(
            _controller,
            _frames,
            new MemoryWatch(_host, _workspace.Log),
            _host,
            new FakeDeviceInfo(),
            new BuildStamp(Commit, "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
            [new EntitlementReading(EntitlementNames.GetTaskAllow, true, EntitlementSourceState.Read, true, EntitlementSourceState.Read)],
            _records,
            _dispatcher,
            _time,
            _workspace.Log,
            Timeout.InfiniteTimeSpan,
            _router,
            ownRates: _ownRates);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A controller and a monitor that know the games' own rates, as a head composes them.
    private GameSessionController ControllerWithOwnRates() => new(
        _workspace.Compat,
        _workspace.Importer,
        _host,
        new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log),
        new FakePrefixInstaller(),
        _session,
        _session,
        _settings,
        Path.Combine(_workspace.Root, "shader-caches"),
        _dispatcher,
        TimeProvider.System,
        _workspace.Log,
        ownRates: _ownRates);

    private SessionMonitor MonitorOf(GameSessionController controller) => new(
        controller,
        _frames,
        new MemoryWatch(_host, _workspace.Log),
        _host,
        new FakeDeviceInfo(),
        new BuildStamp(Commit, "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
        [],
        _records,
        _dispatcher,
        _time,
        _workspace.Log,
        Timeout.InfiniteTimeSpan,
        ownRates: _ownRates);

    public void Dispose()
    {
        _monitor.Dispose();
        _ownRates.Dispose();
        _workspace.Dispose();
    }

    [Fact]
    public async Task TheRecentRatesCoverAboutFiveSecondsOfTheSessionsOwnFrames()
    {
        // A present from before the session is none of its frames.
        _frames.Present(1000);
        await RunAsync();

        _frames.PresentMany(201, 40);
        Tick();

        // The first present of the session ends no frame; of the 200 frames of 40 ms, the last 125
        // make five seconds.
        Assert.Equal(125, _monitor.Recent.Frames);
        Assert.Equal(25, _monitor.Recent.MedianFramesPerSecond, 9);

        _frames.PresentMany(500, 10);
        Tick();

        Assert.Equal(500, _monitor.Recent.Frames);
        Assert.Equal(100, _monitor.Recent.MedianFramesPerSecond, 9);
    }

    [Fact]
    public async Task AStallAsLongAsTheWindowLeavesNoRecentRates()
    {
        await RunAsync();
        _frames.PresentMany(100, 10);
        Tick();

        // Each Tick advances the clock by the tick period first.
        _time.Advance(SessionMonitor.RecentSpan - SessionMonitor.TickPeriod - TimeSpan.FromMilliseconds(1));
        Tick();
        Assert.Equal(99, _monitor.Recent.Frames);

        Tick();
        Assert.Equal(0, _monitor.Recent.Frames);
    }

    [Fact]
    public async Task OverwrittenPresentsMakeNoFrameTimeAcrossTheGap()
    {
        _frames.Capacity = 4;
        await RunAsync();
        _frames.PresentMany(3, 10);
        Tick();

        // Ten presents of which the last four are kept: three frame times, and none for the gap.
        _frames.PresentMany(10, 10);
        Tick();

        Assert.Equal(5, _monitor.Recent.Frames);
        Assert.Equal(100, _monitor.Recent.MedianFramesPerSecond, 9);
    }

    [Fact]
    public async Task AMeasurementEndsByItselfAfterTenMinutes()
    {
        await RunAsync();
        _frames.PresentMany(3, 50);
        Tick();

        _monitor.StartMeasurement();
        _frames.PresentMany(98, 20);
        _frames.Present([30, 50]);
        Tick();
        _time.Advance(SessionMonitor.MeasurementSpan);
        Tick();

        Assert.False(_monitor.IsMeasuring);
        Assert.Equal(100, _monitor.Measurement!.Value.Frames);
        Assert.Equal(50, _monitor.Measurement.Value.MedianFramesPerSecond, 9);
        Assert.Equal(1 / 0.030, _monitor.Measurement.Value.LowOnePercentFramesPerSecond!.Value, 9);

        // Frames after it leave the result as it is.
        _frames.PresentMany(10, 100);
        Tick();
        Assert.Equal(100, _monitor.Measurement.Value.Frames);
    }

    // Deviation 5 of docs/evidence/2026-12-20-l5-one-triangle.md: the time in the background fell into
    // the slowest hundredth of the frames.
    [Fact]
    public async Task ATripOutOfTheAppIsNoFrameTime()
    {
        await RunAsync();
        _frames.PresentMany(101, 20);
        Trip(TimeSpan.FromSeconds(137), AppPresence.Background);
        _frames.Present(137_000);
        _frames.PresentMany(100, 20);
        Tick();
        End(0);

        var report = await ReadReportAsync();
        Assert.Equal(200, report.All.Frames);
        Assert.Equal(50, report.All.LowOnePercent!.Value, 3);
        Assert.Contains(
            "| Trips out of the app | 1, of which 1 to the background; 0:02:17 away |", report.MetricsTable(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMeasurementLeavesTheTimeOfItsTripsOut()
    {
        await RunAsync();
        Trip(TimeSpan.FromSeconds(5), AppPresence.Inactive);
        _monitor.StartMeasurement();
        _frames.PresentMany(51, 20);
        _time.Advance(TimeSpan.FromSeconds(30));

        // The layer may go a moment after the app, so frames can still come; they do not count.
        _monitor.NotePresence(AppPresence.Inactive);
        _frames.PresentMany(4, 90);
        _time.Advance(TimeSpan.FromSeconds(40));
        _monitor.Tick();
        Assert.Equal(TimeSpan.FromSeconds(30), _monitor.MeasurementElapsed);
        _monitor.NotePresence(AppPresence.Active);
        _frames.Present(40_000);
        _frames.PresentMany(50, 20);
        Trip(TimeSpan.FromSeconds(20), AppPresence.Background);
        _time.Advance(TimeSpan.FromSeconds(30));
        _monitor.StopMeasurement();

        Assert.Equal(TimeSpan.FromSeconds(60), _monitor.MeasurementElapsed);
        Assert.Equal(2, _monitor.MeasurementInterruptions);
        Assert.Equal(100, _monitor.Measurement!.Value.Frames);
        Assert.Equal(50, _monitor.Measurement.Value.LowOnePercentFramesPerSecond!.Value, 6);
        End(0);

        var report = await ReadReportAsync();
        Assert.Equal(60, report.MeasurementSeconds!.Value, 3);
        Assert.Equal(2, report.MeasurementInterruptions);
        Assert.Equal(3, report.Trips);
        Assert.Equal(100, report.Measured!.Frames);
        Assert.Equal(50, report.Measured.LowOnePercent!.Value, 3);
        var table = report.MetricsTable();
        Assert.Contains(
            "| the measurement of 0:01:00, interrupted 2 times by leaving the app; the time away is not counted |", table, StringComparison.Ordinal);
        Assert.Contains("| Trips out of the app | 3, of which 1 to the background; 0:01:05 away |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATripAcrossTheEndOfAMeasurementMakesItLastLonger()
    {
        await RunAsync();
        _monitor.StartMeasurement();
        _time.Advance(SessionMonitor.MeasurementSpan - TimeSpan.FromSeconds(10));
        Trip(TimeSpan.FromSeconds(60), AppPresence.Background);
        Tick();
        Assert.True(_monitor.IsMeasuring);

        _time.Advance(TimeSpan.FromSeconds(10));
        _monitor.Tick();
        Assert.False(_monitor.IsMeasuring);
        Assert.Equal(1, _monitor.MeasurementInterruptions);
        End(0);

        var report = await ReadReportAsync();
        Assert.Equal(600.5, report.MeasurementSeconds!.Value, 3);

        // The next measurement starts without the trips of the last.
        Assert.Equal(1, report.MeasurementInterruptions);
    }

    [Fact]
    public async Task ATripWithoutAReturnIsInTheFileAtOnce()
    {
        await RunAsync();
        _monitor.StartMeasurement();
        _time.Advance(TimeSpan.FromSeconds(30));
        _monitor.NotePresence(AppPresence.Inactive);
        _time.Advance(TimeSpan.FromSeconds(1));
        _monitor.NotePresence(AppPresence.Background);

        var report = await ReadReportAsync();
        Assert.Null(report.EndReason);
        Assert.Equal(30, report.MeasurementSeconds!.Value, 3);
        Assert.Equal(1, report.MeasurementInterruptions);
        Assert.Contains(
            "| Trips out of the app | 1, of which 1 to the background; 0:00:00 away, without the last one, which has no return |",
            report.MetricsTable(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRecordSaysWhereTheAppIs()
    {
        // The scene says that it is active at launch, before any session.
        _monitor.NotePresence(AppPresence.Active);
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(2));
        Trip(TimeSpan.FromSeconds(7), AppPresence.Background);
        End(0);

        Assert.Equal(
            [
                """{"type":"app","s":0,"state":"active"}""",
                """{"type":"app","s":2,"state":"inactive"}""",
                """{"type":"app","s":2,"state":"background"}""",
                """{"type":"app","s":9,"state":"active","awaySeconds":7}""",
            ],
            (await ReadExportAsync()).ReplaceLineEndings("\n").Split('\n').Where(line => line.Contains("\"app\"", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AnAppThatLeavesRightAfterTheSessionLosesNoLastLine()
    {
        await RunAsync();
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0xC0000005, 7, 0));
        _dispatcher.RunPending();

        // The host's last lines come as background work of the UI thread, so the app can leave first.
        _monitor.NotePresence(AppPresence.Inactive);
        Assert.Contains("\"state\":\"inactive\"", await ReadExportAsync(), StringComparison.Ordinal);
        _host.RaiseLines(Captured("wine: Unhandled page fault"));
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));

        Assert.Contains("wine: Unhandled page fault", await ReadExportAsync(), StringComparison.Ordinal);
        Assert.NotNull((await ReadReportAsync()).EndReason);
    }

    // The record of a version that did not note where the app was, as those in the field are.
    [Fact]
    public void AnOldRecordSaysThatItsTripsAreNotRecorded()
    {
        var report = SessionReport.Read(
        [
            """{"type":"session","format":1,"startedUtc":"2026-12-20T10:00:00Z"}""",
            """{"type":"measurement","s":1,"state":"start"}""",
            """{"type":"frames","ms":[20,20,137000]}""",
            """{"type":"measurement","s":601,"state":"end"}""",
            """{"type":"end","s":602,"reason":"The game was quit."}""",
        ]);

        Assert.Null(report.Trips);
        Assert.Equal(600, report.MeasurementSeconds);
        Assert.Equal(3, report.Measured!.Frames);
        var table = report.MetricsTable();
        Assert.Contains("| Frame times counted | the measurement of 0:10:00 |", table, StringComparison.Ordinal);
        Assert.Contains("| Trips out of the app | not recorded |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExportHoldsNoPersonalDataAndOutlivesTheRelaunch()
    {
        var id = await RunAsync();
        var planted = PersonalDataRedactorTests.s_planted;
        _host.RaiseLines([.. planted.Select(value => new HostLogEntry(LogLevel.Warning, 1, "saw " + value))]);
        _host.RaiseLines([.. planted.Select(value => Captured("0024:err:module:load_dll " + value))]);

        // A line that the host cut inside a path.
        _host.RaiseLines(Captured("[winemetal] /var/" + "mobile/Containers/Data/Application/Alex Exam..."));
        Tick();
        End(0);

        // The relaunch: another store over the same folder finds the record and exports it.
        var relaunched = new SessionRecordStore(_recordFolder, _workspace.Log);
        var record = Assert.Single(relaunched.List());
        var export = await relaunched.ExportAsync(
            record, new PersonalDataRedactor([PersonalDataRedactorTests.KnownDeviceName]), Token);
        var text = await File.ReadAllTextAsync(export, Token);

        foreach (var value in planted)
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(value.Replace(@"\", @"\\", StringComparison.Ordinal), text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("stderr: [winemetal] <path>\"", text, StringComparison.Ordinal);

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.All(PersonalData.Rules, rule => Assert.False(rule.FiresOn(line, "export.jsonl"), rule.Id + ": " + line));
        }

        // The app's own long values stay, since a report needs them.
        var report = SessionReport.Read(await File.ReadAllLinesAsync(export, Token));
        var entry = report.ReportEntry(null, null);
        Assert.Contains(Commit, entry, StringComparison.Ordinal);
        Assert.Contains(_session.Config!.GameBuild!, entry, StringComparison.Ordinal);
        Assert.Contains(id.ToString(), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheToolsNumbersAndLogSummaryMatchTheSession()
    {
        await RunAsync();
        _host.RaiseLines(
            new HostLogEntry(LogLevel.Information, 1, "info:  D3D11CoreCreateDevice: Using feature level D3D_FEATURE_LEVEL_11_0", HostLineSource.GuestErrors, 7),
            new HostLogEntry(LogLevel.Information, 1, "D3D11 is only named by the host here"),
            new HostLogEntry(LogLevel.Warning, 1, "a warning"),
            new HostLogEntry(LogLevel.Error, 1, "an error"));
        _frames.PresentMany(5, 100);
        Tick();
        _monitor.StartMeasurement();
        _frames.PresentMany(98, 20);
        _frames.Present([30, 50]);
        _time.Advance(TimeSpan.FromSeconds(30));
        _host.Budget = Budget(footprintMiB: 3000);
        Tick();
        _host.Thermal = ThermalState.Serious;
        _host.Raise(new HostEventInfo(MemoryEvents.ThermalStateChanged, (long)ThermalState.Serious, 0, 0));
        _time.Advance(TimeSpan.FromSeconds(30));
        Tick();
        _host.Budget = Budget(footprintMiB: 1500);
        _monitor.StopMeasurement();
        _frames.PresentMany(10, 200);
        Tick();
        End(3);

        var export = await _records.ExportAsync(Assert.Single(_records.List()), new PersonalDataRedactor([]), Token);
        var report = SessionReport.Read(await File.ReadAllLinesAsync(export, Token));

        var measured = report.Measured!;
        Assert.Equal(100, measured.Frames);
        Assert.Equal(50, measured.Median, 3);
        Assert.Equal(1 / 0.030, measured.LowOnePercent!.Value, 3);
        // Two advances of 30 seconds and the two ticks after them.
        Assert.Equal(61, report.MeasurementSeconds!.Value, 3);
        Assert.Equal(4 + 100 + 10, report.All.Frames);
        Assert.Equal(3000, report.PeakMemoryMiB);
        Assert.Equal("serious", report.HighestThermal);
        Assert.Equal(3, report.ExitCode);
        Assert.Equal("The game ended with exit code 3.", report.EndReason);
        Assert.Equal(1, report.ErrorCount);
        Assert.Equal(1, report.WarningCount);
        Assert.Equal(
            "info:  D3D11CoreCreateDevice: Using feature level D3D_FEATURE_LEVEL_11_0",
            Assert.Single(report.DeviceLines).Text);

        var table = report.MetricsTable();
        Assert.Contains("| Median frame rate | 50.0 fps |", table, StringComparison.Ordinal);
        Assert.Contains("| 1% low (99th percentile of frame times) | 33.3 fps |", table, StringComparison.Ordinal);
        Assert.Contains("| Peak memory footprint | 3000 MiB |", table, StringComparison.Ordinal);
        Assert.Contains("| Highest thermal state | serious |", table, StringComparison.Ordinal);
        Assert.Contains("| iOS version and build | 26.1 (23B85) |", table, StringComparison.Ordinal);
        Assert.Contains("| `get-task-allow` | true |", table, StringComparison.Ordinal);

        var entry = report.ReportEntry("runs", "docs/evidence/2026-12-05-orchard.md");
        Assert.Contains("\"fpsMedian\": 50", entry, StringComparison.Ordinal);
        Assert.Contains("\"fpsLow1\": 33.3", entry, StringComparison.Ordinal);
        Assert.Contains("\"peakMemoryMiB\": 3000", entry, StringComparison.Ordinal);
        Assert.Contains("\"iosVersion\": \"26.1 (23B85)\"", entry, StringComparison.Ordinal);
        Assert.Contains("\"rating\": \"runs\"", entry, StringComparison.Ordinal);
        Assert.Contains("D3D_FEATURE_LEVEL_11_0", report.LogSummary(), StringComparison.Ordinal);
    }

    // The settings are what the session applies: no limit where the title sets none.
    [Fact]
    public async Task TheExportHoldsTheSettingsOfTheSession()
    {
        _workspace.UserDefaults.Saved = new()
        {
            ControlPresets = new()
            {
                Kind = ControlPresetKind.KeyboardMouse,
                KeyboardMouse = new() { Preset = ShippedPresets.Trackpad },
            },
        };
        _session.RefreshRate = 120;
        _session.Pixels = new ScreenPixels(2622, 1206);
        await RunAsync(new GraphicsSettings
        {
            RenderScale = 0.8,
            MetalFx = MetalFxMode.Spatial,
            FrameRateCap = 60,
            AspectRatio = AspectRatio.Ratio16x9,
        });
        Tick();
        End(0);

        var text = await ReadExportAsync();
        Assert.Contains(
            """
            "graphics":{"renderScale":0.8,"metalFx":"spatial","aspectRatio":"16:9","heatPreset":"balanced","frameRateCap":60},"touchMode":"trackpad"}
            """,
            text,
            StringComparison.Ordinal);
        var table = (await ReadReportAsync()).MetricsTable();
        Assert.Contains("| Resolution | 80% |", table, StringComparison.Ordinal);
        Assert.Contains("| Upscaling with MetalFX | spatial |", table, StringComparison.Ordinal);
        Assert.Contains("| Aspect ratio | 16:9 |", table, StringComparison.Ordinal);
        Assert.Contains("| Frame rate limit | 60 fps |", table, StringComparison.Ordinal);
        Assert.Contains("| Heat preset | balanced |", table, StringComparison.Ordinal);
        Assert.Contains("| Game's own rate | none recognised |", table, StringComparison.Ordinal);
        Assert.Contains("| Touch mode | trackpad |", table, StringComparison.Ordinal);

        // A title from outside Steam has neither.
        Assert.DoesNotContain("Scan of", table, StringComparison.Ordinal);
        Assert.DoesNotContain("Download", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALimitThatTheSessionDoesNotApplyIsNotInTheExport()
    {
        _session.RefreshRate = 120;
        await RunAsync(new GraphicsSettings { FrameRateCap = 50 });
        Tick();
        End(0);

        Assert.DoesNotContain("frameRateCap", await ReadExportAsync(), StringComparison.Ordinal);
        var table = (await ReadReportAsync()).MetricsTable();
        Assert.Contains("| Resolution | 100% |", table, StringComparison.Ordinal);
        Assert.Contains("| Upscaling with MetalFX | off |", table, StringComparison.Ordinal);
        Assert.Contains("| Aspect ratio | screen |", table, StringComparison.Ordinal);
        Assert.Contains("| Frame rate limit | none |", table, StringComparison.Ordinal);
        Assert.Contains("| Touch mode | off |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASteamTitlesScanAndDownloadReachTheTable()
    {
        var started = new DateTimeOffset(2026, 12, 22, 22, 15, 30, TimeSpan.FromHours(11));
        var header = new SessionHeader(
            started.AddDays(3), "steam-4100000100", "100", "0.1.0", Commit, "Release", "iPhone18,1", "26.1", "23B85", [], null, null, null,
            "en_US.UTF-8", GameGraphics.Default, MouseMovement.Look,
            new SteamScanCost(840, 2113, 1572864),
            new DownloadTimes(started, started.AddHours(25).AddSeconds(7)));
        _records.Create(header)!.End(1, "The game was quit.", 0);

        var table = (await ReadReportAsync()).MetricsTable();

        Assert.Contains("| Scan of the game's files | 840 ms, 2113 files, 1572864 bytes read |", table, StringComparison.Ordinal);
        Assert.Contains(
            "| Download, pauses included | 25:00:07, from 2026-12-22T11:15:30Z to 2026-12-23T12:15:37Z |", table, StringComparison.Ordinal);
    }

    // An export of a build from before these members still reads.
    [Fact]
    public void ARecordWithoutTheSettingsSaysThatTheyAreUnknown()
    {
        var table = SessionReport.Read(["""{"type":"session","format":1,"startedUtc":"2026-12-20T10:00:00Z"}"""]).MetricsTable();

        Assert.Contains("| Heat preset | not recorded |", table, StringComparison.Ordinal);
        Assert.Contains("| Game's own rate | not recorded |", table, StringComparison.Ordinal);
        Assert.Contains("| Aspect ratio | not recorded |", table, StringComparison.Ordinal);
        foreach (var name in new[] { "Resolution", "Upscaling with MetalFX", "Frame rate limit", "Touch mode" })
        {
            Assert.Contains($"| {name} | unknown |", table, StringComparison.Ordinal);
        }
    }

    // The lines of the third attempt in docs/evidence/2026-12-20-l5-one-triangle.md, as the host
    // hands them over on a phone: what DXMT prints comes from descriptor 2.
    [Fact]
    public async Task TheSummaryShowsTheDeviceLinesOfAPhone()
    {
        await RunAsync();
        _host.RaiseLines(
            Captured("info:  Failed to set Metal cache path, fallback to system default"),
            new HostLogEntry(LogLevel.Information, 1, "d3d11_triangle: triangle, 720 seconds, vsync on", HostLineSource.GuestOutput, 7),
            Captured("info:  Maximum supported feature level: D3D_FEATURE_LEVEL_11_1"),
            Captured("info:  Using feature level D3D_FEATURE_LEVEL_11_0"),
            Captured("0024:err:d3d:wined3d_create D3D11 is only named by Wine here"),
            new HostLogEntry(LogLevel.Information, 1, "info:  D3D11 without the prefix is the runtime's own", HostLineSource.Runtime));
        Tick();
        End(0);

        var report = await ReadReportAsync();

        Assert.Equal(
            ["info:  Maximum supported feature level: D3D_FEATURE_LEVEL_11_1", "info:  Using feature level D3D_FEATURE_LEVEL_11_0"],
            report.DeviceLines.Select(line => line.Text));
        Assert.Contains("] info:  Using feature level D3D_FEATURE_LEVEL_11_0", report.LogSummary(), StringComparison.Ordinal);
    }

    // The start of a session holds the UI thread, so what the runtime printed about its failure
    // reaches the app only after the launch flow has ended.
    [Fact]
    public async Task TheReasonOfAFailedStartReachesTheRecord()
    {
        _session.StartFailure = "SystemFailure";
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.False(_monitor.IsRunning);

        _host.RaiseLines(Captured("0024:err:module:loader_init \"opengl32.dll\" failed to initialize, aborting"));
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, -9, 0, 0));
        _host.RaiseLines(Captured("after the session"));

        var text = await ReadExportAsync();
        Assert.Contains("failed to initialize, aborting", text, StringComparison.Ordinal);
        Assert.DoesNotContain("after the session", text, StringComparison.Ordinal);
        Assert.Equal(_controller.Message, (await ReadReportAsync()).EndReason);
    }

    [Fact]
    public async Task TheRecordSaysInEnglishHowASessionEndedWhilePageIsChinese()
    {
        using var chinese = EnglishTexts.Chinese();
        await RunAsync();
        End(1);

        var reason = (await ReadReportAsync()).EndReason!;
        Assert.Contains(_controller.Message, character => character is >= '\u4e00' and <= '\u9fff');
        Assert.StartsWith("The game ", reason, StringComparison.Ordinal);
        Assert.DoesNotContain(reason, character => character is >= '\u3000');
    }

    // The app can die right after such a line, as in the third attempt of the L5 record, so the line
    // does not wait for a tick.
    [Fact]
    public async Task ACapturedLineAndAnErrorReachTheFileWithoutATick()
    {
        await RunAsync();

        _host.RaiseLines(
            new HostLogEntry(LogLevel.Information, 1, "d3d11_triangle: triangle, 720 seconds, vsync on", HostLineSource.GuestOutput, 7),
            Captured("*** Terminating app due to uncaught exception 'NSInvalidArgumentException'"));
        Assert.Contains("stderr: *** Terminating app due to uncaught exception", await ReadExportAsync(), StringComparison.Ordinal);

        _host.RaiseLines(new HostLogEntry(LogLevel.Error, 1, "the host's own error"));
        Assert.Contains("own error", await ReadExportAsync(), StringComparison.Ordinal);
    }

    // The stop holds the UI thread too, and the bound of the host's capture hands over the last lines
    // of a program only then.
    [Fact]
    public async Task TheLastLinesOfAStoppedSessionReachTheRecordBeforeItsEnd()
    {
        await RunAsync();
        Tick();
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0xC0000005, 7, 0));
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);

        _time.Advance(TimeSpan.FromMilliseconds(100));
        _host.RaiseLines(Captured("wine: Unhandled page fault"));
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));

        var lines = (await ReadExportAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("wine: Unhandled page fault", lines[^4], StringComparison.Ordinal);
        Assert.Contains("\"type\":\"input\"", lines[^3], StringComparison.Ordinal);
        Assert.Contains("\"type\":\"cause\"", lines[^2], StringComparison.Ordinal);
        Assert.Contains("\"type\":\"end\"", lines[^1], StringComparison.Ordinal);
        var report = await ReadReportAsync();
        Assert.Equal(0xC0000005, report.ExitCode);
        Assert.Equal(SessionMonitor.TickPeriod.TotalSeconds, report.Seconds, 3);
    }

    // A session that ends by itself reports its end before the launch flow stops it.
    [Fact]
    public async Task ASessionWhoseEndWasReportedClosesItsRecordAtOnce()
    {
        await RunAsync();
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);

        Assert.Equal(0, _time.ActiveTimers);
        Assert.Equal("The Windows session ended.", (await ReadReportAsync()).EndReason);
    }

    // A start that the host refuses before it begins brings no session-ended event.
    [Fact]
    public async Task ARecordWithoutASessionsEndClosesAfterAShortWait()
    {
        _session.StartFailure = "InvalidArgument";
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(1, _time.ActiveTimers);

        // The player may share the record in that time.
        Assert.Contains("\"type\":\"session\"", await ReadExportAsync(), StringComparison.Ordinal);

        _time.Advance(SessionMonitor.LastLinesWait);
        _dispatcher.RunPending();

        Assert.Equal(_controller.Message, (await ReadReportAsync()).EndReason);
    }

    // The next launch may come before that wait is over; each session keeps its own record.
    [Fact]
    public async Task ALaunchRightAfterARefusedStartGetsARecordOfItsOwn()
    {
        _session.StartFailure = "InvalidArgument";
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        _time.Advance(SessionMonitor.LastLinesWait);

        // The wait is over, and its close still waits for the UI thread.
        _session.StartFailure = null;
        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();
        _host.RaiseLines(Captured("of the second session"));
        Tick();
        End(0);

        var records = _records.List();
        Assert.Equal(2, records.Count);
        Assert.Contains("of the second session", await File.ReadAllTextAsync(records[0], Token), StringComparison.Ordinal);
        Assert.DoesNotContain("of the second session", await File.ReadAllTextAsync(records[1], Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecordCutShortByACrashStillReads()
    {
        await RunAsync();
        _frames.PresentMany(11, 20);
        Tick();
        var record = Assert.Single(_records.List());

        // The app is gone: no end line, and half a line after the last tick.
        var lines = await ReadSharedAsync(record);
        var copy = Path.Combine(_recordFolder, "cut.jsonl");
        await File.WriteAllTextAsync(copy, lines + "{\"type\":\"fra", Token);
        var export = await _records.ExportAsync(copy, new PersonalDataRedactor([]), Token);

        var report = SessionReport.Read(await File.ReadAllLinesAsync(export, Token));
        Assert.Equal(10, report.All.Frames);
        Assert.Null(report.EndReason);
        Assert.Null(report.Measured);
    }

    [Fact]
    public async Task OnlyTheLatestRecordsAreKept()
    {
        Directory.CreateDirectory(_recordFolder);
        for (var number = 0; number < SessionRecordStore.Kept + 3; number++)
        {
            await File.WriteAllTextAsync(Path.Combine(_recordFolder, $"20250101T0000{number:00}Z-old.jsonl"), "{}", Token);
        }

        await RunAsync();

        var records = _records.List();
        Assert.Equal(SessionRecordStore.Kept, records.Count);
        Assert.EndsWith("-local-orchard.jsonl", records[0], StringComparison.Ordinal);
    }

    // The fake's present times begin at 1 s of the host's clock, whatever the session's clock says.
    [Fact]
    public async Task AFramesLineSaysWhenItsFirstTimeBegins()
    {
        await RunAsync();

        // Read right after the present: at 10.5 s, with the newest present at 1.12 s and the first at 1.02 s.
        _time.Advance(TimeSpan.FromSeconds(10));
        _frames.PresentMany(6, 20);
        Tick();

        // Read late: the smaller difference of before still holds, so the line begins at the present 1.12 s.
        _time.Advance(TimeSpan.FromSeconds(3));
        _frames.PresentMany(2, 20);
        Tick();
        End(0);

        var times = await FrameTimesAsync();
        Assert.Equal([10.4, 10.5], times);
    }

    [Fact]
    public async Task ALaterPromptReadCorrectsTheTimesAndNoLineGoesBack()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(10));
        _frames.PresentMany(3, 100);
        _time.Advance(TimeSpan.FromSeconds(5));

        // 15.5 s at a read of presents from 1.1 to 1.3 s.
        Tick();

        // The newest present is 2.3 s, read at 16 s, which puts the line's beginning, 1.3 s, at 15 s: earlier
        // than the line before says.
        _frames.PresentMany(10, 100);
        Tick();
        _frames.PresentMany(5, 100);
        Tick();
        End(0);

        var times = await FrameTimesAsync();
        Assert.Equal([15.3, 15.3, 16], times);
    }

    [Fact]
    public async Task AChangeOfPresenceStartsTheClocksDifferenceAnew()
    {
        await RunAsync();
        _frames.PresentMany(3, 20);
        Tick();

        // The host's clock stands still while the phone sleeps; the session's goes on.
        Trip(TimeSpan.FromSeconds(100), AppPresence.Background);
        _frames.PresentMany(11, 20);
        Tick();
        End(0);

        // 101 s at the read, less the ten times of 20 ms.
        Assert.Equal(100.8, (await FrameTimesAsync())[^1], 3);
    }

    [Fact]
    public async Task EachLineOfASplitBatchSaysItsOwnTime()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(20));
        _frames.PresentMany(1301, 10);
        Tick();
        End(0);

        var times = await FrameTimesAsync();
        Assert.Equal([7.5, 13.5, 19.5], times);
    }

    [Fact]
    public async Task ATimeIsNeverBelowZeroAlsoWhenTheHostsClockJumps()
    {
        await RunAsync();
        _frames.PresentMany(3, 2000);
        Tick();
        _frames.Present(500_000);
        Tick();
        End(0);

        var times = await FrameTimesAsync();
        Assert.Equal(0, times[0]);
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.True(pair.Second >= pair.First && pair.First >= 0));
    }

    [Fact]
    public async Task TheRecordSaysWhenTheProgramRanAndWhenThePictureCame()
    {
        // The launch takes 3 s from Play to the session's start and 4 s more until the program runs.
        var held = false;
        _session.DuringHold = _ =>
        {
            if (!held)
            {
                held = true;
                _time.Advance(TimeSpan.FromSeconds(3));
            }

            return Task.CompletedTask;
        };
        _session.DuringLaunch = () => _time.Advance(TimeSpan.FromSeconds(4));
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(2));
        _frames.PresentMany(3, 50);

        // Read at 6.5 s; the first present was 100 ms before the newest.
        Tick();
        _frames.PresentMany(3, 50);
        Tick();
        End(0);

        Assert.Equal(
            [
                """{"type":"started","s":4,"what":"program","sincePlayMs":7000}""",
                """{"type":"started","s":6.4,"what":"picture","sincePlayMs":9400}""",
            ],
            await LinesOfAsync("started"));
        var table = (await ReadReportAsync()).MetricsTable();
        Assert.Contains("| Play to the program running | 7.0 s |", table, StringComparison.Ordinal);
        Assert.Contains("| Play to the first picture | 9.4 s |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecondLaunchAfterARefusedStartCountsFromItsOwnPlayAndNoPictureMayCome()
    {
        _session.StartFailure = "InvalidArgument";
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        _time.Advance(TimeSpan.FromSeconds(60));
        _dispatcher.RunPending();

        _session.StartFailure = null;
        _session.DuringLaunch = () => _time.Advance(TimeSpan.FromSeconds(1));
        await _controller.LaunchAsync(id, Token);
        Tick();
        End(0);

        var records = _records.List();
        Assert.DoesNotContain("\"started\"", await File.ReadAllTextAsync(records[1], Token), StringComparison.Ordinal);
        Assert.Equal(
            ["""{"type":"started","s":1,"what":"program","sincePlayMs":1000}"""],
            (await File.ReadAllLinesAsync(records[0], Token)).Where(line => line.Contains("\"started\"", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheFirstLineSaysWhatTheShaderCacheHeld()
    {
        _session.DuringHold = _ =>
        {
            var caches = Path.Combine(_workspace.Root, "shader-caches");
            foreach (var folder in Directory.Exists(caches) ? Directory.GetDirectories(caches) : [])
            {
                Directory.CreateDirectory(Path.Combine(folder, "deeper"));
                File.WriteAllBytes(Path.Combine(folder, "one"), new byte[10]);
                File.WriteAllBytes(Path.Combine(folder, "deeper", "two"), new byte[32]);
            }

            return Task.CompletedTask;
        };
        await RunAsync();
        End(0);

        Assert.Contains("\"shaderCache\":{\"files\":2,\"bytes\":42}", await ReadExportAsync(), StringComparison.Ordinal);
        Assert.Contains(
            "| Shader cache before the session | warm: 2 files, 42 bytes |", (await ReadReportAsync()).MetricsTable(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLineBeforeTheEndSaysWhatReachedTheGame()
    {
        // What went to the game before the session is not the session's.
        _router.IsActive = true;
        _router.Key(4, true);
        _router.Key(4, false);
        _session.DuringLaunch = () => _time.Advance(TimeSpan.FromSeconds(30));
        await RunAsync();

        // The on-screen gamepad counts from the program's start, and not while the app is away.
        _time.Advance(TimeSpan.FromSeconds(60));
        Trip(TimeSpan.FromSeconds(500), AppPresence.Background);
        _time.Advance(TimeSpan.FromSeconds(30));
        var pad = new object();
        _router.Connected(pad, "DualSense");
        _time.Advance(TimeSpan.FromSeconds(45));
        _router.Update(pad, new PadState(PadButtons.A));
        _router.Key(5, true);
        _router.MouseMove(3, 0);
        _router.MouseButton(MouseButton.Left, true);
        _router.MouseWheel(0, 1);
        End(0);

        var lines = (await ReadExportAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("{\"type\":\"end\"", lines[^1], StringComparison.Ordinal);
        Assert.Equal(
            """
            {"type":"input","controller":"DualSense","events":{"gamepad":1,"key":1,"mouseMove":1,"mousePosition":0,"mouseButton":1,"mouseWheel":1,"touch":0},"onScreenSeconds":90}
            """,
            lines[^2].TrimEnd());
        var table = (await ReadReportAsync()).MetricsTable();
        Assert.Contains("| Controller | DualSense |", table, StringComparison.Ordinal);
        Assert.Contains("| On-screen gamepad | 1.5 minutes |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionWithoutAControllerNamesNone()
    {
        await RunAsync();
        End(0);

        Assert.DoesNotContain("\"controller\"", Assert.Single(await LinesOfAsync("input")), StringComparison.Ordinal);
        Assert.Contains("| Controller | none used |", (await ReadReportAsync()).MetricsTable(), StringComparison.Ordinal);
    }

    private async Task<string[]> LinesOfAsync(string type) =>
        [.. (await ReadExportAsync()).ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.StartsWith($"{{\"type\":\"{type}\"", StringComparison.Ordinal))];

    private async Task<double[]> FrameTimesAsync() =>
        [.. (await LinesOfAsync("frames")).Select(line => System.Text.Json.Nodes.JsonNode.Parse(line)!["s"]!.GetValue<double>())];

    private static MemoryBudget Budget(ulong footprintMiB) => new(
        limitBytes: 6144 * FakeRuntimeHost.BytesPerMegabyte,
        availableBytes: (6144 - footprintMiB) * FakeRuntimeHost.BytesPerMegabyte,
        footprintBytes: footprintMiB * FakeRuntimeHost.BytesPerMegabyte,
        gameModeLevelReached: false);

    private static async Task<string> ReadSharedAsync(string path)
    {
        // The recorder still holds the file open for writing.
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(Token);
    }

    // A line that the host took from descriptor 2.
    private static HostLogEntry Captured(string text) =>
        new(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + text, HostLineSource.Runtime);

    // S8.4.6: the host gets the preset's caps before the session starts, and again when the screen's rate
    // is known.
    [Fact]
    public async Task TheHeatCapsOfThePresetAreSetBeforeTheSessionAndWhenTheScreenIsKnown()
    {
        _session.RefreshRate = 0;
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Performance } };
        var atStart = new List<HeatCaps>();
        _controller.PropertyChanged += (_, _) =>
        {
            if (_controller.Phase == GameLaunchPhase.Launching && atStart.Count == 0)
            {
                atStart.AddRange(_frames.HeatCaps);
                _session.RefreshRate = 120;
            }
        };

        await RunAsync();
        Tick();
        Tick();

        Assert.Equal([new HeatCaps(0, 80, 60, 40)], atStart);
        Assert.Equal(new HeatCaps(0, 80, 60, 40), _frames.HeatCaps[^1]);
    }

    [Fact]
    public async Task CustomsPointsMakeTheCaps()
    {
        _session.RefreshRate = 120;
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Custom } };
        _settings.Saved = AppSettings.Default with { CustomHeatPoints = new HeatPoints(60, 24) };

        // With a limit of its own the title learns nothing, so the preset's caps are the session's.
        await RunAsync(new GraphicsSettings { FrameRateCap = 30 });

        Assert.Equal([new HeatCaps(60, 30, 24, 24)], _frames.HeatCaps);
    }

    // S8.4.6: a title's own preset, the player's choice, goes before the app's; without one the app's
    // applies, and Custom takes the app's two points.
    [Theory]
    [InlineData(HeatPreset.Saving, 60, 40, 30, 24)]
    [InlineData(HeatPreset.Custom, 60, 30, 24, 24)]
    [InlineData(null, 0, 80, 60, 40)]
    public async Task ATitlesOwnPresetGoesBeforeTheApps(
        HeatPreset? own, int nominal, int fair, int serious, int critical)
    {
        _session.RefreshRate = 120;
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Performance } };
        _settings.Saved = AppSettings.Default with { CustomHeatPoints = new HeatPoints(60, 24) };

        await RunAsync(new GraphicsSettings { FrameRateCap = 30, HeatPreset = own });

        Assert.Equal([new HeatCaps(nominal, fair, serious, critical)], _frames.HeatCaps);
    }

    [Fact]
    public async Task AMeasurementRunsUnderBalancedWhateverTheTitleChose()
    {
        _session.RefreshRate = 120;
        await RunAsync(new GraphicsSettings { FrameRateCap = 30, HeatPreset = HeatPreset.Saving });

        _monitor.StartMeasurement();
        _monitor.StopMeasurement();
        End(0);

        var saving = new HeatCaps(60, 40, 30, 24);
        Assert.Equal([saving, new HeatCaps(80, 60, 40, 30), saving], _frames.HeatCaps);
        Assert.Contains("\"heatPreset\":\"saving\"", await ReadExportAsync());
    }

    // A gate measurement runs under Balanced, whatever the preset is, however it ends.
    [Theory]
    [InlineData("stop")]
    [InlineData("time")]
    [InlineData("end")]
    public async Task AMeasurementRunsUnderBalancedAndThePresetReturns(string ending)
    {
        _session.RefreshRate = 120;
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Saving } };
        var saving = new HeatCaps(60, 40, 30, 24);
        var balanced = new HeatCaps(80, 60, 40, 30);
        await RunAsync(new GraphicsSettings { FrameRateCap = 30 });
        Assert.Equal([saving], _frames.HeatCaps);

        _monitor.StartMeasurement();
        Assert.Equal([saving, balanced], _frames.HeatCaps);
        Tick();
        Tick();
        switch (ending)
        {
            case "stop":
                _monitor.StopMeasurement();
                break;
            case "time":
                _time.Advance(SessionMonitor.MeasurementSpan);
                Tick();
                break;
            default:
                End(0);
                break;
        }

        Assert.False(_monitor.IsMeasuring);
        Assert.Equal([saving, balanced, saving], _frames.HeatCaps);
    }

    // The screen is asked for 80 Hz while the cap is 80, in a session of the active app only.
    [Fact]
    public async Task TheScreenIsAskedFor80HertzWhileTheCapIs80()
    {
        await RunAsync();
        Assert.False(_monitor.Asks80Hertz);
        _frames.Limit = new FrameLimit(80, 80);
        Tick();
        Tick();
        Assert.True(_monitor.Asks80Hertz);

        _monitor.NotePresence(AppPresence.Inactive);
        Assert.False(_monitor.Asks80Hertz);
        _monitor.NotePresence(AppPresence.Active);
        Assert.True(_monitor.Asks80Hertz);

        _frames.Limit = new FrameLimit(60, 60);
        Tick();
        Tick();
        Assert.False(_monitor.Asks80Hertz);

        _frames.Limit = new FrameLimit(80, 80);
        Tick();
        Tick();
        End(0);
        Assert.False(_monitor.Asks80Hertz);
    }

    // A game that holds 30 by itself: found, kept for the next start, raised to in the caps and told in
    // the record.
    [Fact]
    public async Task TheGamesOwnRateIsFoundKeptAndToldInTheRecord()
    {
        _session.RefreshRate = 120;
        var id = await RunAsync();
        Present(30, 33);

        Assert.Equal(30, await _ownRates.LoadAsync(id, Token));

        // Below 60, so no cap below 60 applies until the session has had its trial.
        Assert.Equal(new HeatCaps(80, 60, 60, 30), _frames.HeatCaps[^1]);
        End(0);

        var table = (await ReadReportAsync()).MetricsTable();
        Assert.Contains("| Game's own rate | 30 fps, found at 0:00:31 |", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARememberedRateHoldsTheCapsFromTheStart()
    {
        _session.RefreshRate = 120;
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _ownRates.SaveAsync(id, 60, Token);
        var controller = ControllerWithOwnRates();
        using var monitor = MonitorOf(controller);

        await controller.LaunchAsync(id, Token);

        Assert.Equal([new HeatCaps(80, 60, 60, 60)], _frames.HeatCaps);
        monitor.Dispose();
        Assert.Contains("| Game's own rate | 60 fps, remembered |", (await ReadReportAsync()).MetricsTable(), StringComparison.Ordinal);
    }

    // The trial: the game has presented for 30 s, the phone is serious, and the caps are lifted.
    [Fact]
    public async Task TheCapsAreLiftedForATrialBeforeACapBelow60()
    {
        _session.RefreshRate = 120;
        _host.Thermal = ThermalState.Serious;
        await RunAsync();
        Assert.Equal([new HeatCaps(80, 60, 60, 30)], _frames.HeatCaps);

        Present(90, 32);
        Assert.Equal(new HeatCaps(0, 0, 0, 30), _frames.HeatCaps[^1]);

        Present(90, 33);
        Assert.Equal(new HeatCaps(80, 60, 40, 30), _frames.HeatCaps[^1]);
    }

    // An older host has no such call. The session runs, and the log says so once.
    [Fact]
    public async Task AHostWithoutHeatCapsIsAskedOnceInASession()
    {
        _frames.HeatFailure = "Unsupported";

        await RunAsync();
        Tick();
        Tick();
        _monitor.StartMeasurement();

        Assert.Single(_workspace.Log.Lines, line => line.Message.Contains("heat caps", StringComparison.Ordinal));
    }

    // The limit says whether it is the heat cap, and whether that of a hot phone: by the state, or because
    // the host still holds the cap of a hotter one.
    [Theory]
    [InlineData(ThermalState.Nominal, 80, false)]
    [InlineData(ThermalState.Fair, 60, false)]
    [InlineData(ThermalState.Serious, 40, true)]
    [InlineData(ThermalState.Fair, 40, true)]
    [InlineData(ThermalState.Critical, 30, true)]
    public async Task TheLimitSaysWhetherTheCapIsThatOfAHotPhone(ThermalState state, int cap, bool hot)
    {
        _session.RefreshRate = 120;
        _host.Thermal = state;
        await RunAsync();
        _frames.Limit = new FrameLimit(cap, cap);

        Tick();
        Tick();

        Assert.True(_monitor.Limit.IsHeatCap);
        Assert.Equal(hot, _monitor.Limit.IsHot);
    }

    [Fact]
    public async Task TheTimePlayedLeavesOutTheTripsOutOfTheApp()
    {
        // The time before the program runs is no time of play.
        _session.DuringLaunch = () => _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(_monitor.PlayedFor);
        await RunAsync();
        _time.Advance(TimeSpan.FromMinutes(10));
        Trip(TimeSpan.FromMinutes(30), AppPresence.Background);
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Null(_monitor.PlayedFor);

        End(0);

        Assert.Equal(TimeSpan.FromMinutes(15), _monitor.PlayedFor);
    }

    [Fact]
    public async Task AnEndWhileTheAppIsAwayDoesNotCountThatAbsence()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromMinutes(10));
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(AppPresence.Background);
        _time.Advance(TimeSpan.FromMinutes(30));

        End(0);

        Assert.Equal(TimeSpan.FromMinutes(10), _monitor.PlayedFor);
    }

    // Frames at a rate for so many seconds, half a second per tick.
    private void Present(double rate, int seconds)
    {
        for (var tick = 0; tick < seconds * 2; tick++)
        {
            _frames.PresentMany((int)(rate / 2), 1000 / rate);
            Tick();
        }
    }

    private async Task<string> ReadExportAsync()
    {
        var export = await _records.ExportAsync(Assert.Single(_records.List()), new PersonalDataRedactor([]), Token);
        return await File.ReadAllTextAsync(export, Token);
    }

    private async Task<SessionReport> ReadReportAsync() =>
        SessionReport.Read((await ReadExportAsync()).Split('\n'));

    private async Task<TitleId> RunAsync(GraphicsSettings? graphics = null)
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Graphics = graphics }, Token);
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.True(_monitor.IsRunning);
        return id;
    }

    private void Tick()
    {
        _time.Advance(SessionMonitor.TickPeriod);
        _monitor.Tick();
    }

    // The scene reports that it is inactive on the way to the background too.
    private void Trip(TimeSpan time, AppPresence farthest)
    {
        _monitor.NotePresence(AppPresence.Inactive);
        _monitor.NotePresence(farthest);
        _time.Advance(time);
        _monitor.NotePresence(AppPresence.Active);
    }

    private void End(long exitCode)
    {
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, exitCode, 7, 0));
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.False(_monitor.IsRunning);

        // The session's stop reports its end, after its last lines.
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
    }
}
