// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// The report of the first try's program (docs/design/dock-host.md, "The report"): only whole lines of its
// forms are taken, and of anything else only the number is known.
public sealed class DockTryReportTests
{
    private const string Mark = "dock-try: ";
    private const string Version = Mark + "version 1";
    private static readonly string s_hash = new('a', 64);

    private readonly DockTryReportReader _reader = new();

    public static TheoryData<string, string> Forms
    {
        get
        {
            var forms = new TheoryData<string, string>();
            foreach (var step in DockTryReport.StepNames)
            {
                forms.Add("step " + step, "- steps: " + step);
            }

            string[] many = ["library-size", "time-library", "time-exports", "time-object", "time-close", "time-wait", "threads-before", "threads-after", "modules"];
            foreach (var (names, values) in new (string[], string[])[]
            {
                (many, ["0", "18446744073709551615", "unknown"]),
                (["library-sha256"], [s_hash, "unknown"]),
                (["export-x1", "export-x2", "export-x3"], ["found", "missing", "unknown"]),
                (["object"], ["given", "none", "unknown"]),
                (["failure-code"], ["0", "4294967295", "unknown"]),
                (["guard"], ["passed", "object", "table", "entry-0", "entry-49", "unknown"]),
                (["close-byte"], ["0", "255", "unknown"]),
                (["module"], ["a", "Steam_client64.x+y-1.dll", new string('m', 64), "unknown"]),
            })
            {
                foreach (var name in names)
                {
                    foreach (var value in values)
                    {
                        forms.Add($"{name} {value}", $"- {name}: {value}");
                    }
                }
            }

            return forms;
        }
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void EveryFormOfTheGrammarIsTaken(string line, string shown)
    {
        Lines(Version, Mark + line);

        var report = _reader.Read();

        Assert.Equal((DockTryReportState.Valid, 2, 0UL), (report.State, report.Lines, report.OtherLines));
        Assert.Contains(shown, report.Describe(null));
    }

    [Theory]
    [InlineData("dock-try: exit 256")]
    [InlineData("dock-try: exit 081")]
    [InlineData("dock-try: exit -1")]
    [InlineData("dock-try: close-byte 256")]
    [InlineData("dock-try: failure-code 4294967296")]
    [InlineData("dock-try: library-size 18446744073709551616")]
    [InlineData("dock-try: library-size 00")]
    [InlineData("dock-try: guard entry-50")]
    [InlineData("dock-try: guard entry-07")]
    [InlineData("dock-try: step  library")]
    [InlineData("dock-try: step other")]
    [InlineData("dock-try: export-x4 found")]
    [InlineData("dock-try: object Given")]
    [InlineData("dock-try: module folder\\robin")]
    [InlineData("dock-try: module ")]
    [InlineData("dock-try: account robin")]
    [InlineData("dock-try:object given")]
    [InlineData(" dock-try: object given")]
    [InlineData("dock-try: object given ")]
    [InlineData("Dock-try: object given")]
    [InlineData("robin dock-try: object given")]
    [InlineData("dock-try: object givenrobin")]
    [InlineData("dock-try: object given\r")]
    [InlineData("dock-try: object given\n")]
    [InlineData("dock-try: object given\ndock-try: guard passed")]
    [InlineData("dock-try: close-byte \u0661")]
    [InlineData("dock-try: module r\u00f6bin.dll")]
    [InlineData("dock-try: module \ufffd.dll")]
    [InlineData("")]
    public void AnyOtherLineIsCountedAndNothingElse(string line)
    {
        Lines(Version, line, Mark + "exit 81");

        var report = _reader.Read();

        Assert.Equal((DockTryReportState.Valid, 2, 1UL), (report.State, report.Lines, report.OtherLines));
        Assert.Empty(report.Facts);
        Assert.Empty(report.Steps);
        Assert.Empty(report.Modules);
        Assert.DoesNotContain("robin", string.Join('\n', report.Describe(81)), StringComparison.OrdinalIgnoreCase);
    }

    // 64 characters are the longest name, so only a line that is no form at all can pass the length.
    [Fact]
    public void ALineThatIsTooLongIsAnotherLine()
    {
        Lines(Version, Mark + "module " + new string('m', 65), Mark + "module " + new string('m', 500));

        Assert.Equal((1, 2UL), (_reader.Read().Lines, _reader.Read().OtherLines));
    }

    [Fact]
    public void ForeignLinesBeforeBetweenAndAfterDoNotTouchTheReport()
    {
        Lines("robin", Version, "robin", Mark + "object given", "robin", Mark + "exit 81", "robin");

        var report = _reader.Read();

        Assert.Equal((DockTryReportState.Valid, 3, 4UL), (report.State, report.Lines, report.OtherLines));
        Assert.Equal(81, report.ExitCode);
    }

    // The host cuts a long line into pieces. A piece never counts as a line, also when it looks like one.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(500)]
    public void PiecesOfAnySizeAreOneLine(int size)
    {
        foreach (var line in new[] { Version, Mark + "library-sha256 " + s_hash, new string('x', 300), Mark + "exit 81" })
        {
            for (var start = 0; start < line.Length; start += size)
            {
                Add(line[start..Math.Min(start + size, line.Length)], start > 0);
            }
        }

        var report = _reader.Read();

        Assert.Equal((DockTryReportState.Valid, 3, 1UL), (report.State, report.Lines, report.OtherLines));
        Assert.Equal(s_hash, report.Facts["library-sha256"]);
        Assert.Equal(81, report.ExitCode);
    }

    [Fact]
    public void APieceThatLooksLikeALineIsNone()
    {
        Lines(Version);
        Add(new string('x', 511));
        Add(Mark + "object given", true);
        Add(Mark + "guard passed", true);

        // The beginning of this one was dropped.
        _reader.Add(new HostLogEntry(LogLevel.Warning, 1, "3 lines dropped", HostLineSource.GuestOutput, 7, false, 3));
        Add(Mark + "exit 81", true);

        var report = _reader.Read();
        Assert.Equal((1, 2UL, 3UL), (report.Lines, report.OtherLines, report.LostLines));
        Assert.Empty(report.Facts);
        Assert.Null(report.ExitCode);
    }

    [Fact]
    public void ALineWithoutAnEndIsOneLineAndIsNotKept()
    {
        Lines(Version);
        var piece = new string('x', 511);
        Add(piece);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100_000; index++)
        {
            Add(piece, true);
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 10_000);
        Assert.Equal((1, 1UL), (_reader.Read().Lines, _reader.Read().OtherLines));
    }

    [Theory]
    [InlineData("another version", "dock-try: version 2", "dock-try: object given")]
    [InlineData("no version", "dock-try: object given", "dock-try: exit 81")]
    [InlineData("a late version", "dock-try: object given", "dock-try: version 1")]
    [InlineData("two versions", "dock-try: version 1", "dock-try: version 1")]
    [InlineData("a fact twice", "dock-try: version 1", "dock-try: object given", "dock-try: object given")]
    [InlineData("a fact with two values", "dock-try: version 1", "dock-try: object given", "dock-try: object none")]
    [InlineData("a step twice", "dock-try: version 1", "dock-try: step close", "dock-try: step wait", "dock-try: step close")]
    [InlineData("a line after the last", "dock-try: version 1", "dock-try: exit 81", "dock-try: object given")]
    [InlineData("two last lines", "dock-try: version 1", "dock-try: exit 81", "dock-try: exit 81")]
    public void AReportThatBreaksTheRulesIsNotShown(string rule, params string[] lines)
    {
        Lines([.. lines, "robin", Mark + "guard passed"]);

        var report = _reader.Read();

        Assert.NotEmpty(rule);
        Assert.Equal(DockTryReportState.NotValid, report.State);
        Assert.Equal("Exit code in the report: none", report.DescribeExit(81));
        Assert.Equal(
            [
                $"Report of the program: not valid ({lines.Length + 1} lines of its form, not shown)",
                "Other lines that the program wrote: 1 (counted only, kept nowhere)",
            ],
            report.Describe(81));
        Assert.Empty(report.Facts);
        Assert.Empty(report.Steps);
        Assert.Null(report.ExitCode);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    [InlineData(5000, false)]
    public void AReportHasABoundedNumberOfLines(int modules, bool valid)
    {
        Lines([Version, .. Enumerable.Range(0, modules).Select(index => $"{Mark}module m{index}.dll")]);

        var report = _reader.Read();

        Assert.Equal(valid ? DockTryReportState.Valid : DockTryReportState.NotValid, report.State);
        Assert.Equal(valid ? modules : 0, report.Modules.Count);
        Assert.True(DockTryReport.StepNames.Count + DockTryReport.FactNames.Count + DockTryReportReader.MaxModules + 2 <= DockTryReportReader.MaxLines);
    }

    [Fact]
    public void AWholeReportIsShownInAFixedOrder()
    {
        Lines(
            Version, Mark + "step arguments", Mark + "threads-before 3", Mark + "step library", Mark + "library-sha256 " + s_hash,
            Mark + "library-size 1234", Mark + "module b.dll", Mark + "module a.dll", Mark + "exit 69");

        Assert.Equal(
            [
                "Report of the program: 9 lines",
                "- steps: arguments, library",
                "- library-size: 1234",
                "- library-sha256: " + s_hash,
                "- export-x1: not reported",
                "- export-x2: not reported",
                "- export-x3: not reported",
                "- object: not reported",
                "- failure-code: not reported",
                "- guard: not reported",
                "- close-byte: not reported",
                "- time-library: not reported",
                "- time-exports: not reported",
                "- time-object: not reported",
                "- time-close: not reported",
                "- time-wait: not reported",
                "- threads-before: 3",
                "- threads-after: not reported",
                "- modules: not reported",
                "- module: b.dll",
                "- module: a.dll",
                "Other lines that the program wrote: 0 (counted only, kept nowhere)",
            ],
            _reader.Read().Describe(69));
    }

    [Fact]
    public void TheTwoExitCodesStandBesideEachOther()
    {
        Assert.Equal("Exit code in the report: none", _reader.Read().DescribeExit(81));
        Lines(Version, Mark + "exit 81");

        Assert.Equal("Exit code in the report: 81, the same as that of the process.", _reader.Read().DescribeExit(81));
        Assert.Equal("Exit code in the report: 81. This is NOT the code of the process.", _reader.Read().DescribeExit(-1073741819));
        Assert.Equal("Exit code in the report: 81. The process gave none.", _reader.Read().DescribeExit(null));
    }

    // A program that ends with a code of its own has finished, so there the line is what is missing.
    [Theory]
    [InlineData(-1073741819L, "The program was ended before it finished. Last step: object.")]
    [InlineData(0L, "The program was ended before it finished. Last step: object.")]
    [InlineData(null, "The program was ended before it finished. Last step: object.")]
    [InlineData(82L, "The report's last line is missing, although the exit code is one of the program's own. The line was lost. Last step: object.")]
    public void AMissingLastLineNamesTheLastStep(long? process, string said)
    {
        Lines(Version, Mark + "step library", Mark + "step object");

        Assert.Equal(said, _reader.Read().Describe(process).ElementAt(1));

        // Text of the library before the report's mark on one line.
        Lines("robin" + Mark + "step close");
        Assert.Equal(said + " A line of the report was damaged or lost, so the last step is uncertain.", _reader.Read().Describe(process).ElementAt(1));
    }

    // The report goes to the standard output alone.
    [Fact]
    public void TheStandardErrorIsCountedAndNeverRead()
    {
        Lines(Version);
        _reader.Add(new HostLogEntry(LogLevel.Information, 1, Mark + "object given", HostLineSource.GuestErrors, 7));
        _reader.Add(new HostLogEntry(LogLevel.Information, 1, new string('x', 511), HostLineSource.GuestErrors, 7));
        _reader.Add(new HostLogEntry(LogLevel.Information, 1, Mark + "guard passed", HostLineSource.GuestErrors, 7, true));

        var report = _reader.Read();

        Assert.Equal((1, 2UL), (report.Lines, report.OtherLines));
        Assert.Empty(report.Facts);
    }

    [Fact]
    public void AnEmptyOutputIsNoReport()
    {
        Assert.Equal(
            ["Report of the program: none", "Other lines that the program wrote: 0 (counted only, kept nowhere)"],
            _reader.Read().Describe(81));
    }

    private void Lines(params string[] lines)
    {
        foreach (var line in lines)
        {
            Add(line);
        }
    }

    private void Add(string text, bool continues = false) =>
        _reader.Add(new HostLogEntry(LogLevel.Information, 1, text, HostLineSource.GuestOutput, 7, continues));
}
