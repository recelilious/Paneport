// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// Ties the table of the second round (src/guest/dockhost/round_entries.h) to the interface record
// (docs/design/dock-interfaces.md), so that the two cannot drift apart: a position of the table that is
// none of the record's, or one that must never be called, fails here before a device sees it.
public sealed partial class DockRoundEntriesTests
{
    private static readonly Dictionary<char, string> s_interfaces = new()
    {
        ['C'] = "CLIENT",
        ['H'] = "UTILITIES",
        ['U'] = "USER",
        ['A'] = "APP_MANAGER",
    };

    [Fact]
    public void EveryPositionIsThatOfItsEntryInTheRecord()
    {
        var record = RecordPositions();
        var table = Table();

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
        var step = Assert.Single(Rows(Section("### 14.3 ")), row => row[0] == "T4")[1];
        Assert.Contains("the loop", step, StringComparison.Ordinal);

        var named = Mentions().Matches(step).SelectMany(Expand).Append("C9").ToHashSet(StringComparer.Ordinal);

        Assert.Equal(named.Order(StringComparer.Ordinal), Table().Select(entry => entry.Id).Order(StringComparer.Ordinal));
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

    private static List<(string Id, string Interface, int Position)> Table()
    {
        var header = Header();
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
            // One function outside of T4 has two positions, so it is none that the table could hold.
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

    [GeneratedRegex(@"\b([CHUA])([0-9]+)(?: to \1([0-9]+))?\b")]
    private static partial Regex Mentions();

    [GeneratedRegex("^[CHUA][0-9]+$")]
    private static partial Regex FunctionId();

    [GeneratedRegex("^E[0-9]+$")]
    private static partial Regex EventId();
}
