// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// What the tests of both versions of the report share: a section of docs/design/dock-host.md with the regular
// expression in it, the cases of tests/runtime, and lines that are almost those of a grammar.
internal static partial class DockGrammar
{
    public const string Mark = "dock-try: ";

    // A fault's line that the expression takes and no reader does: its code or its offset has a leading zero
    // or is above 32 bits.
    public const string FaultOutOfRange =
        "fault (?:0[0-9]+|[4-9][0-9]{9}) [^ ]+ [^ ]+ [0-9]+|fault [0-9]+ [^ ]+ [^ ]+ (?:0[0-9]+|[4-9][0-9]{9})";

    // The names of the cases that start the program with an argument, from the case files themselves.
    public static TheoryData<string> CasesWith(string argument)
    {
        var cases = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(CompatTestFiles.Repository("tests", "runtime", "cases"), "dockhost*.json").Order(StringComparer.Ordinal))
        {
            if (ReadCase(Path.GetFileNameWithoutExtension(file)).Arguments.Contains(argument))
            {
                cases.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return cases;
    }

    public static (string[] Arguments, int ExitCode, string Program, string Expected) ReadCase(string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(CompatTestFiles.Repository("tests", "runtime", "cases", name + ".json")));
        var root = document.RootElement;
        return (
            root.TryGetProperty("arguments", out var arguments) ? [.. arguments.EnumerateArray().Select(argument => argument.GetString()!)] : [],
            root.GetProperty("exit_code").GetInt32(),
            root.GetProperty("program").GetString()!,
            root.GetProperty("expected").GetString()!);
    }

    // What a case's program writes: its expected output, whose patterns stand once for their shortest and
    // once for their longest text.
    public static IEnumerable<IReadOnlyList<string>> Outputs(string expected)
    {
        var lines = File.ReadAllLines(CompatTestFiles.Repository("tests", "runtime", "expected", expected));
        foreach (var pick in new Func<IReadOnlyList<string>, string>[] { all => all[0], all => all[^1] })
        {
            yield return
            [
                .. lines.Select(line => line[..2] switch
                {
                    "= " => line[2..],
                    "~ " => pick(LineForms.Of(Narrow(line[2..]))),
                    _ => throw new FormatException($"{expected} has a line of another kind: {line}"),
                }),
            ];
        }
    }

    public static HostLogEntry Entry(string line) => new(LogLevel.Information, 1, line, HostLineSource.GuestOutput);

    // The numbers of a loader's error and of a fault have 32 bits, so that the longest text that stands for one
    // in a pattern has 10 digits and not 20.
    private static string Narrow(string pattern) =>
        pattern.StartsWith(Mark + "fault ", StringComparison.Ordinal) || pattern.StartsWith(Mark + "loader-error ", StringComparison.Ordinal)
            ? pattern.Replace("[0-9]+", "[0-9]{1,10}", StringComparison.Ordinal)
            : pattern;

    // Each line with one character less, more or changed, at every place.
    public static IEnumerable<string> Near(string line)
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

    // One section of the design, such as "7.5".
    public static string Section(string number)
    {
        var design = File.ReadAllText(CompatTestFiles.Repository("docs", "design", "dock-host.md")).ReplaceLineEndings("\n");
        var start = design.IndexOf($"\n### {number} ", StringComparison.Ordinal) + 1;
        var end = design.IndexOf("\n### ", start, StringComparison.Ordinal);
        var chapter = design.IndexOf("\n## ", start, StringComparison.Ordinal);
        Assert.True(start > 0 && chapter > start, $"The design has no section {number}.");
        return design[start..(end < 0 ? chapter : Math.Min(end, chapter))];
    }

    public static string DesignExpression(string section) => Assert.Single(Expression().Matches(Section(section))).Value;

    // As tools/RunDockHostCases.cs takes it: in .NET a $ also matches before a last line feed.
    public static Regex Whole(string expression) => new(expression[..^1] + @"\z", RegexOptions.CultureInvariant);

    public static int Number(string text, string pattern) =>
        int.Parse(Assert.Single(Regex.Matches(text, pattern)).Groups[1].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\^dock-try: .*\$$", RegexOptions.Multiline)]
    private static partial Regex Expression();
}
