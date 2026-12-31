// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the reader of the second round's report to section 7.6 of docs/design/dock-host.md, its expression,
// its limits and its table of verdicts, and to the expected outputs of the cases of --second-round.
public sealed partial class DockSecondRoundGrammarTests
{
    private const string Mark = DockGrammar.Mark;
    private const string Section = "7.6";
    private const string Version = Mark + "version 2";
    private static readonly string[] s_verdicts = ["passed", "refuted", "expected", "unexpected", "open"];

    // Every case that starts the program with --second-round alone. With --try too, the first round reports
    // the wrong arguments.
    public static TheoryData<string> Cases
    {
        get
        {
            var both = DockGrammar.CasesWith("--try").Select(row => row.Data).ToHashSet();
            var cases = new TheoryData<string>();
            foreach (var row in DockGrammar.CasesWith("--second-round").Where(row => !both.Contains(row.Data)))
            {
                cases.Add(row.Data);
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
        Assert.True(lines.Count > 300, $"Only {lines.Count} lines came out of the expression.");
        Assert.Equal(
            from answer in DockSecondRoundReport.Answers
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
        var more = LineForms.Of(DockSecondRoundReportReader.Form().ToString())
            .Where(line => !grammar.IsMatch(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        Assert.Empty(more);
    }

    [Fact]
    public void TheReaderTakesNoLineThatTheDesignsExpressionRefuses()
    {
        var grammar = DockGrammar.Whole(DockGrammar.DesignExpression(Section));
        var near = LineForms.Of(DockGrammar.DesignExpression(Section))
            .Concat(LineForms.Of(DockSecondRoundReportReader.Form().ToString()))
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

    [Fact]
    public void TheVerdictsAreThoseOfTheDesignsTable()
    {
        var rows = new List<string>();
        foreach (Match row in VerdictRow().Matches(DockGrammar.Section(Section)))
        {
            var verdicts = Quoted().Matches(row.Groups["verdicts"].Value).Select(word => word.Groups[1].Value).ToList();
            rows.AddRange(Quoted().Matches(row.Groups["ids"].Value).Select(id => $"{id.Groups[1].Value}: {string.Join(", ", verdicts)}"));
        }

        Assert.Equal(
            DockSecondRoundReport.Answers.Select(answer => $"{answer.Id}: {string.Join(", ", answer.Verdicts)}").Order(StringComparer.Ordinal),
            rows.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheLimitsAreThoseOfTheDesign()
    {
        var section = DockGrammar.Section(Section);

        Assert.Equal(DockSecondRoundReportReader.MaxLines, DockGrammar.Number(section, @"at most \*\*([0-9]+) lines\*\*"));

        // These two are those of version 1.
        Assert.Equal(DockTryReportReader.MaxModules, DockSecondRoundReportReader.MaxModules);
        Assert.Equal(DockTryReportReader.MaxLineLength, DockSecondRoundReportReader.MaxLineLength);
    }

    // Each expected output of the harness is read whole and is a result, never "no result".
    [Theory]
    [MemberData(nameof(Cases))]
    public void TheReportOfEveryCaseIsReadAndIsAResult(string name)
    {
        var (_, exitCode, program, expected) = DockGrammar.ReadCase(name);
        foreach (var written in DockGrammar.Outputs(expected))
        {
            var own = written.Where(line => line.StartsWith(Mark, StringComparison.Ordinal)).ToList();

            var report = Read(written);

            Assert.Equal((own.Count, (ulong)(written.Count - own.Count)), (report.Lines, report.OtherLines));
            if (own.Count == 0)
            {
                Assert.Equal((DockTryReportState.None, "dockhost.exe"), (report.State, program));
                continue;
            }

            Assert.Equal((DockTryReportState.Valid, exitCode), (report.State, report.ExitCode));
            Assert.Equal(DockSecondRoundReport.FactNames.Order(StringComparer.Ordinal), report.Facts.Keys.Order(StringComparer.Ordinal));
            var values = report.Facts.Select(fact => $"{fact.Key} {fact.Value}")
                .Concat(report.Steps.Select(step => "step " + step))
                .Concat(report.Calls.Select(call => "call " + call))
                .Concat(report.Modules.Select(module => "module " + module))
                .Concat(DockTryGrammarTests.LinesOfAFailure(report))
                .Append("version 2")
                .Append(string.Create(CultureInfo.InvariantCulture, $"exit {report.ExitCode}"));
            Assert.Equal(own.Order(StringComparer.Ordinal), values.Select(value => Mark + value).Order(StringComparer.Ordinal));
            Assert.Equal(own.Where(line => line.StartsWith(Mark + "call ", StringComparison.Ordinal)), report.Calls.Select(call => Mark + "call " + call));

            var said = DockSecondRoundTexts.Conclude(report, exitCode, "THE END.");
            Assert.DoesNotContain("No result", said, StringComparison.Ordinal);
            Assert.DoesNotContain("THE END", said, StringComparison.Ordinal);
            Assert.StartsWith("No result: the report says exit code", DockSecondRoundTexts.Conclude(report, exitCode + 1, string.Empty), StringComparison.Ordinal);
        }
    }

    // Each reader refuses the other's report as a whole.
    [Fact]
    public void NeitherReaderTakesTheOtherVersion()
    {
        var second = DockGrammar.Outputs(DockGrammar.ReadCase("dockhost_second_round").Expected).First();
        var first = new DockTryReportReader();
        foreach (var line in second)
        {
            first.Add(DockGrammar.Entry(line));
        }

        Assert.Equal((DockTryReportState.NotValid, false), (first.Read().State, first.Read().SaysThatTheRoundPassed(81)));

        var report = Read(DockGrammar.Outputs(DockGrammar.ReadCase("dockhost_second_round_with_try").Expected).First());
        Assert.Equal((DockTryReportState.NotValid, "it is not version 2 of the report"), (report.State, report.Fault));
    }

    [Fact]
    public void TheCasesHoldReportsOfBothPrograms()
    {
        var programs = Cases.Select(row => DockGrammar.ReadCase(row.Data).Program).ToHashSet();

        Assert.Superset(new HashSet<string>(["dockhost_try.exe", "dockhost_test.exe"]), programs);
        Assert.True(Cases.Count > 50, $"Only {Cases.Count} cases were found.");
    }

    private static bool IsTaken(string line)
    {
        var isVersion = line.StartsWith(Mark + "version", StringComparison.Ordinal);
        return Read(isVersion ? [line] : [Version, line]).OtherLines == 0;
    }

    private static DockSecondRoundReport Read(IEnumerable<string> lines)
    {
        var reader = new DockSecondRoundReportReader();
        foreach (var line in lines)
        {
            reader.Add(DockGrammar.Entry(line));
        }

        return reader.Read();
    }

    // A leading zero, or a number above the range that the design's tables give.
    [GeneratedRegex("^dock-try: (?:[a-z0-9-]+ (?:entry-)?0[0-9]+|guard-[a-z0-9]+ entry-(?:1[89][0-9]|17[4-9]|[2-9][0-9][0-9])|(?:value-(?:u4|u16|a2)|exit) (?:2[5-9]|[3-9][0-9])[0-9]|(?:failure-code|value-h5|loader-error) [4-9][0-9]{9}|events[a-z0-9-]* [5-9][0-9]{3}|(?:library-size|time-[a-z]+|threads-[a-z]+|modules) (?:1[89]|[2-9][0-9])[0-9]{18}|" + DockGrammar.FaultOutOfRange + ")$")]
    private static partial Regex OutOfRange();

    // A row of the table "answer-": one or more IDs, and then the verdicts.
    [GeneratedRegex(@"^\| (?<ids>`[a-z0-9-]+`(?:, `[a-z0-9-]+`)*) \| (?<verdicts>`(?:passed|expected|open)`(?:, `[a-z]+`)+) \| ", RegexOptions.Multiline)]
    private static partial Regex VerdictRow();

    [GeneratedRegex("`([a-z0-9-]+)`")]
    private static partial Regex Quoted();
}
