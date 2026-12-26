// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// The processor time per frame and the end's rows of the summary tool (docs/design/session-flow.md
// section 9), on records made by hand.
public sealed class SessionReportTests
{
    private const string Start = """{"type":"session","format":1,"startedUtc":"2026-12-24T10:00:00Z"}""";
    private const string Export = """{"type":"export","session":true}""";
    private const string End = """{"type":"end","s":90,"reason":"The game ended."}""";

    // Server, encode, finish, the two guest groups, the busiest, main, host and the rest.
    private static readonly string s_before = Cpu(2, 100, 100, 220, 40, 420, 300, 360, 60, 40, 20);
    private static readonly string s_first = Cpu(4, 50, 200, 100, 40, 500, 100, 440, 100, 0, 100);
    private static readonly string s_withoutFrames = Cpu(6, 0, 40, 0, 0, 0, 200, 200, 0, 0, 0);
    private static readonly string s_after = Cpu(8, 100, 300, 0, 0, 0, 0, 0, 0, 0, 0);

    [Fact]
    public void TheTimeOfAGroupIsDividedByTheFramesAndByTheTime()
    {
        var table = Read(
            Start,
            s_before,
            """{"type":"measurement","s":2,"state":"start"}""",
            s_first,
            s_withoutFrames,
            """{"type":"measurement","s":6,"state":"end"}""",
            s_after).ProcessorTime();

        // The measurement: 50 frames, and 4 s of which 2 have no frame. The session: 250 frames in 6 s of
        // the 8 s.
        Assert.Equal(
            """
            | Threads | Last measurement: ms per frame | Last measurement: share of one core | Whole session: ms per frame | Whole session: share of one core |
            |---|---|---|---|---|
            | Wineserver | 4.00 | 6.0% | 2.40 | 8.0% |
            | DXMT encode thread | 2.00 | 2.5% | 1.28 | 4.0% |
            | DXMT finish thread | 0.80 | 1.0% | 0.32 | 1.0% |
            | Other guest threads of the highest class | 10.00 | 12.5% | 3.68 | 11.5% |
            | All other guest threads | 2.00 | 7.5% | 1.60 | 7.5% |
            | Busiest guest thread of each interval (part of a guest group above) | 8.80 | 16.0% | 3.20 | 12.5% |
            | Main thread | 2.00 | 2.5% | 0.64 | 2.0% |
            | The host's other threads | 0.00 | 0.0% | 0.16 | 0.5% |
            | The rest | 2.00 | 2.5% | 0.48 | 1.5% |
            | Sum of the groups | 22.80 | 34.5% | 10.56 | 36.0% |

            """.ReplaceLineEndings("\n"),
            table);
    }

    [Fact]
    public void WithoutAMeasurementTheTableCoversTheSessionAlone()
    {
        var table = Read(Start, s_before, s_first, s_withoutFrames, s_after).ProcessorTime();

        Assert.StartsWith(
            "| Threads | Whole session: ms per frame | Whole session: share of one core |\n|---|---|---|\n| Wineserver | 2.40 | 8.0% |\n",
            table,
            StringComparison.Ordinal);
        Assert.Contains("| Sum of the groups | 10.56 | 36.0% |\n", table, StringComparison.Ordinal);
    }

    [Fact]
    public void IntervalsWithoutFramesGiveNoTimePerFrame()
    {
        var table = Read(Start, s_withoutFrames).ProcessorTime();

        Assert.Contains("| All other guest threads | not measured | 10.0% |\n", table, StringComparison.Ordinal);
    }

    [Fact]
    public void AMeasurementWithoutAnIntervalIsNotMeasured()
    {
        var table = Read(
            Start,
            s_before,
            """{"type":"measurement","s":2,"state":"start"}""",
            """{"type":"measurement","s":3,"state":"end"}""").ProcessorTime();

        Assert.Contains("| Wineserver | not measured | not measured | 1.00 | 5.0% |\n", table, StringComparison.Ordinal);
    }

    [Fact]
    public void TheThreadsOfTheTopListsHaveATableOfTheirOwn()
    {
        var table = Read(
            Start,
            Top(2, """{"n":1,"name":"game","ms":400},{"n":2,"name":"game","ms":200}"""),
            """{"type":"measurement","s":2,"state":"start"}""",
            Top(4, """{"n":2,"name":"wine_dsound_mixer","ms":500},{"n":1,"name":"game","ms":100},{"n":3,"name":"game","ms":20}"""),
            """{"type":"measurement","s":4,"state":"end"}""",
            Top(6, """{"n":4,"name":"game","ms":60}""")).ProcessorTime();

        // The session: 6 s. Thread 1 used 500 ms of them.
        Assert.EndsWith(
            """

            The busiest guest threads one by one; a thread counts only in the intervals in which it was among the five busiest.

            | Number | Name | Last measurement: share of one core | Whole session: share of one core |
            |---|---|---|---|
            | 2 | wine_dsound_mixer | 25.0% | 11.7% |
            | 1 | game | 5.0% | 8.3% |
            | 3 | game | 1.0% | 0.3% |
            | 4 | game | 0.0% | 1.0% |

            """.ReplaceLineEndings("\n"),
            table,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheTableOfTheThreadsStopsAtTenRows()
    {
        var threads = string.Join(',', Enumerable.Range(1, 12).Select(n => string.Create(
            CultureInfo.InvariantCulture, $$"""{"n":{{n}},"name":"game","ms":{{n}}}""")));

        var table = Read(Start, Top(2, threads)).ProcessorTime();

        Assert.Contains("| Number | Name | Whole session: share of one core |\n|---|---|---|\n| 12 | game |", table, StringComparison.Ordinal);
        Assert.EndsWith("| 3 | game | 0.2% |\n", table, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordWithoutTopListsHasNoSuchTable()
    {
        Assert.DoesNotContain("| Number |", Read(Start, s_first).ProcessorTime(), StringComparison.Ordinal);
        Assert.DoesNotContain("| Number |", Read(Start, Top(2, string.Empty)).ProcessorTime(), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordWithoutCpuLinesSaysSo()
    {
        Assert.Equal("Not recorded: the export has no `cpu` lines.\n", Read(Start, End).ProcessorTime());
    }

    [Theory]
    [InlineData("""{"type":"cause","s":90,"kind":"missingLibrary","exitCode":3221225781,"name":"example.dll"}""", "a file that the game needs was not found: example.dll, exit code 0xC0000135")]
    [InlineData("""{"type":"cause","s":90,"kind":"missingFunction","name":"example.ExampleCall"}""", "a part of Windows that Paneport does not have: example.ExampleCall")]
    [InlineData("""{"type":"cause","s":90,"kind":"takenBase","exitCode":-1073741800}""", "the place in memory that the game needs was taken, exit code 0xC0000018")]
    [InlineData("""{"type":"cause","s":90,"kind":"dotNet"}""", "the game needs .NET")]
    [InlineData("""{"type":"cause","s":90,"kind":"crash","exitCode":3221225477}""", "the game crashed, exit code 0xC0000005")]
    [InlineData("""{"type":"cause","s":90,"kind":"somethingNew"}""", "somethingNew")]
    public void TheCauseOfTheEndIsNamed(string cause, string expected)
    {
        var table = Read(Start, cause, End, Export).MetricsTable();

        Assert.Contains($"| Cause of the end | {expected} |\n", table, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEndWithoutACauseIsNoneKnownAndAnOlderBuildRecordedNone()
    {
        var table = Read(Start, End, Export).MetricsTable();

        Assert.Contains("| Cause of the end | none known |\n", table, StringComparison.Ordinal);
        Assert.DoesNotContain("How the game was quit", table, StringComparison.Ordinal);
        Assert.DoesNotContain("No picture yet", table, StringComparison.Ordinal);
        Assert.Contains("| Cause of the end | not recorded |\n", Read(Start, End).MetricsTable(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("closed", "the game closed by itself when asked")]
    [InlineData("timeout", "asked to close, then ended by Paneport after the wait")]
    [InlineData("again", "ended by Paneport at a second Quit")]
    [InlineData("direct", "ended by Paneport at once, because the game could not be asked")]
    public void HowTheGameWasQuitIsSaid(string quit, string expected)
    {
        var end = string.Create(CultureInfo.InvariantCulture, $$"""{"type":"end","s":90,"reason":"The game was quit.","quit":"{{quit}}"}""");

        Assert.Contains($"| How the game was quit | {expected} |\n", Read(Start, end, Export).MetricsTable(), StringComparison.Ordinal);
    }

    [Fact]
    public void AGameWithoutAPictureSaysAfterWhichTime()
    {
        var table = Read(Start, """{"type":"picture","s":32.4,"state":"none"}""", End, Export).MetricsTable();

        Assert.Contains("| No picture yet after | 0:00:32 |\n", table, StringComparison.Ordinal);
    }

    // The reading with the highest footprint counts, and of those that say what Metal had
    // allocated.
    [Fact]
    public void TheGraphicsMemoryIsThatOfTheHighestFootprint()
    {
        var table = Read(
            Start,
            """{"type":"memory","s":1,"footprintMiB":1600,"peakFootprintMiB":1600,"graphicsMiB":900}""",
            """{"type":"memory","s":263,"footprintMiB":6753,"peakFootprintMiB":6753,"graphicsMiB":5100}""",
            """{"type":"memory","s":264,"footprintMiB":6753,"peakFootprintMiB":6753,"graphicsMiB":5200}""",
            """{"type":"memory","s":300,"footprintMiB":2675,"peakFootprintMiB":6753,"graphicsMiB":6000}""",
            """{"type":"memory","s":301,"footprintMiB":6800,"peakFootprintMiB":6900}""",
            End).MetricsTable();

        Assert.Contains(
            "| Peak memory footprint | 6900 MiB |\n| Graphics memory at the highest footprint | 5100 MiB of 6753 MiB at 0:04:23 |\n",
            table,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordWithoutGraphicsMemorySaysSo()
    {
        var table = Read(Start, """{"type":"memory","s":1,"footprintMiB":1600,"peakFootprintMiB":1600}""", End).MetricsTable();

        Assert.Contains("| Graphics memory at the highest footprint | not recorded |\n", table, StringComparison.Ordinal);
    }

    private static SessionReport Read(params string[] lines) => SessionReport.Read(lines);

    // An interval of two seconds that ends at s and lists these threads.
    private static string Top(int s, string threads) => string.Create(
        CultureInfo.InvariantCulture,
        $$$"""{"type":"cpu","s":{{{s}}},"seconds":2,"frames":10,"ms":{},"top":[{{{threads}}}]}""");

    // An interval of two seconds that ends at s.
    private static string Cpu(
        int s,
        int frames,
        int server,
        int encode,
        int finish,
        int guestHighest,
        int guest,
        int busiest,
        int main,
        int host,
        int other) => string.Create(
            CultureInfo.InvariantCulture,
            $$$"""{"type":"cpu","s":{{{s}}},"seconds":2,"frames":{{{frames}}},"ms":{"server":{{{server}}},"encode":{{{encode}}},"finish":{{{finish}}},"guestHighest":{{{guestHighest}}},"guest":{{{guest}}},"busiest":{{{busiest}}},"main":{{{main}}},"host":{{{host}}},"other":{{{other}}}}}""");
}
