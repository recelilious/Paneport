// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the reader of the first try's report to the program that writes it: to the regular expression of
// docs/design/dock-host.md section 7.5, which tools/RunDockHostCases.cs holds the program to, and to the
// expected outputs of the cases of --try, which the runtime job holds it to.
public sealed partial class DockTryGrammarTests
{
    private const string Mark = "dock-try: ";
    private const string Version = Mark + "version 1";

    // Every case that starts the program with --try, from the case files themselves.
    public static TheoryData<string> Cases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var file in Directory.EnumerateFiles(CompatTestFiles.Repository("tests", "runtime", "cases"), "dockhost*.json").Order(StringComparer.Ordinal))
            {
                if (ReadCase(Path.GetFileNameWithoutExtension(file)).Arguments.Contains("--try"))
                {
                    cases.Add(Path.GetFileNameWithoutExtension(file));
                }
            }

            return cases;
        }
    }

    [Fact]
    public void TheReaderTakesEveryLineOfTheDesignsExpression()
    {
        var grammar = DesignExpression();
        var lines = LineForms.Of(grammar);

        Assert.All(lines, line => Assert.Matches(Whole(grammar), line));
        Assert.True(lines.Count > 100, $"Only {lines.Count} lines came out of the expression.");
        Assert.All(lines, line => Assert.True(IsTaken(line), line));
    }

    // The other direction: a form that only the reader knows would let a line of Valve's library through.
    [Fact]
    public void TheDesignsExpressionTakesEveryLineOfTheReader()
    {
        var grammar = Whole(DesignExpression());

        // Another version's first line is taken to refuse the whole report.
        var more = LineForms.Of(DockTryReportReader.Form().ToString())
            .Where(line => !grammar.IsMatch(line) && !line.StartsWith(Mark + "version ", StringComparison.Ordinal));

        Assert.Empty(more);
    }

    // Each line of both expressions with one character less, more or changed, at every place.
    [Fact]
    public void TheReaderTakesNoLineThatTheDesignsExpressionRefuses()
    {
        var grammar = Whole(DesignExpression());
        var near = LineForms.Of(DesignExpression())
            .Concat(LineForms.Of(DockTryReportReader.Form().ToString()))
            .SelectMany(Near)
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
        var others = Near(Version).Where(line => line != Version && IsTaken(line)).ToList();

        Assert.NotEmpty(others);
        Assert.All(others, line => Assert.Equal(DockTryReportState.NotValid, Read([line, Mark + "object given"]).State));
    }

    [Fact]
    public void TheLimitsAreThoseOfTheDesign()
    {
        var section = Section();

        Assert.Equal(DockTryReportReader.MaxLineLength + 1, Number(section, @"at most \*\*([0-9]+) bytes\*\*"));
        Assert.Equal(DockTryReportReader.MaxLines, Number(section, @"at most \*\*([0-9]+) lines\*\*"));
        Assert.Equal(DockTryReportReader.MaxModules, Number(section, "for the first ([0-9]+) at most"));
    }

    // The lines of the harness's expected output, whose patterns stand for their shortest and longest text.
    [Theory]
    [MemberData(nameof(Cases))]
    public void TheReportOfEveryCaseIsRead(string name)
    {
        var (_, exitCode, expected) = ReadCase(name);
        var lines = File.ReadAllLines(CompatTestFiles.Repository("tests", "runtime", "expected", expected));

        foreach (var pick in new Func<IReadOnlyList<string>, string>[] { all => all[0], all => all[^1] })
        {
            var written = lines.Select(line => line[..2] switch
            {
                "= " => line[2..],
                "~ " => pick(LineForms.Of(line[2..])),
                _ => throw new FormatException($"{expected} has a line of another kind: {line}"),
            }).ToList();
            var own = written.Where(line => line.StartsWith(Mark, StringComparison.Ordinal)).ToList();

            var report = Read(written);

            Assert.Equal((own.Count, (ulong)(written.Count - own.Count)), (report.Lines, report.OtherLines));
            if (own.Count == 0)
            {
                // The program that ships has no such mode, and is silent.
                Assert.Equal((DockTryReportState.None, "dockhost.exe"), (report.State, ReadProgram(name)));
                continue;
            }

            Assert.Equal((DockTryReportState.Valid, exitCode), (report.State, report.ExitCode));
            Assert.Equal(DockTryReport.FactNames.Order(StringComparer.Ordinal), report.Facts.Keys.Order(StringComparer.Ordinal));
            var values = report.Facts.Select(fact => $"{fact.Key} {fact.Value}")
                .Concat(report.Steps.Select(step => "step " + step))
                .Concat(report.Modules.Select(module => "module " + module))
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
        var programs = Cases.Select(row => ReadProgram(row.Data)).ToHashSet();

        Assert.Superset(new HashSet<string>(["dockhost_try.exe", "dockhost_test.exe"]), programs);
    }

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
            reader.Add(new HostLogEntry(LogLevel.Information, 1, line, HostLineSource.GuestOutput));
        }

        return reader.Read();
    }

    private static IEnumerable<string> Near(string line)
    {
        const string Characters = "0159afgxAZ._+- :\r\n\u0661\u00e9";
        for (var i = 0; i <= line.Length; i++)
        {
            foreach (var character in Characters)
            {
                yield return line.Insert(i, character.ToString());
                if (i < line.Length)
                {
                    yield return string.Concat(line.AsSpan(0, i), character.ToString(), line.AsSpan(i + 1));
                }
            }

            if (i < line.Length)
            {
                yield return line.Remove(i, 1);
            }
        }
    }

    private static string Section()
    {
        var design = File.ReadAllText(CompatTestFiles.Repository("docs", "design", "dock-host.md")).ReplaceLineEndings("\n");
        var start = design.IndexOf("### 7.5 ", StringComparison.Ordinal);

        // Section 7.6 holds version 2, which this reader refuses.
        return design[start..design.IndexOf("\n### ", start, StringComparison.Ordinal)];
    }

    private static string DesignExpression() => Assert.Single(Expression().Matches(Section())).Value;

    // As tools/RunDockHostCases.cs takes it: in .NET a $ also matches before a last line feed.
    private static Regex Whole(string expression) => new(expression[..^1] + @"\z", RegexOptions.CultureInvariant);

    private static int Number(string text, string pattern) =>
        int.Parse(Assert.Single(Regex.Matches(text, pattern)).Groups[1].Value, CultureInfo.InvariantCulture);

    private static (string[] Arguments, int ExitCode, string Expected) ReadCase(string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(CompatTestFiles.Repository("tests", "runtime", "cases", name + ".json")));
        var root = document.RootElement;
        return (
            root.TryGetProperty("arguments", out var arguments) ? [.. arguments.EnumerateArray().Select(argument => argument.GetString()!)] : [],
            root.GetProperty("exit_code").GetInt32(),
            root.GetProperty("expected").GetString()!);
    }

    private static string ReadProgram(string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(CompatTestFiles.Repository("tests", "runtime", "cases", name + ".json")));
        return document.RootElement.GetProperty("program").GetString()!;
    }

    [GeneratedRegex(@"^\^dock-try: .*\$$", RegexOptions.Multiline)]
    private static partial Regex Expression();

    // A leading zero, or a number above the range that the design's table gives.
    [GeneratedRegex("^dock-try: (?:[a-z0-9-]+ (?:entry-)?0[0-9]+|guard entry-[5-9][0-9]|(?:close-byte|exit) (?:2[5-9]|[3-9][0-9])[0-9]|failure-code [4-9][0-9]{9}|(?:library-size|time-[a-z]+|threads-[a-z]+|modules) (?:1[89]|[2-9][0-9])[0-9]{18})$")]
    private static partial Regex OutOfRange();
}
