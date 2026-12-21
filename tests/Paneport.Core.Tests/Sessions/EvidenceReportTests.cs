// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S5.0.2: the diagnostics export holds nothing that C-0012 section 4 forbids, and nothing else
// changes. Every planted value is put together at run time, so that the repository holds none.
public sealed class EvidenceReportTests
{
    private const string DeviceName = "Quillfeather";
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private static readonly string s_container = "/private/var/" + "mobile/Containers/Data/Application/9F1C2D3E-4B5A-4C6D-8E7F-0123456789AB";
    private static readonly string s_bundle = "/private/var/" + "containers/Bundle/Application/7A1B2C3D-0000-4000-8000-00000000AAAA/Paneport.app";
    private static readonly string s_udid = "00008140-" + "001A2B3C4D5E6F70";
    private static readonly string s_team = "AB12CD34EF." + "org.sample.app";
    private static readonly string s_token = "eyJhbGciOiJI" + "UzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl";

    // Lines of the console of L4 and L5 as the program and the runtime write them, with the time
    // prefix that the console adds. None holds personal data.
    private static readonly string[] s_realLines =
    [
        "[00:00.0] console: Session started.",
        "[00:00.2] console: Process started.",
        "[00:01.0] runtime: jit pool: 4 regions, 1 for images",
        "[00:01.4] runtime: address space: max_address 0x7ffffffeffff reserved 0x140000000 size 0x10000000",
        "[00:01.9] host: address map: max_address 0x7ffffffeffff",
        "[00:02.1] console: hello from an x86-64 build",
        "[00:02.5] cpu: vendor GenuineIntel sse sse2",
        "[00:03.0] checksum: 0x5e75a40f80343ce2 (expected 0x5e75a40f80343ce2), 412.7 MiB/s",
        "[00:03.1] seh: 3 handlers pass",
        "[00:03.2] threads: 4 threads pass",
        "[00:04.0] d3d11_triangle: an x86-64 build",
        "[00:04.2] info: window 1170x2532",
        "[00:14.3] info: heartbeat after 10 seconds, 600 frames",
        "[00:24.3] info: heartbeat after 20 seconds, 1200 frames",
        "[00:30.0] runtime: jit pool: pool_vm_calls 12 pool_vm_failures 0 refusals 0 exec_pages_outside_pool 0 image_exec_pages_outside_pool 0 pool_pe_regions 1 pool_pe_refusals 0 pool_pe_code_bytes 163840 pool_pe_bytes 5242880",
        "[00:30.1] address map: max_address 0x7ffffffeffff wx 0 pool_max_writable 8192 pool_kept_max_writable 8100 pool_kept_data_max_exec 0",
        "[00:30.2] info: frames = 1800",
        "[00:30.3] info: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed",
        "[00:30.35] info: below 1 s: 1% low 59.1 fps, 1798 frames timed, 2 of 1 s or more left out, 137.0 s",
        "[00:30.4] result: pass",
        "[00:30.5] console: Process exited with exit code 0.",
        "[00:30.6] console: Session ended.",
    ];

    private static readonly DateTimeOffset s_made = new(2026, 12, 13, 10, 20, 30, TimeSpan.Zero);

    private readonly PersonalDataRedactor _redactor = new([DeviceName]);

    [Fact]
    public void RealConsoleLinesOfL4AndL5AreUnchanged()
    {
        var lines = ConsoleOf(Build(Evidence(s_realLines)));

        Assert.Equal(s_realLines, lines);
    }

    // A line of the system's log, which reached descriptor 2 of a test build and was shown as the
    // runtime's, loses its prefix: the local time with its zone, the process's name and its ids.
    [Fact]
    public void ASystemLogPrefixOfACapturedLineIsRemoved()
    {
        string[] console =
        [
            "[00:40.0] runtime: stderr: err:virtual:virtual_setup_exception stack overflow",
            "[01:44.2] runtime: stderr: 2026-12-18 17:45:12.345678+1100 Paneport[612:34567] [UIKit] share sheet closed",
        ];

        var lines = ConsoleOf(Build(Evidence(console)));

        Assert.Equal(
            [console[0], "[01:44.2] runtime: stderr: [UIKit] share sheet closed"],
            lines);
    }

    [Fact]
    public void PlantedValuesAreGoneAndEveryOtherLineStays()
    {
        string[] planted =
        [
            $"[00:05.0] runtime: opened {s_container}/Library/Application Support/Paneport/save.dat",
            $"[00:05.1] host: the device {DeviceName} reported in",
            $"[00:05.2] host: udid {s_udid}",
            $"[00:05.3] runtime: signed by {s_team}",
            $"[00:05.4] host: Authorization: Bearer {s_token}",
            $"[00:05.5] host: access token: {s_token}",
        ];
        var console = s_realLines.Take(5).Concat(planted).Concat(s_realLines.Skip(5)).ToArray();
        var evidence = Evidence(console) with
        {
            Device = [new DiagnosticsRow("Model", "iPhone15,2"), new DiagnosticsRow("Unique device ID", s_udid)],
            Host = [new DiagnosticsRow("Loaded from", $"{s_bundle}/Frameworks/Paneport.Host.framework")],
            Folders = [(s_container, "container"), (s_bundle, "bundle")],
        };

        var text = Build(evidence);

        foreach (var value in new[] { s_udid, DeviceName, s_team, s_token, "9F1C2D3E", "7A1B2C3D", "AB12CD34EF", "/private/var", "/var/mobile" })
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
        }

        var lines = ConsoleOf(text);
        Assert.Equal(console.Length, lines.Count);
        for (var index = 0; index < console.Length; index++)
        {
            if (!planted.Contains(console[index]))
            {
                Assert.Equal(console[index], lines[index]);
            }
        }

        Assert.Contains("[00:05.0] runtime: opened container/Library/Application Support/Paneport/save.dat", lines);
        Assert.Contains("Loaded from: bundle/Frameworks/Paneport.Host.framework", text.Split('\n'));
        Assert.Contains("Model: iPhone15,2", text.Split('\n'));
    }

    // iOS names one folder in two ways, and the app and a line of the runtime may differ in it.
    [Theory]
    [InlineData("", "/private")]
    [InlineData("/private", "")]
    [InlineData("", "")]
    [InlineData("/private", "/private")]
    public void AFolderIsFoundInEitherSpelling(string given, string written)
    {
        var place = s_container["/private".Length..];
        var evidence = Evidence([$"runtime: open {written}{place}/Library/Caches/x"]) with { Folders = [(given + place, "container")] };

        Assert.Equal(["runtime: open container/Library/Caches/x"], ConsoleOf(EvidenceReport.Build(evidence, new PersonalDataRedactor([]))));
    }

    [Fact]
    public void FindingAddressesAndTheCommitSurvive()
    {
        var scan = new RegionScan(
            Regions: 812,
            Findings: 1,
            Ranges: [new RegionRange(0x16ee4c000UL, 16384, "rwx", "rwx")],
            MaximumAllowsBoth: 3,
            MaximumAllowsBothBytes: 1048576);
        var evidence = Evidence([]) with
        {
            Build = [new DiagnosticsRow("Commit", Commit), new DiagnosticsRow("Version", "0.5.0")],
            Scans = [new ScanEntry(s_made, TimeSpan.FromSeconds(192.4), "timer", scan, null)],
        };

        var text = Build(evidence);

        Assert.Contains("Commit: " + Commit, text.Split('\n'));
        Assert.Contains("  finding: 0x16ee4c000, 16384 bytes, protection rwx, maximum rwx", text.Split('\n'));
        Assert.Contains("Distinct W+X mappings found (by current protection): 1", text.Split('\n'));
        Assert.Contains("Findings summed over all scans: 1", text.Split('\n'));
    }

    [Fact]
    public void TextHasLineFeedsOnlyAndAllSectionsInOrder()
    {
        var text = Build(Evidence(s_realLines));

        Assert.DoesNotContain('\r', text);
        string[] titles =
        [
            "Paneport diagnostics export", "== Build ==", "== Device ==", "== Entitlements ==", "== Native host ==",
            "== JIT ==", "== Run summary ==", "== Frames ==", "== Scans ==", "== Life cycle ==",
            "== Memory and thermal ==", "== Console output ==", "== To fill in by hand ==",
        ];
        var last = -1;
        foreach (var title in titles)
        {
            var at = text.IndexOf(title, StringComparison.Ordinal);
            Assert.True(at > last, title);
            last = at;
        }

        Assert.Contains("Made: 2026-12-13T10:20:30Z", text, StringComparison.Ordinal);
        Assert.EndsWith("Game Mode: \n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void JitSectionHoldsTheFiguresTheTimelineAndTheDetach()
    {
        var evidence = Evidence([]) with
        {
            Jit = new JitStatus(JitState.Ready, JitFailure.None, true, false, true, false, 512, 512, 4, 4, 1000, 2000, 300, 400, 500, 3200),
            JitTimeline =
            [
                new JitTimelineEntry(s_made.AddSeconds(-60), JitState.Requesting),
                new JitTimelineEntry(s_made.AddSeconds(-50), JitState.Ready),
            ],
            DetachedAt = s_made.AddSeconds(-52),
        };

        var lines = Build(evidence).Split('\n');

        Assert.Contains("Pool requested: 512 MiB", lines);
        Assert.Contains("Pool granted: 512 MiB", lines);
        Assert.Contains("Time in Verifying: 500 ms", lines);
        Assert.Contains("Authorization time: 3200 ms", lines);
        Assert.Contains("10:19:30.0 Requesting", lines);
        Assert.Contains("10:19:40.0 Ready", lines);
        Assert.Contains("Debugger detached: 2026-12-13T10:19:38Z", lines);
    }

    [Fact]
    public void FramesAreReadFromTheProgramsLines()
    {
        var lines = Build(Evidence(s_realLines)).Split('\n');

        Assert.Contains("Heartbeats: 2", lines);
        Assert.Contains("First heartbeat: after 10 s, 600 frames", lines);
        Assert.Contains("Last heartbeat: after 20 s, 1200 frames, at 00:24.3 since the detach", lines);
        Assert.Contains("Frames at the end: 1800", lines);
        Assert.Contains("Timing: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed", lines);
        Assert.Contains("Timing below 1 s: 1% low 59.1 fps, 1798 frames timed, 2 of 1 s or more left out, 137.0 s", lines);
    }

    [Fact]
    public void TheBelowOneSecondLineOfARunWithoutShortFramesIsReadWhole()
    {
        string[] swapped =
        [
            .. s_realLines.Select(line => line.Contains("info: below 1 s:", StringComparison.Ordinal)
                ? "[00:30.35] info: below 1 s: no frame, 3 frames of 1 s or more left out, 9.0 s"
                : line),
        ];

        var lines = Build(Evidence(swapped)).Split('\n');

        Assert.Contains("Timing: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed", lines);
        Assert.Contains("Timing below 1 s: no frame, 3 frames of 1 s or more left out, 9.0 s", lines);
    }

    [Fact]
    public void TheWhileActiveLineWithHiddenFramesIsReadWhole()
    {
        var lines = Build(Evidence(WithWhileActive(
            "[00:30.36] info: while active, median 60.0 fps, 1% low 58.9 fps, 1700 frames timed; 100 frames and 12.5 s hidden in 2 inactive periods"))).Split('\n');

        Assert.Contains("Timing: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed", lines);
        Assert.Contains("Timing below 1 s: 1% low 59.1 fps, 1798 frames timed, 2 of 1 s or more left out, 137.0 s", lines);
        Assert.Contains("Timing while active: median 60.0 fps, 1% low 58.9 fps, 1700 frames timed; 100 frames and 12.5 s hidden in 2 inactive periods", lines);
    }

    [Fact]
    public void TheWhileActiveLineWithoutHiddenFramesIsReadWhole()
    {
        var lines = Build(Evidence(WithWhileActive(
            "[00:30.36] info: while active, median 60.0 fps, 1% low 58.7 fps, 1800 frames timed; 0 frames and 0.0 s hidden in 0 inactive periods"))).Split('\n');

        Assert.Contains("Timing while active: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed; 0 frames and 0.0 s hidden in 0 inactive periods", lines);
    }

    [Fact]
    public void TheWhileActiveLineOfARunWithNoTimedFrameIsReadWhole()
    {
        var lines = Build(Evidence(WithWhileActive(
            "[00:30.36] info: while active, no frame timed; 1800 frames and 30.0 s hidden in 1 inactive periods"))).Split('\n');

        Assert.Contains("Timing while active: no frame timed; 1800 frames and 30.0 s hidden in 1 inactive periods", lines);
    }

    [Fact]
    public void AnExportWithoutTheWhileActiveLineSaysSoAndKeepsTheOtherRows()
    {
        var lines = Build(Evidence(s_realLines)).Split('\n');

        Assert.Contains("Timing: median 60.0 fps, 1% low 58.7 fps, 1800 frames timed", lines);
        Assert.Contains("Timing below 1 s: 1% low 59.1 fps, 1798 frames timed, 2 of 1 s or more left out, 137.0 s", lines);
        Assert.Contains("Timing while active: not reported", lines);
    }

    [Fact]
    public void TheWhileActiveLineIsNotTakenForTheAllFramesLine()
    {
        // Only the new line is in the export: the all-frames row stays empty.
        string[] only = [.. s_realLines.Where(line => !line.Contains("info: median", StringComparison.Ordinal)),
            "[00:30.36] info: while active, median 60.0 fps, 1% low 58.9 fps, 1700 frames timed; 100 frames and 12.5 s hidden in 2 inactive periods"];

        var lines = Build(Evidence(only)).Split('\n');

        Assert.Contains("Timing: not reported", lines);
        Assert.Contains("Timing while active: median 60.0 fps, 1% low 58.9 fps, 1700 frames timed; 100 frames and 12.5 s hidden in 2 inactive periods", lines);
    }

    private static string[] WithWhileActive(string line) =>
    [
        .. s_realLines.SelectMany(entry => entry.Contains("info: below 1 s:", StringComparison.Ordinal) ? new[] { entry, line } : new[] { entry }),
    ];

    [Fact]
    public void WithoutTheProgramsLinesTheReportSaysSo()
    {
        var text = Build(Evidence(["[00:01.0] console: Session started."]));

        Assert.Contains("The program reported no frames.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ScansListFailuresInTheCountsAndEveryRangeOfAFinding()
    {
        var clean = new RegionScan(800, 0, [], 3, 1048576);
        var dirty = new RegionScan(801, 20, [new RegionRange(0x10000UL, 4096, "rwx", "rwx"), new RegionRange(0x20000UL, 4096, "rwx", "rwx")], 3, 1048576);
        var evidence = Evidence([]) with
        {
            Scans =
            [
                new ScanEntry(s_made, null, "JIT state Requesting", clean, null),
                new ScanEntry(s_made.AddSeconds(10), TimeSpan.FromSeconds(10), "timer", dirty, null),
                new ScanEntry(s_made.AddSeconds(20), TimeSpan.FromSeconds(20), "timer", null, "the host refused"),
            ],
        };

        var lines = Build(evidence).Split('\n');

        Assert.Contains("Scans: 3", lines);
        Assert.Contains("Distinct W+X mappings found (by current protection): 20", lines);
        Assert.Contains("Findings summed over all scans: 20", lines);
        Assert.Contains("Failed scans: 1", lines);
        Assert.Contains("10:20:30.0 UTC | before the detach | JIT state Requesting | regions 800 | findings 0 | maximum allows both: 3 regions, 1048576 bytes", lines);
        Assert.Contains("10:20:40.0 UTC | +00:10.0 since detach | timer | regions 801 | findings 20 | maximum allows both: 3 regions, 1048576 bytes", lines);
        Assert.Contains("  finding: 0x20000, 4096 bytes, protection rwx, maximum rwx", lines);
        Assert.Contains("  18 more findings were counted and not listed", lines);
        Assert.Contains("10:20:50.0 UTC | +00:20.0 since detach | timer | failed: the host refused", lines);
    }

    // The same mapping seen by every scan is one mapping; the sum counts each sighting.
    [Fact]
    public void ScansGiveTheDistinctMappingsAndTheSumOfTheFindingsEachWithItsOwnLabel()
    {
        var range = new RegionRange(0x10000UL, 4096, "rwx", "rwx");
        var other = new RegionRange(0x20000UL, 4096, "rwx", "rwx");
        var evidence = Evidence([]) with
        {
            Scans =
            [
                new ScanEntry(s_made, null, "a", new RegionScan(10, 1, [range], 0, 0), null),
                new ScanEntry(s_made, null, "b", new RegionScan(10, 1, [range], 0, 0), null),
                new ScanEntry(s_made, null, "c", new RegionScan(10, 2, [range, other], 0, 0), null),
                new ScanEntry(s_made, null, "d", null, "the host refused"),
            ],
        };

        var lines = Build(evidence).Split('\n');

        Assert.Contains("Distinct W+X mappings found (by current protection): 2", lines);
        Assert.Contains("Findings summed over all scans: 4", lines);
        Assert.Contains("Failed scans: 1", lines);
    }

    // The moments of the run and of other notes lie between the two of a trip to the background.
    [Fact]
    public void ATripToTheBackgroundEndsOnlyWhereTheAppReturned()
    {
        var evidence = Evidence([]) with
        {
            Moments =
            [
                new MomentEntry(s_made.AddSeconds(-100), TimeSpan.FromSeconds(50), "entered the background"),
                new MomentEntry(s_made.AddSeconds(-90), TimeSpan.FromSeconds(60), "run ended"),
                new MomentEntry(s_made.AddSeconds(-80), TimeSpan.FromSeconds(70), "attaching the display again failed"),
                new MomentEntry(s_made.AddSeconds(-70), TimeSpan.FromSeconds(80), "returned to the foreground"),
                new MomentEntry(s_made.AddSeconds(-20), TimeSpan.FromSeconds(130), "run began"),
            ],
        };

        var lines = Build(evidence).Split('\n');

        Assert.Contains("10:18:50.0 UTC | +00:50.0 since detach | entered the background | in the background for 30.0 s", lines);
        Assert.Contains("10:19:00.0 UTC | +01:00.0 since detach | run ended", lines);
        Assert.Contains("10:20:10.0 UTC | +02:10.0 since detach | run began", lines);
    }

    [Fact]
    public void LifeCycleSaysHowLongEachTripToTheBackgroundLasted()
    {
        var evidence = Evidence([]) with
        {
            Moments =
            [
                new MomentEntry(s_made.AddSeconds(-100), TimeSpan.FromSeconds(50), "entered the background"),
                new MomentEntry(s_made.AddSeconds(-70), TimeSpan.FromSeconds(80), "returned to the foreground"),
                new MomentEntry(s_made.AddSeconds(-20), TimeSpan.FromSeconds(130), "entered the background"),
            ],
        };

        var lines = Build(evidence).Split('\n');

        Assert.Contains("10:18:50.0 UTC | +00:50.0 since detach | entered the background | in the background for 30.0 s", lines);
        Assert.Contains("10:19:20.0 UTC | +01:20.0 since detach | returned to the foreground", lines);
        Assert.Contains("10:20:10.0 UTC | +02:10.0 since detach | entered the background | in the background until the export, 20.0 s", lines);
    }

    [Fact]
    public void MemorySectionHoldsThePeakAndOneSampleInTenSeconds()
    {
        var samples = Enumerable.Range(0, 31)
            .Select(second => new MemorySample(
                TimeSpan.FromSeconds(second),
                new MemoryBudget(4096UL << 20, (4096UL - (uint)second) << 20, (uint)(second == 17 ? 3000 : 1000 + second) * (1UL << 20), false),
                second > 20 ? ThermalState.Fair : ThermalState.Nominal))
            .ToArray();

        var text = Build(Evidence([]) with { Memory = samples });
        var lines = text.Split('\n');

        Assert.Contains("Peak footprint: 3000 MiB at 00:17.0 into the timeline, limit 4096 MiB", lines);
        Assert.Contains("Highest thermal state: fair", lines);
        Assert.Contains("00:00.0 | footprint 1000 MiB | available 4096 MiB | limit 4096 MiB | thermal nominal", lines);
        Assert.Contains("00:10.0 | footprint 1010 MiB | available 4086 MiB | limit 4096 MiB | thermal nominal", lines);
        Assert.Contains("00:30.0 | footprint 1030 MiB | available 4066 MiB | limit 4096 MiB | thermal fair", lines);
        Assert.Equal(4, lines.Count(line => line.Contains(" | footprint ", StringComparison.Ordinal)));
    }

    // The extremes of every sample that the monitor took stand in the report; the kept samples hold about one in ten seconds.
    [Fact]
    public void MemorySectionTakesThePeakAndTheHottestStateFromTheWatchWhenItKnowsThem()
    {
        var kept = Enumerable.Range(0, 3)
            .Select(second => new MemorySample(
                TimeSpan.FromSeconds(second * 10),
                new MemoryBudget(4096UL << 20, 3000UL << 20, 1000UL << 20, false),
                ThermalState.Nominal))
            .ToArray();
        var peak = new MemorySample(TimeSpan.FromSeconds(13), new MemoryBudget(4096UL << 20, 500UL << 20, 3500UL << 20, false), ThermalState.Serious);

        var lines = Build(Evidence([]) with { Memory = kept, PeakMemory = peak, HighestThermal = ThermalState.Critical }).Split('\n');

        Assert.Contains("Peak footprint: 3500 MiB at 00:13.0 into the timeline, limit 4096 MiB", lines);
        Assert.Contains("Highest thermal state: critical", lines);
        Assert.Equal(3, lines.Count(line => line.Contains(" | footprint ", StringComparison.Ordinal)));

        // Without kept samples the watch's extremes alone still make the section.
        var alone = Build(Evidence([]) with { PeakMemory = peak, HighestThermal = ThermalState.Serious }).Split('\n');
        Assert.Contains("Peak footprint: 3500 MiB at 00:13.0 into the timeline, limit 4096 MiB", alone);
        Assert.Contains("Highest thermal state: serious", alone);
    }

    // What the device's redactor really gets: the generic name "iPhone", the re-signed bundle
    // identifier as AltStore writes it (the original identifier, a dot and the team identifier),
    // and a host name. A team prefix in front of the known identifier must still go.
    [Fact]
    public void ATeamPrefixInFrontOfAKnownBundleIdentifierGoesAndTheGenericNameStays()
    {
        var team = "AB12CD34" + "EF";
        var resigned = "org.sample.app." + team;
        var host = "Tamsins-" + "Laptop.local";
        var redactor = new PersonalDataRedactor(["iPhone", resigned, host]);
        var evidence = Evidence([$"[00:05.0] runtime: signed {team}.{resigned} by {host}", "[00:05.1] host: model iPhone15,2"]) with
        {
            Device = [new DiagnosticsRow("Name", "iPhone"), new DiagnosticsRow("Bundle identifier", resigned)],
        };

        var text = EvidenceReport.Build(evidence, redactor);

        foreach (var value in new[] { team, resigned, "org.sample.app", host, "Tamsins" })
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Name: iPhone", text.Split('\n'));
        Assert.Contains("[00:05.0] runtime: signed <team>.<redacted> by <redacted>", text.Split('\n'));
        Assert.Contains("[00:05.1] host: model iPhone15,2", text.Split('\n'));
    }

    private string Build(RunEvidence evidence) => EvidenceReport.Build(evidence, _redactor);

    private static RunEvidence Evidence(IReadOnlyList<string> console) => new()
    {
        MadeAt = s_made,
        Build = [new DiagnosticsRow("Commit", Commit)],
        Device = [new DiagnosticsRow("Model", "iPhone15,2")],
        Entitlements = [new DiagnosticsRow("get-task-allow", "true")],
        Host = [new DiagnosticsRow("Host version", "1.14")],
        Console = console,
    };

    // The lines between the console's title and the next one.
    private static List<string> ConsoleOf(string text)
    {
        var lines = text.Split('\n').SkipWhile(line => line != "== Console output ==").Skip(1)
            .TakeWhile(line => line != "== To fill in by hand ==").ToList();

        // The blank line that opens the next section.
        lines.RemoveAt(lines.Count - 1);
        return lines;
    }
}
