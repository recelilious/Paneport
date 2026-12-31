// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What the summary tool says about where the long frames were and why a session failed
// (docs/design/session-flow.md section 9), on records made by hand.
public sealed class SessionTimelineTests
{
    private const double Sixtieth = 1000.0 / 60;

    [Fact]
    public void LongFramesAreFoundWhereTheyWereAndNamedWithWhatWasNear()
    {
        var record = new Record();
        var session = record.Play(
            from: 3.2,
            until: 240,
            planted: new() { [90] = 850, [150] = 300, [200] = 120 },
            thermal: time => time < 150.5 ? "nominal" : "fair",
            lines: [(91, "information", "runtime", "jit code: range 3 process 20 bytes 1048576 live_ranges 3 live_bytes 3145728 threads 2 ms 900")]);
        var report = record.Read();

        var frames = report.Timeline.Place();
        foreach (var (time, length) in session.Planted)
        {
            var frame = Assert.Single(frames, frame => Math.Abs(frame.Milliseconds - length) < 0.001);
            Assert.InRange(frame.Start, time - 0.020, time + 0.020);
        }

        var text = report.LongFrames();
        Assert.StartsWith("First frame: 3.2 s after the session's start.\n", text, StringComparison.Ordinal);
        var jit = Item(text, "850.0 ms");
        var thermal = Item(text, "300.0 ms");
        var alone = Item(text, "120.0 ms");
        Assert.Contains("ms at 0:01:30.", jit, StringComparison.Ordinal);
        Assert.Contains("jit code: range 3", jit, StringComparison.Ordinal);
        Assert.DoesNotContain("thermal", jit, StringComparison.Ordinal);
        Assert.Contains("thermal: nominal -> fair", thermal, StringComparison.Ordinal);
        Assert.DoesNotContain("jit code", thermal, StringComparison.Ordinal);
        Assert.Contains("nothing recorded within 2 s", alone, StringComparison.Ordinal);
        Assert.True(text.IndexOf("850.0 ms", StringComparison.Ordinal) < text.IndexOf("300.0 ms", StringComparison.Ordinal));
    }

    // The memory is read every second while no frame ends; the long frame is written after them.
    [Fact]
    public void AStallThatReadingsPassKeepsTheFramesInPlace()
    {
        var record = new Record();
        var session = record.Play(from: 1, until: 30, planted: new() { [10] = 5000, [20] = 200 });

        var frames = record.Read().Timeline.Place();

        foreach (var (time, length) in session.Planted)
        {
            var frame = Assert.Single(frames, frame => Math.Abs(frame.Milliseconds - length) < 0.001);
            Assert.InRange(frame.Start, time - 0.020, time + 0.020);
        }
    }

    [Fact]
    public void FramesLieRightAfterATripAndAfterLostPresents()
    {
        var record = new Record();
        record.Play(from: 2, until: 20);
        record.App(20, "inactive").App(50, "active");
        record.Play(from: 50.3, until: 80);

        // Ten seconds of presents are lost: nothing marks it.
        record.Play(from: 90, until: 95);
        var after = record.Play(from: 95, until: 120, planted: new() { [100] = 400 }, continued: true);
        var report = record.Read();

        var frames = report.Timeline.Place();
        var frame = Assert.Single(frames, frame => frame.Milliseconds > 100);
        Assert.InRange(frame.Start, after.Planted[0].Time - 0.020, after.Planted[0].Time + 0.020);
        Assert.InRange(frames.First(frame => frame.Start > 40).Start, 50.28, 50.32);
        Assert.InRange(frames[^1].Start, 119.9, 120);
        var text = report.LongFrames();
        Assert.Contains("400.0 ms at 0:01:40.0", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFramesLineThatSaysItsTimeIsPlacedByIt()
    {
        var record = new Record()
            .Line(new { type = "frames", s = 100.5, ms = (double[])[16, 900, 16] })
            .Memory(400)
            .Line(new { type = "frames", s = 500, ms = (double[])[30] });

        var frames = record.Read().Timeline.Place();

        Assert.Equal([100.5, 100.516, 101.416, 500], frames.Select(frame => Math.Round(frame.Start, 3)));
    }

    [Fact]
    public void ARecordWithoutFramesSaysOnlyThat()
    {
        var report = new Record().Memory(1).Read();

        Assert.Equal("No frames were reported.\n", report.LongFrames());
        Assert.Equal("None.\n", report.CapturedLines());
    }

    // A chain ends at the next line that has a time, or else follows the chain before it.
    [Fact]
    public void FramesWithoutAReadingArePlacedByTheNextTimeOrTheFramesBefore()
    {
        var record = new Record()
            .Frames(1000, 1000)
            .Log(30, "information", "host", "a line")
            .App(null, "active")
            .Frames(500, 500);

        var frames = record.Read().Timeline.Place();

        Assert.Equal([28, 29, 30, 30.5], frames.Select(frame => frame.Start));
    }

    [Fact]
    public void CountsAndSharesCoverTheSessionAndTheLastMeasurement()
    {
        var record = new Record()
            .Frames(200)
            .Measurement(1, "start")
            .Frames(30, 30)
            .Measurement(2, "end")
            .Measurement(3, "start")
            .Frames(25, 25.5, 40, 101)
            .Memory(4)
            .Measurement(5, "end")
            .Frames(16, 16, 16);
        var text = record.Read().LongFrames();

        Assert.Contains("| Frames | Whole session | Last measurement |", text, StringComparison.Ordinal);
        Assert.Contains("| longer than 25 ms | 6 (60.0%) | 3 (75.0%) |", text, StringComparison.Ordinal);
        Assert.Contains("| longer than 40 ms | 2 (20.0%) | 1 (25.0%) |", text, StringComparison.Ordinal);
        Assert.Contains("| longer than 100 ms | 2 (20.0%) | 1 (25.0%) |", text, StringComparison.Ordinal);
        Assert.Contains(", in the measurement\n", Item(text, "101.0 ms"), StringComparison.Ordinal);
        Assert.DoesNotContain("in the measurement", Item(text, "200.0 ms"), StringComparison.Ordinal);
    }

    [Fact]
    public void AtMostFiveLinesStandBelowAFrameAndRangesAndChangesComeFirst()
    {
        var record = new Record().Frames(100).Memory(10);
        for (var index = 0; index < 6; index++)
        {
            record.Log(10, "warning", "runtime", $"warning {index} " + new string('x', 300));
        }

        record.Log(11, "information", "runtime", "jit code: range 1 live_bytes 1");

        var item = Item(record.Read().LongFrames(), "100.0 ms");

        Assert.StartsWith("100.0 ms at 0:00:09.9\n  - jit code: range 1", item, StringComparison.Ordinal);
        Assert.Contains("  - and 2 more", item, StringComparison.Ordinal);
        Assert.Contains("x...\n", item, StringComparison.Ordinal);
        Assert.DoesNotContain("warning 4", item, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordAtItsLimitSaysFromWhenInformationLinesAreMissing()
    {
        Assert.Equal(SessionRecorder.MaxLogLines, SessionTimeline.RecordLogLines);
        var record = new Record().Frames(16).Memory(1);
        for (var index = 1; index < SessionRecorder.MaxLogLines; index++)
        {
            record.Log(2, "information", "host", "a line");
        }

        Assert.DoesNotContain("limit", record.Read().LongFrames(), StringComparison.Ordinal);

        record.Log(75, "information", "host", "the last");

        Assert.Contains(
            "limit of 4000 log lines: information lines, such as `jit code:`, are missing from 0:01:15.0 on.",
            record.Read().LongFrames(),
            StringComparison.Ordinal);
    }

    // A record of an older build could hold more lines of the game, and then none of them is missing.
    [Fact]
    public void ARecordWithAllLinesThatAGameMayHaveSaysSo()
    {
        const string Limit = "The record keeps 3000 lines that the game printed; those after 0:00:09 are missing.\n";
        Assert.Equal(SessionRecorder.MaxGuestLines, SessionTimeline.RecordGuestLines);
        var record = new Record();
        for (var index = 1; index < SessionRecorder.MaxGuestLines; index++)
        {
            record.Log(2, "information", "guestOutput", "a line");
        }

        Assert.DoesNotContain("keeps", record.Read().LogSummary(), StringComparison.Ordinal);

        record.Log(9, "information", "guestErrors", "the last").Log(10, "warning", "host", "a warning");
        Assert.Contains(Limit, record.Read().LogSummary(), StringComparison.Ordinal);

        record.Log(11, "information", "guestOutput", "a line of an older build");
        Assert.DoesNotContain("keeps", record.Read().LogSummary(), StringComparison.Ordinal);
    }

    [Fact]
    public void CapturedLinesAreCountedByClassAndMinute()
    {
        var record = new Record()
            .Captured(10, "0024:err:module:load one")
            .Captured(11, "0130:err:module:load one")
            .Captured(12, "err:   Failed to create a thing")
            .Captured(13, "0024:fixme:ntdll:thing stub")
            .Captured(14, "warn:  a warning of the layer")
            .Captured(15, "00d8:warn:seh:thing")
            .Captured(16, "info:  Using a thing")
            .Line(new { type = "log", s = 16, level = "warning", from = "runtime", text = "stderr: the rest", continuation = true })
            .Captured(200, "printed by Example.exe")
            .Captured(200, "5 lines dropped")
            .Captured(3700, "1234 lines left out")
            .Log(3700, "warning", "runtime", "not captured");

        var text = record.Read().CapturedLines();

        Assert.Contains("| 0:00 | 3 | 1 | 2 | 1 |\n| 0:03 | 0 | 0 | 0 | 1 |\n\n", text, StringComparison.Ordinal);
        Assert.Contains("The host left out 1234 lines and dropped 5.", text, StringComparison.Ordinal);
        Assert.Contains("the first 500 and the last 200", text, StringComparison.Ordinal);
        Assert.Contains("Most frequent messages:\n\n- 2 x err:module:load one\n", text, StringComparison.Ordinal);
        Assert.Equal(5, text.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
    }

    // The form of a failed start: every captured line has the level of a warning, and the end names no code.
    [Fact]
    public void AFailedStartShowsWhyTheGameDidNotStart()
    {
        const string Host = "The Windows process ended with exit code 3221225595 without a report of its start.";
        var record = new Record()
            .Captured(0.4, "0024:err:virtual:map_file_into_view unaligned shared mapping of D:\\Example.dll not supported")
            .Captured(0.4, "wine: cannot start \"D:\\Example.exe\" in single-process mode: c000007b")
            .Log(0.5, "warning", "host", Host)
            .Memory(30)
            .Line(new { type = "end", s = 30, reason = "The program could not start." });

        var summary = record.Read().LogSummary();

        Assert.StartsWith("Log lines: 3; errors: 0; warnings: 3; captured errors: 2\n", summary, StringComparison.Ordinal);
        Assert.Contains("End: The program could not start.\n", summary, StringComparison.Ordinal);
        Assert.Contains(
            "First errors:\n  0024:err:virtual:map_file_into_view unaligned shared mapping of D:\\Example.dll not supported\n"
            + "  wine: cannot start \"D:\\Example.exe\" in single-process mode: c000007b\n",
            summary,
            StringComparison.Ordinal);
        Assert.Contains(
            "  [0:00:00] host: The Windows process ended with exit code 3221225595 (0xC000007B) without a report of its start.\n",
            summary[summary.IndexOf("Last lines", StringComparison.Ordinal)..],
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3221225477L, "(exit code 3221225477, 0xC0000005)")]
    [InlineData(-1073741819L, "(exit code -1073741819, 0xC0000005)")]
    [InlineData(3L, "(exit code 3, 0x00000003)")]
    public void TheExitCodeIsAlsoHexadecimal(long code, string expected)
    {
        var summary = new Record().Line(new { type = "end", s = 1, reason = "Ended.", exitCode = code }).Read().LogSummary();

        Assert.Contains(expected, summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFirstTenErrorsAndTheLastTwentyLinesAreShown()
    {
        var record = new Record();
        for (var index = 0; index < 25; index++)
        {
            record.Log(index, "error", "host", $"failure {index}.");
        }

        var summary = record.Read().LogSummary();

        Assert.Contains("  failure 9.\n  and 15 more\n", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("host: failure 4.", summary, StringComparison.Ordinal);
        Assert.Contains("Last lines before the end:\n  [0:00:05] host: failure 5.\n", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCodePoolIsSummedUpFromItsLines()
    {
        var record = new Record()
            .Log(5, "information", "runtime", "jit pool: 4 regions, 1 for images")
            .Log(10, "information", "runtime", "jit code: range 1 process 20 bytes 1048576 live_ranges 1 live_bytes 1048576 threads 1 ms 0")
            .Log(70, "information", "runtime", "jit code: range 2 process 20 bytes 1048576 live_ranges 2 live_bytes 2097152 threads 1 ms 60000")
            .Log(80, "information", "runtime", "jit pool: regions 4 pool_fex_peak_bytes 1048576 pool_pe_slot_bytes 1048576 refusals 0")
            .Log(81, "information", "runtime", "jit pool: icache_flushes 7 icache_flush_bytes 70")
            .Log(90, "information", "runtime", "jit pool: regions 4 pool_fex_peak_bytes 3145728 pool_pe_slot_bytes 157286400 refusals 2 pool_pe_refusals 1");

        var summary = record.Read().LogSummary();

        Assert.Contains(
            "Code pool:\n  ranges handed out (`jit code:` lines): 2, the last at 0:01:10 with 2.0 MiB live\n"
            + "  pool_fex_peak_bytes: 3.0 MiB\n  pool_pe_slot_bytes: 150.0 MiB\n  refusals: 2\n  pool_pe_refusals: 1\n"
            + "  from the one of 2 `jit pool: regions` lines with the most pool_pe_slot_bytes\n",
            summary,
            StringComparison.Ordinal);
    }

    // A record that a crash cut short has no end, and members can be missing or integers.
    [Fact]
    public void ACutRecordWithMissingMembersStillReads()
    {
        var report = SessionReport.Read(
        [
            """{"type":"session","format":1}""",
            """{"type":"frames"}""",
            """{"type":"frames","ms":[20,null,"x",30]}""",
            """{"type":"memory"}""",
            """{"type":"memory","s":2}""",
            """{"type":"app"}""",
            """{"type":"log"}""",
            """{"type":"log","text":"jit code: range"}""",
            """{"type":"log","text":"jit pool: regions 1"}""",
            """{"type":"measurement"}""",
            """{"type":"end"}""",
        ]);

        Assert.Equal(2, report.All.Frames);
        Assert.Equal([1.95, 1.97], report.Timeline.Place().Select(frame => Math.Round(frame.Start, 3)));
        Assert.Contains("| longer than 25 ms | 1 (50.0%) |", report.LongFrames(), StringComparison.Ordinal);
        Assert.Contains("the record ends without one", report.LogSummary(), StringComparison.Ordinal);
        Assert.Contains("(`jit code:` lines): 1", report.LogSummary(), StringComparison.Ordinal);
    }

    // The lines under one of the longest frames, from its length to the next frame.
    private static string Item(string text, string length)
    {
        var start = text.IndexOf("- " + length, StringComparison.Ordinal);
        Assert.True(start >= 0, $"No frame of {length} is listed:\n{text}");
        var next = text.IndexOf("\n- ", start + 2, StringComparison.Ordinal);
        if (next < 0)
        {
            next = text.IndexOf("\n\n", start, StringComparison.Ordinal);
        }

        return text[(start + 2)..(next + 1)];
    }

    // A record as the app writes it: a tick every half second writes the frames that have ended, and
    // every second tick then reads the memory.
    private sealed class Record
    {
        private readonly List<string> _lines = ["""{"type":"session","format":1,"startedUtc":"2026-12-24T10:00:00Z"}"""];

        private double _present;

        public Record Line(object line)
        {
            _lines.Add(JsonSerializer.Serialize(line));
            return this;
        }

        public Record Frames(params double[] ms) => Line(new { type = "frames", ms });

        public Record Memory(double s, string thermal = "nominal") =>
            Line(new { type = "memory", s, thermal, pressure = "normal" });

        public Record Measurement(double s, string state) => Line(new { type = "measurement", s, state });

        public Record App(double? s, string state) =>
            s is null ? Line(new { type = "app", state }) : Line(new { type = "app", s, state });

        public Record Log(double s, string level, string from, string text) =>
            Line(new { type = "log", s, level, from, text });

        public Record Captured(double s, string text) => Log(s, "warning", "runtime", "stderr: " + text);

        // Presents from one time to another at 60 per second, with long frames that begin at about the
        // planted seconds; it says where they really began. A continued stretch keeps the last present.
        public (List<(double Time, double Length)> Planted, int Frames) Play(
            double from,
            double until,
            Dictionary<double, double>? planted = null,
            Func<double, string>? thermal = null,
            (double Time, string Level, string From, string Text)[]? lines = null,
            bool continued = false)
        {
            var present = continued ? _present : from;
            var began = new List<(double, double)>();
            var waiting = new Queue<KeyValuePair<double, double>>((planted ?? []).OrderBy(pair => pair.Key));
            var frames = 0;
            var next = 0.0;
            var pending = new List<double>();
            for (var tick = (int)Math.Floor(from * 2) + 1; tick * 0.5 <= until; tick++)
            {
                var time = tick * 0.5;
                while (true)
                {
                    var long_ = waiting.Count > 0 && present >= waiting.Peek().Key;
                    next = long_ ? waiting.Peek().Value : Sixtieth;
                    if (present + (next / 1000) > time)
                    {
                        break;
                    }

                    if (long_)
                    {
                        began.Add((present, next));
                        waiting.Dequeue();
                    }

                    pending.Add(Math.Round(next, 3));
                    present += next / 1000;
                    frames++;
                }

                if (pending.Count > 0)
                {
                    Frames([.. pending]);
                    pending.Clear();
                }

                if (tick % 2 == 0)
                {
                    Memory(time + 0.001, thermal?.Invoke(time) ?? "nominal");
                }

                foreach (var line in (lines ?? []).Where(line => (int)Math.Ceiling(line.Time * 2) == tick))
                {
                    Log(line.Time, line.Level, line.From, line.Text);
                }
            }

            _present = present;
            return (began, frames);
        }

        public SessionReport Read() => SessionReport.Read(_lines);
    }
}
