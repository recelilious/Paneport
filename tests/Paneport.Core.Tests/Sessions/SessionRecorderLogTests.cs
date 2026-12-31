// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What a session record keeps of the log when a game prints much (docs/design/session-flow.md section 8).
public sealed class SessionRecorderLogTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();
    private readonly SessionRecorder _recorder;

    public SessionRecorderLogTests()
    {
        _recorder = new SessionRecorder(_folder.FileOf("20261231T050000Z-local-orchard" + SessionRecordStore.Extension), Header, _log);
        _recorder.App(0, AppPresence.Active, null);
    }

    private static SessionHeader Header { get; } = new(
        new DateTimeOffset(2026, 12, 31, 5, 0, 0, TimeSpan.Zero), "local-orchard", null, "0.1.0", "c", "Release", "iPhone18,1",
        "27.4", "24E1", [], null, null, null, null, GameGraphics.Default, MouseMovement.Direct, null, null);

    public void Dispose()
    {
        _recorder.Dispose();
        _folder.Dispose();
    }

    // Disjunction printed one number with every frame. Its record was full after 71 seconds.
    [Fact]
    public void ALineThatComesWithEveryFrameIsCountedAndTheRestOfTheSessionStaysInTheRecord()
    {
        for (var frame = 0; frame < 60 * 120; frame++)
        {
            Print(frame / 60.0, "1");
        }

        Host(121, "The heat cap limits the frame rate to 40 in thermal state 1.");
        _recorder.End(122, "The game was quit.", 0);

        var lines = Lines("log", "logRepeat", "end");
        Assert.Equal("log guestOutput 1", lines[0]);
        Assert.All(lines[1..^2], line => Assert.StartsWith("logRepeat ", line, StringComparison.Ordinal));
        Assert.InRange(lines.Count, 12, 16);
        Assert.Equal((60 * 120) - 1, lines[1..^2].Sum(line => long.Parse(line.Split(' ')[1], CultureInfo.InvariantCulture)));
        Assert.Equal("log host The heat cap limits the frame rate to 40 in thermal state 1.", lines[^2]);
        Assert.Equal("end 0", lines[^1]);
    }

    [Fact]
    public void TheCountStandsBeforeTheNextLineWithTheTimeOfTheLastOne()
    {
        Print(1, "a", "a", "a", "b");
        Print(2, "b");
        Print(3, "a");
        _recorder.Cause(4, new EndReason(EndCause.Crash, null, 3));

        Assert.Equal(
            ["log guestOutput a", "logRepeat 2 1", "log guestOutput b", "logRepeat 1 2", "log guestOutput a", "cause"],
            Lines("log", "logRepeat", "cause"));
    }

    [Fact]
    public void AnotherLevelASourceOrALineInPartsIsNotTheSameLine()
    {
        _recorder.Log(
            1,
            [
                new HostLogEntry(LogLevel.Information, 1, "a"),
                new HostLogEntry(LogLevel.Warning, 1, "a"),
                new HostLogEntry(LogLevel.Warning, 1, "a", HostLineSource.Runtime),
                new HostLogEntry(LogLevel.Warning, 1, "a", HostLineSource.Runtime, IsContinuation: true),
                new HostLogEntry(LogLevel.Warning, 1, "a", HostLineSource.Runtime, IsContinuation: true),
                new HostLogEntry(LogLevel.Warning, 1, "a", HostLineSource.Runtime),
                new HostLogEntry(LogLevel.Warning, 1, "a", HostLineSource.Runtime, DroppedLines: 4),
                new HostLogEntry(LogLevel.Warning, 2, "a", HostLineSource.Runtime),
            ]);
        _recorder.End(2, "The game was quit.", 0);

        Assert.Equal(7, Lines("log").Count);
        Assert.Equal(["logRepeat 1 1"], Lines("logRepeat"));
    }

    // iOS may end the app right after it left the front, and then nothing else writes the count.
    [Fact]
    public void TheCountIsWrittenWhenTheAppLeaves()
    {
        Print(1, "a", "a");
        _recorder.App(2, AppPresence.Inactive, null);
        _recorder.Flush();

        Assert.Equal(["app", "log guestOutput a", "logRepeat 1 1", "app"], Lines("app", "log", "logRepeat"));
    }

    [Fact]
    public void AGameThatPrintsManyLinesLeavesRoomForTheHostsLines()
    {
        for (var line = 0; line < SessionRecorder.MaxLogLines + 500; line++)
        {
            Print(line, $"line {line}");
        }

        Host(5000, "The heat cap limits the frame rate to 40 in thermal state 1.");
        _recorder.Log(5001, [new HostLogEntry(LogLevel.Warning, 0, "7 lines dropped", HostLineSource.GuestOutput, 7, DroppedLines: 7)]);
        _recorder.End(5002, "The game was quit.", 0);

        var lines = Lines("log", "end");
        Assert.Equal(SessionRecorder.MaxGuestLines + 2, lines.Count);
        Assert.Equal(
            [
                $"log guestOutput line {SessionRecorder.MaxGuestLines - 1}",
                "log host The heat cap limits the frame rate to 40 in thermal state 1.",
                $"end {SessionRecorder.MaxLogLines + 507 - SessionRecorder.MaxGuestLines}",
            ],
            lines[^3..]);
    }

    // The tool counts what the record folded, so that a line that Wine repeats is not taken for one.
    [Fact]
    public void TheToolCountsTheLinesThatTheRecordCounted()
    {
        _recorder.Log(1, [Captured("0024:err:virtual:map failed"), .. Enumerable.Repeat(Captured("0024:err:virtual:map failed"), 4)]);
        _recorder.Log(70, [Captured("0024:err:virtual:map failed")]);
        Print(71, "a", "a", "a");
        _recorder.End(72, "The game was quit.", 0);

        var report = SessionReport.Read(File.ReadAllLines(_recorder.Path));

        var summary = report.LogSummary();
        Assert.StartsWith("Log lines: 9; errors: 0; warnings: 6; captured errors: 6\n", summary, StringComparison.Ordinal);
        Assert.Contains("First errors:\n  0024:err:virtual:map failed\n  and 5 more\n", summary, StringComparison.Ordinal);
        Assert.Contains("guestOutput: a\n  [0:01:11] guestOutput: (the line before it, 2 times more)\n", summary, StringComparison.Ordinal);
        Assert.Contains("runtime: stderr: 0024:err:virtual:map failed\n  [0:01:10] runtime: (the line before it, 5 times more)\n", summary, StringComparison.Ordinal);
        var captured = report.CapturedLines();
        Assert.Contains("| 0:00 | 5 | 0 | 0 | 0 |\n| 0:01 | 1 | 0 | 0 | 0 |\n", captured, StringComparison.Ordinal);
        Assert.Contains("- 6 x ", captured, StringComparison.Ordinal);
    }

    private static HostLogEntry Captured(string text) =>
        new(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + text, HostLineSource.Runtime);

    private void Print(double seconds, params string[] lines) =>
        _recorder.Log(seconds, [.. lines.Select(line => new HostLogEntry(LogLevel.Information, 1, line, HostLineSource.GuestOutput, 7))]);

    private void Host(double seconds, string line) => _recorder.Log(seconds, [new HostLogEntry(LogLevel.Information, 1, line)]);

    // The record's lines of these types: a log line with its source and text, a count with its time, and the end with
    // how many log lines were left out.
    private List<string> Lines(params string[] types)
    {
        _recorder.Flush();
        using var file = new FileStream(_recorder.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(file);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            using var document = JsonDocument.Parse(line);
            var entry = document.RootElement;
            var type = entry.GetProperty("type").GetString()!;
            if (types.Contains(type))
            {
                lines.Add(type switch
                {
                    "log" => $"log {entry.GetProperty("from").GetString()} {entry.GetProperty("text").GetString()}",
                    "logRepeat" => $"logRepeat {entry.GetProperty("times").GetInt64()} {entry.GetProperty("s").GetRawText()}",
                    "end" => $"end {(entry.TryGetProperty("logLinesLeftOut", out var left) ? left.GetInt64() : 0)}",
                    _ => type,
                });
            }
        }

        return lines;
    }
}
