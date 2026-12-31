// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Reads the export of a game session and works out what an evidence record and a test report take
// from it (docs/design/session-flow.md sections 8 and 9). Shared by tools/SessionMetrics.cs and the
// unit tests.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed record ThermalChange(double Seconds, string State);

internal sealed record DeviceLine(double Seconds, string Text);

// The frame rates of docs/design/session-flow.md section 7, as the app's GameFrameRates works them
// out. A tool includes files of this folder only, so the rule is written here too; a unit test holds
// the two together.
internal sealed record FrameRates(int Frames, double Median, double? LowOnePercent, double? SlowestOnePercent)
{
    public static FrameRates Of(IReadOnlyCollection<double> frameTimesSeconds)
    {
        var count = frameTimesSeconds.Count;
        if (count == 0)
        {
            return new FrameRates(0, 0, null, null);
        }

        var sorted = frameTimesSeconds.Order().ToArray();
        var median = (sorted[(count - 1) / 2] + sorted[count / 2]) / 2;
        var position = (int)(((99L * count) + 99) / 100);
        var slowest = (count + 99) / 100;
        return new FrameRates(count, 1 / median, 1 / sorted[position - 1], slowest / sorted.TakeLast(slowest).Sum());
    }
}

internal sealed class SessionReport
{
    // The prefixes of the Direct3D translation layer's log lines, and what in such a line names the
    // device that the game created (docs/design/session-flow.md section 9). On a phone the lines come
    // from the runtime, with the prefix that the host puts before what it takes from descriptor 2.
    private const string CapturedPrefix = "stderr: ";
    private static readonly string[] s_translatorPrefixes = ["info:  ", "warn:  ", "err:   "];
    private static readonly string[] s_deviceWords = ["D3D11", "D3D10", "D3D_FEATURE_LEVEL", "DXGI"];
    private static readonly string[] s_thermalOrder = ["nominal", "fair", "serious", "critical"];

    private const int ShownDeviceLines = 20;
    private const int ShownLogLines = 20;
    private const int ShownThreads = 10;
    private const string NotRecorded = "not recorded";

    // The groups of a `cpu` line's times. The busiest guest thread is also in one of the two guest groups.
    private static readonly (string Member, string Name)[] s_threadGroups =
    [
        ("server", "Wineserver"),
        ("encode", "DXMT encode thread"),
        ("finish", "DXMT finish thread"),
        ("guestHighest", "Other guest threads of the highest class"),
        ("guest", "All other guest threads"),
        ("main", "Main thread"),
        ("host", "The host's other threads"),
        ("other", "The rest"),
    ];

    private readonly Dictionary<string, JsonNode?> _header;
    private readonly SessionTimeline _timeline = new();
    private readonly List<double> _all = [];
    private readonly List<double> _measured = [];
    private bool _measuring;
    private double _measurementStarted;
    private bool _notesPresence;
    private bool _away;
    private bool _inBackground;
    private double _leftAt;
    private double _awaySeconds;
    private int _trips;
    private int _backgroundTrips;

    // What a build writes beside the lines of docs/design/session-flow.md section 8 that older ones had.
    private long? _programMs;
    private long? _pictureMs;
    private JsonObject? _input;
    private JsonObject? _export;
    private JsonObject? _crash;
    private JsonObject? _managed;
    private JsonObject? _jit;
    private JsonObject? _cause;
    private string? _quit;
    private double? _noPictureAt;
    private JsonObject? _ownRate;

    // The reading with the highest footprint of those that say what Metal had allocated.
    private (long GraphicsMiB, long FootprintMiB, double Seconds)? _graphics;
    private readonly List<JsonObject> _cpu = [];
    private readonly List<JsonObject> _measuredCpu = [];
    private readonly List<JsonObject> _earlier = [];
    private readonly Queue<string> _appLog = new();
    private readonly List<string> _unreadLogs = [];
    private int _appLines;
    private long _appLeftOut;

    // The level of the last log line, or null before the first.
    private string? _logLevel;
    private long _appWithheld;

    private SessionReport(JsonObject header) =>
        _header = header.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    // False for an export that was made before any session: it holds only what the app knew.
    public bool HasSession { get; private init; } = true;

    public List<ThermalChange> Thermal { get; } = [];

    public List<DeviceLine> DeviceLines { get; } = [];

    public SessionTimeline Timeline => _timeline;

    public int ErrorCount { get; private set; }

    public int WarningCount { get; private set; }

    public int LogLines { get; private set; }

    public long? PeakMemoryMiB { get; private set; }

    public bool? GameMode { get; private set; }

    // The length of the last measurement that began, in seconds and without the time away from the app,
    // or null without one.
    public double? MeasurementSeconds { get; private set; }

    // How often the app left the front during the last measurement.
    public int MeasurementInterruptions { get; private set; }

    // How often the app left the front, or null for a record of a version that did not note it.
    public int? Trips => _notesPresence ? _trips : null;

    public string? EndReason { get; private set; }

    public long? ExitCode { get; private set; }

    public double Seconds { get; private set; }

    public FrameRates All => FrameRates.Of(_all);

    // The rates of the last measurement, or null when there was none.
    public FrameRates? Measured => MeasurementSeconds is null ? null : FrameRates.Of(_measured);

    public string? HighestThermal => Thermal.Count == 0
        ? null
        : Thermal.MaxBy(change => Array.IndexOf(s_thermalOrder, change.State))!.State;

    public static SessionReport Read(IEnumerable<string> lines)
    {
        SessionReport? report = null;
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (line.Length == 0)
            {
                continue;
            }

            JsonObject entry;
            try
            {
                entry = JsonNode.Parse(line) as JsonObject ?? throw new InvalidDataException($"Line {number} is not an object.");
            }
            catch (JsonException)
            {
                throw new InvalidDataException($"Line {number} is not JSON.");
            }

            var type = Text(entry, "type");
            if (report is null)
            {
                if (type == "export" && Flag(entry, "session") == false)
                {
                    report = new SessionReport(new JsonObject()) { HasSession = false };
                }
                else
                {
                    if (type != "session" || Number(entry, "format") != 1)
                    {
                        throw new InvalidDataException("The file is not a session export of format 1.");
                    }

                    report = new SessionReport(entry);
                    report.GameMode = Flag(entry, "gameMode");
                    continue;
                }
            }

            if (Number(entry, "s") is { } seconds)
            {
                report.Seconds = Math.Max(report.Seconds, seconds);
                report._timeline.Time(seconds);
            }

            switch (type)
            {
                case "frames" when entry["ms"] is JsonArray times:
                    report._timeline.Frames(Number(entry, "s"));
                    foreach (var node in times)
                    {
                        if (SessionTimeline.Milliseconds(node) is { } time && time > 0)
                        {
                            var frame = time / 1000;
                            report._all.Add(frame);
                            var measured = report._measuring && !report._away;
                            if (measured)
                            {
                                report._measured.Add(frame);
                            }

                            report._timeline.Frame(time, measured);
                        }
                    }

                    break;
                case "measurement":
                    report._measuring = Text(entry, "state") == "start";
                    if (report._measuring)
                    {
                        report._measured.Clear();
                        report._measuredCpu.Clear();
                        report._measurementStarted = Number(entry, "s") ?? 0;
                        report.MeasurementSeconds = 0;
                        report.MeasurementInterruptions = 0;
                        report._timeline.StartMeasurement();
                    }
                    else
                    {
                        report.MeasurementSeconds = report.MeasuredUntil(Number(entry, "s") ?? 0);
                    }

                    break;
                case "app":
                    report.AddPresence(entry);
                    report._timeline.App(Number(entry, "s"), Text(entry, "state"));
                    break;
                case "memory":
                    report.AddMemory(entry);
                    if (Number(entry, "s") is { } read)
                    {
                        report._timeline.Memory(read, Text(entry, "thermal"), Text(entry, "pressure"));
                    }

                    break;
                case "log":
                    report.AddLog(entry);
                    break;
                case "logRepeat":
                    report.AddRepeats(entry);
                    break;
                // The monitor writes the interval that ends where a measurement begins before the measurement's
                // line, and the one that ends where it ends before that line, so these lie inside it.
                case "cpu":
                    report._cpu.Add(entry);
                    if (report._measuring)
                    {
                        report._measuredCpu.Add(entry);
                    }

                    break;
                case "cause":
                    report._cause = entry;
                    break;
                case "ownRate":
                    report._ownRate = entry;
                    break;
                case "picture" when Text(entry, "state") == "none":
                    report._noPictureAt = Number(entry, "s");
                    break;
                case "end":
                    report._quit = Text(entry, "quit");
                    report.EndReason = Text(entry, "reason");
                    report.ExitCode = Number(entry, "exitCode") is { } code ? (long)code : null;
                    break;
                case "started" when Number(entry, "sincePlayMs") is { } since:
                    if (Text(entry, "what") == "program")
                    {
                        report._programMs = (long)since;
                    }
                    else if (Text(entry, "what") == "picture")
                    {
                        report._pictureMs = (long)since;
                    }

                    break;
                case "input":
                    report._input = entry;
                    break;
                case "export":
                    report._export = entry;
                    break;
                case "earlierSession":
                    report._earlier.Add(entry);
                    break;
                case "crash":
                    report._crash = entry;
                    break;
                case "managedException":
                    report._managed = entry;
                    break;
                case "jit":
                    report._jit = entry;
                    break;
                case "appLog":
                    report.AddAppLog(entry);
                    break;
                case "appLogEnd":
                    report._appLeftOut += (long)(Number(entry, "leftOut") ?? 0);
                    report._appWithheld += (long)(Number(entry, "withheld") ?? 0);
                    break;
                default:
                    break;
            }
        }

        if (report is null)
        {
            throw new InvalidDataException("The file is empty.");
        }

        // A record that a crash cut short ends inside its measurement.
        if (report._measuring)
        {
            report.MeasurementSeconds = report.MeasuredUntil(report.Seconds);
        }

        return report;
    }

    public string MetricsTable()
    {
        var rates = Measured ?? All;
        var table = new StringBuilder("| Metric | Value |\n|---|---|\n");
        row("Frame times counted", MeasurementSeconds is { } length
            ? Invariant($"the measurement of {Clock(length)}{Interruptions()}")
            : "the whole session: no measurement was made");
        row("Frames", Invariant($"{rates.Frames}"));
        row("Median frame rate", Rate(rates.Frames == 0 ? null : rates.Median));
        row("1% low (99th percentile of frame times)", Rate(rates.LowOnePercent));
        row("Mean of the slowest 1%", Rate(rates.SlowestOnePercent));
        row("Peak memory footprint", PeakMemoryMiB is { } peak ? Invariant($"{peak} MiB") : "not read");
        row("Graphics memory at the highest footprint", _graphics is { } graphics
            ? Invariant($"{graphics.GraphicsMiB} MiB of {graphics.FootprintMiB} MiB at {Clock(graphics.Seconds)}")
            : NotRecorded);
        row("Highest thermal state", HighestThermal ?? "not read");
        row("Thermal state over time", Thermal.Count == 0
            ? "not read"
            : string.Join(", ", Thermal.Select(change => Invariant($"{change.State} from {Clock(change.Seconds)}"))));
        row("Session length", Clock(Seconds));
        row("Cause of the end", DescribeCause());
        if (_quit is not null)
        {
            row("How the game was quit", DescribeQuit(_quit));
        }

        row("Trips out of the app", DescribeTrips());
        row("Play to the program running", SincePlay(_programMs));
        row("Play to the first picture", SincePlay(_pictureMs));
        if (_noPictureAt is { } waited)
        {
            row("No picture yet after", Clock(waited));
        }

        row("Shader cache before the session", DescribeShaderCache());
        row("Controller", _input is null ? NotRecorded : Text(_input, "controller") ?? "none used");
        row("Input events", DescribeEvents());
        row("On-screen gamepad", _input is not null && Number(_input, "onScreenSeconds") is { } shown
            ? Invariant($"{shown / 60:0.0} minutes")
            : NotRecorded);
        row("Build", Invariant($"{Header("paneportVersion")}, commit {Header("commit")}, {Header("configuration")}"));
        row("Device model identifier", Header("device"));
        row("iOS version and build", Invariant($"{Header("iosVersion")} ({Header("iosBuild")})"));
        if (_header.GetValueOrDefault("entitlements") is JsonObject entitlements)
        {
            foreach (var (name, value) in entitlements)
            {
                row($"`{name}`", value is null ? "unknown" : value.ToJsonString());
            }
        }

        row("Game Mode", GameMode switch { true => "active", false => "not active", null => "not read" });
        row("Memory limit", Header("memoryLimitMiB", " MiB"));
        row("JIT pool", Header("jitPoolMiB", " MiB"));
        row("Locale", Header("locale"));
        AddSettings(row);
        return table.ToString();

        void row(string name, string value) => table.Append("| ").Append(name).Append(" | ").Append(value.Replace("|", "\\|", StringComparison.Ordinal)).Append(" |\n");
    }

    // The entry for the title file's reports (C-0008 section 4). What the app cannot know stays a
    // placeholder unless the caller names it; the tool's checks of the title file reject those.
    public string ReportEntry(string? rating, string? evidence)
    {
        var rates = Measured ?? All;
        var started = Header("startedUtc");
        var entry = new JsonObject
        {
            ["date"] = started.Length >= 10 ? started[..10] : started,
            ["device"] = Header("device"),
            ["iosVersion"] = Invariant($"{Header("iosVersion")} ({Header("iosBuild")})"),
            ["paneportVersion"] = Header("commit"),
            ["gameBuild"] = _header.GetValueOrDefault("gameBuild")?.ToString() ?? "<game build>",
            ["rating"] = rating ?? "<rating>",
            ["evidence"] = evidence ?? "docs/evidence/<date>-<topic>.md",
        };
        if (rates.Frames > 0)
        {
            entry["fpsMedian"] = Math.Round(rates.Median, 1);
            entry["fpsLow1"] = Math.Round(rates.LowOnePercent!.Value, 1);
        }

        if (PeakMemoryMiB is { } peak)
        {
            entry["peakMemoryMiB"] = peak;
        }

        if (HighestThermal is { } thermal)
        {
            entry["thermalState"] = thermal;
        }

        return entry.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            NewLine = "\n",
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    // The body of the section "Long frames".
    public string LongFrames() => _timeline.LongFrames(MeasurementSeconds is not null);

    // The body of the section "Processor time per frame". An interval without frames counts for the share of
    // a core and not for the time per frame. The table of the threads follows when the lines list any.
    public string ProcessorTime()
    {
        if (_cpu.Count == 0)
        {
            return "Not recorded: the export has no `cpu` lines.\n";
        }

        List<List<JsonObject>> spans = MeasurementSeconds is null ? [_cpu] : [_measuredCpu, _cpu];
        var text = new StringBuilder("| Threads |");
        if (MeasurementSeconds is not null)
        {
            text.Append(" Last measurement: ms per frame | Last measurement: share of one core |");
        }

        text.Append(" Whole session: ms per frame | Whole session: share of one core |\n|---|");
        text.Append(string.Concat(Enumerable.Repeat("---|---|", spans.Count))).Append('\n');
        foreach (var (member, name) in s_threadGroups)
        {
            row(name, [member]);
            if (member == "guest")
            {
                row("Busiest guest thread of each interval (part of a guest group above)", ["busiest"]);
            }
        }

        row("Sum of the groups", [.. s_threadGroups.Select(group => group.Member)]);
        AppendBusyThreads(text, spans);
        return text.ToString();

        void row(string name, string[] members)
        {
            text.Append("| ").Append(name).Append(" |");
            foreach (var span in spans)
            {
                var all = 0.0;
                var seconds = 0.0;
                var framed = 0.0;
                var frames = 0.0;
                foreach (var line in span)
                {
                    var times = line["ms"] as JsonObject;
                    var used = times is null ? 0 : members.Sum(member => Number(times, member) ?? 0);
                    all += used;
                    seconds += Number(line, "seconds") ?? 0;
                    if (Number(line, "frames") is { } count && count > 0)
                    {
                        framed += used;
                        frames += count;
                    }
                }

                text.Append(' ').Append(frames > 0 ? Invariant($"{framed / frames:0.00}") : "not measured").Append(" |");
                text.Append(' ').Append(seconds > 0 ? Invariant($"{all / (seconds * 10):0.0}%") : "not measured").Append(" |");
            }

            text.Append('\n');
        }
    }

    // The threads that the `top` members of the `cpu` lines list, ordered by their time in the first span,
    // the last measurement when there is one, and then in the whole session. An older export has none.
    private void AppendBusyThreads(StringBuilder text, List<List<JsonObject>> spans)
    {
        var names = new SortedDictionary<int, string>();
        var used = spans.Select(_ => new Dictionary<int, double>()).ToList();
        for (var index = 0; index < spans.Count; index++)
        {
            foreach (var line in spans[index])
            {
                foreach (var entry in (line["top"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    if (Number(entry, "n") is not { } n)
                    {
                        continue;
                    }

                    var number = (int)n;
                    used[index][number] = used[index].GetValueOrDefault(number) + (Number(entry, "ms") ?? 0);
                    // A thread names itself a moment after it starts, so a name replaces the word for none.
                    if (Text(entry, "name") is { } name && (!names.TryGetValue(number, out var known) || known == "game"))
                    {
                        names[number] = name;
                    }
                }
            }
        }

        if (names.Count == 0)
        {
            return;
        }

        text.Append("\nThe busiest guest threads one by one; a thread counts only in the intervals in which it was among " +
            "the five busiest.\n\n| Number | Name |");
        if (MeasurementSeconds is not null)
        {
            text.Append(" Last measurement: share of one core |");
        }

        text.Append(" Whole session: share of one core |\n|---|---|");
        text.Append(string.Concat(Enumerable.Repeat("---|", spans.Count))).Append('\n');
        var seconds = spans.Select(span => span.Sum(line => Number(line, "seconds") ?? 0)).ToList();
        var order = names.Keys.OrderByDescending(number => used[0].GetValueOrDefault(number))
            .ThenByDescending(number => used[^1].GetValueOrDefault(number));
        foreach (var number in order.Take(ShownThreads))
        {
            text.Append(Invariant($"| {number} | {names[number]} |"));
            for (var index = 0; index < spans.Count; index++)
            {
                text.Append(' ')
                    .Append(seconds[index] > 0 ? Invariant($"{used[index].GetValueOrDefault(number) / (seconds[index] * 10):0.0}%") : "not measured")
                    .Append(" |");
            }

            text.Append('\n');
        }
    }

    // The body of the section "Captured lines".
    public string CapturedLines() => _timeline.CapturedLines();

    public string LogSummary()
    {
        var summary = new StringBuilder();
        summary.Append(Invariant(
            $"Log lines: {LogLines}; errors: {ErrorCount}; warnings: {WarningCount}; captured errors: {_timeline.CapturedErrors}\n"));
        summary.Append(Invariant($"End: {EndReason ?? "the record ends without one"}"));
        if (ExitCode is { } code)
        {
            // Windows codes such as 0xC0000005 are read in hexadecimal.
            summary.Append(Invariant($" (exit code {code}, 0x{unchecked((uint)code):X8})"));
        }

        summary.Append('\n');
        summary.Append("Direct3D device lines:\n");
        if (DeviceLines.Count == 0)
        {
            summary.Append("  none found\n");
        }

        foreach (var line in DeviceLines.Take(ShownDeviceLines))
        {
            summary.Append(Invariant($"  [{Clock(line.Seconds)}] {line.Text}\n"));
        }

        if (DeviceLines.Count > ShownDeviceLines)
        {
            summary.Append(Invariant($"  and {DeviceLines.Count - ShownDeviceLines} more\n"));
        }

        _timeline.AppendGuestLimit(summary);
        _timeline.AppendFirstErrors(summary);
        _timeline.AppendCodePool(summary);
        _timeline.AppendLastLines(summary);
        return summary.ToString();
    }

    // The rate that the game held by itself, as the last line of it says. A record that names a heat preset
    // is of a build that writes such lines.
    private string OwnRateText(JsonObject? graphics)
    {
        if (_ownRate is { } line && Number(line, "fps") is { } rate)
        {
            var found = line["remembered"]?.GetValue<bool>() == true
                ? "remembered"
                : "found at " + Clock(Number(line, "s") ?? 0);
            return Invariant($"{rate} fps, {found}");
        }

        return graphics is not null && Text(graphics, "heatPreset") is not null ? "none recognised" : NotRecorded;
    }

    // The settings of the session, and what the app knew of a Steam title's download and scan. A record of
    // a version that did not write a member gives "unknown"; a title without a scan or a download that
    // ended in the run of the session gives no row for it.
    private void AddSettings(Action<string, string> row)
    {
        var graphics = _header.GetValueOrDefault("graphics") as JsonObject;
        row("Resolution", graphics is null || Number(graphics, "renderScale") is not { } scale
            ? "unknown"
            : Invariant($"{Math.Round(scale * 100, 1)}%"));
        row("Upscaling with MetalFX", graphics is null ? "unknown" : Text(graphics, "metalFx") ?? "unknown");
        row("Aspect ratio", graphics is null ? NotRecorded : Text(graphics, "aspectRatio") ?? NotRecorded);
        row("Heat preset", graphics is null ? NotRecorded : Text(graphics, "heatPreset") ?? NotRecorded);
        row("Game's own rate", OwnRateText(graphics));
        row("Frame rate limit", graphics is null
            ? "unknown"
            : Number(graphics, "frameRateCap") is { } cap ? Invariant($"{cap} fps") : "none");
        row("Touch mode", Header("touchMode"));
        if (_header.GetValueOrDefault("scan") is JsonObject scan)
        {
            row("Scan of the game's files", Invariant($"{Number(scan, "ms")} ms, {Number(scan, "files")} files, {Number(scan, "bytes")} bytes read"));
        }

        if (_header.GetValueOrDefault("download") is JsonObject download
            && Time(download, "startedUtc") is { } started
            && Time(download, "finishedUtc") is { } finished)
        {
            row("Download, pauses included", Invariant(
                $"{Clock((finished - started).TotalSeconds)}, from {Text(download, "startedUtc")} to {Text(download, "finishedUtc")}"));
        }
    }

    // The body of the section "Besides the session": what an export holds after the session's lines.
    public string Besides()
    {
        if (_export is null)
        {
            return "Not recorded: the export is of an older build.\n";
        }

        var text = new StringBuilder();
        text.Append(Invariant($"Exported: {Value(_export, "exportedUtc")}"));
        if (_export["paneportVersion"] is not null)
        {
            text.Append(Invariant(
                $" by Paneport {Value(_export, "paneportVersion")}, commit {Value(_export, "commit")}, {Value(_export, "configuration")}"));
        }

        if (_export["device"] is not null)
        {
            text.Append(Invariant($", on {Value(_export, "device")} with iOS {Value(_export, "iosVersion")} ({Value(_export, "iosBuild")})"));
        }

        text.Append('\n');
        text.Append('\n').Append("Earlier sessions:\n");
        if (_earlier.Count == 0)
        {
            text.Append("  none\n");
        }

        foreach (var session in _earlier)
        {
            text.Append("  ").Append(DescribeEarlier(session)).Append('\n');
        }

        AppendRecord(text, "Crash record", _crash);
        AppendRecord(text, "Managed exception", _managed);
        text.Append("\nJIT: ").Append(DescribeJit()).Append('\n');
        text.Append(Invariant($"\nApp log: {_appLines} lines"));
        text.Append(_appLeftOut > 0 ? Invariant($", and {_appLeftOut} older ones left out") : string.Empty);
        text.Append(_appWithheld > 0 ? Invariant($"; {_appWithheld} lines withheld, which a program can have made\n") : "\n");
        foreach (var unread in _unreadLogs)
        {
            text.Append("  ").Append(unread).Append('\n');
        }

        if (_appLog.Count > 0)
        {
            text.Append("The last lines of this run:\n");
            foreach (var line in _appLog)
            {
                text.Append("  ").Append(line).Append('\n');
            }
        }

        return text.ToString();
    }

    private void AddAppLog(JsonObject entry)
    {
        var run = (long)(Number(entry, "run") ?? 0);
        if (Text(entry, "problem") is { } problem)
        {
            _unreadLogs.Add(Invariant($"run {run}: {problem}"));
            return;
        }

        _appLines++;
        if (run == 0)
        {
            _appLog.Enqueue(Text(entry, "text") ?? string.Empty);
            if (_appLog.Count > ShownLogLines)
            {
                _appLog.Dequeue();
            }
        }
    }

    // The cause of the `cause` line. An export of a build that did not write one has no `export` line either.
    private string DescribeCause()
    {
        if (_cause is null)
        {
            return _export is null ? NotRecorded : "none known";
        }

        var text = new StringBuilder(DescribeKind(Text(_cause, "kind") ?? "unknown"));
        if (Text(_cause, "name") is { } name)
        {
            text.Append(": ").Append(name);
        }

        if (Number(_cause, "exitCode") is { } code)
        {
            text.Append(Invariant($", exit code 0x{unchecked((uint)(long)code):X8}"));
        }

        return text.ToString();
    }

    private static string DescribeKind(string kind) => kind switch
    {
        "missingLibrary" => "a file that the game needs was not found",
        "takenBase" => "the place in memory that the game needs was taken",
        "dotNet" => "the game needs .NET",
        "missingFunction" => "a part of Windows that Paneport does not have",
        "crash" => "the game crashed",
        _ => kind,
    };

    private static string DescribeQuit(string quit) => quit switch
    {
        "closed" => "the game closed by itself when asked",
        "timeout" => "asked to close, then ended by Paneport after the wait",
        "again" => "ended by Paneport at a second Quit",
        "direct" => "ended by Paneport at once, because the game could not be asked",
        _ => quit,
    };

    private static string SincePlay(long? milliseconds) =>
        milliseconds is { } value ? Invariant($"{value / 1000.0:0.0} s") : NotRecorded;

    // The count stops at 10,000 files, so the app's figures are then a lower bound.
    private string DescribeShaderCache()
    {
        if (_header.GetValueOrDefault("shaderCache") is not JsonObject cache || Number(cache, "files") is not { } files)
        {
            return NotRecorded;
        }

        return files == 0
            ? "cold: no files"
            : Invariant($"warm: {(files >= 10000 ? "at least " : string.Empty)}{files} files, {Number(cache, "bytes")} bytes");
    }

    private string DescribeEvents() => _input?["events"] is JsonObject events
        ? string.Join(", ", events.Select(pair => Invariant($"{pair.Key} {pair.Value?.ToJsonString()}")))
        : NotRecorded;

    private static string DescribeEarlier(JsonObject session)
    {
        if (Text(session, "problem") is { } problem)
        {
            return problem;
        }

        var text = new StringBuilder(Text(session, "startedUtc") ?? "start unknown");
        if (Number(session, "seconds") is { } seconds)
        {
            text.Append(Invariant($", {Clock(seconds)}"));
        }

        if (Flag(session, "ended") == false)
        {
            return text.Append(", the record ends without an end").ToString();
        }

        text.Append(", ").Append(
            Text(session, "cause") is { } cause ? DescribeKind(cause) : Text(session, "reason") ?? "no reason");
        if (Number(session, "exitCode") is { } code)
        {
            text.Append(Invariant($" (exit code {code})"));
        }

        return text.ToString();
    }

    // The rows of a record, whose values can have lines of their own, such as the frames.
    private static void AppendRecord(StringBuilder text, string title, JsonObject? record)
    {
        text.Append('\n').Append(title).Append(':');
        if (record is null)
        {
            text.Append(" none\n");
            return;
        }

        text.Append('\n');
        foreach (var name in new[] { "summary", "problem", "commit", "version", "pairsWithCrash" })
        {
            if (record[name] is { } value)
            {
                text.Append(Invariant($"  {name}: {value}\n"));
            }
        }

        if (record["rows"] is JsonObject rows)
        {
            foreach (var (name, value) in rows)
            {
                text.Append("  ").Append(name).Append(": ")
                    .Append(value?.ToString().Replace("\n", "\n    ", StringComparison.Ordinal)).Append('\n');
            }
        }
    }

    private string DescribeJit()
    {
        if (_jit is null)
        {
            return NotRecorded;
        }

        if (Text(_jit, "state") is not { } state)
        {
            return Text(_jit, "problem") ?? NotRecorded;
        }

        var reason = Text(_jit, "reason") is { } failure ? Invariant($", failure {failure}") : string.Empty;
        return Invariant($"{state}{reason}, pool {Number(_jit, "poolMiB")} MiB of {Number(_jit, "requestedMiB")} MiB asked for");
    }

    private static string Value(JsonObject entry, string name) => entry[name]?.ToString() ?? "unknown";

    // The first line says where the app was as the session began, which is no trip unless it was away.
    private void AddPresence(JsonObject entry)
    {
        _notesPresence = true;
        var seconds = Number(entry, "s") ?? 0;
        var state = Text(entry, "state");
        if (state == "active")
        {
            if (_away)
            {
                _away = false;
                _awaySeconds += Number(entry, "awaySeconds") ?? (seconds - _leftAt);
                _measurementStarted += seconds - MeasurementPausedAt();
            }

            return;
        }

        if (!_away)
        {
            _away = true;
            _inBackground = false;
            _leftAt = seconds;
            _trips++;
            if (_measuring)
            {
                MeasurementInterruptions++;
            }
        }

        if (state == "background" && !_inBackground)
        {
            _inBackground = true;
            _backgroundTrips++;
        }
    }

    // As the app's SessionMonitor counts a measurement: the time away does not belong to it.
    private double MeasurementPausedAt() => Math.Max(_leftAt, _measurementStarted);

    private double MeasuredUntil(double seconds) => (_away ? MeasurementPausedAt() : seconds) - _measurementStarted;

    private string Interruptions() => MeasurementInterruptions switch
    {
        0 => string.Empty,
        1 => ", interrupted once by leaving the app; the time away is not counted",
        var times => Invariant($", interrupted {times} times by leaving the app; the time away is not counted"),
    };

    private string DescribeTrips() => Trips switch
    {
        null => "not recorded",
        0 => "none",
        var trips => Invariant($"{trips}, of which {_backgroundTrips} to the background; {Clock(_awaySeconds)} away")
            + (_away ? ", without the last one, which has no return" : string.Empty),
    };

    private void AddMemory(JsonObject entry)
    {
        var peak = Number(entry, "peakFootprintMiB") ?? Number(entry, "footprintMiB");
        if (peak is { } value)
        {
            PeakMemoryMiB = Math.Max(PeakMemoryMiB ?? 0, (long)value);
        }

        // Of equal footprints the first counts.
        if (Number(entry, "graphicsMiB") is { } graphics && Number(entry, "footprintMiB") is { } footprint
            && (_graphics is not { } highest || footprint > highest.FootprintMiB))
        {
            _graphics = ((long)graphics, (long)footprint, Number(entry, "s") ?? 0);
        }

        if (Text(entry, "thermal") is { } thermal && (Thermal.Count == 0 || Thermal[^1].State != thermal))
        {
            Thermal.Add(new ThermalChange(Number(entry, "s") ?? 0, thermal));
        }

        // Game Mode counts as active when any reading of the session saw it.
        if (Flag(entry, "gameMode") is { } gameMode)
        {
            GameMode = gameMode || GameMode == true;
        }
    }

    // The log line before it came again this many times.
    private void AddRepeats(JsonObject entry)
    {
        if (_logLevel is { } level && Number(entry, "times") is { } number)
        {
            var times = (int)Math.Clamp(number, 0, 1_000_000_000);
            Count(level, times);
            _timeline.Repeat(Number(entry, "s"), times);
        }
    }

    private void Count(string level, int times)
    {
        LogLines += times;
        ErrorCount += level == "error" ? times : 0;
        WarningCount += level == "warning" ? times : 0;
    }

    private void AddLog(JsonObject entry)
    {
        var text = Text(entry, "text") ?? string.Empty;
        var from = Text(entry, "from");
        var level = Text(entry, "level");
        _logLevel = level ?? string.Empty;
        Count(_logLevel, 1);
        _timeline.Log(
            Number(entry, "s"), from ?? "unknown", level, text, Flag(entry, "continuation") == true);

        // The translation layer writes to the standard error of the process that runs the game: the
        // app's descriptor 2 on a phone, and the program's own output in a Wine with processes.
        var captured = from == "runtime" && text.StartsWith(CapturedPrefix, StringComparison.Ordinal);
        if (captured)
        {
            text = text[CapturedPrefix.Length..];
        }

        if ((captured || from is "guestOutput" or "guestErrors")
            && s_translatorPrefixes.Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal))
            && s_deviceWords.Any(word => text.Contains(word, StringComparison.Ordinal)))
        {
            DeviceLines.Add(new DeviceLine(Number(entry, "s") ?? 0, text));
        }
    }

    private string Header(string name, string unit = "") =>
        _header.GetValueOrDefault(name) is { } value ? value.ToString() + unit : "unknown";

    private static string? Text(JsonObject entry, string name) =>
        entry[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static double? Number(JsonObject entry, string name) =>
        entry[name] is JsonValue value && value.GetValueKind() == JsonValueKind.Number
            ? double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture)
            : null;

    private static DateTimeOffset? Time(JsonObject entry, string name) =>
        DateTimeOffset.TryParse(Text(entry, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

    private static bool? Flag(JsonObject entry, string name) =>
        entry[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    private static string Rate(double? rate) =>
        rate is { } value ? Invariant($"{value:0.0} fps") : "not measured";

    // A download that was paused overnight takes more than a day, so the hours are not cut off at 24.
    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Round(seconds));
        return Invariant($"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}");
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
