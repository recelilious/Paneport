// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the reader of the third round's report to section 7.7 of docs/design/dock-host.md, its expression,
// its limits and its table of verdicts, and to the expected outputs of the cases of --third-round.
public sealed partial class DockThirdRoundGrammarTests
{
    private const string Mark = DockGrammar.Mark;
    private const string Section = "7.7";
    private const string Version = Mark + "version 3";
    private static readonly string[] s_verdicts = ["passed", "refuted", "expected", "unexpected", "open"];

    // Every case of the test program with --third-round. The shipped program writes no report.
    public static TheoryData<string> Cases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var row in DockGrammar.CasesWith("--third-round"))
            {
                if (DockGrammar.ReadCase(row.Data).Program == "dockhost_test.exe")
                {
                    cases.Add(row.Data);
                }
            }

            return cases;
        }
    }

    // A line with a verdict that the table does not give to its answer is the one thing that the expression
    // takes and the reader does not.
    [Fact]
    public void TheReaderTakesEveryLineOfTheDesignsExpressionButTheVerdictsThatTheTableRefuses()
    {
        var grammar = DockGrammar.DesignExpression(Section);
        var lines = LineForms.Of(grammar);
        var refused = lines.Where(line => !IsTaken(line)).ToList();

        Assert.All(lines, line => Assert.Matches(DockGrammar.Whole(grammar), line));
        Assert.True(lines.Count > 500, $"Only {lines.Count} lines came out of the expression.");
        Assert.Equal(
            from answer in DockThirdRoundReport.Answers
            from verdict in s_verdicts
            where !answer.Verdicts.Contains(verdict)
            orderby answer.Id, verdict
            select $"{Mark}answer-{answer.Id} {verdict}",
            from line in refused
            let words = line[(Mark + "answer-").Length..].Split(' ')
            orderby words[0], words[1]
            select line);
    }

    [Fact]
    public void TheDesignsExpressionTakesEveryLineOfTheReader()
    {
        var grammar = DockGrammar.Whole(DockGrammar.DesignExpression(Section));

        // Another version's first line is taken to refuse the whole report.
        var more = LineForms.Of(DockThirdRoundReportReader.Form().ToString())
            .Where(line => !grammar.IsMatch(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        Assert.Empty(more);
    }

    [Fact]
    public void TheReaderTakesNoLineThatTheDesignsExpressionRefuses()
    {
        var grammar = DockGrammar.Whole(DockGrammar.DesignExpression(Section));
        var near = LineForms.Of(DockGrammar.DesignExpression(Section))
            .Concat(LineForms.Of(DockThirdRoundReportReader.Form().ToString()))
            .SelectMany(DockGrammar.Near)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var refused = near.Where(line => !grammar.IsMatch(line)).ToList();

        Assert.True(refused.Count > 10_000, $"Only {refused.Count} lines are none of the grammar.");
        Assert.DoesNotContain(refused, line => IsTaken(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        // Of those that the expression takes, the reader refuses only what the tables refuse.
        Assert.All(
            near.Where(line => grammar.IsMatch(line) && !IsTaken(line) && !line.StartsWith(Mark + "answer-", StringComparison.Ordinal)),
            line => Assert.Matches(OutOfRange(), line));
    }

    // The verdicts stand in the table of section 7.6 and, for what the third round asks beside it, in that of
    // section 7.7.
    [Fact]
    public void TheVerdictsAreThoseOfTheDesignsTables()
    {
        var rows = new List<string>();
        foreach (var section in new[] { "7.6", Section })
        {
            foreach (Match row in VerdictRow().Matches(DockGrammar.Section(section)))
            {
                var verdicts = Quoted().Matches(row.Groups["verdicts"].Value).Select(word => word.Groups[1].Value).ToList();
                rows.AddRange(Quoted().Matches(row.Groups["ids"].Value).Select(id => $"{id.Groups[1].Value}: {string.Join(", ", verdicts)}"));
            }
        }

        Assert.Equal(
            DockThirdRoundReport.Answers.Select(answer => $"{answer.Id}: {string.Join(", ", answer.Verdicts)}").Order(StringComparer.Ordinal),
            rows.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheLimitsAreThoseOfTheDesign()
    {
        var section = DockGrammar.Section(Section);

        Assert.Equal(DockThirdRoundReportReader.MaxLines, DockGrammar.Number(section, @"at most \*\*([0-9]+) lines\*\*"));

        // These two are those of version 1.
        Assert.Equal(DockTryReportReader.MaxModules, DockThirdRoundReportReader.MaxModules);
        Assert.Equal(DockTryReportReader.MaxLineLength, DockThirdRoundReportReader.MaxLineLength);
    }

    // Each expected output of the harness is read whole and is a result, never "no result".
    [Theory]
    [MemberData(nameof(Cases))]
    public void TheReportOfEveryCaseIsReadAndIsAResult(string name)
    {
        var (_, exitCode, _, expected) = DockGrammar.ReadCase(name);
        foreach (var written in DockGrammar.Outputs(expected))
        {
            var own = written.Where(line => line.StartsWith(Mark, StringComparison.Ordinal)).ToList();

            var report = Read(written);

            Assert.Equal((own.Count, (ulong)(written.Count - own.Count)), (report.Lines, report.OtherLines));
            Assert.Equal((DockTryReportState.Valid, exitCode, string.Empty), (report.State, report.ExitCode, report.Fault));
            Assert.Equal(DockThirdRoundReport.FactNames.Order(StringComparer.Ordinal), report.Facts.Keys.Order(StringComparer.Ordinal));
            var values = report.Facts.Select(fact => $"{fact.Key} {fact.Value}")
                .Concat(report.Steps.Select(step => "step " + step))
                .Concat(report.Calls.Select(call => "call " + call))
                .Concat(report.Modules.Select(module => "module " + module))
                .Append("version 3")
                .Append(string.Create(CultureInfo.InvariantCulture, $"exit {report.ExitCode}"));
            Assert.Equal(own.Order(StringComparer.Ordinal), values.Select(value => Mark + value).Order(StringComparer.Ordinal));

            var said = DockThirdRoundTexts.Conclude(report, exitCode, "THE END.");
            Assert.DoesNotContain("No result", said, StringComparison.Ordinal);
            Assert.DoesNotContain("THE END", said, StringComparison.Ordinal);
            Assert.StartsWith("No result: the report says exit code", DockThirdRoundTexts.Conclude(report, exitCode + 1, string.Empty), StringComparison.Ordinal);
        }
    }

    // What the page says of each case, and whether it is a pass or a no from Steam. A sentence of a result
    // never names more than a result number.
    [Theory]
    [InlineData("dockhost_third_round", "The client signed in and signed off.", true, false, null)]
    [InlineData("dockhost_third_round_licenses", "The client signed in, and what it says about licenses is right.", true, false, null)]
    [InlineData("dockhost_third_round_a2_zero", "The client signed in and signed off.", true, false, null)]
    [InlineData("dockhost_third_round_a2_zero_licenses", "The client signed in, and what it says about licenses is right. A1 was not asked, because the client named no library folder.", true, false, null)]
    [InlineData("dockhost_third_round_a1_unlicensed", "The client signed in and answered about licenses, but not all that it said is what was expected (A1).", true, false, null)]
    [InlineData("dockhost_third_round_e2_retries", "Steam refuses sign-ins for a while because of too many tries (result 84).", false, true, 84)]
    [InlineData("dockhost_third_round_e2_short", "An answer of the client was not the expected one (the sizes of the events after the known answers). The event is E2. Steam did not sign the account in, with a result that the report does not have.", false, true, null)]
    [InlineData("dockhost_third_round_e3_long", "An answer of the client was not the expected one (the sizes of the events after the known answers). The event is E3. Steam did not sign the account in, with a result that the report does not have.", false, true, null)]
    [InlineData("dockhost_third_round_e3_long_after_u19", "An answer of the client was not the expected one", false, false, null)]
    [InlineData("dockhost_third_round_e3_long_signed_in", "An answer of the client was not the expected one", false, false, null)]
    [InlineData("dockhost_third_round_e5_short", "An answer of the client was not the expected one", false, false, null)]
    [InlineData("dockhost_third_round_end_in_wait", "The session ended before the round was through.", false, false, null)]
    [InlineData("dockhost_third_round_end_in_wait_late", "The session ended before the round was through.", false, false, null)]
    [InlineData("dockhost_third_round_u10_slow", "A time limit of Paneport's program ended the round. The step licenses took longer than it may, and each of its calls came back. The client then signed off.", false, false, null)]
    [InlineData("dockhost_third_round_u10_blocks", "A time limit of Paneport's program ended the round. The last step was licenses, and any of its calls may not have come back.", false, false, null)]
    [InlineData("dockhost_third_round_e3_late", "Steam refuses sign-ins for a while because of too many tries (result 84). The sign-off was not called.", false, true, 84)]
    [InlineData("dockhost_third_round_end_in_u2_refused", "Steam refuses sign-ins for a while because of too many tries (result 84). The sign-off was not called.", false, true, 84)]
    [InlineData("dockhost_third_round_e3_in_queue", "Your account was used elsewhere at the same time (result 6).", false, true, 6)]
    [InlineData("dockhost_third_round_u2_pending", "The call for the sign-in (U2) gave 22 and not 1, and the client signed in all the same. The client then signed off.", false, false, null)]
    [InlineData("dockhost_third_round_e5_servers_only", "The client signed in, but the event that says so (E5) did not come within 90 seconds. The client then signed off.", false, false, null)]
    [InlineData("dockhost_third_round_e5_none", "Steam did not answer within 90 seconds. The sign-off was not called.", false, false, null)]
    [InlineData("dockhost_third_round_end_none", "The program", false, false, null)]
    [InlineData("dockhost_third_round_u19_slow", "The client signed in and signed off.", true, false, null)]
    [InlineData("dockhost_third_round_u2_slow", "The client signed in and signed off.", true, false, null)]
    public void EveryCaseSaysWhatItCameTo(string name, string beginning, bool passed, bool fromSteam, int? result)
    {
        var (_, exitCode, _, expected) = DockGrammar.ReadCase(name);

        var report = Read(DockGrammar.Outputs(expected).First());

        Assert.StartsWith(beginning, DockThirdRoundTexts.Conclude(report, exitCode, string.Empty), StringComparison.Ordinal);
        Assert.Equal(passed, report.HasPassed);
        Assert.Equal(new DockSteamResult(fromSteam, result), DockSteamResult.Of(report, exitCode));
    }

    // Each reader refuses the other's report as a whole.
    [Fact]
    public void NeitherReaderTakesAnotherVersion()
    {
        var third = DockGrammar.Outputs(DockGrammar.ReadCase("dockhost_third_round").Expected).First();
        var second = new DockSecondRoundReportReader();
        foreach (var line in third)
        {
            second.Add(DockGrammar.Entry(line));
        }

        Assert.Equal((DockTryReportState.NotValid, "it is not version 2 of the report"), (second.Read().State, second.Read().Fault));

        var report = Read(DockGrammar.Outputs(DockGrammar.ReadCase("dockhost_second_round").Expected).First());
        Assert.Equal((DockTryReportState.NotValid, "it is not version 3 of the report"), (report.State, report.Fault));
    }

    [Fact]
    public void TheCasesAreThere() => Assert.True(Cases.Count >= 12, $"Only {Cases.Count} cases were found.");

    private static bool IsTaken(string line)
    {
        var isVersion = line.StartsWith(Mark + "version", StringComparison.Ordinal);
        return Read(isVersion ? [line] : [Version, line]).OtherLines == 0;
    }

    private static DockThirdRoundReport Read(IEnumerable<string> lines)
    {
        var reader = new DockThirdRoundReportReader();
        foreach (var line in lines)
        {
            reader.Add(DockGrammar.Entry(line));
        }

        return reader.Read();
    }

    // A leading zero, or a number above the range that the design's tables give.
    [GeneratedRegex("^dock-try: (?:[a-z0-9-]+ (?:entry-)?0[0-9]+|guard-[a-z0-9]+ entry-(?:18[3-9]|19[0-9]|[2-9][0-9][0-9])|(?:value-(?:u4|u16|a2|u2|u4-in|u4-off)|refusal-result|later-end|exit) (?:2[5-9]|[3-9][0-9])[0-9]|(?:failure-code|value-h5) [4-9][0-9]{9}|events[a-z0-9-]* [5-9][0-9]{3}|(?:library-size|time-[a-z-]+|threads-[a-z]+|modules) (?:1[89]|[2-9][0-9])[0-9]{18})$")]
    private static partial Regex OutOfRange();

    // A row of a table "answer-": one or more IDs, and then the verdicts.
    [GeneratedRegex(@"^\| (?<ids>`[a-z0-9-]+`(?:, `[a-z0-9-]+`)*) \| (?<verdicts>`(?:passed|expected|open)`(?:, `[a-z]+`)+) \| ", RegexOptions.Multiline)]
    private static partial Regex VerdictRow();

    [GeneratedRegex("`([a-z0-9-]+)`")]
    private static partial Regex Quoted();
}
