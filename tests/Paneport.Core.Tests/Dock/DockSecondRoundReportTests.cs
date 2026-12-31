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
    [InlineData("dockhost_second_round_u3_yes_c13_blocks", "An answer ended the round: step answers, at U3. The answer is another one than the record knows, so the entry is refuted. The shutdown did not end in time. The last step was shutdown, and the last call was C13, which may not have come back.")]
    [InlineData("dockhost_second_round_c3_entry", "The guard refused an object: step interfaces, at the guard for the object of C3. The reason: entry 173 of its table leads elsewhere. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_c5_object", "The guard refused an object: step interfaces, at the guard for the object of C5. The reason: it cannot be read. The shutdown then made its calls C12, C13 and C1.")]
    [InlineData("dockhost_second_round_table_elsewhere", "The guard refused an object: step object, at the guard for the object of X1. The reason: its table is not in the library. Nothing was called after that.")]
    [InlineData("dockhost_second_round_open_refused", "The library gave no client object (failure code 7). Nothing was called after that.")]
    [InlineData("dockhost_second_round_client_incomplete", "The library does not export X3.")]
    [InlineData("dockhost_second_round_c2_blocks", "A time limit ended the round. The last step was session, and the last call was C2, which may not have come back.")]
    [InlineData("dockhost_second_round_x3_blocks", "A time limit ended the round. The last step was events, and the last call was X2 or X3, which may not have come back.")]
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

    // A fault that the program went on from is no fact, so the round is whole and passes with it.
    [Fact]
    public void ARoundWithAFaultThatItWentOnFromStillPasses()
    {
        var lines = Lines("dockhost_second_round").Where(own => own.StartsWith(Mark, StringComparison.Ordinal)).ToList();
        lines.Insert(3, Mark + "fault 3221225477 read-low steamclient64.dll 16");

        var report = Read(lines);

        Assert.Equal((DockTryReportState.Valid, true), (report.State, DockSecondRoundTexts.SaysThatTheRoundPassed(report, 81)));
        var shown = report.Describe(81).ToList();
        Assert.Equal(
            "- fault: 0xC0000005, read near address 0, in steamclient64.dll at 0x10",
            shown[shown.FindIndex(said => said.StartsWith("- steps: ", StringComparison.Ordinal)) + 1]);
    }

    [Theory]
    [InlineData("it names the error of Windows' loader twice", Mark + "loader-error 126", 2)]
    [InlineData("it names too many faults", Mark + "fault 3221225477 run none 0", 9)]
    public void ARefusedLoadAndFaultsAreBounded(string fault, string line, int times)
    {
        var report = Read([Version, .. Enumerable.Repeat(line, times)]);

        Assert.Equal((DockTryReportState.NotValid, fault), (report.State, report.Fault));
        Assert.Empty(report.ProgramFaults);
        Assert.Null(report.LoaderError);
        Assert.Equal(string.Empty, Read([Version, .. Enumerable.Repeat(line, times - 1)]).Fault);
    }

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
    [InlineData("dockhost_second_round_open_refused", "object none", "object given")]
    [InlineData("dockhost_second_round_client_incomplete", "export-x3 missing", "export-x3 found")]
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

    // Every fact in turn that a whole round finds out: 81 does not make up for one that is unknown.
    [Fact]
    public void AWholeRoundWithAnUnknownFactIsNoResult()
    {
        var lines = Lines("dockhost_second_round");
        string[] needed =
        [
            "export-x1", "export-x2", "export-x3", "object",
            .. DockSecondRoundReport.Guards.Select(id => "guard-" + id),
            .. DockSecondRoundReport.Answers.Select(answer => "answer-" + answer.Id),
        ];
        Assert.Equal(34, needed.Length);
        foreach (var name in needed)
        {
            Assert.Equal(
                $"No result: the report has the code of a whole round, but one of its facts is not what a whole round finds ({name} is unknown). How it ended.",
                Conclude([.. lines.Select(line => line.StartsWith($"{Mark}{name} ", StringComparison.Ordinal) ? $"{Mark}{name} unknown" : line)], 81, "How it ended."));
        }

        // Without a folder there is nothing to ask A3 about.
        var without = Lines("dockhost_second_round_a2_zero");
        Assert.Contains(Mark + "answer-a3 unknown", without);
        Assert.StartsWith("The whole round went through", Conclude(without, 81, "unused"), StringComparison.Ordinal);
    }

    // Valve's library wrote without a line feed, and a line of the report went on behind it, whole or in pieces.
    [Theory]
    [InlineData("robin" + Mark + "call u22", 500)]
    [InlineData("robin" + Mark + "call u22", 3)]
    [InlineData("robin" + Mark + "call u22", 1)]
    public void ADamagedLineMakesTheLastCallUncertain(string damaged, int size)
    {
        foreach (var line in new[] { damaged, new string('x', 1000) + damaged })
        {
            var lines = Lines("dockhost_second_round");
            var reader = new DockSecondRoundReportReader();
            foreach (var own in lines.Take(lines.IndexOf(Mark + "call u20") + 1))
            {
                reader.Add(DockGrammar.Entry(own));
            }

            for (var start = 0; start < line.Length; start += size)
            {
                reader.Add(new HostLogEntry(LogLevel.Information, 1, line[start..Math.Min(start + size, line.Length)], HostLineSource.GuestOutput, 7, start > 0));
            }

            var report = reader.Read();

            Assert.Equal(DockTryReportState.Valid, report.State);
            Assert.Equal(
                Crash + " The report has no last line. The last step was answers, and the last call was U20, which may not have come back. A line of the report was damaged or lost, so the last step and the last call are uncertain.",
                DockSecondRoundTexts.Conclude(report, -1073741819, Crash));
            Assert.Contains("Last call: U20 (it may not have come back) (uncertain, because a line of the report was damaged or lost)", DockSecondRoundTexts.DescribeRound(report));
            Assert.Contains("Damaged lines of the report among them: 1. A step, a call or a fact can be lost there.", report.Describe(null));
        }
    }

    // A line without the mark says nothing about the report, and a line that the host dropped can have been one.
    [Fact]
    public void AForeignLineIsNoDamageAndALostOneIs()
    {
        var lines = Lines("dockhost_second_round_u3_yes");
        var clean = Conclude(lines, 83, "unused");
        Assert.Equal(clean, Conclude(lines.SelectMany(line => new[] { "robin dock-try:", " call u22", line }), 83, "unused"));

        var reader = new DockSecondRoundReportReader();
        reader.Add(DockGrammar.Entry(lines[0]));
        reader.Add(new HostLogEntry(LogLevel.Warning, 1, "3 lines dropped", HostLineSource.GuestOutput, 7, false, 3));
        foreach (var line in lines.Skip(1))
        {
            reader.Add(DockGrammar.Entry(line));
        }

        Assert.Equal(
            clean + " A line of the report was damaged or lost, so the last step and the last call are uncertain.",
            DockSecondRoundTexts.Conclude(reader.Read(), 83, "unused"));
    }

    // A crash and a stop leave a report without an end. The last call is the one that did not come back.
    [Theory]
    [InlineData("call x1", -1073741819L, Crash, Crash + " The report has no last line. The last step was object, and the last call was X1, which may not have come back.")]
    [InlineData("call x2", null, "It ended.", "It ended. The report has no last line. The last step was events, and the last call was X2 or X3, which may not have come back.")]
    [InlineData("call u20", null, "The round was stopped.", "The round was stopped. The report has no last line. The last step was answers, and the last call was U20, which may not have come back.")]
    [InlineData("step exports", -1073741819L, Crash, Crash + " The report has no last line. The last step was exports, and no call was made.")]
    [InlineData("call u20", 82L, "It ended.", OwnCode + "It ended. The last step was answers, and the last call was U20, which may not have come back.")]
    [InlineData("call u20", 83L, "It ended.", OwnCode + "It ended. The last step was answers, and the last call was U20, which may not have come back.")]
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

    private static string Conclude(IEnumerable<string> lines, long? process, string end) =>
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
