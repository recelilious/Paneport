// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the two tables of the Dock host, that of the second round (src/guest/dockhost/round_entries.h) and
// what the third one adds with the account (account_entries.h), to the interface record
// (docs/design/dock-interfaces.md), so that they cannot drift apart: a position of a table that is none of
// the record's, or one that must never be called, fails here before a device sees it.
public sealed partial class DockRoundEntriesTests
{
    private static readonly Dictionary<char, string> s_interfaces = new()
    {
        ['C'] = "CLIENT",
        ['H'] = "UTILITIES",
        ['U'] = "USER",
        ['A'] = "APP_MANAGER",
        ['I'] = "APP_INFO",
    };

    [Fact]
    public void EveryPositionIsThatOfItsEntryInTheRecord()
    {
        var record = RecordPositions();
        List<(string Id, string Interface, int Position)> table = [.. Table(), .. AccountTable()];

        Assert.All(table, entry => Assert.Equal((entry.Id, record.GetValueOrDefault(entry.Id, -1)), (entry.Id, entry.Position)));
        Assert.All(table, entry => Assert.Equal((entry.Id, s_interfaces[entry.Id[0]]), (entry.Id, entry.Interface)));
        Assert.Equal(table.Count, table.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(table.Count, table.Select(entry => (entry.Interface, entry.Position)).Distinct().Count());
    }

    // The step names its functions in the column "What the test build does", and C9 as "the loop" of
    // section 7.2.
    [Fact]
    public void TheTableHoldsTheFunctionsOfStepT4AndNoOther()
    {
        var step = Step("### 14.3 ", "T4");
        Assert.Contains("the loop", step, StringComparison.Ordinal);

        var named = Named(step).Append("C9").ToHashSet(StringComparer.Ordinal);

        Assert.Equal(named.Order(StringComparer.Ordinal), Table().Select(entry => entry.Id).Order(StringComparer.Ordinal));
    }

    // Both steps begin with T4, whose functions stand in the other table. T7 begins with T6.
    [Fact]
    public void TheTableOfTheAccountHoldsTheFunctionsOfStepsT6AndT7AndNoOther()
    {
        var first = Step("### 14.4 ", "T6");
        var second = Step("### 14.4 ", "T7");
        Assert.StartsWith("T4, ", first, StringComparison.Ordinal);
        Assert.StartsWith("T6 up to the sign-in, ", second, StringComparison.Ordinal);

        var known = Table().Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var named = Named(first).Concat(Named(second)).Where(id => !known.Contains(id)).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(named.Order(StringComparer.Ordinal), AccountTable().Select(entry => entry.Id).Order(StringComparer.Ordinal));
    }

    // The tables bind the program only while nothing else calls through an object: round.c looks a position
    // up in them, candidate.c has the one of round 1, and object_check.c reads addresses and calls none.
    [Fact]
    public void NoOtherFileTakesAFunctionOutOfAnObject()
    {
        var uses = Directory.EnumerateFiles(CompatTestFiles.Repository("src", "guest", "dockhost"), "*.c")
            .SelectMany(file => TableUse().Matches(File.ReadAllText(file)).Select(match => $"{Path.GetFileName(file)} {match.Value}"))
            .Order(StringComparer.Ordinal);

        Assert.Equal(["candidate.c table[C1_POSITION]", "object_check.c table[entry]", "round.c table[entries[entry].position]"], uses);
    }

    [Fact]
    public void NoPositionIsOneThatMustNeverBeCalled()
    {
        var forbidden = ForbiddenPositions();

        // A table of the record that this test cannot read any more would forbid nothing.
        Assert.Equal([2, 51, 58, 221, 260], positions("USER"));
        Assert.Equal([0, 1, 27, 29, 68, 80, 86], positions("APP_MANAGER"));
        Assert.Equal(12, forbidden.Count);
        Assert.DoesNotContain(Table(), entry => forbidden.Contains((entry.Interface, entry.Position)));
        Assert.DoesNotContain(AccountTable(), entry => forbidden.Contains((entry.Interface, entry.Position)));

        IEnumerable<int> positions(string name) =>
            forbidden.Where(position => position.Interface == name).Select(position => position.Position).Order();
    }

    [Fact]
    public void EveryEventIsThatOfTheRecord()
    {
        var record = Rows(Section("### 7.3 "))
            .Where(row => EventId().IsMatch(row[0]))
            .Select(row => (row[0], int.Parse(row[1], CultureInfo.InvariantCulture), sizesOf(row[2])))
            .ToList();
        var table = EventLine().Matches(Header())
            .Select(match => (match.Groups[1].Value, Number(match, 2), (Number(match, 3), Number(match, 4))))
            .ToList();

        Assert.Equal(14, record.Count);
        Assert.Equal(record, table);

        static (int, int) sizesOf(string text)
        {
            int[] sizes = [.. text.Split(" or ").Select(size => int.Parse(size, CultureInfo.InvariantCulture))];
            return (sizes[0], sizes[^1]);
        }
    }

    private static List<(string Id, string Interface, int Position)> Table() => Entries(Header());

    private static List<(string Id, string Interface, int Position)> AccountTable() =>
        Entries(Read("src", "guest", "dockhost", "account_entries.h"));

    private static List<(string Id, string Interface, int Position)> Entries(string header)
    {
        var table = EntryLine().Matches(header).Select(match => (match.Groups[1].Value, match.Groups[2].Value, Number(match, 3))).ToList();

        // Every line that begins like an entry was read.
        Assert.Equal(EntryStart().Count(header), table.Count);
        Assert.NotEmpty(table);
        return table;
    }

    // The tables whose columns are ID, a function, and its position.
    private static Dictionary<string, int> RecordPositions()
    {
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in Rows(Record()).Where(row => row.Length == 10 && FunctionId().IsMatch(row[0])))
        {
            // One function outside of both rounds has two positions, so it is none that a table could hold.
            if (int.TryParse(row[2], NumberStyles.None, CultureInfo.InvariantCulture, out var position))
            {
                positions.Add(row[0], position);
            }
        }

        return positions;
    }

    private static HashSet<(string Interface, int Position)> ForbiddenPositions()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Client object"] = "CLIENT",
            ["Utilities"] = "UTILITIES",
            ["User"] = "USER",
            ["App manager"] = "APP_MANAGER",
        };
        return [.. Rows(Section("### 14.5 "))
            .Skip(1)
            .SelectMany(row => row[1].Split(", ").Select(position => (names[row[0]], int.Parse(position, CultureInfo.InvariantCulture))))];
    }

    // What the test build does in a step.
    private static string Step(string heading, string id) => Assert.Single(Rows(Section(heading)), row => row[0] == id)[1];

    private static IEnumerable<string> Named(string step) => Mentions().Matches(step).SelectMany(Expand);

    private static IEnumerable<string> Expand(Match mention)
    {
        var letter = mention.Groups[1].Value;
        var first = Number(mention, 2);
        var last = mention.Groups[3].Success ? Number(mention, 3) : first;
        return Enumerable.Range(first, last - first + 1).Select(number => string.Create(CultureInfo.InvariantCulture, $"{letter}{number}"));
    }

    // The cells of every row of the tables in a text, the row of dashes left out.
    private static IEnumerable<string[]> Rows(string text) => text.Split('\n')
        .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
        .Select(line => line.Trim('|', ' ').Split(" | ").Select(cell => cell.Trim()).ToArray());

    private static string Section(string heading)
    {
        var record = Record();
        var start = record.IndexOf("\n" + heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"The record has no section {heading}.");
        var end = record.IndexOf("\n##", start + 1, StringComparison.Ordinal);
        return record[start..end];
    }

    private static int Number(Match match, int group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    private static string Record() => Read("docs", "design", "dock-interfaces.md");

    private static string Header() => Read("src", "guest", "dockhost", "round_entries.h");

    private static string Read(params string[] parts) => File.ReadAllText(CompatTestFiles.Repository(parts)).ReplaceLineEndings("\n");

    [GeneratedRegex(@"^    ENTRY\(([A-Z][0-9]+), ([A-Z_]+), ([0-9]+)\)(?: \\)?$", RegexOptions.Multiline)]
    private static partial Regex EntryLine();

    [GeneratedRegex(@"^\s*ENTRY\s*\(", RegexOptions.Multiline)]
    private static partial Regex EntryStart();

    [GeneratedRegex(@"^    EVENT\((E[0-9]+), ([0-9]+), ([0-9]+), ([0-9]+)\)(?: \\)?$", RegexOptions.Multiline)]
    private static partial Regex EventLine();

    [GeneratedRegex(@"\b([CHUAI])([0-9]+)(?: to \1([0-9]+))?\b")]
    private static partial Regex Mentions();

    [GeneratedRegex("^[CHUAI][0-9]+$")]
    private static partial Regex FunctionId();

    [GeneratedRegex(@"\btable\s*\[(?:[^\[\]]|\[[^\[\]]*\])*\]")]
    private static partial Regex TableUse();

    [GeneratedRegex("^E[0-9]+$")]
    private static partial Regex EventId();
}
