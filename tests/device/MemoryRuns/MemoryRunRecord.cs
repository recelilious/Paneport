// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Hosting;
using Paneport.Core.Memory;

namespace Paneport.DeviceTest;

// The lines of the memory page's record file, and a run read back from them. Every line is written as it
// happens and names its time in milliseconds since the run's start:
//   run <id> <UTC start> <build>
//   r <ms> <footprint MiB> <available MiB> <written MiB> <what the reading took, in microseconds> <pressure> <thermal state>
//   p <ms> <the value of the pressure source>
//   n <ms> <what happened>
//   end <ms> <why the run ended>
// A run without its last line is one during which the app ended. Pure, so that Paneport.Core.Tests can
// read what a run wrote.
internal sealed record MemoryRunRecord(string Id, DateTimeOffset Started, string Build)
{
    // The numbers of docs/design/memory.md that the runs are for: the start of the fast readings, and the
    // governor's warning and critical levels.
    public static readonly IReadOnlyList<int> Headrooms = [1639, 1024, 512];

    // XNU warns a process at 80 % of its limit (docs/design/memory.md section 2).
    private const double KernelWarningShareLeft = 0.2;

    // The governor's two waits between readings.
    private static readonly double[] s_growthWindows = [250, 2000];

    // Two readings of one limit differ by what the app itself allocates between the footprint and the rest.
    private const double LimitChange = 64;

    private readonly List<MemoryRunReading> _readings = [];
    private readonly List<(double Milliseconds, uint Value)> _reports = [];
    private readonly List<(double Milliseconds, string Text)> _notes = [];

    public IReadOnlyList<MemoryRunReading> Readings => _readings;

    public IReadOnlyList<(double Milliseconds, uint Value)> Reports => _reports;

    public IReadOnlyList<(double Milliseconds, string Text)> Notes => _notes;

    // Null when the record has no end of the run.
    public (double Milliseconds, string Text)? End { get; private set; }

    public static string RunLine(string id, DateTimeOffset started, string build) =>
        Invariant($"run {id} {started.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ} {build}");

    public static string ReadingLine(MemoryRunReading reading) => Invariant(
        $"r {reading.Milliseconds:F1} {reading.FootprintMebibytes:F2} {reading.AvailableMebibytes:F2} {reading.WrittenMebibytes} {reading.CostMicroseconds:F1} {(int)reading.Pressure} {(int)reading.Thermal}");

    public static string ReportLine(double milliseconds, uint value) => Invariant($"p {milliseconds:F1} {value}");

    public static string NoteLine(double milliseconds, string text) => Invariant($"n {milliseconds:F1} {text}");

    public static string EndLine(double milliseconds, string text) => Invariant($"end {milliseconds:F1} {text}");

    // Reads the runs of a record, the oldest first. A line that is cut off, as the last one can be, is left out.
    public static IReadOnlyList<MemoryRunRecord> Read(IEnumerable<string> lines)
    {
        var runs = new List<MemoryRunRecord>();
        foreach (var line in lines)
        {
            var parts = line.Split(' ');
            // The build is the rest of the line: a local build's stamp has spaces.
            if (parts is ["run", var id, var started, .. { Length: > 0 } build])
            {
                if (DateTimeOffset.TryParse(started, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
                {
                    runs.Add(new MemoryRunRecord(id, time, string.Join(' ', build)));
                }
            }
            else if (runs.Count > 0)
            {
                runs[^1].Add(parts);
            }
        }

        return runs;
    }

    // The run as the page shows it.
    public string Describe()
    {
        var text = new List<string> { Invariant($"{MemoryRunPlan.TitleOf(Id)}, {Started.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC, build {Build}") };
        if (_readings.Count == 0)
        {
            text.Add(End is { } early ? $"Ended without a reading: {early.Text}." : "The app ended before the first reading.");
            return string.Join('\n', text);
        }

        var last = _readings[^1];
        text.Add(End is { } end
            ? Invariant($"Ended after {Seconds(end.Milliseconds)}: {end.Text}.")
            : Invariant($"The app ended during this run. The last reading, at {Seconds(last.Milliseconds)}, had a footprint of {last.FootprintMebibytes:F0} MiB and {last.AvailableMebibytes:F0} MiB left."));
        text.Add($"Limit: {string.Join(", then ", Limits())}.");
        if (_readings.MaxBy(reading => reading.WrittenMebibytes) is { WrittenMebibytes: > 0, Milliseconds: > 0 } most)
        {
            // The first reading with the most written is where the writing stopped.
            text.Add(Invariant($"Written: {most.WrittenMebibytes} MiB, {most.WrittenMebibytes * 1000 / most.Milliseconds:F0} MiB/s on average."));
        }

        AddPassed(text, "80 % of the limit", reading => reading.AvailableMebibytes < KernelWarningShareLeft * reading.LimitMebibytes);
        foreach (var headroom in Headrooms)
        {
            AddPassed(text, Invariant($"{headroom} MiB left"), reading => reading.AvailableMebibytes < headroom);
        }

        text.Add($"Largest growth: {string.Join(", ", s_growthWindows.Select(window => Invariant($"{LargestGrowth(window):F0} MiB within {window:F0} ms")))}.");
        var costs = _readings.Select(reading => reading.CostMicroseconds).Order().ToArray();
        text.Add(Invariant($"One reading takes {costs[costs.Length / 2]:F0} us, at most {costs[^1]:F0} us ({costs.Length} readings)."));
        text.AddRange(_reports.Select(report => Invariant($"Pressure report {report.Value} ({NameOf(report.Value)}) at {Seconds(report.Milliseconds)}{HeadroomAt(report.Milliseconds)}.")));
        if (_reports.Count == 0)
        {
            text.Add("No pressure report.");
        }

        text.AddRange(_notes.Select(note => $"{Seconds(note.Milliseconds)}: {note.Text}"));
        return string.Join('\n', text);
    }

    // The largest rise of the footprint between two readings that are at most this far apart.
    public double LargestGrowth(double windowMilliseconds)
    {
        var largest = 0.0;
        for (var late = 1; late < _readings.Count; late++)
        {
            for (var early = late - 1; early >= 0 && _readings[late].Milliseconds - _readings[early].Milliseconds <= windowMilliseconds; early--)
            {
                largest = Math.Max(largest, _readings[late].FootprintMebibytes - _readings[early].FootprintMebibytes);
            }
        }

        return largest;
    }

    // DISPATCH_MEMORYPRESSURE_NORMAL, _WARN and _CRITICAL of <dispatch/source.h>, which one value can combine.
    public static string NameOf(uint value)
    {
        string[] names = [.. new[] { (Flag: 1U, Name: "normal"), (Flag: 2U, Name: "warning"), (Flag: 4U, Name: "critical") }
            .Where(flag => (value & flag.Flag) != 0)
            .Select(flag => flag.Name)];
        return names.Length == 0 ? "unknown" : string.Join(" and ", names);
    }

    private void Add(string[] parts)
    {
        if (parts.Length < 3 || !Number(parts[1], out var milliseconds))
        {
            return;
        }

        switch (parts[0])
        {
            case "r" when parts.Length == 8
                && Number(parts[2], out var footprint)
                && Number(parts[3], out var available)
                && long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var written)
                && Number(parts[5], out var cost)
                && int.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out var pressure)
                && int.TryParse(parts[7], NumberStyles.None, CultureInfo.InvariantCulture, out var thermal):
                _readings.Add(new(milliseconds, footprint, available, written, cost, (MemoryPressure)pressure, (ThermalState)thermal));
                break;
            case "p" when uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var value):
                _reports.Add((milliseconds, value));
                break;
            case "n":
                _notes.Add((milliseconds, string.Join(' ', parts[2..])));
                break;
            case "end":
                End = (milliseconds, string.Join(' ', parts[2..]));
                break;
            default:
                break;
        }
    }

    // The first reading's limit, and each later one that differs, as when Game Mode comes or goes.
    private List<string> Limits()
    {
        var limits = new List<string>();
        var current = double.NegativeInfinity;
        foreach (var reading in _readings.Where(reading => reading.AvailableMebibytes > 0))
        {
            if (Math.Abs(reading.LimitMebibytes - current) > LimitChange)
            {
                current = reading.LimitMebibytes;
                limits.Add(limits.Count == 0
                    ? Invariant($"{current:F0} MiB")
                    : Invariant($"{current:F0} MiB from {Seconds(reading.Milliseconds)}"));
            }
        }

        return limits;
    }

    // When the run first passed a point, and how long before its last reading that was. A run that began past
    // it did not pass it.
    private void AddPassed(List<string> text, string point, Func<MemoryRunReading, bool> isPast)
    {
        var index = _readings.FindIndex(reading => isPast(reading));
        if (index > 0)
        {
            var passed = _readings[index].Milliseconds;
            text.Add($"Passed {point} at {Seconds(passed)}, {Seconds(_readings[^1].Milliseconds - passed)} before the last reading.");
        }
    }

    private string HeadroomAt(double milliseconds)
    {
        var index = _readings.FindLastIndex(reading => reading.Milliseconds <= milliseconds);
        return index < 0 ? string.Empty : Invariant($", with {_readings[index].AvailableMebibytes:F0} MiB left");
    }

    private static bool Number(string text, out double value) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    private static string Seconds(double milliseconds) => Invariant($"{milliseconds / 1000:F2} s");

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
