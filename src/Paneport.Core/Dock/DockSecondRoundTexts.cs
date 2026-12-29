// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// What the second round came to, in one sentence or a few, out of its report and the exit code of the
// process (docs/design/dock-host.md sections 7.5 and 7.6). A finished report that lacks a fact, that names
// another exit code or that says two things at once is no result, and the text says so.
internal static class DockSecondRoundTexts
{
    // DOCK_EXIT_TRY_ANSWER, beside the two codes of DockTryTexts.
    public const int Answer = 83;

    public const string Stopped = "The round was stopped.";

    private const int Interface = (int)DockExitCode.ClientInterface;

    // The two answers of the shutdown, which can go wrong after something else ended the round.
    private static readonly string[] s_shutdownAnswers = ["c13", "c1-closed"];

    private static readonly string[] s_exports = ["x1", "x2", "x3"];

    // What a pass needs beside the facts that make a round whole, as the first round's pass does.
    private static readonly string[] s_found = ["library-size", "library-sha256", "failure-code"];

    private const string Uncertain = " A line of the report was damaged or lost, so the last step and the last call are uncertain.";

    // What the exit code of the process says alone, without the report.
    public static string DescribeExit(long code) => code switch
    {
        DockTryTexts.Done => "The program ended with its code for a whole round (81).",
        DockTryTexts.Timeout => "The program ended with its code for a time limit (82).",
        Answer => "The program ended with its code for an answer that ended the round (83).",
        Interface => "The library lacks a name, gave no client object, or gave an object that the guard refused.",
        _ => DockTryTexts.DescribeExit(code),
    };

    // end says how the process ended, such as with DescribeExit.
    public static string Conclude(DockSecondRoundReport report, long? process, string end)
    {
        if (report.State == DockTryReportState.None)
        {
            return $"No result: the program gave no report. {end}";
        }

        if (report.State == DockTryReportState.NotValid)
        {
            return $"No result: the report of the program is not valid, because {report.Fault}. {end}";
        }

        var said = ConcludeValid(report, process, end);

        // A whole round names no last step.
        return report.IsUncertain && !IsWhole(report, process) ? said + Uncertain : said;
    }

    // Whether round 2 passed, for its note: the report is valid, has every fact of a round that went through,
    // agrees with itself and knows each thing that the round looked for.
    public static bool SaysThatTheRoundPassed(DockSecondRoundReport report, long? process) =>
        report.State == DockTryReportState.Valid
        && DockSecondRoundReport.FactNames.All(report.Facts.ContainsKey)
        && IsWhole(report, process)
        && AgreesWithItself(report, DockTryTexts.Done)
        && s_found.All(name => report.Fact(name) != DockSecondRoundReport.Unknown);

    private static bool IsWhole(DockSecondRoundReport report, long? process) =>
        report.ExitCode == DockTryTexts.Done && process == DockTryTexts.Done && FindUnknown(report) is null;

    private static string ConcludeValid(DockSecondRoundReport report, long? process, string end)
    {
        if (report.ExitCode is not { } code)
        {
            return process is Answer || DockTryTexts.IsOwnExit(process)
                ? $"No result: the report's last line is missing, although the exit code is one of the program's own. {end} {LastOf(report)}"
                : $"{end} The report has no last line. {LastOf(report)}";
        }

        if (code != process)
        {
            return Text($"No result: the report says exit code {code}, and {(process is { } other ? $"the process ended with {DockTexts.CodeOf(other)}" : "the process gave none")}.");
        }

        var missing = DockSecondRoundReport.FactNames.Where(name => !report.Facts.ContainsKey(name)).ToList();
        if (missing.Count > 0)
        {
            return Text($"No result: the report has its last line, but {missing.Count} of its {DockSecondRoundReport.FactNames.Count} facts are missing ({missing[0]} is the first). {end}");
        }

        if (!AgreesWithItself(report, code))
        {
            return $"No result: the report contradicts itself about what ended the round. {end}";
        }

        return code == DockTryTexts.Done && FindUnknown(report) is { } unknown
            ? $"No result: the report has the code of a whole round, but one of its facts is not what a whole round finds ({unknown} is {report.Fact(unknown)}). {end}"
            : Describe(report, code);
    }

    // The first fact that a whole round has to know and this report does not. A3 is not called without a folder.
    private static string? FindUnknown(DockSecondRoundReport report)
    {
        foreach (var (name, needed) in s_exports.Select(id => ("export-" + id, "found"))
            .Append(("object", "given"))
            .Concat(DockSecondRoundReport.Guards.Select(id => ("guard-" + id, "passed"))))
        {
            if (report.Fact(name) != needed)
            {
                return name;
            }
        }

        return DockSecondRoundReport.Answers
            .Where(answer => answer.Id != "a3" || report.Fact("value-a2") != "0")
            .Select(answer => "answer-" + answer.Id)
            .FirstOrDefault(name => report.Fact(name) == DockSecondRoundReport.Unknown);
    }

    // Where the round ended, for a line of the record.
    public static string DescribeEnd(DockSecondRoundReport report) => report.Fact("ended-at") switch
    {
        "none" => "nothing ended it early",
        DockSecondRoundReport.Unknown => $"step {report.LastStep(withShutdown: true)}, at no entry that was judged",
        var at when at.StartsWith("guard-", StringComparison.Ordinal) =>
            $"step {report.LastStep(withShutdown: false)}, at the guard for the object of {DockSecondRoundReport.NameOf(at["guard-".Length..])}",
        var at => $"step {report.LastStep(withShutdown: at is "c13" or "c1-closed")}, at {DockSecondRoundReport.NameOf(at)}",
    };

    // The lines of the record that come before the report itself.
    public static IEnumerable<string> DescribeRound(DockSecondRoundReport report)
    {
        if (report.State != DockTryReportState.Valid)
        {
            yield break;
        }

        var uncertain = report.IsUncertain ? " (uncertain, because a line of the report was damaged or lost)" : string.Empty;
        yield return $"Where the round ended: {DescribeEnd(report)}{uncertain}";
        yield return $"Last call: {report.LastCall ?? "none"}{(report.LastCall is not null && EndedInACall(report) ? " (it may not have come back)" : string.Empty)}{uncertain}";
        yield return $"Connected to Steam, as the client says (value-u5): {Known(report, "value-u5")}. "
            + $"Events: connected (events-e1) {Known(report, "events-e1")}, connecting failed (events-e2) {Known(report, "events-e2")}, connection ended (events-e3) {Known(report, "events-e3")}.";
    }

    // Whether nothing says that the last call came back: no last line, a time limit, or a shutdown without an end.
    private static bool EndedInACall(DockSecondRoundReport report) =>
        report.ExitCode is null or DockTryTexts.Timeout
        || (report.Fact("shutdown") == DockSecondRoundReport.Unknown && report.Steps.Contains(DockSecondRoundReport.StepNames[^1]));

    private static string Known(DockSecondRoundReport report, string name) =>
        report.Fact(name) is var value && value == DockSecondRoundReport.Unknown ? "not known" : value;

    private static string Describe(DockSecondRoundReport report, int code) => code switch
    {
        DockTryTexts.Done => "The whole round went through: no answer ended it, and the client was shut down."
            + (report.IsConnectedWithoutASignIn ? " The client was connected to Steam without a sign-in (U4 gave 2), which the record does not expect." : string.Empty),
        Answer => $"An answer ended the round: {DescribeEnd(report)}. {DescribeVerdict(report)} {DescribeShutdown(report)}",
        Interface => $"{DescribeRefusal(report)} {DescribeShutdown(report)}".TrimEnd(),
        DockTryTexts.Timeout => $"A time limit ended the round. {LastOf(report)}",
        _ => DescribeExit(code),
    };

    private static string DescribeVerdict(DockSecondRoundReport report)
    {
        var at = report.Fact("ended-at");
        var said = report.Fact("answer-" + at) == "refuted"
            ? "The answer is another one than the record knows, so the entry is refuted."
            : "The answer is not the one that the record expects. That does not refute the entry by itself.";
        return at == "sizes" ? $"{said} The event is {DockSecondRoundReport.NameOf(report.Fact("size-event"))}." : said;
    }

    private static string DescribeRefusal(DockSecondRoundReport report)
    {
        var at = report.Fact("ended-at");
        if (at != DockSecondRoundReport.Unknown)
        {
            var why = report.Fact(at) switch
            {
                "object" => "it cannot be read",
                "table" => "its table is not in the library",
                var entry => $"entry {entry["entry-".Length..]} of its table leads elsewhere",
            };
            return $"The guard refused an object: {DescribeEnd(report)}. The reason: {why}.";
        }

        var missing = s_exports.Where(id => report.Fact("export-" + id) == "missing").Select(DockSecondRoundReport.NameOf).ToList();
        return missing.Count > 0
            ? $"The library does not export {string.Join(" and ", missing)}."
            : $"The library gave no client object (failure code {report.Fact("failure-code")}).";
    }

    private static string DescribeShutdown(DockSecondRoundReport report) => report.Fact("shutdown") switch
    {
        "whole" => "The shutdown then made its calls C12, C13 and C1.",
        "part" => "In the shutdown C13 said no, so C1 was not called.",
        "left-out" => "Nothing was called after that.",
        _ when report.Steps.Contains(DockSecondRoundReport.StepNames[^1]) => $"The shutdown did not end in time. {LastOf(report)}",
        _ => string.Empty,
    };

    private static string LastOf(DockSecondRoundReport report) => report.LastCall is { } call
        ? $"The last step was {report.LastStep(withShutdown: true)}, and the last call was {call}, which may not have come back."
        : $"The last step was {report.LastStep(withShutdown: true)}, and no call was made.";

    // What the design says of ended-at: "none" with the code of a whole round alone, an answer that is not
    // the record's with 83, a refusal of the guard with 69, and "unknown" where nothing was judged. An
    // unexpected U4 ends nothing, stands beside any end, and always has the value 2.
    private static bool AgreesWithItself(DockSecondRoundReport report, int code)
    {
        var at = report.Fact("ended-at");
        var bad = DockSecondRoundReport.Guards.Select(id => "guard-" + id)
            .Where(name => report.Fact(name) is not ("passed" or DockSecondRoundReport.Unknown))
            .Concat(DockSecondRoundReport.Answers
                .Where(answer => report.Fact("answer-" + answer.Id) is var verdict
                    && (verdict == "refuted" || (verdict == "unexpected" && answer.Id != "u4")))
                .Select(answer => answer.Id))
            .ToList();
        if (report.Fact("answer-u4") != DockSecondRoundReport.Unknown && report.IsConnectedWithoutASignIn != (report.Fact("value-u4") == "2"))
        {
            return false;
        }

        var isGuard = at.StartsWith("guard-", StringComparison.Ordinal);
        return at switch
        {
            "none" => code == DockTryTexts.Done && bad.Count == 0 && report.Fact("shutdown") == "whole",
            DockSecondRoundReport.Unknown => code is not (DockTryTexts.Done or Answer) && bad.Count == 0
                && (code != Interface || report.Fact("object") == "none" || s_exports.Any(id => report.Fact("export-" + id) == "missing")),
            _ => code == (isGuard ? Interface : Answer) && bad.Contains(at) && bad.All(name => name == at || s_shutdownAnswers.Contains(name)),
        };
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
