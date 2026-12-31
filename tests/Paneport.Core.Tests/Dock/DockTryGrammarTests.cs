// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the reader of the first try's report to the program that writes it: to the regular expression of
// docs/design/dock-host.md section 7.5, which tools/RunDockHostCases.cs holds the program to, and to the
// expected outputs of the cases of --try, which the runtime job holds it to.
public sealed partial class DockTryGrammarTests
{
    private const string Mark = DockGrammar.Mark;
    private const string Section = "7.5";
    private const string Version = Mark + "version 1";

    // Every case that starts the program with --try, from the case files themselves.
    public static TheoryData<string> Cases => DockGrammar.CasesWith("--try");

    [Fact]
    public void TheReaderTakesEveryLineOfTheDesignsExpression()
    {
        var grammar = DockGrammar.DesignExpression(Section);
        var lines = LineForms.Of(grammar);

        Assert.All(lines, line => Assert.Matches(DockGrammar.Whole(grammar), line));
        Assert.True(lines.Count > 100, $"Only {lines.Count} lines came out of the expression.");
        Assert.All(lines, line => Assert.True(IsTaken(line), line));
    }

    // The other direction: a form that only the reader knows would let a line of Valve's library through.
    [Fact]
    public void TheDesignsExpressionTakesEveryLineOfTheReader()
    {
        var grammar = DockGrammar.Whole(DockGrammar.DesignExpression(Section));

        // Another version's first line is taken to refuse the whole report.
        var more = LineForms.Of(DockTryReportReader.Form().ToString())
            .Where(line => !grammar.IsMatch(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        Assert.Empty(more);
    }

    // Each line of both expressions with one character less, more or changed, at every place.
    [Fact]
    public void TheReaderTakesNoLineThatTheDesignsExpressionRefuses()
    {
        var grammar = DockGrammar.Whole(DockGrammar.DesignExpression(Section));
        var near = LineForms.Of(DockGrammar.DesignExpression(Section))
            .Concat(LineForms.Of(DockTryReportReader.Form().ToString()))
            .SelectMany(DockGrammar.Near)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var refused = near.Where(line => !grammar.IsMatch(line)).ToList();

        Assert.True(refused.Count > 10_000, $"Only {refused.Count} lines are none of the grammar.");
        Assert.DoesNotContain(refused, line => IsTaken(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        // Of those that the expression takes, the reader refuses only a number that the table refuses.
        Assert.All(near.Where(line => grammar.IsMatch(line) && !IsTaken(line)), line => Assert.Matches(OutOfRange(), line));
    }

    [Fact]
    public void AnotherVersionIsNoReport()
    {
        var others = DockGrammar.Near(Version).Where(line => line != Version && IsTaken(line)).ToList();

        Assert.NotEmpty(others);
        Assert.All(others, line => Assert.Equal(DockTryReportState.NotValid, Read([line, Mark + "object given"]).State));
    }

    [Fact]
    public void TheLimitsAreThoseOfTheDesign()
    {
        var section = DockGrammar.Section(Section);

        Assert.Equal(DockTryReportReader.MaxLineLength + 1, DockGrammar.Number(section, @"at most \*\*([0-9]+) bytes\*\*"));
        Assert.Equal(DockTryReportReader.MaxLines, DockGrammar.Number(section, @"at most \*\*([0-9]+) lines\*\*"));
        Assert.Equal(DockTryReportReader.MaxModules, DockGrammar.Number(section, "for the first ([0-9]+) at most"));
        Assert.Equal(DockFault.Most, DockGrammar.Number(section, "at most ([0-9]+) in a report"));
    }

    // The lines of the harness's expected output, whose patterns stand for their shortest and longest text.
    [Theory]
    [MemberData(nameof(Cases))]
    public void TheReportOfEveryCaseIsRead(string name)
    {
        var (_, exitCode, program, expected) = DockGrammar.ReadCase(name);
        foreach (var written in DockGrammar.Outputs(expected))
        {
            var own = written.Where(line => line.StartsWith(Mark, StringComparison.Ordinal)).ToList();

            var report = Read(written);

            Assert.Equal((own.Count, (ulong)(written.Count - own.Count)), (report.Lines, report.OtherLines));
            if (own.Count == 0)
            {
                // The program that ships has no such mode, and is silent.
                Assert.Equal((DockTryReportState.None, "dockhost.exe"), (report.State, program));
                continue;
            }

            Assert.Equal((DockTryReportState.Valid, exitCode), (report.State, report.ExitCode));
            Assert.Equal(DockTryReport.FactNames.Order(StringComparer.Ordinal), report.Facts.Keys.Order(StringComparer.Ordinal));
            var values = report.Facts.Select(fact => $"{fact.Key} {fact.Value}")
                .Concat(report.Steps.Select(step => "step " + step))
                .Concat(report.Modules.Select(module => "module " + module))
                .Concat(LinesOfAFailure(report))
                .Append("version 1")
                .Append(string.Create(CultureInfo.InvariantCulture, $"exit {report.ExitCode}"));
            Assert.Equal(own.Order(StringComparer.Ordinal), values.Select(value => Mark + value).Order(StringComparer.Ordinal));
            Assert.Equal(own.Where(line => line.StartsWith(Mark + "step ", StringComparison.Ordinal)), report.Steps.Select(step => Mark + "step " + step));
        }
    }

    // Both the program of the device test flavor and the one with our stub of the library are among them.
    [Fact]
    public void TheCasesHoldReportsOfBothPrograms()
    {
        var programs = Cases.Select(row => DockGrammar.ReadCase(row.Data).Program).ToHashSet();

        Assert.Superset(new HashSet<string>(["dockhost_try.exe", "dockhost_test.exe"]), programs);
    }

    // The lines that a report's loader error and faults were read from, without the mark, for both versions.
    internal static IEnumerable<string> LinesOfAFailure(DockReport report) =>
        (report.LoaderError is { } error ? new[] { string.Create(CultureInfo.InvariantCulture, $"loader-error {error}") } : [])
            .Concat(report.ProgramFaults.Select(
                fault => string.Create(CultureInfo.InvariantCulture, $"fault {fault.Code} {fault.Access} {fault.Module} {fault.Offset}")));

    private static bool IsTaken(string line)
    {
        var isVersion = line.StartsWith(Mark + "version", StringComparison.Ordinal);
        var report = Read(isVersion ? [line] : [Version, line]);
        return report.OtherLines == 0;
    }

    private static DockTryReport Read(IEnumerable<string> lines)
    {
        var reader = new DockTryReportReader();
        foreach (var line in lines)
        {
            reader.Add(DockGrammar.Entry(line));
        }

        return reader.Read();
    }

    // A leading zero, or a number above the range that the design's table gives.
    [GeneratedRegex("^dock-try: (?:[a-z0-9-]+ (?:entry-)?0[0-9]+|guard entry-[5-9][0-9]|(?:close-byte|exit) (?:2[5-9]|[3-9][0-9])[0-9]|(?:failure-code|loader-error) [4-9][0-9]{9}|(?:library-size|time-[a-z]+|threads-[a-z]+|modules) (?:1[89]|[2-9][0-9])[0-9]{18}|" + DockGrammar.FaultOutOfRange + ")$")]
    private static partial Regex OutOfRange();
}
