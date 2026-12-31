// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Sessions;

/// <summary>
/// Makes the text of the diagnostics export of the device test flavor (S5.0.2) from what the app
/// read, so that recelilious can paste it into an evidence record (C-0012 section 4). The text holds
/// none of what that section forbids.
/// </summary>
public static partial class EvidenceReport
{
    private const string Utc = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private const string UtcClock = "HH:mm:ss.f";
    private static readonly TimeSpan s_memoryStep = TimeSpan.FromSeconds(10);
    private static readonly string[] s_notEntering = ["foreground", "returned", "left", "from", "active", "resumed"];
    private static readonly string[] s_returned = ["foreground", "returned", "resumed"];

    /// <summary>Makes the text of an export.</summary>
    /// <param name="evidence">What the app read.</param>
    /// <param name="redactor">Removes the personal data.</param>
    /// <returns>The text, with line feeds as line ends.</returns>
    public static string Build(RunEvidence evidence, PersonalDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(redactor);

        var text = new StringBuilder();
        AppendHeader(text, evidence);
        AppendRows(text, "Build", evidence.Build);
        AppendRows(text, "Device", evidence.Device);
        AppendRows(text, "Entitlements", evidence.Entitlements);
        AppendRows(text, "Native host", evidence.Host);
        AppendJit(text, evidence);
        AppendRows(text, "Run summary", evidence.Summary, "No run was made in this launch.");
        AppendFrames(text, evidence);
        AppendScans(text, evidence);
        AppendLifeCycle(text, evidence);
        AppendMemory(text, evidence);
        AppendConsole(text, evidence);
        AppendByHand(text);

        // The folders first, so that a path of the app's own becomes a relative one with its name
        // ("container/Library/...") and the lines that name a place stay readable. What is left goes
        // through RedactReport and not through Redact: it works line by line, and it keeps the commit
        // line as it is, which Redact would take for a key. The addresses of the findings are at most
        // 16 hexadecimal digits long and are not touched. A line must never change in a way that
        // matters when it holds no personal data; EvidenceReportTests checks the lines of L4 and L5.
        return redactor.RedactReport(MakeRelative(text.ToString(), evidence.Folders));
    }

    private static void AppendHeader(StringBuilder text, RunEvidence evidence)
    {
        text.Append("Paneport diagnostics export\n");
        text.Append("Made: ").Append(evidence.MadeAt.UtcDateTime.ToString(Utc, CultureInfo.InvariantCulture)).Append('\n');
    }

    private static void AppendRows(StringBuilder text, string title, IReadOnlyList<DiagnosticsRow> rows, string? none = null)
    {
        Section(text, title);
        if (rows.Count == 0)
        {
            text.Append(none ?? "Nothing was read.").Append('\n');
            return;
        }

        foreach (var row in rows)
        {
            text.Append(row.Label).Append(": ").Append(row.Value).Append('\n');
        }
    }

    private static void Section(StringBuilder text, string title) => text.Append('\n').Append("== ").Append(title).Append(" ==\n");

    private static void AppendJit(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "JIT");
        if (evidence.Jit is not { } jit)
        {
            text.Append("The host could not tell.\n");
        }
        else
        {
            text.Append("State: ").Append(jit.State).Append('\n');
            if (jit.Failure != JitFailure.None)
            {
                text.Append("Failure: ").Append(jit.Failure).Append('\n');
            }

            text.Append("Debugged since launch: ").Append(YesNo(jit.DebuggedSinceLaunch)).Append('\n');
            text.Append("Debugger attached now: ").Append(YesNo(jit.AttachedNow)).Append('\n');
            text.Append("Enabler opened by this launch: ").Append(YesNo(jit.EnablerOpened)).Append('\n');
            text.Append("Foreign debugger: ").Append(YesNo(jit.ForeignDebugger)).Append('\n');
            text.Append(CultureInfo.InvariantCulture, $"Pool requested: {jit.RequestedMiB} MiB\n");
            text.Append(CultureInfo.InvariantCulture, $"Pool granted: {jit.PoolMiB} MiB\n");
            text.Append(CultureInfo.InvariantCulture, $"Regions mapped: {jit.RegionsMapped} of {jit.RegionsPlanned}\n");
            text.Append(CultureInfo.InvariantCulture, $"Time in the current state: {jit.InStateMilliseconds} ms\n");
            text.Append(CultureInfo.InvariantCulture, $"Time in DebuggerAttached: {jit.DebuggerAttachedMilliseconds} ms\n");
            text.Append(CultureInfo.InvariantCulture, $"Time in Requesting: {jit.RequestingMilliseconds} ms\n");
            text.Append(CultureInfo.InvariantCulture, $"Time in WaitingDetach: {jit.WaitingDetachMilliseconds} ms\n");
            text.Append(CultureInfo.InvariantCulture, $"Time in Verifying: {jit.VerifyingMilliseconds} ms\n");
            text.Append(CultureInfo.InvariantCulture, $"Authorization time: {jit.AuthorizationMilliseconds} ms\n");
        }

        text.Append("Timeline (UTC):\n");
        if (evidence.JitTimeline.Count == 0)
        {
            text.Append("none\n");
        }

        foreach (var entry in evidence.JitTimeline)
        {
            text.Append(Clock(entry.Time)).Append(' ').Append(entry.State).Append('\n');
        }

        text.Append("Debugger detached: ")
            .Append(evidence.DetachedAt is { } at
                ? at.UtcDateTime.ToString(Utc, CultureInfo.InvariantCulture)
                : "no detach was seen")
            .Append('\n');
    }

    private static void AppendFrames(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "Frames");
        var beats = new List<(long Seconds, long Frames, string Since)>();
        long? final = null;
        string? timing = null;
        string? shortTiming = null;
        string? activeTiming = null;
        foreach (var line in evidence.Console)
        {
            if (Heartbeat().Match(line) is { Success: true } beat)
            {
                beats.Add((long.Parse(beat.Groups["seconds"].Value, CultureInfo.InvariantCulture),
                    long.Parse(beat.Groups["frames"].Value, CultureInfo.InvariantCulture),
                    beat.Groups["since"].Success ? beat.Groups["since"].Value : "unknown"));
            }
            else if (FrameCount().Match(line) is { Success: true } count)
            {
                final = long.Parse(count.Groups["frames"].Value, CultureInfo.InvariantCulture);
            }
            else if (BelowOneSecond().Match(line) is { Success: true } below)
            {
                shortTiming = below.Groups["text"].Value;
            }
            else if (WhileActive().Match(line) is { Success: true } active)
            {
                activeTiming = active.Groups["text"].Value;
            }
            else if (Timing().Match(line) is { Success: true } timed)
            {
                timing = string.Create(
                    CultureInfo.InvariantCulture,
                    $"median {timed.Groups["median"].Value} fps, 1% low {timed.Groups["low"].Value} fps, {timed.Groups["frames"].Value} frames timed");
            }
        }

        if (beats.Count == 0 && final is null && timing is null)
        {
            text.Append("The program reported no frames.\n");
            return;
        }

        if (beats.Count == 0)
        {
            text.Append("Heartbeats: none\n");
        }
        else
        {
            var first = beats[0];
            var last = beats[^1];
            text.Append(CultureInfo.InvariantCulture, $"Heartbeats: {beats.Count}\n");
            text.Append(CultureInfo.InvariantCulture, $"First heartbeat: after {first.Seconds} s, {first.Frames} frames\n");
            text.Append(CultureInfo.InvariantCulture, $"Last heartbeat: after {last.Seconds} s, {last.Frames} frames, at {last.Since} since the detach\n");
        }

        text.Append("Frames at the end: ").Append(final is { } frames ? frames.ToString(CultureInfo.InvariantCulture) : "not reported").Append('\n');
        text.Append("Timing: ").Append(timing ?? "not reported").Append('\n');
        text.Append("Timing below 1 s: ").Append(shortTiming ?? "not reported").Append('\n');
        text.Append("Timing while active: ").Append(activeTiming ?? "not reported").Append('\n');
    }

    private static void AppendScans(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "Scans");
        var failures = evidence.Scans.Count(entry => entry.Scan is null);
        var tally = FindingTally.Of(evidence.Scans);
        text.Append(CultureInfo.InvariantCulture, $"Scans: {evidence.Scans.Count}\n");
        text.Append(CultureInfo.InvariantCulture, $"Distinct W+X mappings found (by current protection): {tally.Distinct}\n");
        text.Append(CultureInfo.InvariantCulture, $"Findings summed over all scans: {tally.Total}\n");
        text.Append(CultureInfo.InvariantCulture, $"Failed scans: {failures}\n");
        foreach (var entry in evidence.Scans)
        {
            text.Append(Clock(entry.Time)).Append(" UTC | ").Append(Since(entry.SinceDetach)).Append(" | ").Append(entry.Reason);
            if (entry.Scan is not { } scan)
            {
                text.Append(" | failed: ").Append(entry.Failure ?? "no reason was given").Append('\n');
                continue;
            }

            text.Append(CultureInfo.InvariantCulture, $" | regions {scan.Regions} | findings {scan.Findings}");
            text.Append(CultureInfo.InvariantCulture, $" | maximum allows both: {scan.MaximumAllowsBoth} regions, {scan.MaximumAllowsBothBytes} bytes\n");
            foreach (var range in scan.Ranges)
            {
                text.Append(CultureInfo.InvariantCulture, $"  finding: 0x{range.Address:x}, {range.Size} bytes, protection {range.Protection}, maximum {range.MaximumProtection}\n");
            }

            if ((ulong)scan.Ranges.Count < scan.Findings)
            {
                text.Append(CultureInfo.InvariantCulture, $"  {scan.Findings - (ulong)scan.Ranges.Count} more findings were counted and not listed\n");
            }
        }
    }

    private static void AppendLifeCycle(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "Life cycle");
        if (evidence.Moments.Count == 0)
        {
            text.Append("No change of the life cycle was seen.\n");
            return;
        }

        for (var index = 0; index < evidence.Moments.Count; index++)
        {
            var moment = evidence.Moments[index];
            text.Append(Clock(moment.Time)).Append(" UTC | ").Append(Since(moment.SinceDetach)).Append(" | ").Append(moment.Text);

            // A trip to the background lasts until a moment whose text says that the app returned;
            // other moments between, such as "run ended", do not end it.
            if (EntersBackground(moment.Text))
            {
                var next = evidence.Moments.Skip(index + 1).FirstOrDefault(other => Returned(other.Text));
                if (next is null)
                {
                    var open = evidence.MadeAt - moment.Time;
                    text.Append(" | in the background until the export, ").Append(Length(open));
                }
                else
                {
                    text.Append(" | in the background for ").Append(Length(next.Time - moment.Time));
                }
            }

            text.Append('\n');
        }
    }

    // The words of the life-cycle texts that the run watch writes: "entered the background" starts a
    // trip, and "returned to the foreground" or the like ends it.
    private static bool EntersBackground(string text) =>
        text.Contains("background", StringComparison.OrdinalIgnoreCase)
        && !s_notEntering
            .Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static bool Returned(string text) =>
        s_returned.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static void AppendMemory(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "Memory and thermal");
        if (evidence.Memory.Count == 0 && evidence.PeakMemory is null)
        {
            text.Append("No sample was taken.\n");
            return;
        }

        // The extremes come from every sample that was taken when the watch knows them; the kept
        // list holds about one sample for each 10 seconds and can miss a peak between.
        var peak = evidence.PeakMemory ?? evidence.Memory.MaxBy(sample => sample.Budget.FootprintBytes);
        var hottest = evidence.HighestThermal ?? (evidence.Memory.Count > 0 ? evidence.Memory.Max(sample => sample.ThermalState) : ThermalState.Nominal);
        text.Append(CultureInfo.InvariantCulture, $"Peak footprint: {Mebibytes(peak.Budget.FootprintBytes)} MiB at {DetachClock.Text(peak.Elapsed)} into the timeline, limit {Mebibytes(peak.Budget.LimitBytes)} MiB\n");
        text.Append("Highest thermal state: ").Append(Thermal(hottest)).Append('\n');
        text.Append("Game Mode level reached: ").Append(YesNo(evidence.Memory.Any(sample => sample.Budget.GameModeLevelReached))).Append('\n');

        TimeSpan? last = null;
        foreach (var sample in evidence.Memory)
        {
            if (last is { } previous && sample.Elapsed - previous < s_memoryStep)
            {
                continue;
            }

            last = sample.Elapsed;
            text.Append(CultureInfo.InvariantCulture, $"{DetachClock.Text(sample.Elapsed)} | footprint {Mebibytes(sample.Budget.FootprintBytes)} MiB | available {Mebibytes(sample.Budget.AvailableBytes)} MiB | limit {Mebibytes(sample.Budget.LimitBytes)} MiB | thermal {Thermal(sample.ThermalState)}\n");
        }
    }

    private static void AppendConsole(StringBuilder text, RunEvidence evidence)
    {
        Section(text, "Console output");
        if (evidence.ConsoleLinesRemoved > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"{evidence.ConsoleLinesRemoved} older lines were no longer kept.\n");
        }

        if (evidence.Console.Count == 0)
        {
            text.Append("The console was empty.\n");
        }

        foreach (var line in evidence.Console)
        {
            // One line of the export per line of the console, even for a text that holds a line end.
            text.Append(line.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ')).Append('\n');
        }
    }

    private static void AppendByHand(StringBuilder text)
    {
        Section(text, "To fill in by hand");
        text.Append("Signing route (free or paid team): \n");
        text.Append("Sideloading tool and its version: \n");
        text.Append("StikDebug version: \n");
        text.Append("VPN app (Clash Mi or LocalDevVPN) and its version: \n");
        text.Append("Game Mode: \n");
    }

    // The longest folder first, so that one inside another does not leave the rest of the other.
    private static string MakeRelative(string text, IReadOnlyList<(string Folder, string Name)> folders)
    {
        foreach (var (folder, name) in folders
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Folder) && !string.IsNullOrWhiteSpace(pair.Name))
            .OrderByDescending(pair => pair.Folder.Length))
        {
            var trimmed = folder.TrimEnd('/', '\\');
            if (trimmed.Length == 0)
            {
                continue;
            }

            // iOS names the same place with and without "/private" in front, whichever of the two the
            // folder was given with.
            var place = trimmed.StartsWith("/private/", StringComparison.Ordinal) ? trimmed["/private".Length..] : trimmed;
            text = Regex.Replace(
                text,
                "(?:/private)?" + Regex.Escape(place) + @"(?![\p{L}\p{N}_.-])",
                name,
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2));
        }

        return text;
    }

    private static string Clock(DateTimeOffset time) => time.UtcDateTime.ToString(UtcClock, CultureInfo.InvariantCulture);

    private static string Since(TimeSpan? time) => time is { } span
        ? (span < TimeSpan.Zero ? "-" : "+") + DetachClock.Text(span.Duration()) + " since detach"
        : "before the detach";

    private static string Length(TimeSpan time) => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, time.TotalSeconds):0.0} s");

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string Thermal(ThermalState state) => state.ToString().ToLowerInvariant();

    private static ulong Mebibytes(ulong bytes) => bytes / (1024UL * 1024UL);

    // The program's own lines, after the time prefix "[mm:ss.f] " that the console adds.
    [GeneratedRegex(@"(?:^\[(?<since>\d+:\d\d\.\d)\] )?(?:\S+: )?info: heartbeat after (?<seconds>\d+) seconds, (?<frames>\d+) frames")]
    private static partial Regex Heartbeat();

    [GeneratedRegex(@"info: frames = (?<frames>\d+)\s*$")]
    private static partial Regex FrameCount();

    // The second 1% low, over the frames of less than a second, with the frames it leaves out.
    [GeneratedRegex(@"info: below 1 s: (?<text>.+?)\s*$")]
    private static partial Regex BelowOneSecond();

    // The third line, over the frames that the program was active for, with the frames it leaves out.
    // Its text starts with "no frame timed" when every frame was hidden.
    [GeneratedRegex(@"info: while active, (?<text>.+?)\s*$")]
    private static partial Regex WhileActive();

    [GeneratedRegex(@"info: median (?<median>\d+(?:\.\d+)?) fps, 1% low (?<low>\d+(?:\.\d+)?) fps, (?<frames>\d+) frames timed")]
    private static partial Regex Timing();
}
