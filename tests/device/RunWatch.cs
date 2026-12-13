// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest;

// The watch over a run of the device test flavor (S5.0.1): it scans the process's memory for a
// mapping that is writable and executable (C-0012 section 3) every 10 seconds while a session runs,
// at every state of the JIT pool and at every change of the app's life cycle, keeps what the scans
// found for the diagnostics export, counts the frames that the program reports, keeps a memory
// sample about every 10 seconds, and says all of it in one line for the screen.
//
// Pure C#, so that Paneport.Core.Tests compiles it. Every member runs on the UI thread. A scan
// blocks for the walk and runs on the thread pool, one at a time: a request that comes while a
// scan runs waits in a queue and is never lost, and the results come back through the dispatcher
// in the order of the requests. The one-second timer only posts Tick, which counts the seconds
// from the time provider, so that a test moves the clock and calls Tick.
internal sealed class RunWatch : IDisposable
{
    // The time between two scans of the timer, and between two kept memory samples.
    public static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(10);

    // The entries that each list keeps. A scan entry with a finding or a failure is never dropped
    // for another one, so a long run cannot lose what it found.
    public const int MaxScans = 2000;
    public const int MaxMoments = 500;
    public const int MaxMemorySamples = 2000;

    private const string LogSource = nameof(RunWatch);
    private const string TimerReason = "timer";
    private const string RunBeganReason = "run began";
    private const string HeartbeatStart = "info: heartbeat after ";
    private const string FramesStart = "info: frames = ";
    private const string TriangleFramesStart = "d3d11_triangle: frames = ";

    private static readonly TimeSpan s_tickInterval = TimeSpan.FromSeconds(1);

    private readonly IRegionScanner _scanner;
    private readonly JitFlow _jit;
    private readonly DetachClock _detach;
    private readonly IRuntimeHost _host;
    private readonly MemoryMonitor _memory;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILog _log;
    private readonly List<ScanEntry> _scans = [];
    private readonly List<MomentEntry> _moments = [];
    private readonly List<MemorySample> _samples = [];
    private readonly HashSet<(ulong Address, ulong Size)> _foundRanges = [];
    private readonly Lock _lock = new();
    private readonly Queue<string> _requests = new();
    private Task _pump = Task.CompletedTask;
    private bool _pumping;
    private bool _timerQueued;
    private bool _disposed;
    private ITimer? _ticker;
    private long _lastTimerScan;
    private JitTimelineEntry? _lastTimelineEntry;
    private ulong? _frames;
    private int _scanCount;
    private ulong _mostInOneScan;
    private RegionRange? _firstFinding;
    private string _statusText;
    private int _raisedScanCount;
    private int _raisedMoments;

    // Creates the watch and follows the host, the JIT flow and the memory monitor.
    public RunWatch(
        IRegionScanner scanner,
        JitFlow jit,
        DetachClock detach,
        IRuntimeHost host,
        MemoryMonitor memory,
        TimeProvider time,
        IUiDispatcher dispatcher,
        ILog log)
    {
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(jit);
        ArgumentNullException.ThrowIfNull(detach);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(log);
        _scanner = scanner;
        _jit = jit;
        _detach = detach;
        _host = host;
        _memory = memory;
        _time = time;
        _dispatcher = dispatcher;
        _log = log;
        _lastTimelineEntry = jit.Timeline is { Count: > 0 } timeline ? timeline[^1] : null;
        _statusText = BuildStatus();
        _host.EventReceived += OnHostEvent;
        _host.LinesReceived += OnLines;
        _jit.Changed += OnJitChanged;
        _memory.Sampled += OnSampled;
    }

    // Raised after the status line, the scans or the moments changed.
    public event EventHandler? Changed;

    // True from the start of a run to its end.
    public bool IsRunning { get; private set; }

    // The status line: the time since the detach, the frames and the last scan.
    public string StatusText => _statusText;

    // The scans, oldest first, the ones that failed among them.
    public IReadOnlyList<ScanEntry> Scans => [.. _scans];

    // How many scans were delivered, including the ones that failed and the ones that were dropped from the list.
    public int ScanCount => _scanCount;

    // The changes of the app's life cycle, oldest first.
    public IReadOnlyList<MomentEntry> Moments => [.. _moments];

    // About one memory sample for each 10 seconds, oldest first, from the memory monitor.
    public IReadOnlyList<MemorySample> MemorySamples => [.. _samples];

    // The frames that the last heartbeat or summary line of the program reported, or null.
    public ulong? Frames => _frames;

    // How many findings the scans made so far; the same mapping seen again is not counted again.
    public ulong FindingsSoFar => Math.Max((ulong)_foundRanges.Count, _mostInOneScan);

    // Starts a run: the timer starts, and a first scan shows the state at the start. Does nothing
    // while a run is on. The host's events do this as well, so a caller needs it only for a session
    // that it starts before the program does.
    public void BeginRun()
    {
        if (IsRunning || _disposed)
        {
            return;
        }

        IsRunning = true;
        _lastTimerScan = _time.GetTimestamp();
        _ticker = _time.CreateTimer(_ => _dispatcher.Post(Tick), null, s_tickInterval, s_tickInterval);
        _log.Write(LogLevel.Information, LogSource, "The run watch began.");
        Request(RunBeganReason);
        Refresh();
    }

    // Ends the run: the timer stops. A scan that runs still delivers its result.
    public void EndRun()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        _ticker?.Dispose();
        _ticker = null;
        _log.Write(LogLevel.Information, LogSource, "The run watch ended.");
        Refresh();
    }

    // Says that the app's life cycle changed, such as "entered the background": it makes a moment
    // and a scan, whether a run is on or not.
    public void NoteLifecycle(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var now = _time.GetUtcNow();
        Add(_moments, new MomentEntry(now, SinceDetach(now), text), MaxMoments);
        _log.Write(LogLevel.Information, LogSource, $"Life cycle: {text}.");
        Request(text);
        Refresh();
    }

    // The once-a-second step: it asks for the scan of the timer when 10 seconds passed since the
    // last one, and makes the status line again, because the time since the detach moved.
    public void Tick()
    {
        if (IsRunning && _time.GetElapsedTime(_lastTimerScan) >= ScanInterval)
        {
            _lastTimerScan = _time.GetTimestamp();
            Request(TimerReason);
        }

        Refresh();
    }

    // Completes when the scans that were asked for have finished; their results may still wait for the dispatcher.
    public Task WhenIdle()
    {
        lock (_lock)
        {
            return _pump;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        IsRunning = false;
        _host.EventReceived -= OnHostEvent;
        _host.LinesReceived -= OnLines;
        _jit.Changed -= OnJitChanged;
        _memory.Sampled -= OnSampled;
        _ticker?.Dispose();
        _ticker = null;
    }

    // Queues a scan. A timer scan that is queued already is not queued twice; every other request is kept.
    private void Request(string reason)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (reason == TimerReason)
            {
                if (_timerQueued)
                {
                    return;
                }

                _timerQueued = true;
            }

            _requests.Enqueue(reason);
            if (_pumping)
            {
                return;
            }

            _pumping = true;
            _pump = Task.Run(Pump);
        }
    }

    // Runs on the thread pool: scans for each request in turn and posts each result.
    private void Pump()
    {
        while (true)
        {
            string reason;
            lock (_lock)
            {
                if (!_requests.TryDequeue(out var next))
                {
                    _pumping = false;
                    return;
                }

                reason = next;
                if (reason == TimerReason)
                {
                    _timerQueued = false;
                }
            }

            RegionScan? scan = null;
            string? failure = null;
            try
            {
                scan = _scanner.Scan();
            }
            catch (Exception exception)
            {
                failure = exception is NativeHostException { Status: { } status } ? status : exception.GetType().Name;
            }

            var time = _time.GetUtcNow();
            _dispatcher.Post(() => Deliver(time, reason, scan, failure));
        }
    }

    private void Deliver(DateTimeOffset time, string reason, RegionScan? scan, string? failure)
    {
        if (_disposed)
        {
            return;
        }

        _scanCount++;
        var entry = new ScanEntry(time, SinceDetach(time), reason, scan, failure);
        AddScan(entry);
        if (scan is { Findings: > 0 } found)
        {
            _mostInOneScan = Math.Max(_mostInOneScan, found.Findings);
            foreach (var range in found.Ranges)
            {
                _foundRanges.Add((range.Address, range.Size));
                _firstFinding ??= range;
            }
        }

        var number = _scanCount;
        if (scan is null)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Scan {number} ({reason}) failed: {failure}.");
        }
        else if (scan.Findings > 0)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                string.Create(CultureInfo.InvariantCulture, $"Scan {number} ({reason}): {scan.Findings} W+X mapping(s) of {scan.Regions} regions{FirstText(scan)}."));
        }
        else
        {
            _log.Write(
                LogLevel.Information,
                LogSource,
                string.Create(CultureInfo.InvariantCulture, $"Scan {number} ({reason}): no W+X mapping in {scan.Regions} regions."));
        }

        Refresh();
    }

    private void AddScan(ScanEntry entry)
    {
        _scans.Add(entry);
        if (_scans.Count <= MaxScans)
        {
            return;
        }

        // The oldest entry that is neither a finding nor a failure goes; the last one just came.
        var index = _scans.FindIndex(0, _scans.Count - 1, old => old is { Failure: null, Scan.Findings: 0 });
        if (index >= 0)
        {
            _scans.RemoveAt(index);
        }
    }

    private static void Add<T>(List<T> list, T entry, int limit)
    {
        list.Add(entry);
        if (list.Count > limit)
        {
            list.RemoveAt(0);
        }
    }

    private TimeSpan? SinceDetach(DateTimeOffset time) => _detach.DetachedAt is { } at ? time - at : null;

    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        if (hostEvent.Kind == SessionEvents.ProcessStarted)
        {
            BeginRun();
        }
        else if (hostEvent.Kind == SessionEvents.SessionEnded)
        {
            EndRun();
        }
    }

    // Each state that the JIT flow's timeline gained since the last look makes a scan.
    private void OnJitChanged(object? sender, EventArgs e)
    {
        var timeline = _jit.Timeline;
        var seen = _lastTimelineEntry is { } last ? FindLast(timeline, last) : -1;
        for (var index = seen + 1; index < timeline.Count; index++)
        {
            Request($"JIT state {timeline[index].State}");
        }

        if (timeline.Count > 0)
        {
            _lastTimelineEntry = timeline[^1];
        }

        Refresh();
    }

    private static int FindLast(IReadOnlyList<JitTimelineEntry> timeline, JitTimelineEntry entry)
    {
        for (var index = timeline.Count - 1; index >= 0; index--)
        {
            if (timeline[index] == entry)
            {
                return index;
            }
        }

        return -1;
    }

    // Keeps one sample for each 10 seconds of the memory monitor's own time.
    private void OnSampled(object? sender, EventArgs e)
    {
        if (_memory.Latest is not { } sample)
        {
            return;
        }

        if (_samples.Count == 0 || sample.Elapsed - _samples[^1].Elapsed >= ScanInterval || sample.Elapsed < _samples[^1].Elapsed)
        {
            Add(_samples, sample, MaxMemorySamples);
        }
    }

    private void OnLines(object? sender, IReadOnlyList<HostLogEntry> entries)
    {
        var changed = false;
        foreach (var entry in entries)
        {
            if (entry is { Source: HostLineSource.GuestOutput, IsContinuation: false, DroppedLines: 0 } && TryFrames(entry.Text, out var frames))
            {
                _frames = frames;
                changed = true;
            }
        }

        if (changed)
        {
            Refresh();
        }
    }

    // Reads the frame count of d3d11_triangle's heartbeat ("info: heartbeat after 10 seconds, 600
    // frames") and of its closing line ("info: frames = 7200").
    private static bool TryFrames(string text, out ulong frames)
    {
        frames = 0;
        if (text.StartsWith(HeartbeatStart, StringComparison.Ordinal))
        {
            var comma = text.IndexOf(", ", HeartbeatStart.Length, StringComparison.Ordinal);
            if (comma < 0)
            {
                return false;
            }

            var rest = text.AsSpan(comma + 2);
            var space = rest.IndexOf(' ');
            return space > 0 && rest[(space + 1)..].SequenceEqual("frames") && ulong.TryParse(rest[..space], NumberStyles.None, CultureInfo.InvariantCulture, out frames);
        }

        foreach (var start in (ReadOnlySpan<string>)[FramesStart, TriangleFramesStart])
        {
            if (text.StartsWith(start, StringComparison.Ordinal))
            {
                return ulong.TryParse(text.AsSpan(start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out frames);
            }
        }

        return false;
    }

    private void Refresh()
    {
        var text = BuildStatus();
        var changed = text != _statusText;
        _statusText = text;

        // Scans and moments change the lists, which the export reads, so any refresh may be news.
        if (changed || _scanCount != _raisedScanCount || _moments.Count != _raisedMoments)
        {
            _raisedScanCount = _scanCount;
            _raisedMoments = _moments.Count;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private string BuildStatus()
    {
        var parts = new List<string>(3)
        {
            _detach.SinceDetach is { } since
                ? $"Detached {DetachClock.Text(since)} ago"
                : "Not detached yet",
        };
        if (_frames is { } frames)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{frames} frames"));
        }

        parts.Add(ScanText());
        return string.Join(" | ", parts);
    }

    private string ScanText()
    {
        if (_scans.Count == 0)
        {
            return "no scan yet";
        }

        var number = _scanCount;
        var last = _scans[^1];
        var sticky = FindingsSoFar;
        var soFar = string.Create(
            CultureInfo.InvariantCulture,
            $"{sticky} {(sticky == 1 ? "finding" : "findings")} so far");
        if (last.Scan is null)
        {
            var failed = $"scan {number} failed ({last.Failure})";
            return sticky == 0 ? failed : $"{failed}, {soFar}{StickyFirst()}";
        }

        if (last.Scan.Findings == 0)
        {
            return sticky == 0
                ? $"scan {number}: no W+X mapping"
                : $"scan {number}: no W+X mapping now, {soFar}{StickyFirst()}";
        }

        var count = last.Scan.Findings;
        var mapping = count == 1 ? "MAPPING" : "MAPPINGS";
        return string.Create(CultureInfo.InvariantCulture, $"scan {number}: {count} W+X {mapping}{FirstText(last.Scan)}, {soFar}");
    }

    // " (first 0x... 16 KiB)" of the first range that a scan kept, or nothing.
    private static string FirstText(RegionScan scan) => scan.Ranges.Count > 0 ? $" (first {RangeText(scan.Ranges[0])})" : string.Empty;

    // The first finding of the run, which stays in the line after the scans are clean again.
    private string StickyFirst() => _firstFinding is { } first ? $" (first {RangeText(first)})" : string.Empty;

    private static string RangeText(RegionRange range) => string.Create(CultureInfo.InvariantCulture, $"0x{range.Address:x} {SizeText(range.Size)}");

    private static string SizeText(ulong size) => size switch
    {
        > 0 when size % (1024 * 1024) == 0 => string.Create(CultureInfo.InvariantCulture, $"{size / (1024 * 1024)} MiB"),
        > 0 when size % 1024 == 0 => string.Create(CultureInfo.InvariantCulture, $"{size / 1024} KiB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{size} bytes"),
    };
}
