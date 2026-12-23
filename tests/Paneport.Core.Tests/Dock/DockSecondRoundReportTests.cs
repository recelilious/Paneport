// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// What the second round's report comes to (docs/design/dock-host.md section 7.6), over the expected outputs of
// the harness's cases and over reports that somebody damaged.
public sealed class DockSecondRoundReportTests
{
    private const string Mark = "dock-try: ";
    private const string Version = Mark + "version 2";
    private const string Crash = "The program stopped unexpectedly (exit code 0xC0000005).";
    private const string OwnCode = "No result: the report's last line is missing, although the exit code is one of the program's own. ";

    [Theory]
    [InlineData("dockhost_second_round", "The whole round went through: no answer ended it, and the client was shut down.")]
    [InlineData("dockhost_second_round_u4_connected", "The whole round went through: no answer ended it, and the client was shut down. The client was connected to Steam without a sign-in (U4 gave 2), which the record does not expect.")]
    [InlineData("dockhost_second_round_u4_signing_in", "An answer ended the round: step answers, at U4. The answer is another one than the record knows, so the entry is refuted. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_u3_yes", "An answer ended the round: step answers, at U3. The answer is another one than the record knows, so the entry is refuted. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_h5_other", "An answer ended the round: step answers, at H5. The answer is not the one that the record expects. That does not refute the entry by itself. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_sizes_e14", "An answer ended the round: step events, at the sizes of the events. The answer is another one than the record knows, so the entry is refuted. The event is E14. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_close_open_yes", "An answer ended the round: step session, at C1 with the pipe open. The answer is not the one that the record expects. That does not refute the entry by itself. Nothing was called after that.")]
    [InlineData("dockhost_second_round_c13_no", "An answer ended the round: step shutdown, at C13. The answer is not the one that the record expects. That does not refute the entry by itself. In the shutdown C13 said no, so C1 was not called.")]
    [InlineData("dockhost_second_round_close_refused", "An answer ended the round: step shutdown, at C1 with the pipe closed. The answer is not the one that the record expects. That does not refute the entry by itself. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_u3_yes_c13_no", "An answer ended the round: step answers, at U3. The answer is another one than the record knows, so the entry is refuted. In the shutdown C13 said no, so C1 was not called.")]
    [InlineData("dockhost_second_round_u3_yes_c13_blocks", "An answer ended the round: step answers, at U3. The answer is another one than the record knows, so the entry is refuted. The shutdown did not end in time. The last step was shutdown, and the last call was C13.")]
    [InlineData("dockhost_second_round_c3_entry", "The guard refused an object: step interfaces, at the guard for the object of C3. The reason: entry 173 of its table leads elsewhere. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_c5_object", "The guard refused an object: step interfaces, at the guard for the object of C5. The reason: it cannot be read. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_table_elsewhere", "The guard refused an object: step object, at the guard for the object of X1. The reason: its table is not in the library. Nothing was called after that.")]
    [InlineData("dockhost_second_round_open_refused", "The library gave no client object (failure code 7). Nothing was called after that.")]
    [InlineData("dockhost_second_round_client_incomplete", "The library does not export X3.")]
    [InlineData("dockhost_second_round_c2_blocks", "A time limit ended the round. The last step was session, and the last call was C2.")]
    [InlineData("dockhost_second_round_x3_blocks", "A time limit ended the round. The last step was events, and the last call was X3.")]
    [InlineData("dockhost_device_second_round", "The library is not in the client folder, or it cannot be read.")]
    [InlineData("dockhost_second_round_client_changed", "The library is not the file that was unpacked, or no record fits it.")]
    [InlineData("dockhost_second_round_without_build", "The program did not accept its arguments. This build may hold the shipped dockhost.exe instead of the test one.")]
    public void EachEndOfTheRoundHasItsSentence(string name, string said)
    {
        var (_, code, _, _) = DockGrammar.ReadCase(name);

        Assert.Equal(said, Conclude(Lines(name), code, "unused"));
    }

    [Theory]
    [InlineData("dockhost_second_round", "nothing ended it early")]
    [InlineData("dockhost_second_round_u3_yes", "step answers, at U3")]
    [InlineData("dockhost_second_round_c3_entry", "step interfaces, at the guard for the object of C3")]
    [InlineData("dockhost_second_round_c13_no", "step shutdown, at C13")]
    [InlineData("dockhost_second_round_c2_blocks", "step session, at no entry that was judged")]
    public void TheRecordSaysWhereTheRoundEnded(string name, string where) =>
        Assert.Equal(where, DockSecondRoundTexts.DescribeEnd(Read(Lines(name))));

    [Theory]
    [InlineData("a line with the report's mark has none of its forms", 5, Mark + "account robin")]
    [InlineData("a line with the report's mark has none of its forms", 5, Mark + "answer-c2 open")]
    [InlineData("a line with the report's mark has none of its forms", 5, Mark + "guard-c3 entry-174")]
    [InlineData("a line with the report's mark has none of its forms", 5, Mark + "events 5001")]
    [InlineData("a line with the report's mark has none of its forms", 5, Mark + "object given ")]
    [InlineData("it is not version 2 of the report", 0, Mark + "version 1")]
    [InlineData("it is not version 2 of the report", 0, Mark + "version 3")]
    [InlineData("it does not begin with its version", 0, Mark + "step arguments")]
    [InlineData("its first line comes late or twice", 1, Version)]
    [InlineData("its steps are not in their order", 5, Mark + "step arguments")]
    [InlineData("it has a fact twice", 10, Mark + "export-x1 found")]
    [InlineData("a line follows its last one", -1, Mark + "call c1")]
    [InlineData("a line follows its last one", -1, Mark + "exit 81")]
    public void AReportThatBreaksARuleIsNoResultAndIsNotShown(string fault, int at, string line)
    {
        var lines = Lines("dockhost_second_round").Where(own => own.StartsWith(Mark, StringComparison.Ordinal)).ToList();
        lines.Insert(at < 0 ? lines.Count : at, line);

        var report = Read(lines);

        Assert.Equal((DockTryReportState.NotValid, fault), (report.State, report.Fault));
        Assert.Equal($"No result: the report of the program is not valid, because {fault}. How it ended.", DockSecondRoundTexts.Conclude(report, 81, "How it ended."));
        Assert.Equal(2, report.Describe(81).Count());
        Assert.StartsWith("Report of the program: not valid (", report.Describe(81).First(), StringComparison.Ordinal);
        Assert.DoesNotContain("robin", string.Join('\n', report.Describe(81)), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(report.Facts);
        Assert.Empty(report.Calls);
        Assert.Empty(report.Modules);
        Assert.Null(report.ExitCode);
    }

    // A line that is too long comes in pieces, of which the first can be shorter than the mark.
    [Theory]
    [InlineData(500)]
    [InlineData(4)]
    public void ALineWithTheMarkThatIsTooLongIsNoForm(int size)
    {
        var reader = new DockSecondRoundReportReader();
        reader.Add(DockGrammar.Entry(Version));
        var line = Mark + "module " + new string('m', 300);
        for (var start = 0; start < line.Length; start += size)
        {
            reader.Add(new HostLogEntry(LogLevel.Information, 1, line[start..Math.Min(start + size, line.Length)], HostLineSource.GuestOutput, 7, start > 0));
        }

        Assert.Equal("a line with the report's mark is too long", reader.Read().Fault);
        Assert.Equal(1UL, reader.Read().OtherLines);
    }

    [Theory]
    [InlineData(100, "")]
    [InlineData(101, "it names too many modules")]
    public void OnlySoManyModulesAreNamed(int modules, string fault) =>
        Assert.Equal(fault, Read([Version, .. Enumerable.Range(0, modules).Select(index => $"{Mark}module m{index}.dll")]).Fault);

    [Theory]
    [InlineData(239, "")]
    [InlineData(240, "it has too many lines")]
    public void AReportHasABoundedNumberOfLines(int calls, string fault) =>
        Assert.Equal(fault, Read([Version, .. Enumerable.Repeat(Mark + "call c9", calls)]).Fault);

    // What Valve's library writes is no line of the report, whatever it is, and only its number is known.
    [Fact]
    public void ForeignLinesAreCountedAndDoNotTouchTheReport()
    {
        var lines = Lines("dockhost_second_round").Where(line => line.StartsWith(Mark, StringComparison.Ordinal));

        var report = Read(lines.SelectMany(line => new[] { "robin", "robin " + Mark + "object none", line }));

        Assert.Equal(DockTryReportState.Valid, report.State);
        Assert.Equal((ulong)report.Lines * 2, report.OtherLines);
        Assert.DoesNotContain("robin", string.Join('\n', report.Describe(81)), StringComparison.OrdinalIgnoreCase);
    }

    // Every fact in turn. A line that is lost must never read as a round that went through.
    [Fact]
    public void AFinishedReportWithoutOneOfItsFactsIsNoResult()
    {
        var lines = Lines("dockhost_second_round");
        foreach (var name in DockSecondRoundReport.FactNames)
        {
            var said = Conclude([.. lines.Where(line => !line.StartsWith($"{Mark}{name} ", StringComparison.Ordinal))], 81, "How it ended.");

            Assert.Equal(
                string.Create(CultureInfo.InvariantCulture, $"No result: the report has its last line, but 1 of its {DockSecondRoundReport.FactNames.Count} facts are missing ({name} is the first). How it ended."),
                said);
        }
    }

    [Theory]
    [InlineData(82L, "No result: the report says exit code 81, and the process ended with 82.")]
    [InlineData(-1073741819L, "No result: the report says exit code 81, and the process ended with 0xC0000005.")]
    [InlineData(null, "No result: the report says exit code 81, and the process gave none.")]
    public void AnotherExitCodeThanThatOfTheProcessIsNoResult(long? process, string said) =>
        Assert.Equal(said, Conclude(Lines("dockhost_second_round"), process, "unused"));

    [Theory]
    [InlineData("dockhost_second_round", "ended-at none", "ended-at u3")]
    [InlineData("dockhost_second_round", "ended-at none", "ended-at unknown")]
    [InlineData("dockhost_second_round", "answer-u3 passed", "answer-u3 refuted")]
    [InlineData("dockhost_second_round", "answer-u4 passed", "answer-u4 refuted")]
    [InlineData("dockhost_second_round", "answer-u4 passed", "answer-u4 unexpected")]
    [InlineData("dockhost_second_round", "answer-u20 expected", "answer-u20 unexpected")]
    [InlineData("dockhost_second_round", "value-u4 1", "value-u4 2")]
    [InlineData("dockhost_second_round_u4_connected", "answer-u4 unexpected", "answer-u4 passed")]
    [InlineData("dockhost_second_round_u4_connected", "value-u4 2", "value-u4 3")]
    [InlineData("dockhost_second_round_u4_connected", "ended-at none", "ended-at u4")]
    [InlineData("dockhost_second_round_u4_signing_in", "answer-u4 refuted", "answer-u4 unexpected")]
    [InlineData("dockhost_second_round", "guard-c3 passed", "guard-c3 table")]
    [InlineData("dockhost_second_round", "shutdown whole", "shutdown part")]
    [InlineData("dockhost_second_round_u3_yes", "ended-at u3", "ended-at none")]
    [InlineData("dockhost_second_round_u3_yes", "ended-at u3", "ended-at unknown")]
    [InlineData("dockhost_second_round_u3_yes", "ended-at u3", "ended-at h4")]
    [InlineData("dockhost_second_round_u3_yes", "answer-u3 refuted", "answer-u3 passed")]
    [InlineData("dockhost_second_round_c3_entry", "guard-c3 entry-173", "guard-c3 passed")]
    [InlineData("dockhost_second_round_c2_blocks", "ended-at unknown", "ended-at c2")]
    public void AReportThatSaysTwoThingsAboutTheEndIsNoResult(string name, string line, string other)
    {
        var lines = Lines(name).Select(own => own == Mark + line ? Mark + other : own).ToList();
        var (_, code, _, _) = DockGrammar.ReadCase(name);

        Assert.Contains(Mark + other, lines);
        Assert.Equal("No result: the report contradicts itself about what ended the round. How it ended.", Conclude(lines, code, "How it ended."));
    }

    // U4 is the one answer that can be unexpected while the round goes on. For every other it is a contradiction.
    [Fact]
    public void OnlyAnUnexpectedU4StandsBesideAnEndThatIsNotItsOwn()
    {
        var connected = Lines("dockhost_second_round_u4_connected");
        foreach (var (id, _) in DockSecondRoundReport.Answers.Where(answer => answer.Id != "u4" && answer.Verdicts.Contains("unexpected")))
        {
            var lines = connected.Select(line => line.StartsWith($"{Mark}answer-{id} ", StringComparison.Ordinal) ? $"{Mark}answer-{id} unexpected" : line).ToList();

            Assert.StartsWith("No result: the report contradicts itself", Conclude(lines, 81, "How it ended."), StringComparison.Ordinal);
        }

        // A later answer that ends the round leaves the one of U4 as it is.
        string[] of = ["value-u4 1", "answer-u4 passed", "value-u4 2", "answer-u4 unexpected"];
        var ended = Lines("dockhost_second_round_u20_beside").Select(line => line == Mark + of[0] ? Mark + of[2] : line == Mark + of[1] ? Mark + of[3] : line).ToList();
        Assert.Contains(Mark + of[3], ended);
        Assert.StartsWith("An answer ended the round: step answers, at U20.", Conclude(ended, 83, "How it ended."), StringComparison.Ordinal);
    }

    // A crash and a stop leave a report without an end. The last call is the one that did not come back.
    [Theory]
    [InlineData("call x1", -1073741819L, Crash, Crash + " The report has no last line. The last step was object, and the last call was X1.")]
    [InlineData("call u20", null, "The round was stopped.", "The round was stopped. The report has no last line. The last step was answers, and the last call was U20.")]
    [InlineData("step exports", -1073741819L, Crash, Crash + " The report has no last line. The last step was exports, and no call was made.")]
    [InlineData("call u20", 82L, "It ended.", OwnCode + "It ended. The last step was answers, and the last call was U20.")]
    [InlineData("call u20", 83L, "It ended.", OwnCode + "It ended. The last step was answers, and the last call was U20.")]
    public void AReportWithoutItsLastLineNamesTheLastCall(string last, long? process, string end, string said)
    {
        var lines = Lines("dockhost_second_round");

        Assert.Equal(said, Conclude([.. lines.Take(lines.IndexOf(Mark + last) + 1)], process, end));
    }

    [Fact]
    public void AProgramThatReportsNothingGivesNoResult() =>
        Assert.Equal("No result: the program gave no report. How it ended.", Conclude(["robin"], 81, "How it ended."));

    [Theory]
    [InlineData(81, "The program ended with its code for a whole round (81).")]
    [InlineData(82, "The program ended with its code for a time limit (82).")]
    [InlineData(83, "The program ended with its code for an answer that ended the round (83).")]
    [InlineData(69, "The library lacks a name, gave no client object, or gave an object that the guard refused.")]
    [InlineData(78, "Loading the library did not end in time.")]
    [InlineData(-1073741819, Crash)]
    public void EachExitCodeHasOneSentence(long code, string text) => Assert.Equal(text, DockSecondRoundTexts.DescribeExit(code));

    private static string Conclude(IReadOnlyList<string> lines, long? process, string end) =>
        DockSecondRoundTexts.Conclude(Read(lines), process, end);

    private static List<string> Lines(string name) => [.. DockGrammar.Outputs(DockGrammar.ReadCase(name).Expected).First()];

    private static DockSecondRoundReport Read(IEnumerable<string> lines)
    {
        var reader = new DockSecondRoundReportReader();
        foreach (var line in lines)
        {
            reader.Add(DockGrammar.Entry(line));
        }

        return reader.Read();
    }
}
