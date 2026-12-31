// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Puts the frames of a session export in time and says why a session failed or where its long frames
// were (docs/design/session-flow.md section 9). SessionReport feeds it while it reads. Shared by
// tools/SessionMetrics.cs and the unit tests.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Frames that follow one another without a break: frame k ended at Origin plus the lengths up to it.
internal sealed class FrameChain
{
    // The time of the present that began the first frame, or an upper bound of it; null until known.
    public double? Origin { get; set; }

    // Whether the record says the origin itself.
    public bool Known { get; init; }

    // The lengths of the chain's frames so far, in seconds.
    public double Length { get; set; }

    // The time of the last memory reading after a frame of the chain.
    public double? Read { get; set; }

    // The time of the first line after the chain's last frame, and whether the chain waits for one.
    public double? Following { get; set; }

    public bool Waits { get; set; }
}

// A frame: its chain, the chain's length up to its end, its own length, and its measurement (0 for none).
internal readonly record struct TimedFrame(FrameChain Chain, double Upto, double Milliseconds, int Measurement);

// A frame with its start, in seconds since the session's start.
internal readonly record struct PlacedFrame(double Start, double Milliseconds, int Measurement);

internal sealed record LogEntryLine(double Seconds, string From, string Text);

internal sealed partial class SessionTimeline
{
    // The record's limits of log lines (SessionRecorder.MaxLogLines) and of those among them that the game
    // printed (MaxGuestLines); a unit test holds them together.
    internal const int RecordLogLines = 4000;
    internal const int RecordGuestLines = 3000;

    private const string CapturedPrefix = "stderr: ";
    private const string CodeRangePrefix = "jit code: ";
    private const string PoolPrefix = "jit pool: regions ";

    // How far a frame may end before a reading that it was read after, for the rounding of the record.
    private const double Rounding = 0.020;
    private const double Around = 2;
    private const int LongestShown = 10;
    private const int NearShown = 5;
    private const int FrequentShown = 5;
    private const int ProblemsShown = 10;
    private const int LastShown = 20;
    private const int TextShown = 200;

    private static readonly double[] s_limits = [25, 40, 100];
    private static readonly string[] s_classes = ["err", "fixme", "warn", "other"];

    private readonly List<FrameChain> _chains = [];
    private readonly List<FrameChain> _waiting = [];
    private readonly List<TimedFrame> _frames = [];
    private FrameChain? _open;
    private int _measurements;

    // What can lie near a long frame: ranges of generated code and changes come first.
    private readonly List<(double Seconds, bool First, string Text)> _events = [];
    private string? _thermal;
    private string? _pressure;
    private bool _away;

    private readonly SortedDictionary<long, int[]> _minutes = [];
    private readonly Dictionary<string, (int Count, int First)> _messages = new(StringComparer.Ordinal);
    private int _captured;
    private long _leftOut;
    private long _dropped;

    private readonly List<string> _problems = [];
    private int _problemCount;
    private readonly List<LogEntryLine> _last = [];
    private int _logLines;
    private double? _fullAt;
    private int _guestLines;
    private double? _guestFullAt;

    // What the last log line counted as, for the times that it came again, and how many those are so far.
    private string _lastFrom = string.Empty;
    private int _lastTimes;
    private bool _lastProblem;
    private (string Type, string Message)? _lastCaptured;

    private int _ranges;
    private double _rangeAt;
    private long? _liveBytes;
    private readonly List<Dictionary<string, long>> _pools = [];

    public int CapturedErrors { get; private set; }

    // The time of any line that has one.
    public void Time(double seconds)
    {
        foreach (var chain in _waiting)
        {
            chain.Following = seconds;
            chain.Waits = false;
        }

        _waiting.Clear();
    }

    public void StartMeasurement() => _measurements++;

    // A frames line. A record of a later version says when the first of its times begins.
    public void Frames(double? begins)
    {
        if (begins is { } origin)
        {
            _open = Chain(new FrameChain { Origin = origin, Known = true });
        }
    }

    public void Frame(double milliseconds, bool measured)
    {
        var length = milliseconds / 1000;

        // A frame that was read after a reading cannot have ended before it. If it would have, presents
        // were lost in between, and the time across the gap is no frame.
        if (_open is null
            || (_open is { Known: false, Origin: { } origin, Read: { } read } && origin + _open.Length + length <= read - Rounding))
        {
            _open = Chain(new FrameChain());
        }

        _open.Length += length;
        _open.Following = null;
        if (!_open.Waits)
        {
            _open.Waits = true;
            _waiting.Add(_open);
        }

        _frames.Add(new TimedFrame(_open, _open.Length, milliseconds, measured ? _measurements : 0));
    }

    public void Memory(double seconds, string? thermal, string? pressure)
    {
        if (_open is { Length: > 0 } chain)
        {
            chain.Read = seconds;
            if (!chain.Known)
            {
                chain.Origin = Math.Min(chain.Origin ?? double.MaxValue, seconds - chain.Length);
            }
        }

        Change("thermal", ref _thermal, thermal, seconds);
        Change("memory pressure", ref _pressure, pressure, seconds);
    }

    // The monitor forgets the last present at each change of where the app is.
    public void App(double? seconds, string? state)
    {
        _open = null;
        var away = state != "active";
        if (seconds is { } time && away != _away)
        {
            _events.Add((time, true, away ? $"the app left the front ({state ?? "unknown"})" : "the app came back to the front"));
        }

        _away = away;
    }

    public void Log(double? seconds, string from, string? level, string text, bool continuation)
    {
        var time = seconds ?? 0;
        _logLines++;
        if (_logLines == RecordLogLines)
        {
            _fullAt = time;
        }

        // A record with more lines of the game is of an older build, which had no limit for them.
        if (from is "guestOutput" or "guestErrors" && ++_guestLines >= RecordGuestLines)
        {
            _guestFullAt = _guestLines == RecordGuestLines ? time : null;
        }

        _lastTimes = 0;
        Remember(new LogEntryLine(time, from, text));
        _lastFrom = from;
        _lastCaptured = null;

        var problem = level == "error";
        var shown = text;
        if (from == "runtime" && text.StartsWith(CapturedPrefix, StringComparison.Ordinal))
        {
            shown = text[CapturedPrefix.Length..];
            if (Captured(time, shown, continuation))
            {
                CapturedErrors++;
                problem = true;
            }
        }

        _lastProblem = problem;
        if (problem)
        {
            _problemCount++;
            if (_problems.Count < ProblemsShown)
            {
                _problems.Add(shown);
            }
        }

        var range = text.StartsWith(CodeRangePrefix, StringComparison.Ordinal);
        if (range)
        {
            _ranges++;
            _rangeAt = time;
            _liveBytes = Values(text[CodeRangePrefix.Length..]).TryGetValue("live_bytes", out var live) ? live : null;
        }
        else if (text.StartsWith(PoolPrefix, StringComparison.Ordinal))
        {
            _pools.Add(Values(text["jit pool: ".Length..]));
        }

        if (seconds is { } at && (range || level is "warning" or "error"))
        {
            _events.Add((at, range, text));
        }
    }

    // The last log line came again this many times, the last of them at this time.
    public void Repeat(double? seconds, int times)
    {
        // A line that goes on coming has a count every ten seconds, and the last lines show their sum.
        var time = seconds ?? 0;
        if (_lastTimes > 0)
        {
            _last.RemoveAt(_last.Count - 1);
        }

        _lastTimes += times;
        Remember(new LogEntryLine(time, _lastFrom, _lastTimes == 1
            ? "(the line before it, once more)"
            : Invariant($"(the line before it, {_lastTimes} times more)")));
        _problemCount += _lastProblem ? times : 0;
        if (_lastCaptured is { } line)
        {
            CountCaptured(time, line.Type, line.Message, times);
            CapturedErrors += _lastProblem ? times : 0;
        }
    }

    // The body of the section "Long frames".
    public string LongFrames(bool measured)
    {
        var frames = Place();
        var text = new StringBuilder();
        if (frames.Count == 0)
        {
            return "No frames were reported.\n";
        }

        text.Append(Invariant($"First frame: {Math.Max(0, frames[0].Start):0.0} s after the session's start.\n\n"));
        text.Append("A frame longer than 25 ms missed a refresh at 60 fps, one longer than 40 ms a refresh at 30 fps. ");
        text.Append("33 ms would lie exactly on the length of a frame at 30 fps, where noise decides.\n\n");
        text.Append(measured ? "| Frames | Whole session | Last measurement |\n|---|---|---|\n" : "| Frames | Whole session |\n|---|---|\n");
        var last = frames.Where(frame => frame.Measurement == _measurements).ToList();
        foreach (var limit in s_limits)
        {
            text.Append(Invariant($"| longer than {limit} ms | {Share(frames, limit)} |"));
            if (measured)
            {
                text.Append(Invariant($" {Share(last, limit)} |"));
            }

            text.Append('\n');
        }

        var longest = frames.Where(frame => frame.Milliseconds > s_limits[0])
            .OrderByDescending(frame => frame.Milliseconds).Take(LongestShown).ToList();
        if (longest.Count == 0)
        {
            text.Append("\nNo frame was longer than 25 ms.\n");
        }
        else
        {
            text.Append("\nThe longest frames over 25 ms, each with what was recorded within 2 s of it:\n\n");
        }

        foreach (var frame in longest)
        {
            text.Append(Invariant($"- {frame.Milliseconds:0.0} ms at {Tenths(frame.Start)}"));
            text.Append(frame.Measurement > 0 ? ", in the measurement\n" : "\n");
            var end = frame.Start + (frame.Milliseconds / 1000);
            var near = _events.Where(entry => entry.Seconds >= frame.Start - Around && entry.Seconds <= end + Around)
                .OrderByDescending(entry => entry.First).ThenBy(entry => entry.Seconds).ToList();
            foreach (var entry in near.Take(NearShown))
            {
                text.Append("  - ").Append(Cut(entry.Text)).Append('\n');
            }

            if (near.Count > NearShown)
            {
                text.Append(Invariant($"  - and {near.Count - NearShown} more\n"));
            }
            else if (near.Count == 0)
            {
                text.Append("  - nothing recorded within 2 s\n");
            }
        }

        text.Append("\nA log line's time is the moment at which the app took it; lines that came while a start or a stop ");
        text.Append("held the app carry a later time.\n");
        if (_fullAt is { } full)
        {
            text.Append(Invariant($"The record reached its limit of {RecordLogLines} log lines: information lines, such as "));
            text.Append(Invariant($"`jit code:`, are missing from {Tenths(full)} on.\n"));
        }

        return text.ToString();
    }

    // The body of the section "Captured lines".
    public string CapturedLines()
    {
        if (_captured == 0 && _leftOut == 0 && _dropped == 0)
        {
            return "None.\n";
        }

        var text = new StringBuilder("| Minute | err | fixme | warn | other |\n|---|---|---|---|---|\n");
        foreach (var (minute, counts) in _minutes)
        {
            text.Append(Invariant($"| {minute / 60}:{minute % 60:00} | {string.Join(" | ", counts)} |\n"));
        }

        text.Append(Invariant($"\nThe host left out {_leftOut} lines and dropped {_dropped}. It hands over at most the first 500 "));
        text.Append("and the last 200 lines of a session, so the counts of a busy session are a lower bound.\n");
        if (_messages.Count > 0)
        {
            text.Append("\nMost frequent messages:\n\n");
            foreach (var (message, seen) in _messages.OrderByDescending(pair => pair.Value.Count)
                         .ThenBy(pair => pair.Value.First).Take(FrequentShown))
            {
                text.Append(Invariant($"- {seen.Count} x {Cut(message)}\n"));
            }
        }

        return text.ToString();
    }

    public void AppendFirstErrors(StringBuilder summary)
    {
        if (_problems.Count == 0)
        {
            return;
        }

        summary.Append("First errors:\n");
        foreach (var line in _problems)
        {
            summary.Append("  ").Append(line).Append('\n');
        }

        if (_problemCount > _problems.Count)
        {
            summary.Append(Invariant($"  and {_problemCount - _problems.Count} more\n"));
        }
    }

    public void AppendGuestLimit(StringBuilder summary)
    {
        if (_guestFullAt is { } full)
        {
            summary.Append(Invariant($"The record keeps {RecordGuestLines} lines that the game printed; those after {Clock(full)} are missing.\n"));
        }
    }

    public void AppendCodePool(StringBuilder summary)
    {
        if (_ranges == 0 && _pools.Count == 0)
        {
            return;
        }

        summary.Append("Code pool:\n");
        if (_ranges > 0)
        {
            summary.Append(Invariant($"  ranges handed out (`jit code:` lines): {_ranges}, the last at {Clock(_rangeAt)}"));
            summary.Append(_liveBytes is { } live ? Invariant($" with {MiB(live)} live\n") : "\n");
        }

        if (_pools.Count == 0)
        {
            return;
        }

        // Each process that ended left a line; the one with the most image slots saw the pool fullest.
        var pool = _pools.MaxBy(values => values.GetValueOrDefault("pool_pe_slot_bytes", -1))!;
        foreach (var name in new[] { "pool_fex_peak_bytes", "pool_pe_slot_bytes", "refusals", "pool_pe_refusals" })
        {
            if (pool.TryGetValue(name, out var value))
            {
                summary.Append(Invariant($"  {name}: "))
                    .Append(name.EndsWith("_bytes", StringComparison.Ordinal) ? MiB(value) : Invariant($"{value}"))
                    .Append('\n');
            }
        }

        if (_pools.Count > 1)
        {
            summary.Append(Invariant($"  from the one of {_pools.Count} `jit pool: regions` lines with the most pool_pe_slot_bytes\n"));
        }
    }

    public void AppendLastLines(StringBuilder summary)
    {
        if (_last.Count == 0)
        {
            return;
        }

        summary.Append("Last lines before the end:\n");
        foreach (var line in _last)
        {
            summary.Append(Invariant($"  [{Clock(line.Seconds)}] {line.From}: {WithHexadecimalCode(Cut(line.Text))}\n"));
        }
    }

    // The frames with their times. A chain that no reading followed gets its place from the next line
    // that has a time, and without one from the end of the chain before it.
    public List<PlacedFrame> Place()
    {
        var origins = new Dictionary<FrameChain, double>();
        var end = 0.0;
        foreach (var chain in _chains)
        {
            var origin = chain.Origin ?? (chain.Following - chain.Length) ?? end;
            origins[chain] = origin;
            end = origin + chain.Length;
        }

        return
        [
            .. _frames.Select(frame => new PlacedFrame(
                origins[frame.Chain] + frame.Upto - (frame.Milliseconds / 1000), frame.Milliseconds, frame.Measurement)),
        ];
    }

    // The number of a member of a JSON array, or null when it is none.
    public static double? Milliseconds(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.Number
            ? value.GetValue<double>()
            : null;

    private FrameChain Chain(FrameChain chain)
    {
        _chains.Add(chain);
        return chain;
    }

    private void Change(string name, ref string? current, string? next, double seconds)
    {
        if (next is null)
        {
            return;
        }

        if (current is not null && current != next)
        {
            _events.Add((seconds, true, $"{name}: {current} -> {next}"));
        }

        current = next;
    }

    // Counts a captured line and says whether it is an error: of the class err, or of Wine's start.
    private bool Captured(double seconds, string text, bool continuation)
    {
        if (HostCount().Match(text) is { Success: true } count
            && long.TryParse(count.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var lines))
        {
            if (count.Groups[2].Value == "left out")
            {
                _leftOut += lines;
            }
            else
            {
                _dropped += lines;
            }

            return false;
        }

        // The rest of a line that was too long belongs to the line before it.
        if (continuation)
        {
            return false;
        }

        var wine = WineClass().Match(text);
        var type = wine.Success ? wine.Groups[1].Value
            : text.StartsWith("err:   ", StringComparison.Ordinal) ? "err"
            : text.StartsWith("warn:  ", StringComparison.Ordinal) ? "warn"
            : "other";
        var message = ThreadId().Replace(text, string.Empty);
        CountCaptured(seconds, type, message, 1);
        _lastCaptured = (type, message);
        return type == "err" || text.StartsWith("wine: ", StringComparison.Ordinal);
    }

    private void CountCaptured(double seconds, string type, string message, int times)
    {
        var minute = (long)Math.Floor(seconds / 60);
        if (!_minutes.TryGetValue(minute, out var counts))
        {
            _minutes[minute] = counts = new int[s_classes.Length];
        }

        counts[Array.IndexOf(s_classes, type)] += times;
        _messages[message] = _messages.TryGetValue(message, out var seen) ? (seen.Count + times, seen.First) : (times, _captured);
        _captured += times;
    }

    private void Remember(LogEntryLine line)
    {
        _last.Add(line);
        if (_last.Count > LastShown)
        {
            _last.RemoveAt(0);
        }
    }

    // The values of a line of names, each followed by a decimal number.
    private static Dictionary<string, long> Values(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var values = new Dictionary<string, long>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < words.Length; index++)
        {
            if (long.TryParse(words[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                values[words[index]] = value;
            }
        }

        return values;
    }

    private static string Share(List<PlacedFrame> frames, double limit)
    {
        var count = frames.Count(frame => frame.Milliseconds > limit);
        return Invariant($"{count} ({(frames.Count == 0 ? 0 : 100.0 * count / frames.Count):0.0}%)");
    }

    // The host names a program's exit code in decimal, and the end of a failed start names none.
    private static string WithHexadecimalCode(string text) => ExitCode().Replace(text, match =>
        uint.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var code) && code > 255
            ? Invariant($"{match.Value} (0x{code:X8})")
            : match.Value);

    private static string MiB(long bytes) => Invariant($"{bytes / 1048576.0:0.0} MiB");

    private static string Cut(string text) => text.Length <= TextShown
        ? text
        : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[TextShown - 1]) ? TextShown - 1 : TextShown), "...");

    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Round(Math.Max(0, seconds)));
        return Invariant($"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}");
    }

    private static string Tenths(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Round(Math.Max(0, seconds), 1));
        return Invariant($"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds / 100}");
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    [GeneratedRegex("^[0-9a-f]{4,8}:(err|fixme|warn):")]
    private static partial Regex WineClass();

    [GeneratedRegex("^[0-9a-f]{4,8}:")]
    private static partial Regex ThreadId();

    [GeneratedRegex("exit code ([0-9]+)\\b")]
    private static partial Regex ExitCode();

    [GeneratedRegex("^([0-9]+) lines (left out|dropped)$")]
    private static partial Regex HostCount();
}
